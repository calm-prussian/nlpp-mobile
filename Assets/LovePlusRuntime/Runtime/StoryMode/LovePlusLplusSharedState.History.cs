using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLplusSharedState
    {
        private static readonly DateTime Epoch = new(2000, 1, 1);
        public static long NativeMilliseconds(DateTime value) => (value.Ticks - Epoch.Ticks) / TimeSpan.TicksPerMillisecond;
        //70cf04 clears hours/minutes/seconds/milliseconds on both operands.
        public static long NativeCalendarDayDifference(long origin, long now)
        {
            long DayStart(long value)
            {
                var day = Math.DivRem(value, 86400000L, out var remainder);
                if (remainder < 0) day--;
                return unchecked(day * 86400000L);
            }
            return unchecked((DayStart(now) - DayStart(origin)) * 1000000L) / 86400000000000L;
        }
        //4a86a4 records actual task entry, independently of voice playback.
        public void Enter(DateTime clock)
        {
            ObserveBits(0x38, 0xe000, 0);
            var now = NativeMilliseconds(clock);
            var days = NativeCalendarDayDifference(ReadI64(0x48), now);
            if (days != 0)
            {
                if (days > 0)
                    for (var day = 0; day < Math.Min(days, 16); day++) ShiftEntryHistory(0);
                ClearCategoryCounts();
            }
            IncrementEntryCount();
            WriteI64(0x48, now);
            ShiftEntryTimeBandHistory(unchecked((byte)LovePlusLoverShopCatalog.TimeBand(clock.Hour)));
        }
        //1fb100 saturates the original byte, not a broad level counter.
        public void IncrementEntryCount()
        { var value = ReadU8(0x5a); if (value != 255) WriteU8(0x5a, (byte)(value + 1)); }
        //1fb184 retains exactly the original16-entry byte shift.
        public void ShiftEntryHistory(byte value)
        { for (var i = 15; i > 0; i--) WriteU8(0x5a + i, ReadU8(0x5a + i - 1)); WriteU8(0x5a, value); }
        //1fb1e8 stores actual70d420 time-band+1; zero means no entry.
        public void ShiftEntryTimeBandHistory(byte timeBand)
        { for (var i = 4; i > 0; i--) WriteU8(0x6a + i, ReadU8(0x6a + i - 1)); WriteU8(0x6a, unchecked((byte)(timeBand + 1))); }
        public void ClearCategoryCounts()
        { for (var i = 0; i < 96; i++) WriteU8(0x6f + i, 0); }
        //1fb164: only valid low-byte categories, saturated at255.
        public void RecordCategory(byte category)
        { if (category >= 96) return; var value = ReadU8(0x6f + category); if (value != 255) WriteU8(0x6f + category, (byte)(value + 1)); }
        //1fb114 increments21..24. The separate28..31 level is unchanged.
        public void RecordConversationRequest()
        { var n = ReadBits(0x38, 0x01e00000) >> 21; ObserveBits(0x38, 0x01e00000, Math.Min(15, n + 1) << 21); }

        //4a6d6c queries the independent SpecialItem enabled bank, then ORs
        //seven availability bits. These are not the acquired/NEW item banks.
        //The first feature is re-offered only while the original+50 clock is0.
        public void UpdateEnabledFeatures(Func<uint, bool> itemEnabled)
        {
            if (itemEnabled == null) throw new ArgumentNullException(nameof(itemEnabled));
            if (itemEnabled(149) && ReadI64(0x50) == 0) ObserveBits(0x58, 1, 1, 1);
            uint[] items = { 2, 46, 5, 60, 63, 66 };
            for (var i = 0; i < items.Length; i++)
                if (itemEnabled(items[i])) ObserveBits(0x58, 2u << i, 2u << i, 1);
        }

        //4a6d6c scans low bits in order and records "seen" immediately when
        //requesting the dialog, even if its UI allocation returns NULL. Bit0
        //uses the existing dialog10→11 sequence; all other bits use bit+3.
        public bool TryMarkNextFeatureNotification(out int bit)
        {
            for (bit = 0; bit < 7; bit++)
            {
                var mask = 1u << bit;
                if (ReadBits(0x58, mask, 1) != 0 && ReadBits(0x59, mask, 1) == 0)
                { ObserveBits(0x59, mask, mask, 1); return true; }
            }
            bit = -1;
            return false;
        }

        public bool TryApplyFeedback(short type, short value)
        {
            switch (type)
            {
                case 3: ObserveBits(0x30, 0x80000, 0x80000); break;
                case 9: ObserveBits(0x38, 0xf3, 1); break; //1fab58
                case 11: IncrementAnswerField(4); break; //1fbd08
                case 12: IncrementAnswerField(6); break; //1fbd74
                case 13: ObserveBits(0x38, 0x1f0000, (unchecked((uint)value) & 31) << 16); break;
                case 18: ObserveBits(0x30, 0x08000000, 0); break;
                case 19: ObserveBits(0x30, 0x10000000, 0); break;
                case 20: ObserveBits(0x30, 0x20000000, 0); break;
                case 21: ObserveBits(0x30, 0x40000000, 0); break;
                case 23: ObserveBits(0x30, 0x40000, 0x40000); break;
                case 40: WriteU8(0xcf, unchecked((byte)(ReadU8(0xcf) + value))); break;
                case 54: RecordCategory(unchecked((byte)value)); break;
                case 57: WriteU8(0xd0, 0); break;
                case 58: WriteU8(0xd0, unchecked((byte)(ReadU8(0xd0) + 1))); break;
                default: return false;
            }
            return true;
        }
        public void SetAnswerChoice(uint value) => ObserveBits(0x38, 12, (value & 3) << 2);
        private void IncrementAnswerField(int shift)
        {
            var mask = 3u << shift;
            var n = Math.Min(2, (ReadBits(0x38, mask) >> shift) + 1);
            ObserveBits(0x38, mask, n << shift);
            if (n > 1) ObserveBits(0x38, 3, 2);
        }
    }
}
