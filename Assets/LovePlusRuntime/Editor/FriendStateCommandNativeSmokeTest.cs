using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Component comparison with unchanged retail opcode87 fixtures.
    /// This does not replace production host, natural route or device acceptance.</summary>
    public static class FriendStateCommandNativeSmokeTest
    {
        private const string Hash = "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c";
        private static int cases, assertions;

        public static void RunFromCommandLine()
        {
            Run();
            Debug.Log("LOVEPLUS_FRIEND_STATE_NATIVE_OK");
        }

        public static void Run()
        {
            cases = assertions = 0;
            var root = Directory.GetCurrentDirectory();
            var path = Path.Combine(root, "tools/data/friend_state_command_native.json");
            var proof = JObject.Parse(File.ReadAllText(path));
            Need((string)proof["schema"] == "friend-state-command-native-v1" &&
                (string)proof["code_sha256"] == Hash, "Unverified Friend command native fixture.");
            var counts = new Dictionary<uint, int>();
            foreach (var row in proof["rows"])
            {
                var native = (uint)row["native"];
                if (!LovePlusFriendStateCommands.Ids.Contains(native)) continue;
                CheckRow(row);
                counts[native] = counts.TryGetValue(native, out var count) ? count + 1 : 1;
                cases++;
            }
            Need(LovePlusFriendStateCommands.Ids.All(id => counts.ContainsKey(id) &&
                counts[id] == (int)proof["counts"][id.ToString()]), "Fixture must cover all eleven Friend command bodies.");
            BindingContracts();
            var report = Environment.GetEnvironmentVariable("LOVEPLUS_FRIEND_STATE_NATIVE_REPORT");
            if (string.IsNullOrWhiteSpace(report))
                report = Path.Combine(root, "build/friend-state-command-completion-20261117/friend-state-native-smoke.json");
            var directory = Path.GetDirectoryName(Path.GetFullPath(report));
            Directory.CreateDirectory(directory);
            File.WriteAllText(report, JsonConvert.SerializeObject(new
            {
                code_sha256 = Hash, fixture = path, native_cases = cases, assertions,
                counts, scope = "Eleven public default handlers against unchanged retail opcode87 component fixtures, " +
                    "including previous scalars and complete personality metadata. No natural route, UI or device acceptance."
            }, Formatting.Indented) + "\n");
        }

        private static void CheckRow(JToken row)
        {
            var input = row["input"];
            var before = row["before"];
            var source = LovePlusSaveCodec.Capture(new LovePlusProgressionState(observedDate: new DateTime(2026, 11, 17)),
                new ScenarioGameState(), 0);
            for (var girl = 0; girl < 3; girl++)
            {
                var state = before["friends"][girl];
                var relationship = source.progression.relationships.Single(value => value.girl_selector == girl);
                relationship.tokimeki = relationship.native_candidate_score = (int)state["affection"];
                relationship.tokimeki_previous = (int)state["affection_previous"];
                relationship.encounter_count = (int)state["encounters"];
                relationship.encounter_count_previous = (int)state["encounters_previous"];
                relationship.character_type = (int)state["kind"];
                relationship.character_type_change_state = (int)state["phase"];
                relationship.character_type_points = state["type_points"].Values<int>().ToArray();
                relationship.character_type_points_previous = state["type_point_scalars"]
                    .Select(scalar => (int?)(int)scalar[1]).ToArray();
                relationship.native_personality = Personality(girl, state);
            }
            source.scenario_state.encounter_log = before["player"]["history"].Values<int>().ToArray();
            var loaded = LovePlusSaveCodec.Restore(source);
            var flags = new ScenarioGameState();
            foreach (var flag in input["flag_ids"].Values<uint>()) flags.WriteBitFlag(flag, 1);
            var registry = new NativeCommandRegistry();
            LovePlusFriendStateCommands.ConfigureDefault(registry);
            var vm = new ScenarioRuntime(loaded.ScenarioState, registry) { RejectGenericPortableCommands = true };
            if ((bool)input["process"]) vm.LoverScriptProcess = new LovePlusLoverScriptProcessState(replay: (byte)input["replay"]);
            var observed = new LovePlusFriendStateCommands.Inputs
            {
                ProcessPresent = (bool)input["process"], Replay = (byte)input["replay"],
                RelationshipPresent = (bool)input["relationship"], RelationshipMode = (int)input["mode"],
                ActiveLoverGirl = (uint)input["active_girl"], Friends = loaded.Progression.Relationship,
                FlagOwnerPresent = (bool)input["flags"], Flags = flags,
                PlayerPresent = (bool)input["player"], ReadPlayerType = () => unchecked((int)(uint)input["applied_type"]),
                History = loaded.ScenarioState
            };
            LovePlusFriendStateCommands.Bind(vm, observed);
            //The structural observation is captured; replacing the caller's
            //fields or a returned projection cannot exchange the sealed owners.
            observed.ProcessPresent = null;
            observed.RelationshipPresent = null;
            observed.Flags = null;
            observed.History = null;
            observed.Validate = () => throw new InvalidOperationException("External input replacement leaked into a binding.");
            Need(LovePlusFriendStateCommands.TryGetBoundInputs(vm, out var projection), "Friend binding was not installed.");
            projection.ProcessPresent = null;
            projection.Friends = null;
            projection.Replay = 255;
            var bitsBefore = JsonConvert.SerializeObject(flags.CaptureSnapshot());
            var randomBefore = loaded.ScenarioState.CaptureRandomState();
            var status = vm.Start(Program((uint)row["native"], row["arguments"].Values<uint>().ToArray()));
            var label = "Friend native fixture " + row["native"] + "/" + row["group"] + " " + row["arguments"] +
                " input=" + input.ToString(Formatting.None);
            Need(status == ScenarioRuntimeStatus.Completed && vm.ReturnValue == (uint)row["result"], label + ": return/fault " + vm.Error);
            Need(vm.PendingTicket == null && vm.RegisteredAsyncCommands.Count == 0, label + ": unexpected UI/wait.");
            Need(bitsBefore == JsonConvert.SerializeObject(flags.CaptureSnapshot()) &&
                randomBefore.SequenceEqual(loaded.ScenarioState.CaptureRandomState()), label + ": changed flags or RNG.");
            for (var girl = 0u; girl < 3; girl++) Compare(loaded.Progression.Relationship(girl), row["after"]["friends"][(int)girl], label);
            Need(loaded.ScenarioState.SnapshotEncounterLog().SequenceEqual(row["after"]["player"]["history"].Values<int>()), label + ": Player history.");
        }

        private static LovePlusNativePersonalityState Personality(int girl, JToken state)
        {
            var first = state["axes"][0].Values<short>().ToArray();
            var second = state["axes"][1].Values<short>().ToArray();
            return new LovePlusNativePersonalityState
            {
                girl = girl, kind = (int)state["kind"], pending = (int)state["pending"], change = (byte)state["change"],
                first = first[0], previous_first = first[1], first_lower = first[2], first_upper = first[3],
                second = second[0], previous_second = second[1], second_lower = second[2], second_upper = second[3]
            };
        }

        private static void BindingContracts()
        {
            var registry = new NativeCommandRegistry();
            foreach (var id in LovePlusFriendStateCommands.Ids)
                registry.Register(id, c => LovePlusFriendStateCommands.TryExecuteBound(c, out var result)
                    ? result : throw new InvalidOperationException("Expected an installed Friend component."));
            var vm = new ScenarioRuntime(new ScenarioGameState(), registry)
            { LoverScriptProcess = new LovePlusLoverScriptProcessState() };
            LovePlusFriendStateCommands.Bind(vm, new LovePlusFriendStateCommands.Inputs { ProcessPresent = true });
            Need(LovePlusFriendStateCommands.TryGetBoundInputs(vm, out var oldProjection), "Missing captured Friend input.");
            LovePlusFriendStateCommands.Retire(vm);
            foreach (var sample in new[]
            {
                (native: 293u, args: Array.Empty<uint>(), expected: 3u),
                (native: 294u, args: Array.Empty<uint>(), expected: 0u),
                (native: 299u, args: Array.Empty<uint>(), expected: 4u),
                (native: 297u, args: new[] { 0u }, expected: 1u),
                (native: 300u, args: Array.Empty<uint>(), expected: 0u),
                (native: 295u, args: new[] { 0u, 0u }, expected: 2u),
                (native: 295u, args: new[] { uint.MaxValue, 0u }, expected: 2u)
            })
                Need(vm.Start(Program(sample.native, sample.args)) == ScenarioRuntimeStatus.Completed && vm.ReturnValue == sample.expected,
                    "TryExecuteBound validated a retired owner before the original short-arity/positive32 early return: " + sample.native);
            Need(vm.Start(Program(294, new[] { 0u })) == ScenarioRuntimeStatus.Faulted,
                "A nonempty Friend query read a retired binding.");
            var rejected = false;
            try { oldProjection.Validate(); } catch (InvalidOperationException) { rejected = true; }
            Need(rejected, "An escaped input projection retained access after retirement.");
            LovePlusFriendStateCommands.Bind(vm, new LovePlusFriendStateCommands.Inputs { ProcessPresent = true });
            vm.LoverScriptProcess = new LovePlusLoverScriptProcessState();
            Need(vm.Start(Program(293, Array.Empty<uint>())) == ScenarioRuntimeStatus.Completed && vm.ReturnValue == 3,
                "Short-arity query inspected a replaced Process.");
            Need(vm.Start(Program(294, new[] { 0u })) == ScenarioRuntimeStatus.Faulted,
                "A Friend command borrowed a replacement typed Process.");
        }

        private static void Compare(LovePlusRelationshipState actual, JToken expected, string label)
        {
            Need(actual.GirlSelector == (uint)expected["girl"] && actual.Tokimeki == (int)expected["affection"] &&
                actual.PreviousTokimeki == (int)expected["affection_previous"] &&
                actual.EncounterCount == (int)expected["encounters"] && actual.PreviousEncounterCount == (int)expected["encounters_previous"],
                label + ": current/previous affection or encounter scalar, girl " + actual.GirlSelector +
                " actual=" + JsonConvert.SerializeObject(new { actual.Tokimeki, actual.PreviousTokimeki,
                    actual.EncounterCount, actual.PreviousEncounterCount }) + " expected=" + expected.ToString(Formatting.None));
            Need(actual.CharacterTypeChangeState == (int)expected["phase"] &&
                actual.CharacterTypePoints.SequenceEqual(expected["type_points"].Values<int>()) &&
                actual.PreviousCharacterTypePoints.SequenceEqual(expected["type_point_scalars"].Select(scalar => (int?)(int)scalar[1])),
                label + ": route points/previous or transition phase, girl " + actual.GirlSelector);
            var personality = actual.NativePersonality;
            var original = Personality((int)actual.GirlSelector, expected);
            Need(actual.CharacterType == original.kind && personality != null &&
                JsonConvert.SerializeObject(personality) == JsonConvert.SerializeObject(original),
                label + ": complete personality axes/previous/pending/change, girl " + actual.GirlSelector);
        }

        private static ScenarioObjectIr Program(uint native, uint[] args)
        {
            var result = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = 0 };
            return new ScenarioObjectIr
            {
                entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock
                {
                    label = "main", operations = new[] { new ScenarioOperation
                    {
                        op = "call_native", function_id = native, argument_count = args.Length, source_offsets = new[] { 0, 1 },
                        arguments = args.Select((value, index) => new ScenarioArgument { push_index = index,
                            value = new ScenarioExpression { kind = "constant", value = value } }).ToArray()
                    } },
                    state_out = new ScenarioBlockState { accumulator = result,
                        condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                    terminator = new ScenarioTerminator { op = "return", value = result }
                } }
            };
        }

        private static void Need(bool value, string message)
        {
            assertions++;
            if (!value) throw new InvalidOperationException(message);
        }
    }
}
