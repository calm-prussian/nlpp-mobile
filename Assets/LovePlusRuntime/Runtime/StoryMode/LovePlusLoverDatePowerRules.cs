using System;

namespace LovePlus.Scenario
{
    /// <summary>Original 3ab688: four selected ability grades plus four birthday
    /// biorhythm grades produce eighteen effects and up to three ranked skills.</summary>
    public static partial class LovePlusLoverDatePowerRules
    {
        public sealed class Result
        {
            internal Result(uint effects, int[] skills) { Effects = effects; Skills = Array.AsReadOnly(skills); }
            public uint Effects { get; }
            public System.Collections.Generic.IReadOnlyList<int> Skills { get; }
            public bool HasEffect(int effect) => effect >= 0 && effect < 18 && (Effects & (1u << effect)) != 0;
        }

        public static int GradeValue(int grade)
        {
            if (grade < 0 || grade > 6) throw new ArgumentOutOfRangeException(nameof(grade));
            return GradeValues[grade];
        }

        public static int Grade(int value)
        {
            for (var grade = 0; grade < 6; grade++) if (value < GradeValues[grade + 1]) return grade;
            return 6;
        }

        public static Result Evaluate(int[] selected, int[] biorhythm, int dateType,
            bool multipleSkills, bool alternateSkills)
        {
            Validate(selected, 6, nameof(selected));
            Validate(biorhythm, 8, nameof(biorhythm));
            if (dateType < 0 || dateType > 3) throw new ArgumentOutOfRangeException(nameof(dateType));
            uint effects = 0;
            for (var id = 0; id < EffectRules.Length; id++)
            {
                if (!EffectMatches(id, selected, dateType)) continue;
                // The stronger adjacent effect suppresses its weaker counterpart.
                var stronger = id == 3 ? 4 : id == 4 ? 5 : id == 6 ? 7 : id == 8 ? 9 : -1;
                if (stronger >= 0 && EffectMatches(stronger, selected, dateType)) continue;
                effects |= 1u << id;
            }
            var rules = alternateSkills ? AlternateSkillRules : NormalSkillRules;
            var skills = new[] { 28, 28, 28 };
            for (var id = 0; id < rules.Length; id++)
            {
                var row = rules[id];
                if (row[9 + dateType] == 0 || !Matches(row, 0, selected) || !Matches(row, 4, biorhythm)) continue;
                var empty = Array.IndexOf(skills, 28);
                if (empty >= 0) { skills[empty] = id; continue; }
                var weakest = 0;
                for (var i = 1; i < 3; i++) if (rules[skills[i]][8] < rules[skills[weakest]][8]) weakest = i;
                if (rules[skills[weakest]][8] < row[8]) skills[weakest] = id;
            }
            // Native selection sort retains its actual tie ordering (not LINQ ordering).
            for (var i = 0; i < 2; i++)
                for (var j = i + 1; j < 3; j++)
                    if (skills[i] != 28 && skills[j] != 28 && rules[skills[i]][8] < rules[skills[j]][8])
                    { var swap = skills[i]; skills[i] = skills[j]; skills[j] = swap; }
            if (!multipleSkills) skills[1] = skills[2] = 28;
            return new Result(effects, skills);
        }

        private static bool EffectMatches(int id, int[] values, int type) =>
            EffectRules[id][4 + type] == 1 && Matches(EffectRules[id], 0, values);

        // 3aaff8 is also used directly by fashionChkStart, before the ranked
        // DatePlay effects are calculated. No stronger-effect suppression here.
        public static bool HasAbilityEffect(int effect, int[] grades, int context)
        {
            Validate(grades, 6, nameof(grades));
            return effect >= 0 && effect < 18 && context >= 0 && context < 4 && EffectMatches(effect, grades, context);
        }

        private static bool Matches(byte[] row, int offset, int[] values)
        {
            for (var i = 0; i < 4; i++)
            {
                var code = row[offset + i]; var value = values[i];
                if (code == 0 || code == 11 || code == 30) continue;
                if (code >= 1 && code <= 10) { if (value == code - 1) continue; }
                else if (code >= 12 && code <= 20) { if (value >= code - 11) continue; }
                else if (code >= 21 && code <= 29) { if (value <= code - 21) continue; }
                return false;
            }
            return true;
        }

        private static void Validate(int[] values, int maximum, string name)
        {
            if (values == null || values.Length != 4) throw new ArgumentException("Four original ability axes are required.", name);
            foreach (var value in values) if (value < 0 || value > maximum) throw new ArgumentOutOfRangeException(name);
        }
    }
}
