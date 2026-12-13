using System;
using System.Globalization;

namespace LovePlus.Scenario
{
    [Serializable]
    public sealed class LovePlusLoginDayCounterSnapshot
    {
        public int schema = 1;
        public uint value;
        public string last_observed_date;
    }

    /// <summary>
    /// Native master+10 owner+38, used as selector117's cumulative floor.
    /// This is independent of the Lover record and must survive confession.
    /// Missing old-save history stays unavailable; it is never inferred from an anniversary.
    /// </summary>
    public sealed class LovePlusLoginDayCounterState
    {
        public const uint Maximum = 0x3fffffff;
        public bool IsAvailable { get; private set; }
        public uint Value { get; private set; }
        public DateTime? LastObservedDate { get; private set; }

        /// <summary>49a7b0 initializes the counter for a genuinely new save only.</summary>
        public static LovePlusLoginDayCounterState CreateNewSave(DateTime observedDate)
        {
            return new LovePlusLoginDayCounterState
            {
                IsAvailable = true,
                Value = 0,
                LastObservedDate = observedDate.Date
            };
        }

        public static LovePlusLoginDayCounterState Restore(LovePlusLoginDayCounterSnapshot snapshot)
        {
            if (snapshot == null) return new LovePlusLoginDayCounterState();
            if (snapshot.schema != 1 || snapshot.value > Maximum ||
                !DateTime.TryParseExact(snapshot.last_observed_date, "yyyy-MM-dd",
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                throw new ArgumentException("Invalid original login-day counter snapshot.", nameof(snapshot));
            return new LovePlusLoginDayCounterState
            {
                IsAvailable = true,
                Value = snapshot.value,
                LastObservedDate = date
            };
        }

        /// <summary>
        /// 4c3b84 / 4c4f74: positive calendar days accumulate; backward dates do not
        /// subtract. The observed-date baseline always moves, even when time goes back.
        /// Call at the original login/date-observation boundary, not additionally at SleepHome.
        /// </summary>
        public bool TryObserveDate(DateTime observedDate)
        {
            if (!IsAvailable || !LastObservedDate.HasValue) return false;
            var date = observedDate.Date;
            var elapsed = (date - LastObservedDate.Value).Days;
            if (elapsed >= 0) Value = AddNative(Value, elapsed);
            LastObservedDate = date;
            return true;
        }

        /// <summary>40628c selector117's negative-anchor-date correction.</summary>
        public bool TryRaiseRollbackFloor()
        {
            if (!IsAvailable) return false;
            if (Value < 7) Value = 7;
            return true;
        }

        // 4b13fc also calls 494dc8 at confession; move the clock baseline
        // without resetting or incrementing the independent cumulative value.
        internal void ResetObservedDateAtConfession(DateTime date)
        {
            if (IsAvailable) LastObservedDate = date.Date;
        }

        public LovePlusLoginDayCounterSnapshot Capture()
        {
            if (!IsAvailable) return null;
            return new LovePlusLoginDayCounterSnapshot
            {
                value = Value,
                last_observed_date = LastObservedDate.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            };
        }

        // 78a530 adds in uint32, then 78a540 clamps using unsigned comparisons.
        public static uint AddNative(uint value, int elapsedDays)
        {
            if (value > Maximum) throw new ArgumentOutOfRangeException(nameof(value));
            if (elapsedDays < 0) return value;
            var sum = unchecked(value + (uint)elapsedDays);
            return sum > Maximum ? Maximum : sum;
        }
    }
}
