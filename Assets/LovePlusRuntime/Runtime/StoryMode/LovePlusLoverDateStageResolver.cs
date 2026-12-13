using System;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>3b1a94 -> 40de00's original STAT query. This selects stage
    /// scripts; it does not manufacture a DatePlay owner or advance a stage.</summary>
    public sealed class LovePlusLoverDateStageResolver
    {
        private readonly LovePlusFriendConditionDatabase database;
        private static readonly string[] Queries =
        {
            "condition_900tkn_program_date_part", "condition_900kby_program_date_part",
            "condition_900ang_program_date_part"
        };

        public LovePlusLoverDateStageResolver(LovePlusFriendConditionDatabase database)
        { this.database = database ?? throw new ArgumentNullException(nameof(database)); }

        //3b0758 checks this only after the ScriptProcess is ready. Ending the
        //stage script is necessary; the closing flag alone is not completion.
        public static bool HasNextStage(uint stage) => stage > 0 && stage < 39;

        public ulong Resolve(int girl, int characterType, uint stage)
        {
            if (girl < 0 || girl >= 3) throw new ArgumentOutOfRangeException(nameof(girl));
            if (!LovePlusFriendModeNativeRules.IsCharacterTypeAllowed((uint)girl, characterType))
                throw new ArgumentOutOfRangeException(nameof(characterType));
            // 3ac1e8 accepts only stages 0..39. Native59..61 are the personality
            // discriminator, not the relationship's Friend/Lover mode.
            if (stage >= 40) throw new ArgumentOutOfRangeException(nameof(stage));
            var personality = LovePlusFriendModeNativeRules.ConditionRelationshipMode((uint)girl, characterType);
            var candidates = database.Evaluate(Queries[girl], predicate =>
            {
                if (predicate.Operand != 0 || predicate.AuxiliaryArgument != 0)
                    throw new NotSupportedException("Unexpected DatePlay predicate comparison.");
                if (predicate.Selector == 162) return stage == predicate.Argument;
                if (predicate.Selector == 59 + girl) return personality == predicate.Argument;
                throw new NotSupportedException("Unowned DatePlay predicate: " + predicate.Selector);
            }).OrderBy(value => value.Index).ToArray();
            // Each supported original (girl, personality, stage) has zero or one
            // row. Thus original729998(mode0) consumes no RNG; assert the contract
            // instead of silently inventing tie-breaking if the corpus changes.
            if (candidates.Length > 1)
                throw new InvalidOperationException("Original DatePlay stage unexpectedly has multiple candidates.");
            return candidates.Length == 0 ? 0 : candidates[0].Token;
        }
    }
}
