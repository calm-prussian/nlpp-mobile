using System;

namespace LovePlus.Scenario
{
    /// <summary>Task6c shared alarm/timer fields. All clocks are the actual L+
    /// adjusted RTC; this service never selects a keyword or launches a script.</summary>
    public sealed partial class LovePlusLplusTimeTools : IDisposable
    {
        [Flags]
        public enum AlarmDays : uint { None = 0, EveryDay = 0x200, Weekdays = 0x400, Holidays = 0x800 }
        private static readonly DateTime Epoch = new(2000, 1, 1);
        private readonly LovePlusLplusSharedState shared;
        private readonly Func<DateTime> clock;
        private readonly Func<byte> nativeWeekday;
        private readonly Action validate;
        private bool disposed;
        public long RemainingMilliseconds { get; private set; } //UI+3d8, not shared save data.
        public event Action ScheduleChanged;

        public LovePlusLplusTimeTools(LovePlusLplusSharedState shared, Func<DateTime> clock,
            Func<byte> nativeWeekday, Action validate = null)
        {
            this.shared = shared ?? throw new ArgumentNullException(nameof(shared));
            this.clock = clock ?? throw new ArgumentNullException(nameof(clock));
            this.nativeWeekday = nativeWeekday ?? throw new ArgumentNullException(nameof(nativeWeekday));
            this.validate = validate;
        }

        public bool AlarmEnabled { get { RequireActive(); return shared.ReadBits(0x30, 0x100) != 0; } }
        public bool TimerEnabled { get { RequireActive(); return shared.ReadBits(0x30, 8) != 0; } }
        public AlarmDays SelectedAlarmDays
        { get { RequireActive(); return (AlarmDays)shared.ReadBits(0x30, 0xe00); } }
        public DateTime AlarmTime { get { RequireActive(); return FromNative(shared.ReadI64(0x28)); } }

        //1f2340 state10 commits the three independent checkboxes before state11.
        //Cancelling the following clock page does not roll this commit back.
        public void SetAlarmDays(AlarmDays days)
        {
            RequireActive();
            if (((uint)days & ~0xe00u) != 0) throw new ArgumentOutOfRangeException(nameof(days));
            shared.ObserveBits(0x30, 0xe00, (uint)days);
            if (days == AlarmDays.None) DisableAlarm();
            else ScheduleChanged?.Invoke();
        }

        //1fbde0 ->1faa58. The selected clock retains its date even though the
        //updater combines its time fields with the actual current calendar day.
        public void ConfirmAlarmTime(DateTime selectedClock)
        {
            RequireActive();
            shared.ObserveBits(0x30, 0x2e180, 0x20080);
            shared.WriteI64(0x28, ToNative(selectedClock));
            shared.WriteI64(0x18, 0);
            shared.ObserveBits(0x38, 0xff00, 0);
            EnablePendingAlarm();
            ScheduleChanged?.Invoke();
        }
        public void ConfigureAlarm(AlarmDays days, DateTime selectedClock)
        { SetAlarmDays(days); if (days != AlarmDays.None) ConfirmAlarmTime(selectedClock); }
        public void DisableAlarm()
        {
            RequireActive();
            shared.ObserveBits(0x30, 0x2ff00, 0); //1faa20.
            ScheduleChanged?.Invoke();
        }
        private void EnablePendingAlarm()
        {
            if (shared.ReadBits(0x30, 0x80) != 0) shared.ObserveBits(0x30, 0x180, 0x100);
        }

        public void ConfigureTimer(TimeSpan selectedDuration)
        {
            if (selectedDuration < TimeSpan.Zero || selectedDuration >= TimeSpan.FromDays(1) ||
                selectedDuration.Ticks % TimeSpan.TicksPerSecond != 0)
                throw new ArgumentOutOfRangeException(nameof(selectedDuration));
            ConfigureTimer((sbyte)selectedDuration.Hours, (sbyte)selectedDuration.Minutes, (sbyte)selectedDuration.Seconds);
        }
        //1fbe58 reads the original signed hour/minute/second bytes, then1faa78.
        //The UI supplies valid clock fields; the raw API preserves the ABI.
        public void ConfigureTimer(sbyte hours, sbyte minutes, sbyte seconds)
        {
            RequireActive();
            shared.ObserveBits(0x30, 0x7c, 4);
            shared.WriteI64(0x20, unchecked(((long)hours * 3600 + (long)minutes * 60 + seconds) * 1000000000L));
            if (shared.ReadBits(0x30, 4) != 0)
            {
                shared.ObserveBits(0x30, 0xc, 8);
                shared.WriteI64(0x10, ToNative(clock()));
            }
            ScheduleChanged?.Invoke();
        }

        public bool TryEvaluateCondition(short selector, uint argument, uint auxiliary, short operand, out bool value)
        {
            RequireActive(); value = false;
            if (selector == 128)
            {
                if (argument < 3)
                    value = shared.ReadBits(0x30, 0x1000) != 0 && shared.ReadBits(0x30, 0x2000u << (int)argument) != 0;
                else if (argument < 5)
                    value = shared.ReadBits(0x30, 0x10) != 0 && shared.ReadBits(0x30, 0x20u << ((int)argument - 3)) != 0;
                return true;
            }
            if (selector != 129) return false;
            var count = shared.ReadBits(0x38, 0xe000) >> 13;
            value = argument == 0 ? count < auxiliary : argument == 1 && count == auxiliary;
            return true; //Original128/129 ignore operand.
        }

        public bool TryApplyFeedback(short type, short value, DateTime feedbackClock)
        {
            RequireActive();
            switch (type)
            {
                case 14: //1fbcb8: three-bit alarm response count, saturating7.
                    var packed = shared.ReadBits(0x38, 0xe000);
                    var count = Math.Min(7u, (packed >> 13) + 1);
                    shared.ObserveBits(0x38, 0xe000, count << 13); return true;
                case 15: //1fbfbc: current day number and stop current ring only.
                    shared.ObserveBits(0x38, 0x1f00, (uint)feedbackClock.Day << 8);
                    shared.ObserveBits(0x30, 0x1000, 0);
                    ScheduleChanged?.Invoke();
                    return true;
                case 16:
                    shared.ObserveBits(0x38, 0x1f00, 0);
                    ScheduleChanged?.Invoke();
                    return true;
                case 17:
                    shared.ObserveBits(0x30, 0x78, 0);
                    ScheduleChanged?.Invoke();
                    return true;
                case 22: shared.ObserveBits(0x34, 1, 1); return true;
                default: return false;
            }
        }
        private void RequireActive()
        { if (disposed) throw new ObjectDisposedException(nameof(LovePlusLplusTimeTools)); validate?.Invoke(); }
        internal static long ToNative(DateTime value) => (value.Ticks - Epoch.Ticks) / TimeSpan.TicksPerMillisecond;
        internal static DateTime FromNative(long value) => Epoch.AddTicks(checked(value * TimeSpan.TicksPerMillisecond));

        public static void ComputePendingTriggers(
            LovePlusLplusSharedState shared,
            DateTime now,
            Func<DateTime, byte> weekdayAt,
            out DateTime? alarmTrigger,
            out DateTime? timerTrigger)
        {
            alarmTrigger = null;
            timerTrigger = null;
            if (shared == null) return;

            if (shared.ReadBits(0x30, 8) != 0 && shared.ReadBits(0x30, 0x10) == 0)
            {
                var durationNs = shared.ReadI64(0x20);
                if (durationNs > 0)
                {
                    var fireMs = shared.ReadI64(0x10) + durationNs / 1000000L;
                    var fireTime = FromNative(fireMs);
                    if (fireTime > now.AddMilliseconds(500))
                        timerTrigger = fireTime;
                }
            }

            if (shared.ReadBits(0x30, 0x100) != 0)
            {
                var flags = shared.ReadBits(0x30, 0xe00);
                if (flags != 0)
                {
                    var alarmClock = FromNative(shared.ReadI64(0x28));
                    var stoppedDay = (int)(shared.ReadBits(0x38, 0x1f00) >> 8);
                    var rangToday = shared.ReadBits(0x38, 0xe000) != 0 || shared.ReadBits(0x30, 0x1000) != 0;
                    for (var dayOffset = 0; dayOffset <= 14; dayOffset++)
                    {
                        var date = now.Date.AddDays(dayOffset);
                        var candidate = new DateTime(
                            date.Year, date.Month, date.Day,
                            alarmClock.Hour, alarmClock.Minute, alarmClock.Second);
                        if (candidate <= now.AddMilliseconds(500)) continue;
                        if (dayOffset == 0 && (candidate.Day == stoppedDay || rangToday)) continue;
                        var weekday = weekdayAt != null ? weekdayAt(candidate) : (byte)candidate.DayOfWeek;
                        var allowed = (flags & 0x200) != 0 ||
                            ((flags & 0x400) != 0 && weekday != 0 && weekday != 6) ||
                            ((flags & 0x800) != 0 && (weekday == 0 || weekday == 6));
                        if (allowed)
                        {
                            alarmTrigger = candidate;
                            break;
                        }
                    }
                }
            }
        }

        public void Dispose() => disposed = true;
    }
}
