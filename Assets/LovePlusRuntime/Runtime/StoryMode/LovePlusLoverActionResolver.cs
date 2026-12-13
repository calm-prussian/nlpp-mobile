using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>
    /// RTM ordinary/scheduled-event branch: 54a880 -> 1ffc34 rolls the grade;
    /// 54a6f8 -> 1ff9b4 decodes the low signed PRAM byte and multiplies by three.
    /// 4ce32c settles through the common 4d2324 ability writer. The caller owns
    /// the schedule's completion marker and must settle each action once.
    /// </summary>
    public static class LovePlusLoverActionResolver
    {
        public static bool Supports(LovePlusScheduleAction action) =>
            action != null && (FindRow(action.Category) >= 0 || LovePlusLoverOutingMap.Find(action) != null);

        public static int ResolveGrade(ScenarioGameState state, int existingGrade = 5)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (existingGrade < 0 || existingGrade > 5)
                throw new ArgumentOutOfRangeException(nameof(existingGrade));
            // Native 54a880 preserves an already-resolved grade without RNG.
            if (existingGrade != 5) return existingGrade;
            var roll = state.NextRandomUnitFloat() * 100f;
            if (roll < 5f) return 0;
            if (roll < 25f) return 1;
            if (roll < 75f) return 2;
            return roll < 95f ? 3 : 4;
        }

        public static int[] SourceEffects(LovePlusScheduleAction action)
        {
            if (action == null) throw new ArgumentNullException(nameof(action));
            if (action.Category == 2) return LovePlusLoverOutingMap.SourceEffects(action);
            var row = FindRow(action.Category);
            if (row < 0)
                throw new NotSupportedException("RTM action category requires a separate host: " + action.Category);
            // These LIST entries resolve directly, so variant/extra do
            // not participate in their action.btbl lookup.
            var result = new int[4];
            for (var axis = 0; axis < result.Length; axis++)
                result[axis] = LovePlusLoverActionSources.Rows[row, axis + 1];
            return result;
        }

        public static LovePlusLoverActionResult ApplyAbilities(
            LovePlusScheduleAction action, int grade, ScenarioGameState state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (grade < 0 || grade > 4) throw new ArgumentOutOfRangeException(nameof(grade));
            var sources = SourceEffects(action);
            var deltas = new int[4];
            for (var axis = 0; axis < deltas.Length; axis++)
                deltas[axis] = LovePlusOriginalAbilityEffectResolver.ResolveDelta(
                    sources[axis], grade, axis, action, state);
            var abilities = new LovePlusPlayerAbilityState(state);
            for (var axis = 0; axis < deltas.Length; axis++)
                deltas[axis] = LovePlusOriginalAbilityEffectResolver.ApplyEffect(
                    abilities, state, axis, deltas[axis]);
            return new LovePlusLoverActionResult(grade, deltas, abilities.Snapshot());
        }

        private static int FindRow(byte category)
        {
            for (var row = 0; row < LovePlusLoverActionSources.Rows.GetLength(0); row++)
                if (LovePlusLoverActionSources.Rows[row, 0] == category) return row;
            return -1;
        }
    }

    public sealed class LovePlusLoverActionResult
    {
        internal LovePlusLoverActionResult(int grade, int[] deltas, int[] resultingAbilities)
        {
            Grade = grade;
            AbilityDeltas = Array.AsReadOnly(deltas);
            ResultingAbilities = Array.AsReadOnly(resultingAbilities);
        }

        public int Grade { get; }
        public IReadOnlyList<int> AbilityDeltas { get; }
        public IReadOnlyList<int> ResultingAbilities { get; }
    }
}
