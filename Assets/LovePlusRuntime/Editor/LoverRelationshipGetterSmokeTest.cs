using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverRelationshipGetterSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var document = JObject.Parse(File.ReadAllText("tools/data/lover_relationship_getter_native.json"));
            foreach (var row in document["rows"])
            {
                var arguments = row["arguments"].Values<uint>().ToArray();
                var native = (uint)row["native"];
                var query = arguments.Length == 0 ? uint.MaxValue : arguments.Last();
                uint expected = 0;
                if (native == 91 && !(bool)row["process"]) expected = (uint)arguments.Length;
                else if (arguments.Length != 0 && (bool)row["process"] && query < 3)
                {
                    var index = (int)row["mode"] == 2 && query == (uint)row["girl"] ? 3 : (int)query;
                    var character = (bool)row["relationship"] ? index : 0;
                    if (native == 92) expected = (uint)LovePlusFriendModeNativeRules.ScriptNumberForCharacterType(query, character);
                    else if ((bool)row["relationship"])
                        expected = native == 91 ? (uint)character : unchecked((uint)new[] { -32768, -1, 255, 32767 }[index]);
                }
                Need((uint)row["result"] == expected, "Original read routing/arity/replay/null contract: " + row);
            }
            var checkedVm = 0;
            foreach (var row in document["personality"])
            {
                var girl = (int)row["girl"];
                var arguments = row["arguments"].Values<uint>().ToArray();
                var characters = row["characters"].Values<int>().ToArray();
                var feelings = row["feelings"].Values<int>().ToArray();
                var index = arguments.Last() == girl ? 3 : (int)arguments.Last();
                var native = (uint)row["native"];
                var expected = native == 88 ? unchecked((uint)feelings[index]) : native == 91 ? (uint)characters[index] :
                    (uint)LovePlusFriendModeNativeRules.ScriptNumberForCharacterType(arguments.Last(), characters[index]);
                Need((uint)row["result"] == expected, "Original personality mapping differs.");
                // Native signed read is checked above; production Lover saves
                // enforce bounded0..255. Do not create corrupt Lover fixtures.
                if (feelings[3] < 0 || feelings[3] > 255) continue;
                foreach (var replay in new[] {false,true})
                {
                    var progression = new LovePlusProgressionState();
                    progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl), progression.Calendar.OriginalDate);
                    var state = new ScenarioGameState();
                    var snapshot = LovePlusSaveCodec.Capture(progression, state, 1, DateTimeOffset.UnixEpoch);
                    for (var i = 0; i < 3; i++)
                    {
                        snapshot.progression.relationships[i].character_type = characters[i];
                        snapshot.progression.relationships[i].feeling = feelings[i];
                    }
                    snapshot.progression.lover_mode.shared.character_type = characters[3];
                    snapshot.progression.lover_mode.feeling = feelings[3];
                    var restored = LovePlusSaveCodec.Restore(snapshot);
                    state = restored.ScenarioState;
                    // A conflicting generic cached value must not supersede any real record.
                    state.WriteNativeValue(LovePlusNativeStateKeys.NativeCommandValue(native, arguments.Last()), 99);
                    var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
                    var commands = LovePlusNativeCommands.CreateDefault(null);
                    new LovePlusLoverDateRelationshipContext(restored.Progression.LoverMode,
                        new LovePlusLoverDateScriptState(replay), 0, restored.Progression.Relationship).Configure(commands, replay);
                    Need(commands.GetImplementationStatus(native) == NativeCommandImplementationStatus.Verified &&
                        Execute(state, commands, native, arguments) == expected, "Actual Date VM read stale cache or wrong relationship.");
                    Need(Execute(state, commands, native, new uint[] {17, 19, arguments.Last()}) == expected,
                        "Extra arguments changed last-argument getter.");
                    Need(Execute(state, commands, native, Array.Empty<uint>()) == 0 &&
                        Execute(state, commands, native, new uint[] {3}) == 0 &&
                        Execute(state, commands, native, new uint[] {uint.MaxValue}) == 0, "Empty/invalid girl getter differs.");
                    Need(before == JsonConvert.SerializeObject(state.CaptureSnapshot()), "Read query mutated transaction state.");
                    checkedVm++;
                }
            }
            Debug.Log("LoverRelationshipGetterSmokeTest PASS13500 original ARM read cases and " + checkedVm +
                " valid saved-owner VM cases with stale cache, extra/empty/invalid arguments, replay and Friend routing.");
        }
        private static uint Execute(ScenarioGameState state, NativeCommandRegistry commands, uint native, uint[] args)
        {
            var runtime = new ScenarioRuntime(state, commands);
            var result = new ScenarioExpression {kind="operation_result",operation="call_native",source_offset=0};
            runtime.Start(new ScenarioObjectIr { entry_points = new[] {new ScenarioEntryPoint {selector=0,target="main"}},
                blocks=new[] {new ScenarioBasicBlock {label="main", operations=new[] {new ScenarioOperation {
                    op="call_native",function_id=native,argument_count=args.Length,source_offsets=new[]{0,1},
                    arguments=args.Select((v,i)=>new ScenarioArgument {push_index=i,value=new ScenarioExpression {kind="constant",value=v}}).ToArray()}},
                    state_out=new ScenarioBlockState {accumulator=result,condition_flag=new ScenarioExpression {kind="constant",value=0}},
                    terminator=new ScenarioTerminator {op="return",value=result}}}});
            Need(runtime.Status==ScenarioRuntimeStatus.Completed,"Relationship query VM: "+runtime.Error);
            return runtime.ReturnValue;
        }
        private static void Need(bool value,string message) { if(!value) throw new InvalidOperationException(message); }
    }
}
