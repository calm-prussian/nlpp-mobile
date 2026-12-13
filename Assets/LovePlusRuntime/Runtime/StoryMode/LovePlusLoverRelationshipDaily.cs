using System;

namespace LovePlus.Scenario
{
    /// <summary>Original Lover+428/+434 bounded counters and+440 last feeling
    /// level. This is independent of personality and friendship counters.</summary>
    [Serializable]
    public sealed class LovePlusLoverRelationshipDaily
    {
        public short steady_42c, steady_previous_42e, steady_lower_430, steady_upper_432;
        public short high_438, high_previous_43a, high_lower_43c, high_upper_43e;
        public int last_level_440;

        public static LovePlusLoverRelationshipDaily CreateNew() => new LovePlusLoverRelationshipDaily
        {
            steady_upper_432 = 255, high_upper_43e = 255, last_level_440 = 2
        };

        public LovePlusLoverRelationshipDaily Copy() => (LovePlusLoverRelationshipDaily)MemberwiseClone();

        //26a184. Caller supplies Clock+a4 at the actual call boundary:
        //after RTC increments in4cf018, before Skip increments in4d28bc.
        public int AdvanceDays(int days, int feeling, uint friendship, int personality, uint? clockA4)
        {
            if (days <= 0) return feeling;
            var next = EvaluateFeeling(days, feeling, friendship, clockA4);
            var nowLevel = LovePlusGirlFeelingRules.Level(personality, next);
            var paired = nowLevel == 0 && last_level_440 == 1 || nowLevel == 1 && last_level_440 == 0 ||
                nowLevel == 3 && last_level_440 == 4 || nowLevel == 4 && last_level_440 == 3;
            steady_previous_42e = steady_42c;
            steady_42c = Clip(unchecked((short)((nowLevel == last_level_440 || paired ? steady_42c : 0) + (short)days)),
                steady_lower_430, steady_upper_432);
            high_previous_43a = high_438;
            high_438 = Clip(nowLevel == 4 ? unchecked((short)((last_level_440 == 4 ? high_438 : 0) + (short)days)) : (short)0,
                high_lower_43c, high_upper_43e);
            last_level_440 = nowLevel;
            return next;
        }

        public static int EvaluateFeeling(int days, int feeling, uint friendship, uint? clockA4)
        {
            if (days <= 0) return feeling;
            var level = Math.Min(10, LovePlusLoverFeelingTick.FriendshipLevel(friendship));
            var target = LovePlusLoverFeelingTickTable.Targets[level];
            var early = clockA4.HasValue ? Math.Max(0, unchecked(14 - (int)clockA4.Value)) : 0;
            early = Math.Min(days, early);
            var delta = unchecked(early * Sum(feeling > target ? LovePlusLoverFeelingTickTable.Above :
                LovePlusLoverFeelingTickTable.Below, level));
            var distance = target - feeling;
            var next = target;
            if (distance < 0 ? unchecked(-delta) != distance && delta <= -distance : delta < distance)
                next = unchecked((short)(feeling + delta));
            if (days > early)
                next = unchecked((short)((short)(days - early) * Sum(LovePlusLoverFeelingTickTable.Absent, level) + (short)next));
            next = Math.Max(0, Math.Min(255, next));
            return next;
        }

        //26c124 is called only when the original naming task asks to reset
        //these counters; it does not reset the current feeling level history.
        public void ResetCounters()
        {
            steady_previous_42e = steady_42c;
            steady_42c = Clip(0, steady_lower_430, steady_upper_432);
            high_previous_43a = high_438;
            high_438 = Clip(0, high_lower_43c, high_upper_43e);
        }

        private static int Sum(int[] source, int level)
        {
            var sum = 0;
            for (var i = 1; i <= 6; i++) sum += source[level * 7 + i];
            return sum;
        }
        private static short Clip(short value, short lower, short upper) =>
            value < upper ? (short)Math.Max((int)value, lower) : upper;
    }
}
