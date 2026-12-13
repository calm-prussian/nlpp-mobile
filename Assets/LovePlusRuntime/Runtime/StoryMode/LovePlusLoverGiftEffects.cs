using System;

namespace LovePlus.Scenario
{
    /// <summary>Original4250e8 effects and48f824 score for all three girls and513 gifts.
    /// Tables are generated from unchanged code.bin with verified original FSPs.</summary>
    public static partial class LovePlusLoverGiftEffects
    {
        private struct Effect
        {
            public int Girl, Item, Selector, Variant, Cooldown;
            public uint Set, Clear;
            public bool Unlock;
            public Effect(int girl, int item, uint set, uint clear, int selector, int variant, int cooldown, bool unlock)
            { Girl = girl; Item = item; Set = set; Clear = clear; Selector = selector; Variant = variant; Cooldown = cooldown; Unlock = unlock; }
        }

        public static int Score(uint girl, uint personality, uint item)
        {
            if (girl >= 3 || personality >= 4 || item > 512)
                throw new ArgumentOutOfRangeException("Original gift evaluation inputs are outside the retained table.");
            return Scores[(int)((girl * 4 + personality) * 513 + item)];
        }

        public static uint Reaction(uint girl, uint personality, uint item)
        {
            var score = Score(girl, personality, item);
            return score >= 7 ? 0u : score >= 3 ? 1u : 2u;
        }

        //Native972 uses the verified ItemMaster metadata, without a held-item
        //or gift transaction. Bind only in a scene with that actual owner;
        //unknown process/resource lifetimes keep the strict default handler.
        internal static ScenarioCommandResult ExecuteScoreQuery(NativeCommandContext context)
        {
            if (context.Arguments.Count < 3) return ScenarioCommandResult.Completed();
            var item = unchecked((short)context.RequireLastArgument());
            var score = ScoreForQuery(context.RequireArgument(context.Arguments.Count - 2),
                context.RequireArgument(context.Arguments.Count - 3), item);
            return ScenarioCommandResult.Completed(score >= 7 ? 2u : score >= 3 ? 1u : 0u);
        }

        //48f824's fixed9 branches precede the girl/personality table access.
        //Both345 and972 reach this same raw score but number their reactions
        //in opposite directions. Do not apply appearance effects here.
        internal static int ScoreForQuery(uint girl, uint personality, int item)
        {
            if (item < 0 || item > 512) return 0;
            if (HasFixedScore((uint)item)) return 9;
            if (girl >= 3 || personality >= 4)
                throw new NotSupportedException("Gift score table indexing outside the retained girl/personality domain is unrestored.");
            return Score(girl, personality, (uint)item);
        }

        public static void Apply(LovePlusLoverAppearanceState appearance, ScenarioGameState state, uint girl, uint item)
        {
            if (appearance == null) throw new ArgumentNullException(nameof(appearance));
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (girl >= 3 || item > 512) throw new ArgumentOutOfRangeException(nameof(item));
            foreach (var effect in Effects)
            {
                if (effect.Girl != girl || effect.Item != item) continue;
                appearance.flags_20c = (appearance.flags_20c | effect.Set) & ~effect.Clear;
                if (effect.Selector != 32767)
                {
                    appearance.gift_clothing_310 = (short)effect.Selector;
                    appearance.gift_clothing_variant_312 = (byte)effect.Variant;
                    appearance.gift_clothing_cooldown_318 = (byte)effect.Cooldown;
                }
                if (effect.Unlock) state.WriteBitFlag(0x04000123, 1);
                return;
            }
        }
    }
}
