using System;

namespace LovePlus.Scenario
{
    /// <summary>Ordinary date kind0's original 5d351c/5d43ec/5d4ff0 time rules.</summary>
    public static class LovePlusLoverAppointmentTime
    {
        public static readonly int[] BandStartHours = { 0, 5, 8, 12, 15, 18, 21 };

        public static byte PermittedBands(DateTime now, DateTime day, bool holiday,
            bool todayBlocked, LovePlusLoverAppointmentRecord callingDate, Func<int, bool> calendarBusy)
        {
            if (calendarBusy == null) throw new ArgumentNullException(nameof(calendarBusy));
            var notFuture = day.Date <= now.Date;
            var workday = day.DayOfWeek != DayOfWeek.Sunday && !holiday;
            var start = 2;
            if (notFuture)
            {
                if (todayBlocked) return 0;
                var currentBand = LovePlusLoverTelephoneRules.TimeBandForHour(now.Hour);
                if (currentBand > 1) start = currentBand + 1;
                if (workday && start < 4) start = 4;
            }
            else if (workday) return 0;
            byte mask = 0;
            for (var band = start; band < 6; band++)
            {
                if (calendarBusy(band)) continue;
                if (notFuture && callingDate?.IsActive == true &&
                    LovePlusLoverTelephoneRules.TimeBandForHour(callingDate.Date.Value.Hour) == band) continue;
                mask |= (byte)(1 << band);
            }
            return mask;
        }

        public static int FirstLegalBand(DateTime now, DateTime day, byte permittedBands,
            int spot, bool eveningParkOpen, bool skipMode = false)
        {
            var start = 2;
            if (!skipMode && day.Date <= now.Date)
            {
                var current = LovePlusLoverTelephoneRules.TimeBandForHour(now.Hour);
                if (current > 1) start = current + 1;
            }
            for (var band = start; band < 6; band++)
                if ((permittedBands & (1 << band)) != 0 &&
                    SpotTimeAllowed(spot, BandStartHours[band], eveningParkOpen)) return band;
            return 7;
        }

        public static int FirstLegalBand(Func<DateTime> readRealtime, DateTime day, byte permittedBands,
            int spot, bool eveningParkOpen, bool skipMode = false) =>
            FirstLegalBand(skipMode ? default : (readRealtime ?? throw new ArgumentNullException(nameof(readRealtime)))(),
                day, permittedBands, spot, eveningParkOpen, skipMode);

        // Native117: 0 accepted, 1 too early, 2 too late, -1 no legal time.
        public static int CheckTime(DateTime now, DateTime selected, byte permittedBands,
            int spot, bool eveningParkOpen, bool skipMode = false)
        {
            var band = LovePlusLoverTelephoneRules.TimeBandForHour(selected.Hour);
            if (band >= 2 && band <= 5 && (permittedBands & (1 << band)) != 0 &&
                SpotTimeAllowed(spot, selected.Hour, eveningParkOpen)) return 0;
            var first = FirstLegalBand(now, selected, permittedBands, spot, eveningParkOpen, skipMode);
            if (first < 2 || first > 5) return -1;
            return first < band ? 2 : 1;
        }

        public static int CheckTime(Func<DateTime> readRealtime, DateTime selected, byte permittedBands,
            int spot, bool eveningParkOpen, bool skipMode = false)
        {
            var band = LovePlusLoverTelephoneRules.TimeBandForHour(selected.Hour);
            if (band >= 2 && band <= 5 && (permittedBands & (1 << band)) != 0 &&
                SpotTimeAllowed(spot, selected.Hour, eveningParkOpen)) return 0;
            //5d4ff0 only reaches5d43ec after its direct selected-time gate.
            var first = FirstLegalBand(readRealtime, selected, permittedBands, spot, eveningParkOpen, skipMode);
            return first < 2 || first > 5 ? -1 : first < band ? 2 : 1;
        }

        private static bool SpotTimeAllowed(int spot, int hour, bool eveningParkOpen)
        {
            if (spot == 201 && hour >= 18) return eveningParkOpen;
            if (spot == 204 || spot == 403 || spot == 404) return hour <= 16;
            return true;
        }
    }
}
