using System;

namespace LovePlus.Scenario
{
    /// <summary>
    /// Friend Mode ability writeback recovered from code.bin FUN_0048e430 and
    /// FUN_004d2324. Modifier rows are the 102 native five-short records at
    /// 0x007b6996; only their first four percentage fields affect abilities.
    /// </summary>
    public static class LovePlusOriginalAbilityEffectResolver
    {
        public const int ModifierCount = LovePlusStoryActionContract.AbilityModifierCount;
        // 4d2324 clamps against the destination record+0x0a, not a separate
        // fixed +/-128 effect limit.
        public const int EffectMinimum = -LovePlusStoryActionContract.PlayerAbilityMaximum;
        public const int EffectMaximum = LovePlusStoryActionContract.PlayerAbilityMaximum;
        private const uint ModifierCountKeyBase = 0xA5FD0000u;
        private const uint AbilityGrowthFlagKeyBase = 0xA5FC0000u;

        private static readonly int[] GrowthThresholds =
            LovePlusStoryActionContract.AbilityGrowthThresholds;
        private static readonly float[] GrowthFactors =
            LovePlusStoryActionContract.AbilityGrowthFactors;
        private static readonly float[] GradeMultipliers =
            LovePlusStoryActionContract.GradeMultipliers;
        private static readonly short[] ModifierRows =
            LovePlusStoryActionContract.AbilityModifierRows;

        public static uint ModifierStateKey(int modifierIndex)
        {
            ValidateModifier(modifierIndex);
            return ModifierCountKeyBase + checked((uint)modifierIndex);
        }

        public static int DecodeFriendModeParameter(int packedParameter)
        {
            // Friend action vtable 0x8062d0+0x24 calls 0x1ffd30 directly.
            // The x3 wrapper at 0x1ff9b4 belongs to the RTM action type.
            // strcmp(get_abilityparam_adv, get_abilityparam_rtm) is nonzero:
            // 0x1ffd30 takes the signed high byte.
            return unchecked((sbyte)((packedParameter >> 8) & 0xff));
        }

        public static uint AbilityGrowthFlagStateKey(int abilitySelector, int flagSelector)
        {
            ValidateAbility(abilitySelector);
            if (flagSelector < 0 || flagSelector > 1)
            {
                throw new ArgumentOutOfRangeException(nameof(flagSelector));
            }
            return AbilityGrowthFlagKeyBase + checked((uint)(abilitySelector * 2 + flagSelector));
        }

        public static void SetAbilityGrowthFlag(
            ScenarioGameState state,
            int abilitySelector,
            int flagSelector,
            bool enabled)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            state.WriteNativeValue(
                AbilityGrowthFlagStateKey(abilitySelector, flagSelector),
                enabled ? 1u : 0u);
        }

        public static int GetModifierCount(ScenarioGameState state, int modifierIndex)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            var value = state.ReadNativeValue(ModifierStateKey(modifierIndex));
            return value > short.MaxValue ? short.MaxValue : checked((int)value);
        }

        public static void SetModifierCount(
            ScenarioGameState state,
            int modifierIndex,
            int count)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (count < 0 || count > short.MaxValue)
            {
                throw new ArgumentOutOfRangeException(nameof(count));
            }
            state.WriteNativeValue(ModifierStateKey(modifierIndex), checked((uint)count));
        }

        //48e1dc: the caller narrows elapsed days to signed16, and each positive
        //counter is narrowed again before <=0 saturation. Keep the raw native
        //order so large calendar jumps do not become an invented uint clamp.
        public static void AdvanceModifierCounters(ScenarioGameState state, int elapsedDays)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            var days = unchecked((short)elapsedDays);
            for (var index = ModifierCount - 1; index >= 0; index--)
            {
                var key = ModifierStateKey(index);
                var previous = unchecked((short)state.ReadNativeValue(key));
                if (previous <= 0) continue;
                var next = unchecked((short)(previous - days));
                state.WriteNativeValue(key, next <= 0 ? 0u : (uint)next);
            }
        }

        public static int ResolveDelta(
            int baseDelta,
            int grade,
            int abilitySelector,
            LovePlusScheduleAction action,
            ScenarioGameState state,
            bool applyGradeMultiplier = true)
        {
            if (grade < 0 || grade >= GradeMultipliers.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(grade));
            }
            ValidateAbility(abilitySelector);
            if (action == null) throw new ArgumentNullException(nameof(action));
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (baseDelta == 0) return 0;

            var positive = baseDelta > 0;
            // 4d24b8/4d24c0 multiply the two factors first; 4d24dc then
            // multiplies the base value. Reassociation changes float32
            // rounding at integer boundaries (e.g. 120 * (.75 * 1.2)).
            var factor = ResolveModifierFactor(state, abilitySelector, action, positive);
            if (positive && applyGradeMultiplier) factor *= GradeMultipliers[grade];
            var value = baseDelta * factor;
            value = Math.Max(EffectMinimum, Math.Min(EffectMaximum, value));
            if (positive && value > 0f && value < 1f)
            {
                value = 1f;
            }
            return checked((int)value);
        }

        public static int ApplyEffect(
            LovePlusPlayerAbilityState abilities,
            ScenarioGameState state,
            int abilitySelector,
            int effect)
        {
            if (abilities == null) throw new ArgumentNullException(nameof(abilities));
            if (state == null) throw new ArgumentNullException(nameof(state));
            ValidateAbility(abilitySelector);

            var current = abilities.Get(abilitySelector);
            if (effect <= 0)
            {
                var decreased = abilities.Add(abilitySelector, effect);
                return decreased - current;
            }

            var next = abilities.SetAndGet(abilitySelector,
                PositiveGrowthNext(current, effect, state, abilitySelector));
            return next - current;
        }

        //Native97 reads the physical scalar with ldrsh. The public gameplay
        //ability API accepts validated0..255 values; it must not reinterpret
        //negative signed16 observations as uint/int.MaxValue during dispatch.
        internal static int ApplyNativeEffect(ScenarioGameState state, uint selector, short effect)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            var axis = selector < 4 ? (int)selector : 0;
            var key = LovePlusNativeStateKeys.PlayerAbility((uint)axis);
            if (!state.TryReadNativeValue(key, out var raw))
                throw new NotSupportedException("The actual Player ability scalar is unavailable.");
            var current = (int)unchecked((short)raw);
            var next = effect <= 0 ? unchecked((short)(current + effect)) : PositiveGrowthNext(current, effect, state, axis);
            next = Math.Max(LovePlusPlayerAbilityState.OriginalMinimum, Math.Min(LovePlusPlayerAbilityState.OriginalMaximum, next));
            state.WriteNativeValue(LovePlusNativeStateKeys.PlayerAbilityPrevious((uint)axis), unchecked((uint)(short)raw));
            state.WriteNativeValue(key, (uint)next);
            return next - current;
        }

        private static int PositiveGrowthNext(int current, int effect, ScenarioGameState state, int abilitySelector)
        {
            var value = (float)effect;
            if (state.ReadNativeValue(AbilityGrowthFlagStateKey(abilitySelector, 0)) != 0)
            {
                value *= LovePlusStoryActionContract.AbilityGrowthFlagFactors[0];
            }
            if (state.ReadNativeValue(AbilityGrowthFlagStateKey(abilitySelector, 1)) != 0)
            {
                value *= LovePlusStoryActionContract.AbilityGrowthFlagFactors[1];
            }
            var band = 0;
            while (band < GrowthThresholds.Length && current >= GrowthThresholds[band])
            {
                band++;
            }
            value *= GrowthFactors[band];
            if (value > 0f && value < 1f)
            {
                value = 1f;
            }
            return unchecked((short)(int)(current + value));
        }

        public static float ResolveModifierFactor(
            ScenarioGameState state,
            int abilitySelector,
            LovePlusScheduleAction action,
            bool positive)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (action == null) throw new ArgumentNullException(nameof(action));
            ValidateAbility(abilitySelector);

            var factor = 1f;
            var category02Variant = action.Category == LovePlusCategory02ActionResolver.Category
                ? action.Variant
                : (ushort)0;
            for (var modifier = ModifierCount - 1; modifier >= 0; modifier--)
            {
                if (GetModifierCount(state, modifier) <= 0 ||
                    !MatchesCategory02Variant(modifier, category02Variant))
                {
                    continue;
                }
                var rowFactor = ModifierRows[modifier * 5 + abilitySelector] * 0.01f;
                if ((positive && rowFactor > 1f) || (!positive && rowFactor < 1f))
                {
                    factor *= rowFactor;
                }
            }
            return factor;
        }

        private static bool MatchesCategory02Variant(int modifierIndex, ushort variant)
        {
            var indices = LovePlusStoryActionContract.AbilityModifierFilterIndices;
            var variants = LovePlusStoryActionContract.AbilityModifierFilterVariants;
            for (var index = indices.Length - 1; index >= 0; index--)
            {
                if (indices[index] == modifierIndex) return variants[index] == variant;
            }
            return true;
        }

        private static void ValidateModifier(int modifierIndex)
        {
            if (modifierIndex < 0 || modifierIndex >= ModifierCount)
            {
                throw new ArgumentOutOfRangeException(nameof(modifierIndex));
            }
        }

        private static void ValidateAbility(int abilitySelector)
        {
            if (abilitySelector < 0 || abilitySelector >= LovePlusPlayerAbilityState.AbilityCount)
            {
                throw new ArgumentOutOfRangeException(nameof(abilitySelector));
            }
        }
    }
}
