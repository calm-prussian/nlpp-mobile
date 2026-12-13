using System;
using System.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static partial class LoverEventReplaySmokeTest
    {
        private static void VerifyOutingLevelRecords()
        {
            const int spot = 501;
            var key = 0xa5f60100u + (uint)LovePlusFriendSpotHistoryTable.SpotIndices[spot];
            var state = new ScenarioGameState();
            Expect<NotSupportedException>(() => LovePlusFriendSpotHistory.ReadAndClearLevelChange(state, spot, 0));
            Need(state.SnapshotNativeValues().Count == 0, "Missing target created map records.");
            foreach (byte flags in new byte[] { 0, 1, 4, 5, 255 })
            foreach (byte exp in new byte[] { 0, 9, 10, 29, 30, 49, 50, 255 })
            {
                uint packed = flags | ((uint)exp << 8) | 0x9b0000u;
                state.WriteNativeValue(key, packed);
                if ((flags & 4) == 0)
                {
                    Expect<NotSupportedException>(() => LovePlusFriendSpotHistory.ReadAndClearLevelChange(state, spot, null));
                    Need(state.ReadNativeValue(key) == packed, "Unknown grade changed map.");
                    foreach (byte grade in new byte[] { 0, 1, 2, 255 })
                        Need(LovePlusFriendSpotHistory.ReadAndClearLevelChange(state, spot, grade) == (grade <= 1 ? 1u : 0u), "Process byte grade changed.");
                }
                else
                {
                    var level = (flags & 1) == 0 ? -1 : LovePlusFriendSpotExperienceTable.Levels[exp];
                    Need(LovePlusFriendSpotHistory.ReadAndClearLevelChange(state, spot, null) ==
                        (level >= 1 && level <= 3 ? (uint)(level + 1) : 0), "Level branch required absent grade.");
                    Need(state.ReadNativeValue(key) == (packed & ~4u) &&
                        LovePlusFriendSpotHistory.ReadAndClearLevelChange(state, spot, 5) == 0, "Map clear changed unrelated bytes or ran twice.");
                }
                Need(state.SnapshotNativeValues().Count == 1, "Map query initialized unrelated records.");
            }
            state.WriteNativeValue(key, 0x1000000u);
            Expect<FormatException>(() => LovePlusFriendSpotHistory.ReadAndClearLevelChange(state, spot, 0));
            Need(state.ReadNativeValue(key) == 0x1000000u, "Invalid record cleared before validation.");
            var empty = new ScenarioGameState();
            Need(LovePlusFriendSpotHistory.ReadAndClearLevelChange(empty, -1, 0) == 1 &&
                LovePlusFriendSpotHistory.ReadAndClearLevelChange(empty, -1, 255) == 0 && empty.SnapshotNativeValues().Count == 0,
                "Known invalid spot consumed a missing map record.");
            Expect<NotSupportedException>(() => LovePlusFriendSpotHistory.ReadAndClearLevelChange(empty, -1, null));
            var date = new DateTime(2026, 10, 31);
            var day = LovePlusLoverDayState.CreateFreshClock(date.AddHours(8));
            for (var slot = 0; slot < 4; slot++) day.Plan.SetNativeSlotState(slot, (byte)slot, 0, 0, 0);
            var owner = new LovePlusLoverHomeActionGrade();
            Need(owner.Value == 5 && owner.Observe(date.AddHours(23), day) == 5, "Fresh Context grade5 lost at slot4.");
            foreach (var hour in new[] { 8, 12, 15, 18 })
            {
                var expected = (byte)LovePlusLoverScheduleDirectory.SlotAt(date.AddHours(hour));
                Need(owner.Observe(date.AddHours(hour), day) == expected && owner.Observe(date.AddHours(23), day) == expected,
                    "Actual clock grade or slot4 retained byte changed.");
            }
            Need(owner.Observe(date.AddDays(1).AddHours(8), day) == null && owner.Observe(date.AddDays(1).AddHours(23), day) == null,
                "Missing current plan became constructor grade5.");
            owner.Invalidate();
            Need(owner.Observe(date.AddHours(23), day) == null && owner.Observe(date.AddHours(12), day) == 1,
                "Unknown historical producer became known at night or failed to recover from an actual row.");
            Debug.Log("LOVEPLUS_OUTING_LEVEL_RECORDS_OK target-only/40-records/grade-sources/unknown/slot4/invalid");
        }

        private static void VerifyOutingLevelReplay(int girl)
        {
            var source = LovePlusLoverDateArchive.CreateNew(); var root = source.BeginRecord();
            var writer = new LovePlusLoverEventArchiveWriter(source);
            writer.Start(RootToken, 2, 17); writer.RecordQuery(324, 0xcafe0123u);
            using (var fixture = Fixture.Create(girl, source, root, 0))
            {
                const int spot = 501;
                var key = 0xa5f60100u + (uint)LovePlusFriendSpotHistoryTable.SpotIndices[spot];
                fixture.Session.State.WriteNativeValue(key, 0x9b1e05u);
                var commands = Commands(); var vm = new ScenarioRuntime(fixture.Session.State, commands);
                fixture.Session.Bind(commands, vm, (_, __) => { }, _ => { });
                vm.ScriptBackground = Enumerable.Range(0, 20000).First(id => LovePlusMapBackgroundRules.MainMap((uint)id) == spot);
                Need(vm.Start(Object(RootToken, new[] { Call(324, 0) }, Result(0))) == ScenarioRuntimeStatus.Completed &&
                    vm.ReturnValue == 0xcafe0123u && fixture.Session.State.ReadNativeValue(key) == 0x9b1e01u,
                    "Replay replaced query before consuming actual SharedMap bit2.");
                fixture.Session.Complete(vm);
            }
        }

        private static void Expect<T>(Action action) where T : Exception
        {
            try { action(); } catch (T) { return; }
            throw new InvalidOperationException("Expected " + typeof(T).Name);
        }
    }
}
