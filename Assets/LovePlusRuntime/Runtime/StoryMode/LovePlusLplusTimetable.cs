using System;

namespace LovePlus.Scenario
{
    /// <summary>Task6c daily activity owner, original1f3ad8 and1f33f8.
    /// All56 time slots are generated together from the original daily RNG.</summary>
    public sealed class LovePlusLplusTimetable
    {
        private readonly byte[] rows;
        private readonly byte[] activities = new byte[56];
        private readonly ushort[] labels = new ushort[56];
        public int Girl { get; }
        public DateTime Date { get; }
        public int DayKind { get; }

        public LovePlusLplusTimetable(int girl, DateTime date, int dayKind, Func<DateTime, uint> weather)
        {
            if (girl < 0 || girl > 2) throw new ArgumentOutOfRangeException(nameof(girl));
            if (dayKind < 0 || dayKind > 3) throw new ArgumentOutOfRangeException(nameof(dayKind));
            if (weather == null) throw new ArgumentNullException(nameof(weather));
            Girl = girl; Date = date.Date; DayKind = dayKind;
            rows = LovePlusLplusTimetableRows.Girls[girl];
            var random = new ScenarioRandomStream((uint)(date.Year + date.Month + date.Day));
            var previousIndex = 0; var previousRain = false;
            for (var slot = 0; slot < 56; slot++)
            {
                var row = slot * 18;
                var at = Date.AddHours(rows[row]).AddMinutes(rows[row + 1]);
                var forecast = weather(at);
                if (forecast > 3) throw new ArgumentOutOfRangeException(nameof(weather));
                var rain = forecast == 2 || forecast == 3;
                var descriptor = row + 2 + dayKind * 4;
                var index = previousIndex;
                switch (rows[descriptor])
                {
                    case 0: index = 0; break;
                    case 1:
                        for (var candidate = 0; candidate < 2; candidate++)
                        {
                            var activity = rows[descriptor + candidate + 1];
                            var wetActivity = activity == 5 || activity == 15 || activity == 22 || activity == 24;
                            if (wetActivity == rain) { index = candidate; break; }
                        }
                        break;
                    case 2: index = girl; break;
                    case 3: index = Next(random, 2); break;
                    case 4:
                        if (rain) index = 0;
                        else
                        {
                            index = Next(random, 2);
                            if (index == 1 && date.Month >= 6 && date.Month <= 8 && Next(random, 2) != 0) index = 2;
                        }
                        break;
                    case 5: index = rain ? 0 : Next(random, 2) + 1; break;
                    case 6: break; //Original falls through with the previous slot's index.
                    case 7: if (rain != previousRain) index = rain ? 0 : Next(random, 2) + 1; break;
                    default: throw new FormatException("Unknown original L+ timetable selector.");
                }
                previousIndex = index; previousRain = rain;
                var selected = rows[descriptor + index + 1];
                activities[slot] = selected;
                var label = LovePlusLplusTimetableRows.Labels[selected];
                if ((selected == 8 || selected == 9) && (rows[row] == 8 || rows[row] == 14)) label = 29;
                else if (selected == 6 || selected == 7 || selected == 27)
                {
                    switch (slot)
                    {
                        case 19: case 20: label = 30; break;
                        case 22: case 23: label = 32; break;
                        case 25: case 26: label = 33; break;
                        case 28: case 29: label = 34; break;
                        case 32: case 33: label = 36; break;
                        case 35: case 36: label = 37; break;
                    }
                }
                else if (selected == 10 && dayKind != 0) label = 48;
                labels[slot] = label;
            }
        }

        //1f3ad8:115/121/127 school vacation, optional friend schedule's
        //selected-girl school activity override, otherwise111 public holiday/Sunday.
        public static int ResolveDayKind(DateTime at, Func<int, bool> calendarDay, bool scheduledSchoolActivity)
        {
            if (calendarDay == null) throw new ArgumentNullException(nameof(calendarDay));
            if (calendarDay(115) || calendarDay(121) || calendarDay(127)) return scheduledSchoolActivity ? 3 : 2;
            return calendarDay(111) || at.DayOfWeek == DayOfWeek.Sunday ? 3 : at.DayOfWeek == DayOfWeek.Saturday ? 1 : 0;
        }

        public sbyte ActivityAt(DateTime at) => unchecked((sbyte)activities[Slot(at)]);
        public ushort LabelAt(DateTime at) => labels[Slot(at)];
        public byte[] CaptureActivities() => (byte[])activities.Clone();
        public ushort[] CaptureLabels() => (ushort[])labels.Clone();
        private int Slot(DateTime at)
        {
            if (at.Date != Date) throw new InvalidOperationException("L+ activity owner needs regeneration on a new day.");
            var selected = 0; var minute = at.Hour * 60 + at.Minute;
            for (var index = 0; index < 56; index++) if (minute >= rows[index * 18] * 60 + rows[index * 18 + 1]) selected = index;
            return selected;
        }
        private static int Next(ScenarioRandomStream random, uint bound)
        {
            var state = random.StateWords;
            unchecked
            {
                var temporary = state[0] ^ (state[0] << 11);
                var value = temporary ^ (temporary >> 8) ^ state[3] ^ (state[3] >> 19);
                state[0] = state[1]; state[1] = state[2]; state[2] = state[3]; state[3] = value;
                return (int)((value % bound) & 0xffff);
            }
        }
    }
}
