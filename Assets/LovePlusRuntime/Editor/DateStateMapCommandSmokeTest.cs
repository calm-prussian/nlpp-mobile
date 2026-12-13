using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class DateStateMapCommandSmokeTest
    {
        public static void RunFromCommandLine()
        {
            VerifyEnvironment();
            VerifyDateOwners();
            VerifyGiftOwners();
            LoverDateSpotLevelSmokeTest.RunFromCommandLine();
            LoverDateAutomaticMapSmokeTest.RunFromCommandLine();
            LoverDateCafeSpotSmokeTest.RunFromCommandLine();
            LoverGiftSessionSmokeTest.RunFromCommandLine();
            LoverDateRainyMapSmokeTest.RunFromCommandLine();
            LoverDateReplayHostSmokeTest.RunFromCommandLine();
            LoverEventReplaySmokeTest.VerifyDateStateQueries();
            Debug.Log("LOVEPLUS_DATE_STATE_MAP_COMMANDS_OK");
        }

        private static void VerifyEnvironment()
        {
            var state = new ScenarioGameState();
            state.NativeWeather.ChangeWeather(3);
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            var clock = new DateTime(2026, 7, 25, 12, 0, 0);
            vm.BindScriptClock(clock, 1);
            vm.ScriptWeather = 2;
            Check(Execute(vm, Call(616, 99)) == 0 && Execute(vm, Call(663, 99)) == 1 &&
                Execute(vm, Call(746, 99)) == 0, "A captured value alone cannot create a Process.");
            vm.LoverScriptProcess = new LovePlusLoverScriptProcessState(2);
            Check(Execute(vm, Call(616)) == 2 && Execute(vm, Call(663)) == 7 &&
                Execute(vm, Call(746)) == 1, "Captured Process inputs differ from the scene's calendar or global weather.");
            LovePlusReviewedStateQueryCommands.Bind(vm, new LovePlusReviewedStateQueryCommands.Inputs
            {
                Month = () => -2, Weekday = () => 255, Weather = () => 0xcafe0123
            });
            Check(Execute(vm, Call(616, 33)) == 0xcafe0123 && Execute(vm, Call(663, 33)) == 0xfffffffe &&
                Execute(vm, Call(746, 33)) == 255, "Process field width, sign or argument convention differs.");
        }

        private static void VerifyDateOwners()
        {
            var globals = new LovePlusScriptGlobalInputs();
            var caller = new ScenarioGameState();
            var commands = LovePlusNativeCommands.CreateDefault(null, scriptGlobals: globals);
            var vm = new ScenarioRuntime(caller, commands) { RejectGenericPortableCommands = true };
            Check(Execute(vm, Call(586)) == 0 && Execute(vm, Call(586, 28)) == 0 &&
                Execute(vm, Call(589)) == 0 && Execute(vm, Call(804)) == 0 && Execute(vm, Call(836)) == 5 &&
                Execute(vm, Call(873)) == 1 && Execute(vm, Call(1092, 464, 0)) == 2, "Missing owner return values differ.");
            foreach (var id in new[] { 839, 840, 841, 874 })
                Check(Execute(vm, Call(id, 12, 99)) == 2, "Absent map owner lost argc.");
            Check(caller.SnapshotNativeValues().Count == 0, "An absent owner created generic keys.");

            var date = new LovePlusLoverDateScriptState();
            var evaluation = LovePlusLoverDateEvaluationState.Restore(new LovePlusLoverDateEvaluationState.Snapshot
                { points = 70, possible_points = 100 });
            var entry = LovePlusLoverDateEntryContext.FromArchive(3, 201, new DateTime(2026, 7, 25, 21, 0, 0), 12, 0);
            var map = new ScenarioGameState();
            map.NativeWeather.date = new LovePlusNativeDateWeatherState { baseline = 3, selected = 0 };
            for (uint i = 0; i < 112; i++) map.WriteNativeValue(0xa5f60100u + i, 1u | 10u << 8);
            using (globals.ObserveDateCreated(date, state: new LovePlusLoverDateStateCommands.Inputs(
                date, entry, evaluation, map, new LovePlusRelationshipParameterCommands.Inputs())))
            {
                Check(Execute(vm, Call(586, 0, 28)) == 1 && Execute(vm, Call(586, 0x1001c)) == 0 &&
                    Execute(vm, Call(586, 15)) == 0 && Execute(vm, Call(589, 255)) == 1 &&
                    Execute(vm, Call(804)) == 3 && Execute(vm, Call(836)) == 3,
                    "Global Date lookup or fresh defaults differ without a Process.");
                Check(LovePlusLoverDateScriptState.Restore(date.CaptureSnapshot()).CheckDateEffect(28),
                    "A fresh pre-preparation snapshot lost the original effect slots.");
                date.SetSelectedSkills(new[] { 1, 27, 24 });
                Check(Execute(vm, Call(586, 28)) == 0 && Execute(vm, Call(586, 27)) == 1,
                    "Explicit preparation did not replace the fresh slots.");
                Check(Execute(vm, Call(839, 999, 0xabcd00c9)) == 2 &&
                    Execute(vm, Call(841, 0xabcd00ca)) == 1 &&
                    Execute(vm, Call(840, 5, 0xabcdffff)) == 2 &&
                    Execute(vm, Call(874)) == 0 && date.MainMap == -1 &&
                    Execute(vm, Call(874, 5, 201)) == 2, "Map writer width, order or argc differs.");
                var slots = date.CaptureSnapshot();
                Check(slots.main_map == 201 && slots.extra_map == 201 && slots.remembered_map == 201 &&
                    slots.dining_map == 202, "Date map writer changed an unrelated slot.");
                Check(Execute(vm, Call(873)) == 1, "Automatic map skipped its independent Process gate.");
                vm.LoverScriptProcess = new LovePlusLoverScriptProcessState(1);
                var candidates = LovePlusLoverDateAutomaticMap.Candidates(map, 201, new short[] { -1, -1, -1, -1 },
                    0, entry.RequirementClock, null);
                Check(candidates.Count > 1, "Fixture needs an actual choice.");
                var mirror = new ScenarioGameState();
                mirror.RestoreSnapshot(map.CaptureSnapshot());
                var expected = (uint)candidates[(int)mirror.NextRandom((uint)candidates.Count)];
                var callerRandom = caller.CaptureRandomState();
                Check(Execute(vm, Call(873, 404)) == expected && date.MainMap == 201 &&
                    map.CaptureRandomState().SequenceEqual(mirror.CaptureRandomState()) &&
                    caller.CaptureRandomState().SequenceEqual(callerRandom), "Automatic map selected from the wrong owner or RNG.");
            }
            Check(Execute(vm, Call(836)) == 5, "Disposed Date lease was reused.");
            date.SetRainyMap(0x8000);
            using (globals.ObserveDateCreated(date, state: new LovePlusLoverDateStateCommands.Inputs(
                date, null, evaluation, null, new LovePlusRelationshipParameterCommands.Inputs())))
                Check(Execute(vm, Call(873)) == 0xffff8000 && Execute(vm, Call(836)) == 5 &&
                    Execute(vm, Call(589)) == 0, "Absent Date context must preserve the signed main map.");
        }

        private static void VerifyGiftOwners()
        {
            var globals = new LovePlusScriptGlobalInputs();
            var state = new ScenarioGameState();
            var commands = LovePlusNativeCommands.CreateDefault(null, scriptGlobals: globals);
            var vm = new ScenarioRuntime(state, commands)
            {
                RejectGenericPortableCommands = true, LoverScriptProcess = new LovePlusLoverScriptProcessState(1)
            };
            var relationship = new LovePlusRelationshipParameterCommands.Inputs
            {
                Friends = new LovePlusProgressionState().Relationship
            };
            Check(Execute(vm, Call(1092, 513, 0)) == 2, "Out-of-range item requires no ItemMaster lookup.");
            LovePlusGiftInventoryCommands.Bind(vm, new LovePlusGiftInventoryCommands.Inputs { Relationship = relationship });
            Check(Execute(vm, Call(1092, 7, 0x123401d0, 2)) == 0 &&
                Execute(vm, Call(1092, 513, 2)) == 2, "Replay1 without Date must score the actual argument.");
            var entry = LovePlusLoverDateEntryContext.FromArchive(0, 201, new DateTime(2026, 7, 25), 12, 0);
            var date = new LovePlusLoverDateScriptState();
            date.SetCarriedPresent(464);
            using (globals.ObserveDateCreated(date, state: new LovePlusLoverDateStateCommands.Inputs(
                date, entry, new LovePlusLoverDateEvaluationState(), state, relationship)))
            {
                LovePlusGiftInventoryCommands.Bind(vm, new LovePlusGiftInventoryCommands.Inputs { ItemMasterPresent = false });
                Check(Execute(vm, Call(1092, 513, 2)) == 0 && !date.TryReadGiftReaction(out _) &&
                    Execute(vm, Call(1092, 464, uint.MaxValue)) == 2, "Uncached replay must score the Date context's carried item.");
                date.RecordGiftReaction(1);
                Check(Execute(vm, Call(1092, 513, uint.MaxValue)) == 1 && Execute(vm, Call(1092, 2)) == 2,
                    "Cached replay must short-circuit after the arity guard.");
                vm.LoverScriptProcess = new LovePlusLoverScriptProcessState(2);
                LovePlusGiftInventoryCommands.Bind(vm, new LovePlusGiftInventoryCommands.Inputs { Relationship = relationship });
                Check(Execute(vm, Call(1092, 513, 2)) == 2 && date.TryReadGiftReaction(out var recorded) && recorded == 2 &&
                    Execute(vm, Call(1092, 464, 2)) == 0 && date.TryReadGiftReaction(out recorded) && recorded == 0,
                    "Replay2 must score the Process argument and update the Date cache.");
            }
        }

        private static void Check(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }
    }

    public static partial class LoverEventReplaySmokeTest
    {
        internal static void VerifyDateStateQueries()
        {
            var archive = LovePlusLoverDateArchive.CreateNew();
            var root = archive.BeginRecord();
            var writer = new LovePlusLoverEventArchiveWriter(archive);
            writer.Start(RootToken, 2, 17);
            writer.RecordQuery(804, 4);
            writer.RecordQuery(820, 3);
            archive.AppendWord(0x99ab);
            using var fixture = Fixture.Create(0, archive, root, 0);
            var commands = Commands();
            var vm = new ScenarioRuntime(fixture.Session.State, commands) { RejectGenericPortableCommands = true };
            var observed = new List<uint>();
            commands.Register(65001, c =>
            {
                observed.Add(c.RequireLastArgument());
                return ScenarioCommandResult.Completed();
            });
            fixture.Session.Bind(commands, vm, (_, _) => { }, _ => { });
            var expected = new[] { 2u, (uint)fixture.Session.Clock.Month, (uint)fixture.Session.Clock.DayOfWeek, 4u, 3u, 0u };
            var body = new[]
            {
                Call(616, 0), Observe(1, 0), Call(663, 2), Observe(3, 2),
                Call(746, 4), Observe(5, 4), Call(804, 6), Observe(7, 6),
                Call(820, 8, 54), Observe(9, 8), Call(1092, 10, 464, 0), Observe(11, 10)
            };
            Need(vm.Start(Object(RootToken, body, Result(10))) == ScenarioRuntimeStatus.Completed &&
                observed.SequenceEqual(expected), "Ordinary Date queries used the wrong Process/Date/recorded results: " + vm.Error);
            ushort remaining = 0;
            fixture.Reader.ReadWord(ref remaining);
            Need(remaining == 0x99ab, "An unrecorded Date query advanced the ordinary archive.");
            fixture.Session.Complete(vm);
            Debug.Log("LOVEPLUS_ORDINARY_DATE_STATE_QUERIES_OK");
        }
    }
}
