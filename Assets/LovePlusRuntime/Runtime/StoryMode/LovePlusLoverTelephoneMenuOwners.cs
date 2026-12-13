using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>Read actual shared state for the telephone menu without filling
    /// missing old-save records from current relationship or appointment state.</summary>
    public static partial class LovePlusLoverTelephoneMenuOwners
    {
        public static LovePlusLoverTelephoneMenuInput Read(ScenarioGameState state,
            LovePlusLoverModeState lover, LovePlusLoverDayState day,
            LovePlusLoverCalendar calendar, DateTime now, bool isSkipMode)
        {
            if (state == null || lover == null) throw new ArgumentNullException();
            var telephone = new LovePlusLoverDateParentReturn(state);
            var trip = lover.Appointments?.Record(3);
            return new LovePlusLoverTelephoneMenuInput
            {
                Now = now,
                Appointments = lover.Appointments,
                IsSkipMode = isSkipMode,
                // 5d7fcc reads the priority byte independently of the stored call time.
                HasCallHistory = telephone.TryReadRecentPriority(out var priority) ? priority != 0 : (bool?)null,
                TelephoneFlag42 = telephone.TryReadFlag(42, out var flag42) ? flag42 : (bool?)null,
                // 5d7058 -> Action54ae18(0) -> 200cbc. This is a category
                // classifier for morning travel actions38..40, not a UI task lock.
                MeetingTaskBusy = day == null ? (bool?)null : IsMeetingTaskBusy(day.Category(0)),
                HasEligibleExtraDateTicket = ReadExtraDateTickets(state, lover.Inventory, now),
                RemainingTravelHolidays = trip?.IsActive == true && calendar != null ?
                    calendar.CountFutureTravelStartDates(now, trip.Date.Value) : (int?)null
            };
        }

        public static bool IsMeetingTaskBusy(int morningCategory) =>
            unchecked((uint)(morningCategory - 38)) < 3;

        public static bool? ReadExtraDateTickets(ScenarioGameState state,
            LovePlusLoverItemInventory inventory, DateTime now)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (inventory == null) return null;
            var stock = new LovePlusLoverSharedStock(state, inventory);
            var currentSeason = LovePlusLoverShopCatalog.Season(now.Month);
            var nextSeason = LovePlusLoverShopCatalog.Season(now.Month == 12 ? 1 : now.Month + 1);
            var complete = true;
            for (var item = 0; item < 30; item++)
            {
                var season = ExtraDateTicketSeasons[item];
                if (season != 4 && season != currentSeason && season != nextSeason) continue;
                if (!stock.TryIsOwned(2, item, out var owned)) complete = false;
                else if (owned) return true;
            }
            return complete ? false : (bool?)null;
        }
    }

    public sealed partial class LovePlusLoverCalendar
    {
        /// <summary>3cfb5c/728c0c: first day of each eligible consecutive pair.
        /// 5d821c changes day-of-month while preserving the trip's time of day.</summary>
        public int CountFutureTravelStartDates(DateTime now, DateTime trip)
        {
            var count = 0;
            foreach (var day in TravelStartDays(trip.Year, trip.Month))
                if (new DateTime(trip.Year, trip.Month, day).AddTicks(trip.TimeOfDay.Ticks) > now) count++;
            return count;
        }

        public IReadOnlyList<int> TravelStartDays(int year, int month)
        {
            if (year < 1900 || year > 2189 || month < 1 || month > 12)
                throw new ArgumentOutOfRangeException();
            var rule = LovePlusLoverTelephoneMenuOwners.TravelMonthRows[month - 1];
            var result = new List<int>();
            if (rule[0] == 0 || rule[1] <= rule[0]) return result.AsReadOnly();
            var previous = 0;
            for (var day = rule[0]; day <= rule[1]; day++)
            {
                var date = new DateTime(year, month, day);
                var candidate = date.DayOfWeek == DayOfWeek.Saturday || date.DayOfWeek == DayOfWeek.Sunday || IsSchoolHoliday(date);
                if (candidate && rule[2] != 0xf0)
                {
                    if (!TryIsDay(date, rule[2], out var excluded))
                        throw new NotSupportedException("Original travel-start exclusion calendar is unavailable.");
                    candidate = !excluded;
                }
                if (!candidate) continue;
                if (previous != 0 && previous + 1 == day) result.Add(previous);
                previous = day;
            }
            return result.AsReadOnly();
        }
    }
}
