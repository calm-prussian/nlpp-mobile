using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class GirlsRoomQueryCommandSmokeTest
    {
        private static int checks, opcodeCases;
        public static void RunFromCommandLine()
        {
            checks = opcodeCases = 0;
            var bytes = File.ReadAllBytes("tools/data/girls_room_queries_native.json");
            using var sha = SHA256.Create();
            Need(string.Concat(sha.ComputeHash(bytes).Select(b => b.ToString("x2"))) ==
                "bd78ca0c07cd2d38cf0d1d171da5770bf1062ce6c69ac233b1078da4676fefe2", "The frozen native fixture changed.");
            var proof = JObject.Parse(System.Text.Encoding.UTF8.GetString(bytes));
            Need((string)proof["schema"] == "loveplus-girls-room-queries-native-v1" &&
                (string)proof["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c", "Original query evidence changed.");
            foreach (var row in proof["cases"].Concat(proof["style_bytes"])) VerifyOpcode(row);
            Need(opcodeCases == 3072, "The original opcode matrix lost cases.");
            VerifyProduction(proof["production"]);
            VerifyUnknownAndAbsence();
            VerifyQuizActivity();
            VerifyDateStage();
            Debug.Log("LOVEPLUS_GIRLS_ROOM_QUERY_COMMAND_PASS checks=" + checks + " original=" + opcodeCases +
                " full-u32/arity/presence/mode2-3/all256-style/byte-count/75-producer/saturation/JSON-save/recent-reset/unknown/foreign/retired-activity/Date-stage/no-query-KVS-RNG; new_UI=0 pixels=0 device=0");
        }

        private static void VerifyOpcode(JToken row)
        {
            var state = NewState(); var commands = LovePlusNativeCommands.CreateDefault(null);
            var native = (int)row["native"];
            var lover = native == 372 && (bool)row["relationship_present"]
                ? ControlledLover((int)row["relationship_mode"], unchecked((int)(uint)row["current_girl"]), (sbyte)row["style"]) : null;
            if (native == 355) SetCounts(state, row["counters"].Values<byte>().ToArray());
            var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true,
                LoverScriptProcess = (bool)row["process_present"] ? new LovePlusLoverScriptProcessState((byte)row["replay"]) : null };
            LovePlusGirlsRoomQueryCommands.Bind(vm, new LovePlusGirlsRoomQueryCommands.Inputs
            {
                ProcessPresent = (bool)row["process_present"], SharedMapPresent = native == 355 && (bool)row["shared_scene_owner_present"],
                GlobalMapPresent = native != 355 || (bool)row["global_map_control_present"] && (bool)row["global_map_record_present"],
                SharedMapState = state, Lover = lover
            });
            var before = Fingerprint(state, lover);
            Need(Execute(vm, Call(native, row["arguments"].Values<uint>().ToArray())) == (uint)row["result"], "Original opcode differs: " + row);
            Need(Fingerprint(state, lover) == before && vm.PendingTicket == null && vm.RegisteredAsyncCommands.Count == 0,
                "A pure room query changed state/RNG, initialized Fashion or started UI/wait.");
            Need(commands.GetImplementationStatus((uint)native) == NativeCommandImplementationStatus.Verified,
                "Room query retained name-based generic dispatch.");
            opcodeCases++;
        }

        private static void VerifyProduction(JToken proof)
        {
            var state = NewState(); var commands = LovePlusNativeCommands.CreateDefault(null);
            var lover = ControlledLover(2, 0, 0);
            var visit = new LovePlusFriendSpotVisitContext(new LovePlusOriginalCalendarDate(2012, 4, 9,
                LovePlusOriginalCalendarDateSeed.Id), lover: lover, nativeDateContextPresent: false);
            var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            LovePlusLoverQuizContext.Configure(commands, vm, lover, visit, sharedMapPresent: true);
            var randomBefore = state.CaptureRandomState();
            foreach (var row in proof["visits"])
            {
                Need(Counts(state).SequenceEqual(row["before"].Values<uint>()), "Visit producer before-state differs.");
                //75's independently existing return contract is outside this batch;
                //compare its actual production, not a newly invented visit writer.
                Execute(vm, Call(75, row["arguments"].Values<uint>().ToArray()));
                Need(Counts(state).SequenceEqual(row["after"].Values<uint>()), "Original75 background/aggregate mapping differs.");
                foreach (var girl in Enumerable.Range(0, 3))
                    Need(Execute(vm, Call(355, (uint)girl)) == Counts(state)[girl], "Actual355 ignored the produced shared aggregate.");
            }
            foreach (var row in proof["replay_writes"])
            {
                vm.SpotVisitContext = new LovePlusFriendSpotVisitContext(visit.Date, mode: (byte)row["replay"],
                    lover: lover, nativeDateContextPresent: false);
                Execute(vm, Call(75, 37));
                Need(Counts(state).SequenceEqual(row["after"].Values<uint>()), "Replay75 incremented room history.");
            }
            vm.SpotVisitContext = visit;
            SetCounts(state, new byte[] { 254, 4, 4 });
            Execute(vm, Call(75, 37)); Need(Execute(vm, Call(355, 0)) == 255, "Room counter did not reach255.");
            Execute(vm, Call(75, 37)); Need(Execute(vm, Call(355, 0)) == 255, "Room counter wrapped at255.");
            var snapshot = state.CaptureSnapshot();
            Execute(vm, Call(75, 41)); Need(Execute(vm, Call(355, 1)) == 5, "Recorded query cached an obsolete visit count.");
            var restored = ScenarioGameState.FromSnapshot(JsonConvert.DeserializeObject<ScenarioGameStateSnapshot>(JsonConvert.SerializeObject(snapshot)));
            Need(Counts(restored).SequenceEqual(proof["save_restore"]["restored"].Values<uint>()), "JSON save/read changed original count state.");
            LovePlusFriendSpotCounts.ClearRecentCounters(restored);
            Need(Counts(restored).SequenceEqual(proof["save_restore"]["restored"].Values<uint>()), "Recent reset erased cumulative room history.");
            Need(state.CaptureRandomState().SequenceEqual(randomBefore), "Room count production consumed extra RNG.");
            foreach (sbyte style in new sbyte[] { -1, 0, 1, 2, 3 })
            {
                lover.Appearance.style_263 = style;
                var copy = LovePlusLoverModeState.FromSnapshot(JsonConvert.DeserializeObject<LovePlusLoverModeSnapshot>(
                    JsonConvert.SerializeObject(lover.CaptureSnapshot())));
                Need(copy.Appearance.style_263 == style, "Saved style changed its signed value.");
            }
        }

        private static void VerifyUnknownAndAbsence()
        {
            var state = new ScenarioGameState(); var commands = LovePlusNativeCommands.CreateDefault(null);
            var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            Need(Execute(vm, Call(355)) == 0 && Execute(vm, Call(372)) == 0 && Execute(vm, Call(372, 0, 1)) == 0,
                "An arity failure inspected an unknown owner.");
            NeedFault(vm, 355, typeof(NotSupportedException), 0);
            var input = new LovePlusGirlsRoomQueryCommands.Inputs { ProcessPresent = false };
            LovePlusGirlsRoomQueryCommands.Bind(vm, input);
            Need(Execute(vm, Call(355, 0)) == 0 && Execute(vm, Call(372, 0)) == 0, "Explicit missing Process did not return0.");
            input.ProcessPresent = true; LovePlusGirlsRoomQueryCommands.Bind(vm, input);
            NeedFault(vm, 355, typeof(NotSupportedException), 0);
            input.SharedMapPresent = false; LovePlusGirlsRoomQueryCommands.Bind(vm, input);
            Need(Execute(vm, Call(355, 0)) == 0, "Missing+b4 should return0 without reading Map.");
            input.SharedMapPresent = true; input.GlobalMapPresent = false; LovePlusGirlsRoomQueryCommands.Bind(vm, input);
            Need(Execute(vm, Call(355, 0)) == 0, "Missing global Map should return0.");
            input.GlobalMapPresent = true; input.SharedMapState = state; LovePlusGirlsRoomQueryCommands.Bind(vm, input);
            var before = Fingerprint(state, null);
            NeedFault(vm, 355, typeof(NotSupportedException), 0);
            Need(Fingerprint(state, null) == before, "An unknown old counter was filled with zero/default history.");
            Need(Execute(vm, Call(355, uint.MaxValue)) == 0, "Invalid full-width girl read unknown counter data.");
            var lover = ControlledLover(2, 0, 0); lover.Appearance.style_263 = null; input.Lover = lover;
            LovePlusGirlsRoomQueryCommands.Bind(vm, input); NeedFault(vm, 372, typeof(NotSupportedException), 0);
            Need(Execute(vm, Call(372, 1)) == 0 && lover.Appearance.style_263 == null, "Unmatched girl borrowed or initialized an unknown Lover style.");
            lover.Appearance.style_263 = -1;
            Need(Execute(vm, Call(372, 0)) == 1 && lover.Appearance.style_263 == -1,
                "Original constructor FF was treated as nullable history or initialized by the query.");
        }

        private static void VerifyQuizActivity()
        {
            var state = NewState(); var lover = ControlledLover(2, 0, -1);
            var commands = LovePlusNativeCommands.CreateDefault(null); var vm = new ScenarioRuntime(state, commands);
            var visit = new LovePlusFriendSpotVisitContext(new LovePlusOriginalCalendarDate(2012, 4, 9,
                LovePlusOriginalCalendarDateSeed.Id), lover: lover, nativeDateContextPresent: false);
            LovePlusLoverQuizContext.ConfigureStandalone(commands, vm, lover, visit);
            SetCounts(state, new byte[] { 7, 8, 9 });
            //Both Bootstrap launch paths refresh this projection after owner
            //configuration. Keep the real state/Process lifetime independent.
            vm.SpotVisitContext = new LovePlusFriendSpotVisitContext(visit.Date, lover: lover, nativeDateContextPresent: false);
            vm.LoverScriptProcess = new LovePlusLoverScriptProcessState();
            var day = LovePlusLoverDayState.CreateFreshClock(new DateTime(2012, 4, 9));
            using (var activity = new LovePlusLoverQuizActivity(commands, vm, lover, day, _ => { }, _ => { }, () => 0))
            {
                Need(Execute(vm, Call(355, 0)) == 7 && Execute(vm, Call(372, 0)) == 1,
                    "Real Quiz activity retained a fixed0 or replaced the parent's Map binding.");
                lover.Appearance.style_263 = 3; Need(Execute(vm, Call(372, 0)) == 1, "Actual Quiz style3 failed.");
                lover.Appearance.style_263 = 2; Need(Execute(vm, Call(372, 0)) == 0, "Actual Quiz style2 failed.");
                var foreign = new ScenarioRuntime(state, commands); NeedFault(foreign, 372, typeof(InvalidOperationException), 0);
                activity.Dispose(); NeedFault(vm, 372, typeof(ObjectDisposedException), 0);
            }
            //FoodDraw itself binds only to an idle VM. Exercise replacement
            //of the query's activity validator without pretending to restart
            //that independent subsystem after VM END/fault.
            var replacementDisposed = false;
            LovePlusGirlsRoomQueryCommands.ConfigureRelationship(commands, vm, lover, () =>
            {
                if (replacementDisposed) throw new ObjectDisposedException("replacement-query-owner");
            });
            lover.Appearance.style_263 = -1;
            Need(Execute(vm, Call(372, 0)) == 1, "A retired old activity poisoned its replacement query binding.");
            replacementDisposed = true; NeedFault(vm, 372, typeof(ObjectDisposedException), 0);
        }

        private static void VerifyDateStage()
        {
            var state = NewState(); SetCounts(state, new byte[] { 7, 128, 255 });
            state.NativeWeather.date = new LovePlusNativeDateWeatherState(); //Explicit Date component owner.
            var progression = new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession(0, progression.Relationship(0), new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
            var commands = LovePlusNativeCommands.CreateDefault(null); var vm = new ScenarioRuntime(state, commands);
            var date = new LovePlusLoverDateScriptState(); date.SetPart(14);
            var entry = LovePlusLoverDateEntryContext.FromArchive(0, 201, new DateTime(2026, 11, 13, 12, 0, 0), 12, 0);
            using (var stage = LovePlusLoverDateStageCommands.Configure(commands, vm, date, new LovePlusLoverDateEvaluationState(), entry,
                progression.LoverMode, new LovePlusLoverCalendar(null, new DateTime(2012, 4, 9), 0), progression.FriendMode.MailCallbacks, progression.Relationship))
            {
                Need(Execute(vm, Call(355, 1)) == 128 && Execute(vm, Call(372, 0)) == 1, "Date did not use its actual Map and Lover owners.");
                vm.LoverScriptProcess = new LovePlusLoverScriptProcessState(); NeedFault(vm, 355, typeof(InvalidOperationException), 0);
                vm.LoverScriptProcess = null; stage.Dispose(); NeedFault(vm, 372, typeof(InvalidOperationException), 0);
            }
        }

        private static ScenarioGameState NewState()
        {
            var state = new ScenarioGameState(); LovePlusSharedMapState.InitializeNewPlayer(state);
            foreach (uint id in new uint[] { 355, 372 }) foreach (uint girl in new uint[] { 0, 1, 2, uint.MaxValue })
                state.WriteNativeValue(LovePlusNativeStateKeys.NativeCommandValue(id, girl), 0xdeadbeef);
            return state;
        }
        private static LovePlusLoverModeState ControlledLover(int mode, int girl, sbyte style)
        {
            var p = new LovePlusProgressionState(); p.LoverMode.CompleteConfession(0, p.Relationship(0),
                new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
            //Explicit original component inputs for invalid modes/girls; no
            //production setter or natural style3 producer is introduced.
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(LovePlusLoverModeState).GetField("<NativeMode>k__BackingField", flags).SetValue(p.LoverMode, mode);
            typeof(LovePlusLoverModeState).GetField("<GirlId>k__BackingField", flags).SetValue(p.LoverMode, girl);
            p.LoverMode.Appearance.style_263 = style; return p.LoverMode;
        }
        private static void SetCounts(ScenarioGameState state, byte[] values)
        {
            var payload = new byte[LovePlusFriendSpotCountTable.NativeSaveStride];
            LovePlusFriendSpotCounts.WriteNativePayload(state, 0, payload);
            for (var i = 0; i < 3; i++) payload[LovePlusFriendSpotCountTable.PayloadSize - 4 + i] = values[i];
            LovePlusFriendSpotCounts.RestoreNativePayload(state, 0, payload);
        }
        private static uint[] Counts(ScenarioGameState state) => Enumerable.Range(0, 3)
            .Select(girl => (uint)LovePlusFriendSpotCounts.ReadAggregate(state, 0, girl + 3)).ToArray();
        private static string Fingerprint(ScenarioGameState state, LovePlusLoverModeState lover) =>
            JsonConvert.SerializeObject(state.CaptureSnapshot()) + JsonConvert.SerializeObject(lover?.CaptureSnapshot());
        private static void NeedFault(ScenarioRuntime vm, int native, Type type, params uint[] arguments)
        {
            var status = vm.Start(NativeAsyncRegistrationSmokeTest.Program(new[] { Call(native, arguments) }));
            Need(status == ScenarioRuntimeStatus.Faulted && type.IsInstanceOfType(vm.Error), "Expected original owner/lifetime boundary was not enforced: " + native + " " + vm.Error);
        }
        private static void Need(bool condition, string message) { checks++; if (!condition) throw new InvalidOperationException(message); }
    }
}
