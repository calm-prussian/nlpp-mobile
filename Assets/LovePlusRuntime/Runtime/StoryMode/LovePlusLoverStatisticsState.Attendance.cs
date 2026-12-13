using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverStatisticsState
    {
        public const uint AttendanceKnownKey = AvailabilityKey + 1104;
        public const uint ConsecutiveDaysKey = AttendanceKnownKey + 1; //native+4c
        public const uint AbsentDaysKey = AttendanceKnownKey + 2; //native+60
        public const uint MaximumAbsentDaysKey = AttendanceKnownKey + 3; //native+70
        public const uint MaximumConsecutiveDaysKey = AttendanceKnownKey + 4; //native+72
        public const uint ClockChangeCooldownKey = AttendanceKnownKey + 5; //native+104
        public const uint ApplicationAbsentDaysKey = AttendanceKnownKey + 6; //16c880 application+bc

        private void InitializeAttendanceNewSave()
        {
            //49a7b0 constructs both clamped32-bit values and clears the maxima,
            //cooldown. Application state is not guessed by this constructor.
            for (uint i = 1; i <= 5; i++) state.WriteNativeValue(AttendanceKnownKey + i, 0);
            state.WriteNativeValue(AttendanceKnownKey, 31);
        }
        public bool TryReadAttendance(uint selector, out uint value)
        {
            if (selector != 7 && selector != 8) throw new ArgumentOutOfRangeException(nameof(selector));
            var index = selector == 7 ? 2u : 1u;
            value = 0;
            if ((state.ReadNativeValue(AttendanceKnownKey) & (1u << (int)(index - 1))) == 0 ||
                !state.TryReadNativeValue(AttendanceKnownKey + index, out _)) return false;
            value = ReadAttendance(index);
            return true;
        }
        //4d0e50's explicit synchronization branch, only called by its actual
        //producer; ordinary RTC observation must never manufacture this flag.
        public void RecordExplicitClockSynchronization()
        { WriteAttendance(5, 30); }

        //4cf018. The zero-calendar-day4d10b8 branch never calls this method.
        //Unknown legacy counters stay unknown until an actual overwrite makes
        //their value certain; no old consecutive streak is silently invented.
        public void AdvanceRtcAttendance(int days, bool clockAdjusted = false)
        {
            var known = state.ReadNativeValue(AttendanceKnownKey);
            for (uint i = 1; i <= 6; i++)
                if ((known & (1u << (int)(i - 1))) != 0) ReadAttendance(i);
            if (clockAdjusted || days < 0)
            {
                WriteAttendance(1, 0); WriteAttendance(2, 0); WriteAttendance(6, 0);
                return;
            }
            if (days == 0) return;
            if (days == 1)
            {
                if ((known & 1) != 0)
                {
                    var current = Math.Min(0x3fffffffu, ReadAttendance(1) + 1);
                    WriteAttendance(1, current);
                    if ((known & 8) != 0 && ReadAttendance(4) < current)
                        WriteAttendance(4, Math.Min(65534u, current));
                }
                WriteAttendance(2, 0); WriteAttendance(6, 0);
            }
            else
            {
                WriteAttendance(1, 0); WriteAttendance(2, Math.Min(0x3fffffffu, (uint)days));
                WriteAttendance(6, (uint)days);
                //Original compares promoted ushort then narrows the assignment.
                if ((known & 4) != 0 && ReadAttendance(3) < days)
                    WriteAttendance(3, unchecked((ushort)days));
            }
            if ((known & 16) != 0)
                WriteAttendance(5, (uint)Math.Max(0, (int)ReadAttendance(5) - days));
        }
        //4d28bc clears absence while preserving the independent login streak.
        public void CompleteSkipAttendance()
        { WriteAttendance(2, 0); WriteAttendance(6, 0); }

        private uint ReadAttendance(uint index)
        {
            if (!state.TryReadNativeValue(AttendanceKnownKey + index, out var value))
                throw new NotSupportedException("Original attendance history is incomplete.");
            var maximum = index == 3 || index == 4 ? 65535u : index == 5 ? 255u :
                index == 6 ? int.MaxValue : 0x3fffffffu;
            if (value > maximum) throw new FormatException("Invalid original attendance owner.");
            return value;
        }
        private void WriteAttendance(uint index, uint value)
        {
            state.WriteNativeValue(AttendanceKnownKey + index, value);
            state.WriteNativeValue(AttendanceKnownKey,
                state.ReadNativeValue(AttendanceKnownKey) | (1u << (int)(index - 1)));
        }

        internal void RestoreImportedSection06(uint clockTotal, uint consecutiveDays, ushort maxAbsentDays,
            ushort maxConsecutiveDays, byte cooldown, uint loginCount, DateTime? loginClock,
            uint? clock7c = null, uint? clock90 = null, uint? clockA4 = null, uint? clockB8 = null,
            uint? clockCc = null, uint? clockE0 = null, uint? clockF4 = null)
        {
            var clampedClock = Math.Min(0x3fffffffu, clockTotal);
            state.WriteNativeValue(ClockTotalsKnownKey + 1, clampedClock);
            state.WriteNativeValue(ClockTotalsKnownKey + 2, clampedClock);
            var totalsMask = state.ReadNativeValue(ClockTotalsKnownKey) | 1u;
            if (clock7c.HasValue)
            {
                var v = Math.Min(0x3fffffffu, clock7c.Value);
                state.WriteNativeValue(ClockTotalsKnownKey + 3, v);
                state.WriteNativeValue(ClockTotalsKnownKey + 4, v);
                totalsMask |= 2u;
            }
            if (clockCc.HasValue)
            {
                var v = Math.Min(0x3fffffffu, clockCc.Value);
                state.WriteNativeValue(ClockTotalsKnownKey + 5, v);
                state.WriteNativeValue(ClockTotalsKnownKey + 6, v);
                totalsMask |= 4u;
            }
            state.WriteNativeValue(ClockTotalsKnownKey, totalsMask);
            if (clock90.HasValue)
            {
                var v = Math.Min(0x3fffffffu, clock90.Value);
                state.WriteNativeValue(CallingDateClockCurrent, v);
                state.WriteNativeValue(CallingDateClockPrevious, v);
                state.WriteNativeValue(CallingDateClockAvailability, 3u);
            }
            if (clockA4.HasValue) state.WriteNativeValue(ClockCounterA4Key, Math.Min(0x3fffffffu, clockA4.Value));
            if (clockB8.HasValue)
            {
                state.WriteNativeValue(ClockCounterB8Key, Math.Min(0x3fffffffu, clockB8.Value));
                state.WriteNativeValue(ClockCounterB8AvailableKey, 1u);
            }
            if (clockE0.HasValue) state.WriteNativeValue(ClockCounterE0Key, Math.Min(0x3fffffffu, clockE0.Value));
            if (clockF4.HasValue) state.WriteNativeValue(ClockCounterF4Key, Math.Min(0x3fffffffu, clockF4.Value));
            WriteAttendance(1, Math.Min(0x3fffffffu, consecutiveDays));
            WriteAttendance(3, maxAbsentDays);
            WriteAttendance(4, maxConsecutiveDays);
            WriteAttendance(5, cooldown);
            state.WriteNativeValue(LoginCountKey, Math.Min(0x3fffffffu, loginCount));
            if (loginClock.HasValue && loginClock.Value >= LoginEpoch)
            {
                var raw = checked((ulong)((loginClock.Value.Ticks - LoginEpoch.Ticks) / TimeSpan.TicksPerMillisecond));
                state.WriteNativeValue(LoginClockLowKey, (uint)raw);
                state.WriteNativeValue(LoginClockHighKey, (uint)(raw >> 32));
            }
            state.WriteNativeValue(LoginKnownKey, 1);
        }
    }
}
