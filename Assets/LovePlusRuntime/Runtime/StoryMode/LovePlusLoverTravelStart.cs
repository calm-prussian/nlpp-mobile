using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>Original TripModeStart preconditions. The live host must apply
    /// the returned expiry effects in its transaction, including the optional
    /// clock rollback owner; this evaluator never changes a live save.</summary>
    public static class LovePlusLoverTravelStart
    {
        public readonly struct Departure
        {
            public readonly bool CanDepart;
            public readonly byte Status;
            public readonly int FeelingDelta;
            public Departure(bool canDepart, byte status, int feelingDelta)
            { CanDepart = canDepart; Status = status; FeelingDelta = feelingDelta; }
        }

        public static Departure EvaluateDeparture(DateTime appointment, byte status, DateTime now)
        {
            //4da6e4→70cf04 compares calendar dates, then7332d8 compares hours.
            //Minutes do not postpone an appointment within its starting hour.
            if (status < 1 || status > 3) return new Departure(false, status, 0);
            var days = (now.Date - appointment.Date).Days;
            if (days > 0) return new Departure(false, 4, -192);
            return new Departure(days == 0 && appointment.Hour <= now.Hour, status, 0);
        }

        public static int SelectRecord(IReadOnlyList<byte> status, IReadOnlyList<byte> flags,
            IReadOnlyList<long> clock)
        {
            if (status?.Count != 6 || flags?.Count != 6 || clock?.Count != 6)
                throw new ArgumentException("Travel requires the original six-record archive.");
            var candidate = -1;
            for (var index = 0; index < 6; index++)
            {
                if ((flags[index] & 1) != 0) continue;
                if (status[index] == 0) return index;
                if (status[index] == 2 && (candidate < 0 || clock[index] < clock[candidate])) candidate = index;
            }
            return candidate < 0 ? 0 : candidate; //72d1a8 original fallback, even when all records protected.
        }

        public static int OutfitContext(int tripKind, int day)
        {
            if (tripKind < 1 || tripKind > 3 || day < 0 || day > 1) throw new ArgumentOutOfRangeException();
            return 25 + tripKind * 2 + day; //7d5f56
        }

        public static LovePlusLoverDiaryDay[] CreateDiaryPlan(DateTime departure)
        {
            //5a586c constructs NEW daily owners. Previously linked events are
            //not retained when these records replace their monthly archive slots.
            var first = LovePlusLoverDiaryDay.Create(departure.Date);
            var second = LovePlusLoverDiaryDay.Create(departure.Date.AddDays(1));
            byte[] firstCategories = { 38, 39, 40, 40 }, secondCategories = { 40, 39, 39, 38 };
            for (var slot = 0; slot < 4; slot++)
            { first.RecordOutcome(slot, firstCategories[slot], 5); second.RecordOutcome(slot, secondCategories[slot], 5); }
            first.MarkTravelPlan(); second.MarkTravelPlan();
            return new[] { first, second };
        }
    }
}
