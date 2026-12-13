using System;

namespace LovePlus.Scenario
{
    /// <summary>Skip's201078 action subtype. Its grade/source virtuals differ
    /// from both Friend and RTM; only the final4d2324 ability writer is shared.</summary>
    public static class LovePlusSkipActionResolver
    {
        public static int ResolveGrade(ScenarioGameState state, byte category, int existingGrade)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (existingGrade < 0 || existingGrade > 5) throw new ArgumentOutOfRangeException(nameof(existingGrade));
            if (category == 0) return existingGrade;
            //54b52c clears the supplied quality's low16 before200fc0. All
            //five zero multipliers become1, retaining200678 base5/20/50/20/5.
            //Unlike RTM, there is no existing-grade guard.
            var roll = state.NextRandomUnitFloat() * 100f;
            if (roll < 5f) return 0;
            if (roll < 25f) return 1;
            if (roll < 75f) return 2;
            return roll < 95f ? 3 : 4;
        }

        public static int[] SourceEffects(LovePlusScheduleAction action)
        {
            if (action == null) throw new ArgumentNullException(nameof(action));
            if (action.Category == 2) return LovePlusSkipOutingMap.Source(action);
            for (var row = 0; row < LovePlusSkipActionSources.Rows.GetLength(0); row++)
            {
                if (LovePlusSkipActionSources.Rows[row, 0] != action.Category) continue;
                var result = new int[4];
                for (var axis = 0; axis < 4; axis++) result[axis] = LovePlusSkipActionSources.Rows[row, axis + 1];
                return result;
            }
            throw new NotSupportedException("Skip action requires its own event/outing host: " + action.Category);
        }

        public static LovePlusLoverActionResult ApplyAbilities(LovePlusScheduleAction action,
            int grade, ScenarioGameState state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (grade < 0 || grade > 4) throw new ArgumentOutOfRangeException(nameof(grade));
            var sources = SourceEffects(action);
            var deltas = new int[4];
            var abilities = new LovePlusPlayerAbilityState(state);
            for (var axis = 0; axis < 4; axis++)
                deltas[axis] = LovePlusOriginalAbilityEffectResolver.ResolveDelta(sources[axis], grade, axis, action, state);
            for (var axis = 0; axis < 4; axis++)
                deltas[axis] = LovePlusOriginalAbilityEffectResolver.ApplyEffect(abilities, state, axis, deltas[axis]);
            return new LovePlusLoverActionResult(grade, deltas, abilities.Snapshot());
        }
    }
}
