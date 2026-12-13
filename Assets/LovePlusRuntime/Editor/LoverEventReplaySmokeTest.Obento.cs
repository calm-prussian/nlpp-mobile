using System;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static partial class LoverEventReplaySmokeTest
    {
        public static void RunObentoFromCommandLine()
        {
            VerifyObentoGlobals();
            VerifyObentoReplay();
            ScheduledFoodSmokeTest.RunFromCommandLine();
            RunRecipeInputFromCommandLine();
        }

        private static void VerifyObentoGlobals()
        {
            var global = new LovePlusScriptGlobalInputs();
            Need(global.DatePresent == false && global.StandbyPhotography == 0, "Fresh native SystemRoot/image observations differ.");
            var owner = new object(); var lease = global.ObserveDateCreated(owner);
            Need(global.DatePresent == true && ReferenceEquals(lease, global.ObserveDateCreated(owner)), "Date adoption was not same-owner idempotent.");
            Expect<InvalidOperationException>(() => global.ObserveDateCreated(new object()));
            global.ObserveStandbyScriptPublished(); lease.Dispose();
            Need(global.DatePresent == false && global.StandbyPhotography == 1, "Date teardown restored stale Date or cleared independent Standby.");
            var old = global.ObserveDateCreated(new object()); global.InvalidateDateOwner();
            var next = global.ObserveDateCreated(new object()); old.Dispose();
            Need(global.DatePresent == true, "Late Date release cleared another actual singleton generation.");
            next.Dispose(); global.ObserveStandbyReadyExit();
            var p = new LovePlusProgressionState();
            p.LoverMode.CompleteConfession(0, p.Relationship(0), p.Calendar.OriginalDate);
            p.LoverMode.ApplyDateFeelingLevel(0);
            var state = new ScenarioGameState(); state.ReseedRandom(1064);
            var commands = Commands();
            LovePlusLoverObentoCommands.Configure(commands, c => LovePlusLoverObentoCommands.CreateLoverInput(c.GameState, p.LoverMode, null, null, global));
            var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            Need(vm.Start(Object(RootToken, new[] { Call(660, 0) }, Result(0))) == ScenarioRuntimeStatus.Completed && vm.ReturnValue == 20142,
                "Actual absent Date/Standby0 rare witness differs.");
            state.ReseedRandom(1064); global.ObserveStandbyScriptPublished();
            Need(vm.Start(Object(RootToken, new[] { Call(660, 0) }, Result(0))) == ScenarioRuntimeStatus.Completed && vm.ReturnValue == 20137,
                "Actual Standby1 did not suppress rare46 and its final draw.");
            state.ReseedRandom(1064); global.InvalidateStandbyPhotography();
            var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
            Need(vm.Start(Object(RootToken, new[] { Call(660, 0) }, Result(0))) == ScenarioRuntimeStatus.Faulted && vm.Error is NotSupportedException &&
                before == JsonConvert.SerializeObject(state.CaptureSnapshot()), "Late unknown global byte consumed real RNG before failure.");
            var unbound = Commands(); LovePlusLoverObentoCommands.Configure(unbound, null);
            foreach (var argc in new[] { 1, 2, 3 })
            {
                var bare = new ScenarioRuntime(state, unbound) { RejectGenericPortableCommands = true };
                Need(bare.Start(Object(RootToken, new[] { Call(660, 0, Enumerable.Repeat(uint.MaxValue, argc).ToArray()) }, Result(0))) ==
                    ScenarioRuntimeStatus.Completed && bare.ReturnValue == argc && before == JsonConvert.SerializeObject(state.CaptureSnapshot()),
                    "Wrong660 arity consulted unknown owners or RNG.");
            }
            Debug.Log("LOVEPLUS_OBENTO_GLOBAL_BINDING_OK fresh/adopt/whole-release/generation/independent-Standby/rare46/unknown-before-RNG/arity");
        }

        private static void VerifyObentoReplay()
        {
            var count = 0;
            foreach (var girl in Enumerable.Range(0, 3))
            foreach (var date in new[] { false, true })
            foreach (var standby in new[] { false, true })
            foreach (var prefetch in new byte[] { 0, 1 })
            {
                var archive = LovePlusLoverDateArchive.CreateNew(); var root = archive.BeginRecord();
                var writer = new LovePlusLoverEventArchiveWriter(archive); writer.Start(RootToken, 0, 0);
                if (prefetch == 0) writer.RecordQuery(660, 0xabcddcba);
                else for (var i = 0; i < 9; i++) archive.AppendWord((ushort)(i + 1));
                using (var f = Fixture.Create(girl, archive, root, prefetch))
                {
                    var global = new LovePlusScriptGlobalInputs(); var dateLease = date ? global.ObserveDateCreated(new object()) : null;
                    if (standby) global.ObserveStandbyScriptPublished();
                    f.Session.Progression.LoverMode.ApplyDateFeelingLevel(4); f.Session.State.ReseedRandom(1064);
                    Func<NativeCommandContext, LovePlusLoverObentoInput> input = c => LovePlusLoverObentoCommands.CreateLoverInput(c.GameState,
                        f.Session.Progression.LoverMode, f.Clock, 27, global);
                    var expected = ScenarioGameState.FromSnapshot(f.Session.State.CaptureSnapshot());
                    var expectedInput = LovePlusLoverObentoCommands.CreateLoverInput(expected, f.Session.Progression.LoverMode, f.Clock, 27, global);
                    var raw = LovePlusLoverObentoSelection.Execute(expected, expectedInput, 0);
                    var commands = Commands(); var vm = new ScenarioRuntime(f.Session.State, commands) { RejectGenericPortableCommands = true };
                    f.Session.Bind(commands, vm, (_, __) => { }, _ => { }, obentoInput: input);
                    Need(vm.Start(Object(RootToken, new[] { Call(660, 0) }, Result(0))) == ScenarioRuntimeStatus.Completed &&
                        vm.ReturnValue == (prefetch == 0 ? 0xabcddcbau : raw) &&
                        JsonConvert.SerializeObject(expected.CaptureSnapshot()) == JsonConvert.SerializeObject(f.Session.State.CaptureSnapshot()),
                        "660 replay skipped actual selector/RNG or used saved data as its inputs.");
                    f.Session.Complete(vm); dateLease?.Dispose();
                    var late = new ScenarioRuntime(f.Session.State, commands);
                    Need(late.Start(Object(RootToken, new[] { Call(660, 0) }, Result(0))) == ScenarioRuntimeStatus.Faulted,
                        "Retired660 used a newer app/global context.");
                }
                count++;
            }
            using (var f = QueryFixture(0, 0))
            {
                var globals = new LovePlusScriptGlobalInputs(); globals.InvalidateDateOwner();
                var commands = Commands(); var vm = new ScenarioRuntime(f.Session.State, commands) { RejectGenericPortableCommands = true };
                f.Session.Bind(commands, vm, (_, __) => { }, _ => { }, obentoInput: c => LovePlusLoverObentoCommands.CreateLoverInput(
                    c.GameState, f.Session.Progression.LoverMode, null, null, globals));
                var before = Fingerprint(f.Session.State, f.Session.Progression);
                Need(vm.Start(Object(RootToken, new[] { Call(660, 0) }, Result(0))) == ScenarioRuntimeStatus.Faulted && vm.Error is NotSupportedException &&
                    before == Fingerprint(f.Session.State, f.Session.Progression), "Unknown Date global was replaced by an archived660 or changed state.");
                ushort first = 0;
                Need(f.Reader.ReadWord(ref first) && first == 1, "Unresolved660 consumed the original archive cursor.");
            }
            Debug.Log("LOVEPLUS_OBENTO_REPLAY_OK cases=" + count + " three-girl/both-global-modes/body-RNG-before-archive/prefetch/unknown/cursor/retired");
        }
    }
}
