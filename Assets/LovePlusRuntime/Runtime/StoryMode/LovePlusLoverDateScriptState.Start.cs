using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverDateScriptState
    {
        /// <summary>3afae0: called after the preparation VM has completed. The
        /// returned level, when present, must be applied to the transaction's girl
        /// with 26aaa8 semantics. Null girl means the original missing-owner path.</summary>
        public int? ApplyStartEffects(uint abilityEffects, int? girlFeelingLevel)
        {
            if (state.selected_skills == null)
                throw new InvalidOperationException("Original selected date skills are required before start effects.");
            if (girlFeelingLevel.HasValue && (girlFeelingLevel < 0 || girlFeelingLevel > 4))
                throw new ArgumentOutOfRangeException(nameof(girlFeelingLevel));
            state.invite_to_eat_rest = (short)((abilityEffects & (1u << 7)) != 0 ? 2 :
                (abilityEffects & (1u << 6)) != 0 ? 1 : 0);
            state.extra_spots_remaining = (short)((abilityEffects & (1u << 9)) != 0 ? 2 :
                (abilityEffects & (1u << 8)) != 0 ? 1 : 0);
            state.waypoint = 0;
            var delta = CheckDateEffect(8) ? 3 : CheckDateEffect(9) ? -3 : 0;
            if (delta != 0)
            {
                state.hunger_previous = state.hunger;
                var next = unchecked((short)(state.hunger + delta));
                // Original bounded scalar compares upper first (also observable
                // for reversed raw bounds); do not replace with nested Min/Max.
                state.hunger = next >= state.hunger_upper ? state.hunger_upper :
                    next <= state.hunger_lower ? state.hunger_lower : next;
            }
            if (!girlFeelingLevel.HasValue) return null;
            var level = girlFeelingLevel.Value;
            if (CheckDateEffect(26))
            {
                state.flags[22] = 1; //+435, including a girl already at level4.
                if (level < 4) return Math.Min(4, level + 2);
            }
            else if (CheckDateEffect(23) && level < 4) return level + 1;
            return null;
        }
    }
}
