using System;

namespace LovePlus.Scenario
{
    /// <summary>Retail5d42e8 ticket mask and kind1 branches of5d351c/5d4ff0.</summary>
    public static class LovePlusLoverExtraDateRules
    {
        public static short Spot(int ticket) => LovePlusLoverTelephoneMenuOwners.ExtraDateTicketSpots[RequireTicket(ticket)];

        private static int RequireTicket(int ticket)
        {
            if (ticket < 0 || ticket >= 30) throw new ArgumentOutOfRangeException(nameof(ticket));
            return ticket;
        }

        public static uint TicketMask(int month, Func<int, bool> owned)
        {
            if (month < 1 || month > 12) throw new ArgumentOutOfRangeException(nameof(month));
            if (owned == null) throw new ArgumentNullException(nameof(owned));
            var current = LovePlusLoverShopCatalog.Season(month);
            var next = LovePlusLoverShopCatalog.Season(month == 12 ? 1 : month + 1);
            uint mask = 0;
            for (var ticket = 0; ticket < 30; ticket++)
            {
                // The original asks ownership before filtering its season,
                // and scans all thirty records in their original order.
                if (!owned(ticket)) continue;
                var season = LovePlusLoverTelephoneMenuOwners.ExtraDateTicketSeasons[ticket];
                if (season == 4 || season == current || season == next) mask |= 1u << ticket;
            }
            return mask;
        }

        public static byte PermittedBands(DateTime now, DateTime candidate, int ticket, Func<int, bool> busy)
        {
            RequireTicket(ticket);
            if (busy == null) throw new ArgumentNullException(nameof(busy));
            if (candidate.Date <= now.Date) return 0;
            var season = LovePlusLoverTelephoneMenuOwners.ExtraDateTicketSeasons[ticket];
            if (season != 4 && season != LovePlusLoverShopCatalog.Season(candidate.Month)) return 0;
            if (busy(4) || busy(5)) return 0;
            return (1 << 4) | (1 << 5);
        }

        public static int CheckTime(int hour)
        {
            if (hour < 0 || hour > 23) throw new ArgumentOutOfRangeException(nameof(hour));
            var band = LovePlusLoverTelephoneRules.TimeBandForHour(hour);
            return band == 5 ? 0 : band > 5 ? 2 : 1;
        }
    }
}
