using System;
using System.Linq;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverCalendar
    {
        // 40628c/42 ->72b4f0. Most recent occurrence, including today;
        // the strict positive guards for operands3/5 exclude the event day.
        public bool TryEvaluateDaysSince(DateTime now, uint argument, uint days, short operand, out bool result)
        {
            result = false;
            var descriptor = native.date_descriptors.SingleOrDefault(row => row.argument == argument) ??
                supplement.descriptors.SingleOrDefault(row => row.argument == argument) ??
                (argument < OriginalDescriptors.Length ? OriginalDescriptors[argument] : null);
            if (descriptor == null) return false;
            if (descriptor.queries.Length == 0 || descriptor.queries[0] == 0xf0) return true;
            var date = now.Date;
            result = operand == 2 || operand == 4;
            foreach (var query in descriptor.queries.Take(8))
            {
                if (!TryEndDate(date.Year, query, out var previous, out var present)) return false;
                if (!present) continue;
                // Native switches to72b098 (start date) for the previous year.
                if (date < previous && !TryHistoryStartDate(date.Year - 1, query, out previous)) return false;
                var difference = unchecked((uint)(date - previous).Days);
                switch (operand)
                {
                    case 0: case 1: if (difference == days) { result = operand == 0; return true; } break;
                    case 2: if (difference < days) { result = false; return true; } break;
                    case 3: if ((int)difference > 0 && difference <= days) { result = true; return true; } break;
                    case 4: if (difference <= days) { result = false; return true; } break;
                    case 5: if ((int)difference > 0 && difference < days) { result = true; return true; } break;
                }
            }
            if (operand == 1) result = true;
            return true;
        }

        // Original72a4b4 table7c8eae: query,start query,end query,end offset.
        private static readonly int[] EndDateMap =
        {
            115,44,15,0, 121,51,28,0, 127,39,6,0, 119,80,80,6,
            120,81,81,6, 125,82,82,6, 126,83,83,6, 114,84,84,6,
            113,3,3,3, 117,16,19,1, 129,49,28,0, 130,36,54,1,
            110,36,54,1, 141,60,51,1
        };

        private bool TryEndDate(int year, int query, out DateTime date, out bool present)
        {
            date = default;
            present = true;
            if (query <= 106) return TryEvent(year, query, out date);
            if (query == 122) { date = new DateTime(year, 9, 1); return true; }
            if (query == 139) { date = Sunday(year, 9, 1).AddDays(7); return true; }
            for (var i = 0; i < EndDateMap.Length; i += 4)
            {
                if (EndDateMap[i] != query) continue;
                if (!TryHistoryPointDate(year, EndDateMap[i + 2], out date)) return false;
                date = date.AddDays(EndDateMap[i + 3]);
                return true;
            }
            present = false; // Original exhausts all14 table rows and returns0.
            return true;
        }

        private bool TryHistoryPointDate(int year, int query, out DateTime date)
        {
            if (query == 36) { date = new DateTime(year, 12, 1); return true; }
            if (query == 54) { date = new DateTime(year, 3, 1).AddDays(-1); return true; }
            if (query >= 80 && query <= 84)
            {
                var interval = new[] {119,120,125,126,114}[query - 80];
                return TryEvent(year, interval, out date);
            }
            return TryEvent(year, query, out date);
        }

        private bool TryHistoryStartDate(int year, int query, out DateTime date)
        {
            if (query >= 107 && query <= 110) { date = new DateTime(year,3*(query-106),1); return true; }
            if (query == 122) { date = new DateTime(year,8,1); return true; }
            if (query == 139) { date = Sunday(year,9,1); return true; }
            for (var i = 0; i < EndDateMap.Length; i += 4)
                if (EndDateMap[i] == query) return TryHistoryPointDate(year, EndDateMap[i + 1], out date);
            return TryEvent(year, query, out date);
        }

        // 40628c/38 ->72b824. Calendar date (no05:00 shift); select the
        // strictly future event, then subtract weekdays before dividing by7.
        public bool TryEvaluateUpcomingWeeks(DateTime now, uint argument, uint weeks, short operand, out bool result)
        {
            result = false;
            var descriptor = native.date_descriptors.SingleOrDefault(row => row.argument == argument) ??
                supplement.descriptors.SingleOrDefault(row => row.argument == argument) ??
                (argument < OriginalDescriptors.Length ? OriginalDescriptors[argument] : null);
            if (descriptor == null) return false;
            if (descriptor.queries.Length == 0 || descriptor.queries[0] == 0xf0) return true;
            var date = now.Date;
            result = operand == 2 || operand == 4;
            foreach (var query in descriptor.queries.Take(8))
            {
                if (!TryHistoryStartDate(date.Year, query, out var upcoming)) return false;
                if (date >= upcoming && !TryHistoryStartDate(date.Year + 1, query, out upcoming)) return false;
                var difference = unchecked((uint)(((upcoming - date).Days - (int)upcoming.DayOfWeek + (int)date.DayOfWeek) / 7));
                switch (operand)
                {
                    case 0: case 1: if (difference == weeks) { result = operand == 0; return true; } break;
                    case 2: if (difference < weeks) { result = false; return true; } break;
                    case 3: if ((int)difference >= 0 && difference <= weeks) { result = true; return true; } break;
                    case 4: if (difference <= weeks) { result = false; return true; } break;
                    case 5: if ((int)difference >= 0 && difference < weeks) { result = true; return true; } break;
                }
            }
            if (operand == 1) result = true;
            return true;
        }
    }

    public interface ILovePlusLoverCalendarWeekConditionInput
    {
        bool TryEvaluateDaysSince(uint argument, uint days, short operand, out bool result);
        bool TryEvaluateUpcomingWeeks(uint argument, uint weeks, short operand, out bool result);
    }

    public sealed partial class LovePlusLoverDreamProgressionInput : ILovePlusLoverCalendarWeekConditionInput
    {
        public bool TryEvaluateDaysSince(uint argument, uint days, short operand, out bool result) =>
            calendar.TryEvaluateDaysSince(currentDate, argument, days, operand, out result);

        public bool TryEvaluateUpcomingWeeks(uint argument, uint weeks, short operand, out bool result) =>
            calendar.TryEvaluateUpcomingWeeks(currentDate, argument, weeks, operand, out result);
    }
}
