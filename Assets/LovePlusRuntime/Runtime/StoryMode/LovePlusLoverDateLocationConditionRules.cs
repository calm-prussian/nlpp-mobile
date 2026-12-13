using System;

namespace LovePlus.Scenario
{
    /// <summary>Original Date condition161/198. Spot enums are condition arguments,
    /// distinct from the selected submap and background selector.</summary>
    public static partial class LovePlusLoverDateLocationConditionRules
    {
        // Original729d98; selector161 ignores auxiliary and comparison operand.
        // Enum87 is an unconditional match, including the signed-short -1 map.
        public static bool MatchesSelectedMap(short selectedMap, uint argument)
        {
            if (argument == 87) return true;
            if (argument >= MatchMaps.Length) return false;
            foreach (var map in MatchMaps[argument])
                if (map == selectedMap) return true;
            return false;
        }

        public static int BackgroundForEnum(uint argument)
        {
            return argument < Backgrounds.Length ? Backgrounds[argument] : -1;
        }

        // Original40628c case198. Skills are Date+4a0/+4a4/+4a8, queried
        // through3ae4b8/3ae5fc. Skill19 wins over20, even when both are selected.
        // Only operand1 inverts. Unknown enums still honor the skill overrides.
        public static bool EvaluateSpecialSpot(uint argument, short operand,
            bool dateOwnerPresent, Func<int, bool> hasSelectedSkill,
            DateTime conditionDate, Func<int, DateTime, bool> specialSpot)
        {
            bool actual;
            if (dateOwnerPresent && (hasSelectedSkill ?? throw new ArgumentNullException(nameof(hasSelectedSkill)))(19))
                actual = false;
            else if (dateOwnerPresent && hasSelectedSkill(20))
                actual = true;
            else
            {
                var background = BackgroundForEnum(argument);
                if (background == -1) actual = false;
                else
                {
                    if (specialSpot == null) throw new ArgumentNullException(nameof(specialSpot));
                    actual = specialSpot(background, conditionDate);
                    // Both original calls execute; do not short-circuit the
                    // second calendar query when the first result is true.
                    if (argument == 43) actual |= specialSpot(105, conditionDate);
                }
            }
            return operand == 1 ? !actual : actual;
        }

        // Explicit original null-reputation owner boundary. Reuse SpotMood,
        // its calendar predicates, time/season masks and last-row precedence.
        // Backgrounds requiring programme/weather owners remain unsupported.
        public static bool EvaluateSpecialSpotWithoutReputation(uint argument, short operand,
            bool dateOwnerPresent, Func<int, bool> hasSelectedSkill, DateTime conditionDate,
            Func<int, bool> calendarQuery, bool schoolHoliday)
        {
            return EvaluateSpecialSpot(argument, operand, dateOwnerPresent, hasSelectedSkill,
                conditionDate, (background, date) => LovePlusRenewalEnvironment.ResolveWithoutReputation(
                    background, date, calendarQuery, schoolHoliday).SpecialSpot);
        }
    }
}
