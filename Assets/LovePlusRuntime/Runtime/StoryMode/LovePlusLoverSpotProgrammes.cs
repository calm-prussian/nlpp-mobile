using System;

namespace LovePlus.Scenario
{
    internal static partial class LovePlusLoverSpotProgrammes
    {
        internal static short CinemaMap(int category) => CinemaMaps[category < 0 ? 0 : category];

        internal static int Category(DateTime date, int channel)
        {
            var value = Raw(date, channel);
            var count = channel == 1 ? 7 : 6;
            return value >= 0 && value < count * 2 ? value % count : -1;
        }

        internal static int Raw(DateTime date, int channel)
            => Raw(LovePlusLoverDateStageRules.Clock.FromDateTime(date), channel);

        //3f144c normalizes signed month/day independently. Do not construct a
        //DateTime: original clocks retain zero/full32-bit years and February31.
        internal static int Raw(LovePlusLoverDateStageRules.Clock clock, int channel)
        {
            if (channel < 0 || channel > 3) throw new ArgumentOutOfRangeException(nameof(channel));
            var month = clock.month >= 1 && clock.month <= 12 ? clock.month : 1;
            var day = clock.day >= 1 && clock.day <= 31 ? clock.day : 1;
            return Programmes[(int)(OriginalWeek(clock.year, month, day) - 1) * 4 + channel];
        }

        //601e8c/6022d0/733340/3cd984. Keep signed32 intermediates, signed64
        //nanosecond multiplication and the original reciprocal division.
        internal static uint OriginalWeek(uint year, int month, int day)
        {
            unchecked
            {
                var first = OriginalDay(year, 1, 1);
                var current = OriginalDay(year, month, day);
                var weekday = ((first + 6) % 7 + 7) % 7;
                var nanoseconds = (long)((ulong)((long)current - first) * 86400000000000UL);
                var elapsed = (int)(nanoseconds / 86400000000000L);
                var value = (uint)(elapsed + weekday);
                return (uint)(((ulong)value * 0x49249249u + 0x49249249u) >> 33) % 52 + 1;
            }
        }

        private static int OriginalDay(uint year, int month, int day)
        {
            unchecked
            {
                var adjusted = (int)year - (month < 3 ? 2001 : 2000);
                month += month < 3 ? 9 : -3;
                var correction = adjusted >= 0 || adjusted % 400 == 0 ||
                    adjusted % 100 != 0 && (adjusted & 3) == 0 ? 1 : 0;
                return (adjusted / 100 * 146097) / 4 + (adjusted % 100 * 1461) / 4 +
                    (month * 153 + 2) / 5 + day + correction + 58;
            }
        }

        internal static int AbilityAxis(int map, DateTime date)
        {
            if (map != 101 && map != 301) throw new ArgumentOutOfRangeException(nameof(map));
            var category = Category(date, map == 101 ? 1 : 0);
            if (category < 0) return ProgrammeAxes[7];
            return ProgrammeAxes[(map == 101 ? 0 : 7) + category];
        }

    }
}
