using System;

namespace LovePlus.Scenario
{
    [Serializable]
    public sealed class LovePlusPlayerActiveSnapshot
    {
        public int schema = 1;
        public int current;
        public int base_maximum;
        public int relationship_bonus;
        public int daily_bonus;
        public int value_20;
        public int value_24;
        public uint daily_flags;
    }

    /// <summary>Shared player master+5c/+c Active owner, constructor3dfe4c and
    /// codec3dfd28/3df408. It survives relationship entry and is not a wallet.</summary>
    public sealed class LovePlusPlayerActiveState
    {
        private static readonly uint[] LevelThresholds =
        { 100, 250, 750, 1200, 2500, 3500, 5000, 7500, 9999, 13000, 14500,
          16250, 18250, 20500, 23000, 25750, 28750, 32000, 35500, 39250, 43250, 47500 };
        public int Current { get; private set; }
        public int BaseMaximum { get; private set; }
        public int RelationshipBonus { get; private set; }
        public int DailyBonus { get; private set; }
        public int Value20 { get; private set; }
        public int Value24 { get; private set; }
        public uint DailyFlags { get; private set; }
        public int Maximum => Math.Min(99, unchecked(BaseMaximum + RelationshipBonus + DailyBonus));
        public int Effective => Math.Min(Current, Maximum); // 728e64

        public static LovePlusPlayerActiveState CreateNew() => new LovePlusPlayerActiveState
        { Current = 30, BaseMaximum = 30 };

        public static int RelationshipLevel(uint friendship)
        {
            var level = 0;
            while (level < LevelThresholds.Length && friendship >= LevelThresholds[level]) level++;
            return level + 1; // 726b58; level1 even at zero friendship.
        }

        // 3dfbe8 binds the active relationship; a missing relationship contributes zero.
        public void BindRelationship(uint? friendship)
        {
            var level = friendship.HasValue ? RelationshipLevel(friendship.Value) : 0;
            RelationshipBonus = Math.Min(level, 10) * 4 + Math.Max(0, level - 10);
            Add(0);
        }

        public void Add(int amount)
        {
            var value = unchecked(Current + amount);
            var maximum = Maximum;
            Current = value < maximum ? Math.Max(0, value) : maximum; // 3dfc48 signed wrapping add.
        }

        // Home4b7d4c ->3df8e0 derives the first due point from Clock+38,
        // then3df654 catches up and rearms strictly after the current clock.
        // Clock+38 is published with this owner: no separate portable timer
        // or inferred legacy deadline is needed across save/load.
        public void RecoverRealtime(DateTime previous, DateTime now, uint? friendship, int? feelingLevel)
        {
            var due = NextRecoveryTime(previous);
            if (due.Date == now.Date)
            {
                // The original refresh is in this branch even with no due
                // ticks, and clamps a lowered capacity before adding points.
                BindRelationship(friendship);
                while (due <= now && Effective < Maximum)
                {
                    var level = friendship.HasValue ? feelingLevel ??
                        throw new NotSupportedException("Original Active recovery needs its bound relationship feeling.") : 2;
                    if (level < 0 || level > 4) throw new ArgumentOutOfRangeException(nameof(feelingLevel));
                    Add(level == 4 ? 3 : level == 3 ? 2 : 1);
                    if (due.Hour == 20 && level < 3) DailyFlags |= 4;
                    due = NextRecoveryTime(due);
                }
            }
            else if (now >= due)
            {
                // Whole-day catch-up deliberately retains the old capacity.
                // It does not run the relationship refresh or the 20:00 flag.
                Add(Maximum);
            }
        }

        // 3dfc94: first event of kind0/1 increases the day's maximum, then
        // records its flag. Other native kinds only record their flag.
        public void RecordDailyEvent(byte kind)
        {
            var mask = kind < 32 ? 1u << kind : 0; // ARM register LSL, not C# masked shift.
            if ((DailyFlags & mask) == 0)
            {
                if (kind == 0) DailyBonus = Math.Max(0, Math.Min(20, DailyBonus + 5));
                else if (kind == 1) DailyBonus = Math.Max(0, Math.Min(20, DailyBonus + 3));
            }
            DailyFlags |= mask;
        }

        // 3df514. The streak value is the actual bound owner+4c; the caller
        // must not infer it from unrelated login/quest statistics.
        public void BeginNativeDay(uint? boundStreak)
        {
            DailyBonus = 0;
            DailyFlags = 0;
            if (boundStreak.HasValue)
            {
                var streak = Math.Min(boundStreak.Value, 5u);
                if (streak > 1) DailyBonus = (int)streak * 4;
            }
            Add(Maximum);
        }

        // 3df95c: the next strictly future half-hour in 08:00..20:00.
        public static DateTime NextRecoveryTime(DateTime date)
        {
            if (date.Hour < 8) return date.Date.AddHours(8);
            if (date.Hour >= 20) return date.Date.AddDays(1).AddHours(8);
            return date.Date.AddHours(date.Hour).AddMinutes(date.Minute < 30 ? 30 : 60);
        }

        public LovePlusPlayerActiveSnapshot CaptureSnapshot() => new LovePlusPlayerActiveSnapshot
        {
            current = Current, base_maximum = BaseMaximum, relationship_bonus = RelationshipBonus,
            daily_bonus = DailyBonus, value_20 = Value20, value_24 = Value24, daily_flags = DailyFlags
        };
        public LovePlusPlayerActiveState Copy() => Restore(CaptureSnapshot());
        public static LovePlusPlayerActiveState Restore(LovePlusPlayerActiveSnapshot snapshot)
        {
            if (snapshot == null) return null;
            if (snapshot.schema != 1 || snapshot.current < 0 || snapshot.current > 99 ||
                snapshot.base_maximum < 0 || snapshot.base_maximum > 99 ||
                snapshot.relationship_bonus < 0 || snapshot.relationship_bonus > 53 ||
                snapshot.daily_bonus < 0 || snapshot.daily_bonus > 20)
                throw new FormatException("Invalid original player Active owner.");
            return new LovePlusPlayerActiveState
            {
                Current = snapshot.current, BaseMaximum = snapshot.base_maximum,
                RelationshipBonus = snapshot.relationship_bonus, DailyBonus = snapshot.daily_bonus,
                Value20 = snapshot.value_20, Value24 = snapshot.value_24, DailyFlags = snapshot.daily_flags
            };
        }
    }
}
