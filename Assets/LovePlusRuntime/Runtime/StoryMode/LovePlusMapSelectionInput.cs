using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>Native124's original last-word ABI and3e9fe8 clock mask.</summary>
    public readonly struct LovePlusMapSelectionInput
    {
        public uint Mode { get; }
        public short SourceBackground { get; }
        public ushort TimeMask { get; }
        public LovePlusMapSelectionInput(uint mode, short sourceBackground = -1, ushort timeMask = 0)
        { Mode = mode; SourceBackground = sourceBackground; TimeMask = timeMask; }
        public static LovePlusMapSelectionInput Parse(IReadOnlyList<uint> arguments)
        {
            if (arguments == null) throw new ArgumentNullException(nameof(arguments));
            var count = arguments.Count;
            return new LovePlusMapSelectionInput(count == 0 ? 3 : arguments[count - 1],
                count < 2 ? (short)-1 : unchecked((short)arguments[count - 2]),
                count < 3 ? (ushort)0 : unchecked((ushort)arguments[count - 3]));
        }
        //Common Process-clock step before mode-specific changes. Phone
        //modes3/7/10 separately select the Schedule draft date and noon.
        public LovePlusLoverDateStageRules.Clock CaptureClock(LovePlusLoverDateStageRules.Clock processClock)
        {
            var hour = processClock.hour;
            if (TimeMask != 0)
            {
                //The original3ea088..90 passes hour as70e1d4's month and
                //month as its hour. Preserve the actual A32 argument order.
                var band = MaskBand(unchecked((sbyte)hour), unchecked((sbyte)processClock.month));
                var includesCurrent = band < 3 && (TimeMask & (0x10 << band)) != 0;
                if (!includesCurrent)
                {
                    if ((TimeMask & 0x10) != 0) hour = 12;
                    else if ((TimeMask & 0x40) != 0) hour = SeasonalHour(processClock.month, 2);
                    else if ((TimeMask & 0x20) != 0) hour = SeasonalHour(processClock.month, 1);
                }
            }
            processClock.hour = hour;
            processClock.minute = processClock.second = 0;
            processClock.millisecond = 0;
            return processClock;
        }
        private static int MaskBand(int month, int hour)
        {
            if (month < 1 || month > 12 || hour < 0 || hour > 23) return 3;
            var index = Season(month) * 3;
            var table = LovePlusLoverDateStageClockTables.SeasonalHourThresholds;
            if (hour < table[index]) return 2;
            if (hour < table[index + 1]) return 0;
            return hour < table[index + 2] ? 1 : 2;
        }
        private static byte SeasonalHour(int month, int index) => month < 1 || month > 12 ? (byte)255 :
            LovePlusLoverDateStageClockTables.SeasonalHourThresholds[Season(month) * 3 + index];
        private static int Season(int month) => month < 3 || month == 12 ? 3 : month < 6 ? 0 : month < 9 ? 1 : 2;
    }
}
