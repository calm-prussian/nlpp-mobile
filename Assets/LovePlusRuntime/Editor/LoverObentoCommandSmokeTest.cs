using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>660's actual Process adapter and explicit component binding.
    /// The locked original matrix remains the source of packed/RNG results;
    /// this fixture does not claim natural unlocks or FoodDraw rendering.</summary>
    public static class LoverObentoCommandSmokeTest
    {
        private static int checks;
        public static void RunFromCommandLine() => Debug.Log("LOVEPLUS_OBENTO_COMMAND_PASS checks=" + RunChecks() +
            " original1983/independent-Bit-U8-TIME-Player-RNG/process-mode/global-Date-Standby/progress-counter/arity/replay/retirement; natural=0 graphics=0 device=0");

        public static int RunChecks()
        {
            checks = 0;
            var proof = JObject.Parse(File.ReadAllText("tools/data/obento-rule-boundaries-native.json"));
            Need((string)proof["schema"] == "obento-rule-boundaries-native-v1" &&
                (string)proof["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c",
                "The obento original matrix is not locked.");
            Need(proof["rows"].Count() == 1983, "The obento native coverage changed without review.");
            foreach (var row in proof["rows"])
            {
                VerifyExplicit(row);
                if (CanRepresentLover(row["inputs"])) VerifyRuntimeOwners(row);
            }
            VerifyMissingAndRetired(proof["rows"].First());
            VerifyRequiredOwners();
            VerifyGlobalDateHunger();
            return checks;
        }

        private static NativeCommandRegistry Commands()
        {
            return LovePlusNativeCommands.CreateDefault(null);
        }

        private static LovePlusLoverObentoInput Explicit(JToken row)
        {
            var i = row["inputs"]; var mask = (int)i["preference_mask"];
            return new LovePlusLoverObentoInput
            {
                ProcessPresent = true, ProcessHidden = (bool)i["hidden"],
                RelationshipPresent = (bool)i["relationship_present"], RelationshipMode = (byte)i["relationship_mode"],
                CurrentGirl = (uint)i["girl"], BitOwnerPresent = (bool)i["bit_present"],
                ByteOwnerPresent = (bool)i["byte_present"], TimeOwnerPresent = (bool)i["time_present"],
                CharacterType = (int)i["character_type"], Feeling = (int)i["feeling"], Friendship = (uint)i["friendship"],
                Month = (int)i["month"], SharedElapsedDay = (uint)i["elapsed_day"], ProcessHour = (int)i["hour"],
                DateOwnerPresent = (bool)i["date_present"], StandbyActive = (bool)i["standby"],
                ReadByteFlag = flag => (byte)i["counts"][(int)(flag - 0x040001f4)],
                ReadAbility = axis => unchecked((uint)(long)i["abilities"][axis]),
                ReadBitFlag = flag =>
                {
                    var group = (int)(flag & 0xffffff) - 7; var girl = (int)(flag >> 24) - 1;
                    Need(group >= 0 && group < 3 && girl >= 0 && girl < 3, "Unexpected obento preference query.");
                    return (mask & 1 << (group * 3 + girl)) != 0 ? 1u : 0u;
                },
                ReadTimeEnabledMode0 = (flag, day, hour) =>
                {
                    var expected = row["time_reads"].First();
                    Need(flag == (uint)expected["flag"] && day == (uint)expected["day"] &&
                        hour == (int)expected["hour"] && (uint)expected["mode"] == 0, "Original obento TIME arguments differ.");
                    return (bool)row["time_value"];
                }
            };
        }

        private static void VerifyExplicit(JToken row)
        {
            var state = new ScenarioGameState(); state.ReseedRandom((uint)row["inputs"]["seed"]);
            var vm = new ScenarioRuntime(state, Commands()) { RejectGenericPortableCommands = true };
            var input = Explicit(row);
            LovePlusLoverObentoCommands.Bind(vm, _ => input);
            Need(Execute(vm) == (uint)row["result"], "Explicit original660 packed result differs: " + row["label"]);
            Need(state.CaptureRandomState().SequenceEqual(row["random_after"].Values<uint>()),
                "Explicit original660 RNG differs: " + row["label"]);
            Need(state.SnapshotBitFlags().Count == 0 && state.SnapshotU8Flags().Count == 0 && state.SnapshotNativeValues().Count == 0,
                "Obento generation wrote growth/inventory/query cache.");
        }

        private static bool CanRepresentLover(JToken i) => (uint)i["girl"] < 3 &&
            ((int)i["relationship_mode"] == 2 || (int)i["relationship_mode"] == 3) &&
            (int)i["character_type"] >= 0 && (int)i["character_type"] < 4 &&
            (int)i["feeling"] >= 0 && (int)i["feeling"] <= 255 && (uint)i["friendship"] <= 0x183b2 &&
            (int)i["month"] >= 1 && (int)i["month"] <= 12 && (int)i["hour"] >= 0 && (int)i["hour"] < 24;

        private static void VerifyRuntimeOwners(JToken row)
        {
            var i = row["inputs"]; var state = new ScenarioGameState(); state.ReseedRandom((uint)i["seed"]);
            var bits = new ScenarioGameState(); var bytes = new ScenarioGameState();
            var time = new ScenarioGameState(); var player = new ScenarioGameState();
            for (var n = 0; n < 13; n++) bytes.WriteU8Flag(0x040001f4u + (uint)n, (uint)i["counts"][n]);
            var mask = (int)i["preference_mask"];
            for (var n = 0; n < 9; n++) bits.WriteBitFlag((uint)(n % 3 + 1) << 24 | (uint)(n / 3 + 7), (mask & 1 << n) != 0 ? 1u : 0u);
            for (var n = 0; n < 4; n++) player.WriteNativeValue(LovePlusNativeStateKeys.PlayerAbility((uint)n), unchecked((uint)(long)i["abilities"][n]));
            var date = (bool)i["date_present"];
            if ((bool)i["cooldown"]) LovePlusFriendTimeFlags.SetDeadline(time, date ? 0x04000008u : 0x04000007u, 1010, 5, 0);
            var progression = new LovePlusProgressionState(); var girl = (int)i["girl"];
            progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl), progression.Calendar.OriginalDate);
            var snapshot = progression.LoverMode.CaptureSnapshot();
            snapshot.native_mode = (int)i["relationship_mode"]; snapshot.shared.character_type = (int)i["character_type"];
            snapshot.feeling = (int)i["feeling"]; snapshot.friendship = (int)i["friendship"];
            var lover = LovePlusLoverModeState.FromSnapshot(snapshot);
            var process = new LovePlusLoverScriptProcessState((byte)(checks % 3));
            var vm = new ScenarioRuntime(state, Commands()) { LoverScriptProcess = process, RejectGenericPortableCommands = true };
            vm.BindScriptClock(new DateTime(2026, (int)i["month"], 1, (int)i["hour"], 0, 0));
            LovePlusSharedFlagCommands.Bind(vm, new LovePlusSharedFlagCommands.Inputs
            {
                Replay = process.Replay, ContextMode = (bool)i["hidden"] ? 1 : 0,
                BitOwnerPresent = (bool)i["bit_present"], U8OwnerPresent = (bool)i["byte_present"], TimeOwnerPresent = (bool)i["time_present"],
                BitState = bits, U8State = bytes, TimeState = time,
                PlayerPresent = true, PlayerDayCounter = () => (uint)i["elapsed_day"], CapturedHour = () => (int)i["hour"]
            });
            LovePlusRelationshipParameterCommands.Bind(vm, new LovePlusRelationshipParameterCommands.Inputs
            {
                Replay = process.Replay, ContextMode = (bool)i["hidden"] ? 1 : 0, RelationshipPresent = (bool)i["relationship_present"],
                Lover = lover, PlayerPresent = true, PlayerState = player
            });
            var globals = new LovePlusScriptGlobalInputs();
            var lease = date ? globals.ObserveDateCreated(new object()) : null;
            if ((bool)i["standby"]) globals.ObserveStandbyScriptPublished();
            LovePlusLoverObentoCommands.Bind(vm, globals);
            var owners = new[] { bits, bytes, time, player }; var before = owners.Select(Fingerprint).ToArray();
            Need(Execute(vm) == (uint)row["result"], "Actual Process660 packed result differs: " + row["label"]);
            Need(state.CaptureRandomState().SequenceEqual(row["random_after"].Values<uint>()),
                "Actual Process660 RNG differs: " + row["label"]);
            Need(before.SequenceEqual(owners.Select(Fingerprint)), "660 wrote a separate Bit/U8/TIME/ability Player owner.");
            lease?.Dispose();
        }

        private static void VerifyMissingAndRetired(JToken sample)
        {
            var state = new ScenarioGameState(); state.ReseedRandom(99);
            var vm = new ScenarioRuntime(state, Commands()); var before = Fingerprint(state);
            Need(Execute(vm, 17, 19) == 2 && before == Fingerprint(state), "Wrong660 arity read unbound owners.");
            LovePlusSharedFlagCommands.Bind(vm, new LovePlusSharedFlagCommands.Inputs { ProcessPresent = false });
            Need(Execute(vm) == 0 && before == Fingerprint(state), "Absent Process660 required global/relationship inputs.");
            var input = Explicit(sample); input.ProcessHidden = true; input.BitOwnerPresent = false;
            input.StandbyActive = false;
            var process = new LovePlusLoverScriptProcessState();
            vm = new ScenarioRuntime(state, Commands()) { LoverScriptProcess = process };
            vm.BindScriptClock(new DateTime(2026, 7, 1, 12, 0, 0));
            LovePlusLoverObentoCommands.Bind(vm, _ => input);
            Execute(vm); before = Fingerprint(state);
            vm.LoverScriptProcess = new LovePlusLoverScriptProcessState();
            Fault(vm, before, "Replaced Process accepted old660 binding.");
            vm.LoverScriptProcess = process; vm.BindScriptClock(new DateTime(2026, 8, 1, 12, 0, 0));
            Fault(vm, before, "Recaptured clock accepted old660 binding.");
            vm.BindScriptClock(new DateTime(2026, 7, 1, 12, 0, 0));
            LovePlusProcessKvsCommands.RetireProcess(process);
            Fault(vm, before, "Retired Process accepted old660 binding.");

            var legacy = Commands(); LovePlusLoverObentoCommands.Configure(legacy, _ => input);
            var first = new ScenarioRuntime(new ScenarioGameState(), legacy); Execute(first);
            var late = new ScenarioRuntime(new ScenarioGameState(), legacy);
            Fault(late, Fingerprint(late.GameState), "Legacy660 callback migrated into a new VM.");
            var active = true;
            var standalone = new ScenarioRuntime(new ScenarioGameState(), Commands());
            LovePlusLoverObentoCommands.Bind(standalone, _ => input, () =>
            { if (!active) throw new InvalidOperationException("The explicit component host has retired."); });
            Execute(standalone); active = false;
            Fault(standalone, Fingerprint(standalone.GameState), "Retired standalone host accepted660.");
            var dateState = new LovePlusLoverDateScriptState();
            var stage = new LovePlusLoverDateStageContext(dateState, LovePlusLoverDateEntryContext.FromArchive(
                0, 0, new DateTime(2026, 7, 1, 12, 0, 0), 12, 0));
            var stageVm = new ScenarioRuntime(new ScenarioGameState(), Commands()) { LoverDateStageContext = stage };
            LovePlusLoverObentoCommands.Bind(stageVm, _ => input); stage.Dispose();
            Fault(stageVm, Fingerprint(stageVm.GameState), "Disposed Date stage accepted660.");

            var globals = new LovePlusScriptGlobalInputs(); globals.InvalidateDateOwner();
            var unknownVm = new ScenarioRuntime(new ScenarioGameState(), Commands());
            LovePlusSharedFlagCommands.Bind(unknownVm, new LovePlusSharedFlagCommands.Inputs { ContextMode = 1, BitOwnerPresent = false });
            LovePlusLoverObentoCommands.Bind(unknownVm, globals);
            Fault(unknownVm, Fingerprint(unknownVm.GameState), "Unknown Date singleton became absent.");
        }

        private static void VerifyGlobalDateHunger()
        {
            var globals = new LovePlusScriptGlobalInputs();
            Need(globals.ReadDateHunger() == -1, "Absent global Date hunger differs.");
            var owner = new object(); var lease = globals.ObserveDateCreated(owner);
            Need(globals.ReadDateHunger() == null, "Unobserved present Date hunger became0.");
            var hunger = 3; globals.ObserveDateCreated(owner, () => hunger);
            Need(globals.ReadDateHunger() == 3, "Date owner hunger observation was not attached.");
            hunger = 7; Need(globals.ReadDateHunger() == 7, "Date hunger was frozen instead of read from its owner.");
            globals.InvalidateDateOwner(); Need(globals.ReadDateHunger() == null, "Unknown global Date hunger became absent.");
            var next = globals.ObserveDateCreated(new object(), () => 9); lease.Dispose();
            Need(globals.ReadDateHunger() == 9, "Late Date teardown cleared replacement hunger owner.");
            next.Dispose(); Need(globals.ReadDateHunger() == -1, "Whole Date teardown retained a hunger getter.");
        }

        private static void VerifyRequiredOwners()
        {
            var state = new ScenarioGameState(); state.ReseedRandom(99);
            var bits = new ScenarioGameState(); var bytes = new ScenarioGameState(); var time = new ScenarioGameState();
            for (var n = 0; n < 13; n++) bytes.WriteU8Flag(0x040001f4u + (uint)n, n == 3 ? 1u : 0u);
            var p = new LovePlusProgressionState();
            p.LoverMode.CompleteConfession(0, p.Relationship(0), p.Calendar.OriginalDate);
            var snapshot = p.LoverMode.CaptureSnapshot(); snapshot.feeling = 255; snapshot.shared.character_type = 0;
            var relationship = new LovePlusRelationshipParameterCommands.Inputs
                { Lover = LovePlusLoverModeState.FromSnapshot(snapshot), PlayerPresent = false };
            var flags = new LovePlusSharedFlagCommands.Inputs
            {
                ContextMode = 0, BitOwnerPresent = true, U8OwnerPresent = true, TimeOwnerPresent = true,
                BitState = bits, U8State = bytes, TimeState = time, PlayerPresent = false,
                PlayerDayCounter = () => throw new InvalidOperationException("An absent statistics pointer was read."),
                CapturedHour = () => throw new InvalidOperationException("660 did not use its actual Process+57 byte.")
            };
            var vm = new ScenarioRuntime(state, Commands()); vm.BindScriptClock(new DateTime(2026, 11, 1, 12, 0, 0));
            LovePlusSharedFlagCommands.Bind(vm, flags); LovePlusRelationshipParameterCommands.Bind(vm, relationship);
            var globals = new LovePlusScriptGlobalInputs(); LovePlusLoverObentoCommands.Bind(vm, globals);
            var before = Fingerprint(state);
            Fault(vm, before, "A known missing statistics pointer became day0 even with disabled TIME.");
            flags.PlayerPresent = true; flags.PlayerDayCounter = () => null;
            //Known disabled TIME may retain an unknown old counter; the later
            //required ability Player remains a separate original unsafe input.
            Fault(vm, before, "Required Player ability bank became zero abilities.");
            relationship.PlayerPresent = true; relationship.PlayerState = new ScenarioGameState();
            Fault(vm, before, "Unknown old Player abilities became zero abilities.");
            for (var n = 0; n < 4; n++) relationship.PlayerState.WriteNativeValue(LovePlusNativeStateKeys.PlayerAbility((uint)n), 125);
            Execute(vm);
            state.ReseedRandom(99); before = Fingerprint(state);
            LovePlusFriendTimeFlags.SetDeadline(time, 0x04000007, 1010, 5, 0);
            Fault(vm, before, "Enabled TIME used a fabricated old statistics counter.");
            flags.PlayerDayCounter = () => 1000; Execute(vm);

            flags.ContextMode = 0x80; flags.U8OwnerPresent = flags.TimeOwnerPresent = null;
            flags.PlayerPresent = null; relationship.RelationshipPresent = false;
            state.ReseedRandom(99); Execute(vm);
            flags.BitOwnerPresent = false;
            state.ReseedRandom(1064); globals.InvalidateStandbyPhotography(); before = Fingerprint(state);
            Fault(vm, before, "Unknown late Standby byte consumed actual RNG.");
            globals.ObserveStandbyReadyExit();
            Need(Execute(vm) == 20142, "Observed Standby0 did not preserve original rare46 witness.");
        }

        private static string Fingerprint(ScenarioGameState state) => JsonConvert.SerializeObject(state.CaptureSnapshot());
        private static uint Execute(ScenarioRuntime runtime, params uint[] arguments)
        {
            var call = new ScenarioOperation { op = "call_native", function_id = 660, argument_count = arguments.Length,
                source_offsets = new[] { 0, 1 }, arguments = arguments.Select((v, n) => new ScenarioArgument
                { push_index = n, value = new ScenarioExpression { kind = "constant", value = v } }).ToArray() };
            var result = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = 0 };
            var status = runtime.Start(new ScenarioObjectIr { entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock { label = "main", operations = new[] { call },
                    state_out = new ScenarioBlockState { accumulator = result, condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                    terminator = new ScenarioTerminator { op = "return", value = result } } } });
            if (status != ScenarioRuntimeStatus.Completed) throw new InvalidOperationException("Obento VM failed.", runtime.Error);
            return runtime.ReturnValue;
        }
        private static void Fault(ScenarioRuntime vm, string before, string label)
        {
            var failed = false;
            try { Execute(vm); } catch (InvalidOperationException) { failed = true; }
            Need(failed && before == Fingerprint(vm.GameState), label);
        }
        private static void Need(bool value, string message) { checks++; if (!value) throw new InvalidOperationException(message); }
    }
}
