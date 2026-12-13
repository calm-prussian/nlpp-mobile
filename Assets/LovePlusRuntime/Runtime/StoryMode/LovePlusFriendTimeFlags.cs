using System;

namespace LovePlus.Scenario
{
    /// <summary>
    /// Native TIME records, separate from bit/U8 flags with the same IDs.
    /// Native commands use actual statistics+24 progress, independent of the
    /// legacy stored clock helpers.2520ac mode1 replaces with progress+delta
    /// at hour23;7264e4 compares inclusively without clearing the record.
    /// </summary>
    public static class LovePlusFriendTimeFlags
    {
        private const uint MetadataBase = 0xa5f50000u;
        private const uint DeadlineBase = 0xa5f50100u;
        private const uint ClockPresentKey = 0xa5f50200u;
        private const uint ClockDayKey = 0xa5f50201u;
        private const uint ClockHourKey = 0xa5f50202u;
        private const uint ClockFrozenKey = 0xa5f50203u;
        private const uint ClockModeKey = 0xa5f50204u;

        // Native shared calendar byte 1 (70cac8/70cbcc). Estimate inherits it.
        public static bool IsClockFrozen(ScenarioGameState state) =>
            state.ReadNativeValue(ClockFrozenKey) != 0;

        public static void SetClockFrozen(ScenarioGameState state, bool frozen) =>
            state.WriteNativeValue(ClockFrozenKey, frozen ? 1u : 0u);

        public static void SetClock(ScenarioGameState state, int day, int hour, byte mode = 1)
        {
            if (day < 0 || hour < 0 || hour > 23 || mode > 1) throw new ArgumentOutOfRangeException();
            state.WriteNativeValue(ClockPresentKey, 1);
            state.WriteNativeValue(ClockModeKey, (uint)mode + 1);
            state.WriteNativeValue(ClockDayKey, (uint)day);
            state.WriteNativeValue(ClockHourKey, (uint)hour);
        }

        public static void SetDay(ScenarioGameState state, int day) =>
            SetClock(state, day, (int)state.ReadNativeValue(ClockHourKey), ClockMode(state));

        public static bool TryReadClock(ScenarioGameState state, out uint day, out int hour, out byte mode)
        {
            if (state == null || state.ReadNativeValue(ClockPresentKey) == 0)
            {
                day = 0;
                hour = 0;
                mode = 0;
                return false;
            }
            day = state.ReadNativeValue(ClockDayKey);
            hour = checked((int)state.ReadNativeValue(ClockHourKey));
            mode = ClockMode(state);
            return true;
        }

        public static int HourForOwnerSlot(int slot)
        {
            var hours = LovePlusFriendQuestNativeTable.FriendHours;
            return hours[slot >= 0 && slot < hours.Length - 1 ? slot : hours.Length - 1];
        }

        public static void Add(ScenarioGameState state, uint flag, uint delta)
        {
            // Missing native owner/clock and out-of-range IDs are no-ops. Old
            // portable scalar sums cannot reconstruct an original deadline.
            if (state.ReadNativeValue(ClockPresentKey) == 0) return;
            Add(state, flag, delta, state.ReadNativeValue(ClockDayKey), ClockMode(state));
        }

        //Native81 supplies the actual Process Player+24/e4 separately. Do not
        //write or borrow the shared saved clock while executing this command.
        public static void Add(ScenarioGameState state, uint flag, uint delta, uint day, byte mode)
            => AddWithProgressDay(state, flag, delta, day, mode);

        public static void AddWithProgressDay(ScenarioGameState state, uint flag, uint delta, uint? day, byte mode)
        {
            var index = Index(flag);
            if (index < 0) return;
            // 2520ac/25d0b8: RTC mode extends an existing record. Friend mode
            // replaces it; an existing Friend record is capped at day100.
            if (mode == 0)
            {
                var metadata = ReadMetadata(state, index, flag);
                if ((metadata & 255u) != 0)
                {
                    var deadline = unchecked(ReadDeadline(state, index, flag) + delta);
                    if (((metadata >> 8) & 255u) != 0) deadline = Math.Min(100u, deadline);
                    state.WriteNativeValue(DeadlineBase + (uint)index, deadline);
                    state.WriteNativeValue(MetadataBase + (uint)index, (metadata & 65535u) | (23u << 16));
                    return;
                }
            }
            if (!day.HasValue)
                throw new NotSupportedException("Original TIME replacement requires the actual statistics progress counter.");
            state.WriteNativeValue(DeadlineBase + (uint)index,
                unchecked(day.Value + delta));
            state.WriteNativeValue(MetadataBase + (uint)index, 1u | ((uint)mode << 8) | (23u << 16));
        }

        // Direct native25d1c4 writer, used by food260e78 with mode0/hour5.
        public static void SetDeadline(ScenarioGameState state, uint flag, uint day, byte hour, byte mode)
        {
            var index = Index(flag);
            if (index < 0) return;
            if (hour > 23 || mode > 1) throw new ArgumentOutOfRangeException();
            state.WriteNativeValue(DeadlineBase + (uint)index, day);
            state.WriteNativeValue(MetadataBase + (uint)index, 1u | ((uint)mode << 8) | ((uint)hour << 16));
        }

        public static bool IsEnabled(ScenarioGameState state, uint flag) =>
            state.ReadNativeValue(ClockPresentKey) != 0 && IsEnabled(state, flag,
                state.ReadNativeValue(ClockDayKey), (int)state.ReadNativeValue(ClockHourKey), ClockMode(state));

        public static bool IsEnabled(ScenarioGameState state, uint flag, uint day, int hour, byte mode = 1)
            => IsEnabledWithProgressDay(state, flag, day, hour, mode);

        //A known disabled/mismatched record does not depend on a missing old
        //statistics counter. An enabled matching record must never borrow0.
        public static bool IsEnabledWithProgressDay(ScenarioGameState state, uint flag, uint? day, int hour, byte mode = 1)
        {
            var index = Index(flag);
            if (index < 0) return false;
            var metadata = ReadMetadata(state, index, flag);
            if ((metadata & 0xffu) == 0 || ((metadata >> 8) & 0xffu) != mode) return false;
            if (!day.HasValue)
                throw new NotSupportedException("Original TIME query requires the actual statistics progress counter.");
            var deadline = ReadDeadline(state, index, flag);
            return deadline > day.Value || (deadline == day.Value && ((metadata >> 16) & 0xffu) >= hour);
        }

        // 25ce00 removes expired or mode-mismatched records; 7264e4's
        // read-only Friend query above deliberately retains its old semantics.
        public static bool TestAndExpire(ScenarioGameState state, uint flag, uint day, int hour, byte mode)
            => TestAndExpireWithProgressDay(state, flag, day, hour, mode);

        public static bool TestAndExpireWithProgressDay(ScenarioGameState state, uint flag, uint? day, int hour, byte mode)
        {
            var result = IsEnabledWithProgressDay(state, flag, day, hour, mode);
            if (!result) Clear(state, flag);
            return result;
        }

        public static void Clear(ScenarioGameState state, uint flag)
        {
            var index = Index(flag);
            if (index < 0) return;
            state.WriteNativeValue(MetadataBase + (uint)index, 0);
            state.WriteNativeValue(DeadlineBase + (uint)index, 0);
        }

        private static byte ClockMode(ScenarioGameState state) =>
            state.ReadNativeValue(ClockModeKey) == 1 ? (byte)0 : (byte)1;

        private static uint ReadMetadata(ScenarioGameState state, int index, uint flag)
        {
            if (state.TryReadNativeValue(MetadataBase + (uint)index, out var value)) return value;
            if (state.TryReadNativeValue(DeadlineBase + (uint)index, out _))
                throw new NotSupportedException("Original TIME record has a retained deadline but unknown metadata: " + flag.ToString("x8"));
            //Retain the existing empty-slot representation. This does not
            //reconstruct history from a partially retained record.
            return 0;
        }

        private static uint ReadDeadline(ScenarioGameState state, int index, uint flag)
        {
            if (state.TryReadNativeValue(DeadlineBase + (uint)index, out var value)) return value;
            throw new NotSupportedException("Original TIME record has unknown deadline: " + flag.ToString("x8"));
        }

        private static int Index(uint flag)
        {
            var groups = LovePlusFriendQuestNativeTable.TimeFlagGroups;
            var offset = 0;
            for (var i = 0; i < groups.GetLength(0); i++)
            {
                if ((flag & 0xff000000u) == groups[i, 0])
                    return (flag & 0xffffffu) < groups[i, 1] ? offset + (int)(flag & 0xffffffu) : -1;
                offset += (int)groups[i, 1];
            }
            return -1;
        }
    }
}
