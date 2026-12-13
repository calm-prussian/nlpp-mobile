using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>4d3ac8's local offline dialogue bank. Downloaded city voices have a separate service owner.</summary>
    public static partial class LovePlusTownMapNpc
    {
        public sealed class Message
        {
            public int Bank { get; }
            public int Index { get; }
            public bool IsLocalAnnouncement => Bank == 0xb102;
            internal Message(int bank, int index) { Bank = bank; Index = index; }
        }

        // Calendar and service-dependent predicates remain explicit: an unknown
        // owner never authorizes a message claiming a live event is available.
        public static IReadOnlyList<Message> Select(DateTime date, int area, int weather,
            Func<int, bool?> calendarQuery, Func<bool?> holiday, ScenarioGameState state)
        {
            if (area < 0 || area > 6 || weather < 0 || weather > 3) throw new ArgumentOutOfRangeException();
            var band = new[] { 5, 8, 12, 15, 18, 21 }.Count(hour => date.Hour >= hour);
            var time = band == 0 ? 1u : band == 1 ? 4u : 1u << (band - 1);
            var areas = new uint[] { 0x400, 0x800, 0x1000, 0x4000, 0x2000, 0x10000, 0x8000 };
            var required = time | (1u << (weather + 6)) | areas[area] |
                (date.DayOfWeek == DayOfWeek.Sunday || holiday?.Invoke() == true ? 0x40000u : 0x20000u);
            var counters = new int[8]; var primary = new List<Message>(); var announcements = new List<Message>();
            foreach (var row in Rows)
            {
                var category = (int)row[0]; var index = counters[category]++;
                if (category == 1 && calendarQuery == null || (row[4] & required) != required) continue;
                if (!DateMatches((int)row[1], date, calendarQuery, holiday)) continue;
                if (!OfflineCondition((int)row[2], state)) continue;
                // These flags are set only by a live event/service record.
                if ((row[4] & 0x380000) != 0) continue;
                var output = category == 3 ? announcements : primary;
                if (output.Count < 30) output.Add(new Message(category + 0xb0ff, index));
            }
            return ChoosePrimary(primary, date.Day).Concat(announcements.Take(10)).ToArray();
        }

        //43ff38 zero-initializes its result when441260 has no downloaded
        //event manager. Local port has no such manager; keep its offline branch.
        private static bool OfflineCondition(int condition, ScenarioGameState state)
        {
            if (condition <= 1 || condition == 34 || condition == 35 || condition == 36) return true; //58fa18 passes -1.
            if (condition == 8 || condition == 10 || condition == 12 || condition == 14 || condition == 16 || condition == 18 || condition == 20) return true;
            if (condition == 23) return state != null && LovePlusFriendSpotHistory.ReadLevel(state, 305) >= 0;
            if (condition == 24) return state != null && LovePlusFriendSpotHistory.ReadLevel(state, 404) >= 0;
            //No downloaded area-reputation owner:362d20=>0,3635a8=>3.
            return false;
        }

        public static IReadOnlyList<Message> ChoosePrimary(IReadOnlyList<Message> values, int day)
        {
            if (values.Count <= 10) return values.ToArray();
            var selected = new List<Message>(); var used = new bool[values.Count + 1];
            var stride = day % values.Count + 1; var index = stride;
            //The first stride can address the zero-filled spare entry of the
            //native 30-element buffer. Preserve that native empty-bank result.
            while (selected.Count < 10)
            {
                if (!used[index])
                { used[index] = true; selected.Add(index < values.Count ? values[index] : new Message(0, 0)); index += stride; }
                else index++;
                index &= 255;
                if (index >= values.Count) index -= values.Count;
            }
            return selected;
        }

        private static bool DateMatches(int predicate, DateTime date, Func<int, bool?> query, Func<bool?> holiday)
        {
            var month = date.Month; var day = date.Day;
            bool Calendar(int id) => query?.Invoke(id) == true;
            switch (predicate)
            {
                case 0: return true;
                case 1: return Calendar(0x20);
                case 2: return month == 12 && day >= 10 && day < 24;
                case 3: return month == 12 && day == 24;
                case 4: return month == 12 && day >= 27 && day < 31;
                case 5: return month == 12 && day == 31;
                case 6: return month == 1 && day < 4;
                case 7: return month == 2 && day < 14;
                case 8: return month == 2 && day == 14;
                case 9: return month == 3 && day < 14;
                case 10: return month == 3 && day == 14;
                case 11: return month == 4 && day == 1;
                case 12: return Calendar(0x3c);
                case 13: return month == 7 && day > 24;
                case 14: return month == 8 && date < FourthAugustSunday(date.Year);
                case 15: return date.DayOfWeek == DayOfWeek.Sunday && date.Date == FourthAugustSunday(date.Year);
                case 16: return Calendar(0x5b);
                case 17: return Calendar(0x2f);
                case 18: return Calendar(0x1e);
                case 19: return Calendar(0xc5);
                case 20: return month == 7 && Calendar(0x87);
                case 21: return (month == 12 || month == 11 && day > 24) && Calendar(0x82);
                case 34: return month == 7 || month == 8;
                case 35: return month == 12 || month < 3;
                case 36: return new[] { 119, 120, 125, 126, 114 }.Any(Calendar);
                case 37: return Calendar(0x7f);
                case 38: return Calendar(0x73);
                case 39: return Calendar(0x79);
                default: return predicate >= 22 && predicate <= 33 && month == (predicate - 12) % 12 + 1;
            }
        }
        private static DateTime FourthAugustSunday(int year)
        {
            var first = new DateTime(year, 8, 1);
            return first.AddDays((7 - (int)first.DayOfWeek) % 7 + 21);
        }
    }
}
