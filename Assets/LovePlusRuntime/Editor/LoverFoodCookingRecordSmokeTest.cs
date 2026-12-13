using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class LoverFoodCookingRecordSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var doc = JObject.Parse(File.ReadAllText("tools/data/lover_food_cooking_record_native.json"));
            foreach (var row in doc["rows"])
            {
                var state = new ScenarioGameState(); state.ReseedRandom(123);
                foreach (var pair in ((JObject)row["initial"]).Properties()) state.WriteU8Flag(uint.Parse(pair.Name), (uint)pair.Value);
                foreach (var flag in row["initial_bits"].Values<uint>()) state.WriteBitFlag(flag, 1);
                CheckVm(state, (uint)row["native"], row["args"].Values<uint>().ToArray(), (byte)row["replay"], (uint)row["result"], row);
                for (var flag = 0x04000000u; flag < 0x04000893; flag++)
                    Require(state.ReadU8Flag(flag) == ((uint?)row["bytes"][flag.ToString()] ?? 0), "Cooking byte differs " + flag.ToString("x") + " native=" + row["native"] + " args=" + row["args"] + " replay=" + row["replay"]);
                for (var flag = 0x04000000u; flag < 0x04000700; flag++)
                    Require(state.ReadBitFlag(flag) == (row["bits"].Values<uint>().Contains(flag) ? 1 : 0), "Cooking bit differs " + flag.ToString("x") + " native=" + row["native"]);
                foreach (var time in row["time"])
                    Require(LovePlusFriendTimeFlags.IsEnabled(state, (uint)time[0], (uint)time[2], (int)time[3], (byte)time[1]), "Original cooking deadline");
                Require(JsonConvert.SerializeObject(state.CaptureSnapshot()) == JsonConvert.SerializeObject(ScenarioGameState.FromSnapshot(state.CaptureSnapshot()).CaptureSnapshot()), "Cooking save roundtrip");
            }
            foreach (var row in doc["queries"])
            {
                var state = new ScenarioGameState(); state.ReseedRandom((uint)row["seed"]);
                var stats = row["stats"].Values<uint>().ToArray();
                for (var i = 0; i < 5; i++) state.WriteU8Flag(0x04000137u + (uint)i, stats[i]);
                var args = (uint)row["native"] == 923 ? new[] { (uint)row["selector"] } : new[] { (uint)row["selector"], (uint)row["second"] };
                CheckVm(state, (uint)row["native"], args, 0, (uint)row["genre"] < 5 ? (uint)row["result"] : uint.MaxValue, row, (uint)row["girl"]);
                if ((uint)row["genre"] < 5) Require(state.CaptureRandomState().SequenceEqual(row["random"].Values<uint>()), "Cooking result RNG " + row);
            }
            foreach (var row in doc["breakfast"])
            {
                var state = new ScenarioGameState(); state.ReseedRandom((uint)row["seed"]);
                CheckVm(state, 930, new[] { (uint)row["genre"] }, 0, (uint)row["result"], row, 1, (int)row["month"]);
                Require(state.CaptureRandomState().SequenceEqual(row["random"].Values<uint>()), "Original breakfast shuffle RNG");
            }
            Debug.Log("LoverFoodCookingRecordSmokeTest PASS144 original records and1134 actual cooking results.");
        }
        private static void CheckVm(ScenarioGameState state, uint native, uint[] topFirst, byte replay, uint expected, JToken row, uint girl = 1, int month = 10)
        {
                var commands = LovePlusNativeCommands.CreateDefault(null);
                LovePlusLoverFoodSession.Register(commands);
                var runtime = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
                //The original fixture explicitly supplies statistics+24=9785;
                //ctor calendarDay is no longer a production owner substitute.
                state.WriteNativeValue(LovePlusProgressDayCounterState.CurrentKey, 9785);
                runtime.BindScriptClock(new DateTime(2026, month, 16));
                LovePlusSharedFlagProcessOwners.BindState(runtime, 0, replay, null);
                var session = new LovePlusLoverFoodSession(new DateTime(2026, month, 16), 9785, () => 302, scriptReplay: replay);
                session.BindCookingOwners(() => girl, null);
                LovePlusLoverFoodSession.Attach(runtime, session);
                var args = topFirst.Reverse().ToArray();
                var operation = new ScenarioOperation
                {
                    op = "call_native", function_id = native, argument_count = args.Length,
                    source_offsets = new[] { 0, 1 },
                    arguments = args.Select((value, index) => new ScenarioArgument
                    { push_index = index, value = new ScenarioExpression { kind = "constant", value = value } }).ToArray()
                };
                var result = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = 0 };
                var status = runtime.Start(new ScenarioObjectIr
                {
                    entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                    blocks = new[] { new ScenarioBasicBlock
                    {
                        label = "main", operations = new[] { operation },
                        state_out = new ScenarioBlockState { accumulator = result, condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                        terminator = new ScenarioTerminator { op = "return", value = result }
                    } }
                });
                Require(expected == uint.MaxValue ? status == ScenarioRuntimeStatus.Faulted : status == ScenarioRuntimeStatus.Completed && runtime.ReturnValue == expected,
                    "Original dispatcher/owner/arity differs: " + row + " status=" + status + " actual=" + runtime.ReturnValue + " " + runtime.Error);
        }
        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
