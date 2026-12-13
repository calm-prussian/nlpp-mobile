using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLplusTimeTools
    {
        //4a8144 calls these in this order with multiplier1. The UI aggregate
        //exists throughout L+; hiding a tool window must not stop this polling.
        public void Tick(int multiplier = 1)
        { RequireActive(); TickAlarm(multiplier); TickTimer(multiplier); }

        private void TickAlarm(int multiplier)
        {
            if (shared.ReadBits(0x30, 0x100) == 0) return;
            if (clock().Day == (shared.ReadBits(0x38, 0x1f00) >> 8)) return;
            _ = clock(); //Original second RTC read precedes the weekday gate.
            var weekday = nativeWeekday();
            var flags = shared.ReadBits(0x30, 0xe00);
            var allowed = (flags & 0x200) != 0 ||
                (flags & 0x400) != 0 && weekday != 0 && weekday != 6 ||
                (flags & 0x800) != 0 && (weekday == 0 || weekday == 6);
            if (!allowed) return;
            var alarm = FromNative(shared.ReadI64(0x28));
            //1fab7c independently samples day, month, year and current time.
            var day = clock().Day; var month = clock().Month; var year = clock().Year;
            var target = new DateTime(year, month, day, alarm.Hour, alarm.Minute, alarm.Second);
            var elapsed = unchecked((ToNative(clock()) - ToNative(target)) * 1000000L);
            var window = unchecked((long)unchecked(multiplier * 120) * 1000000000L);
            if (shared.ReadBits(0x38, 0xe000) == 0)
            {
                shared.WriteI64(0x18, ToNative(clock()));
                if (elapsed >= 0 && elapsed < window)
                    shared.ObserveBits(0x30, 0xf000, 0x3000);
                else if (elapsed >= 600000000000L && elapsed < unchecked(600000000000L + window))
                    shared.ObserveBits(0x30, 0xf000, 0x5000);
                else if (elapsed >= 900000000000L && elapsed < unchecked(900000000000L + window))
                    shared.ObserveBits(0x30, 0xf000, 0x9000);
                else shared.ObserveBits(0x30, 0xf000, 0);
                return;
            }
            elapsed = unchecked((ToNative(clock()) - shared.ReadI64(0x18)) * 1000000L);
            if (elapsed >= 0 && elapsed < window)
            {
                if (shared.ReadBits(0x30, 0x1000) == 0) shared.WriteI64(0x18, ToNative(clock()));
                shared.ObserveBits(0x30, 0x1000, 0x1000);
            }
            else if (elapsed >= window) shared.ObserveBits(0x30, 0xf000, 0);
        }

        private void TickTimer(int multiplier)
        {
            if (shared.ReadBits(0x30, 8) == 0) return;
            var elapsed = unchecked((ToNative(clock()) - shared.ReadI64(0x10)) * 1000000L);
            var duration = shared.ReadI64(0x20);
            if (elapsed < duration)
            {
                RemainingMilliseconds = unchecked(duration - elapsed) / 1000000L;
                return;
            }
            if (shared.ReadBits(0x30, 0x10) == 0) RemainingMilliseconds = 0;
            var overdue = unchecked(elapsed - duration);
            var window = unchecked((long)unchecked(multiplier * 60) * 1000000000L);
            if (overdue >= 0 && overdue < window)
                shared.ObserveBits(0x30, 0x70, 0x30);
            else if (overdue >= 300000000000L && overdue < unchecked(300000000000L + window))
                shared.ObserveBits(0x30, 0x70, 0x50);
            else shared.ObserveBits(0x30, 0x78, 0);
        }
    }
}
