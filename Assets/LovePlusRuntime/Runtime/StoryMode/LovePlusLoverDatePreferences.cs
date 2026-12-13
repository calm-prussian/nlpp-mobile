using System;

namespace LovePlus.Scenario
{
    /// <summary>Original186/188/190/192/194 against the current DatePlay Fashion
    /// owner, including long-term preferences. No menu or score is fabricated.</summary>
    public static class LovePlusLoverDatePreferences
    {
        public static void Configure(NativeCommandRegistry commands, LovePlusLoverDateOutfit outfit,
            LovePlusLoverModeState lover, Func<uint, LovePlusCoordinateAppearance> visibleAppearance, byte scriptReplay = 0)
        {
            if (commands == null || outfit == null || lover == null) throw new ArgumentNullException();
            LovePlusLoverAppearanceRequests.Configure(commands, outfit, lover, scriptReplay);
            var input = new LovePlusFashionFeedbackPreferenceCommands.Inputs
            {
                ProcessPresent = true, Replay = scriptReplay,
                Validate = () =>
                {
                    if (outfit.Completed) throw new InvalidOperationException("Fashion preference owner has ended.");
                },
                ReadEffectiveAppearance = girl => (visibleAppearance ?? throw new NotSupportedException(
                    "Fashion preference queries require the actual effective descriptor provider."))(girl),
                ReadFashion = girl =>
                {
                    if (girl != outfit.Girl || girl != lover.GirlId)
                        throw new NotSupportedException("Fashion preference requested an unbound girl's native Fashion owner.");
                    var relation = lover.NativeMode == 2 || lover.NativeMode == 3 ? lover.FashionRelationship : null;
                    return new LovePlusFashionFeedbackPreferenceCommands.FashionRecord
                    {
                        Context = checked((byte)outfit.Prepared.Context),
                        //A portable Date result is not the native base descriptor.
                        //Context27 must be supplied by the bound actual Process.
                        Current = null,
                        Temporary = outfit.Prepared.Coordinate.Temporary,
                        AcquireAppearance = () => outfit.AcquireFashionAppearance(girl),
                        Relationship = relation,
                        ReadPersonality = () => lover.CharacterType ?? throw new NotSupportedException("Actual Fashion personality is unknown."),
                        PreferredStyleSatisfied = outfit.Prepared.Clothing.PreferredStyleSatisfied,
                        SetPreferredStyleSatisfied = value => outfit.Prepared.Clothing.PreferredStyleSatisfied = value,
                        Synchronize = () =>
                        {
                            outfit.SynchronizeAppearanceChanges();
                            outfit.Prepared.Relationship = lover.FashionRelationship.Copy();
                        }
                    };
                }
            };
            foreach (var native in new uint[] { 186, 188, 190, 192, 194 })
                commands.Register(native, c => LovePlusFashionFeedbackPreferenceCommands.TryExecuteBound(c, out var bound)
                    ? bound : LovePlusFashionFeedbackPreferenceCommands.ExecuteCore(c, input), replace: true);
            commands.Register(1091, c =>
            {
                if (LovePlusLightweightQueryCommands.TryExecuteBound(c, 1091, out var bound)) return bound;
                if (c.Arguments.Count == 0) return ScenarioCommandResult.Completed();
                var girl = c.RequireLastArgument();
                var visible = girl >= 3 ? null : (visibleAppearance ?? throw new NotSupportedException("Hat query requires the current presentation descriptor."))(girl);
                return ScenarioCommandResult.Completed(IsWearingHat(visible) ? 1u : 0u);
            }, replace: true);
        }

        //3fb408 ->3eaad4 reads the visible descriptor;422608 removes hat aliases.
        public static bool IsWearingHat(LovePlusCoordinateAppearance visible)
        {
            if (visible == null) return false;
            var hair = unchecked((short)visible.Hair);
            return LovePlusLoverDateAccessories.NormalizeHair(hair) != hair;
        }

        //420c38. Return the updated Fashion+87 flag; it is cleared by a valid
        //answer even when relationship flag5 prevents score changes.
        public static bool ApplyClothing(uint girl, int personality, LovePlusLoverAppearanceState owner,
            LovePlusLoverFashionRelationship relationship, int bodySelector, bool satisfied, uint answer)
        {
            if (answer < 1 || answer > 3) return satisfied;
            if (owner == null || relationship?.flags_84?.Length != 20) throw new ArgumentException("Original preference owners are unavailable.");
            if (!owner.style_263.HasValue || !owner.style_score_265.HasValue || !owner.style_score_266.HasValue || !owner.style_score_267.HasValue)
                throw new NotSupportedException("Original clothing preference scores are unavailable.");
            var bodyStyle = LovePlusLoverDateAccessories.GetBody(girl, bodySelector)?.style ?? -1;
            int selectedDelta, otherDelta, style;
            var changed = relationship.flags_84[6] != 0;
            if (changed && bodyStyle != 3)
            {
                var pairs = new[] { 50, -20, -50, 20, -100, 0 };
                selectedDelta = pairs[(answer - 1) * 2]; otherDelta = pairs[(answer - 1) * 2 + 1]; style = bodyStyle;
                if (answer == 1 && satisfied) owner.style_263 = unchecked((sbyte)bodyStyle);
            }
            else
            {
                var pairs = changed ? new[] { -50, 0, 50, 0, -25, -25 } : new[] { 30, -10, -30, 30, -60, -60 };
                selectedDelta = pairs[(answer - 1) * 2]; otherDelta = pairs[(answer - 1) * 2 + 1]; style = changed ? owner.style_263.Value : bodyStyle;
            }
            if (relationship.flags_84[5] == 0)
            {
                var scores = new[] { owner.style_score_265.Value, owner.style_score_266.Value, owner.style_score_267.Value };
                for (var i = 0; i < 3; i++) scores[i] = (byte)Math.Max(0, Math.Min(128, scores[i] + (i == style ? selectedDelta : otherDelta)));
                owner.style_score_265 = scores[0]; owner.style_score_266 = scores[1]; owner.style_score_267 = scores[2];
                relationship.flags_84[4] = LovePlusLoverDateClothing.PreferredStyle((int)girl, personality, owner) != owner.style_263.Value ? (sbyte)1 : (sbyte)0;
            }
            relationship.flags_84[6] = 0;
            return false;
        }

        //417fd0 initializes the temporary hair record's family to0. Its
        //sentinel -1 lookup compares equal to the -1 result and returns that0.
        public static int HairLength(uint girl, int selector) => selector == -1 ? 0 :
            LovePlusLoverDateAccessories.GetHairBySelector(girl, selector)?.family ?? -1;

        //420804 normalizes the proposed hair before writing42520c/425274.
        public static void ApplyHair(uint girl, LovePlusLoverAppearanceState owner, int proposedHair, bool accepted)
        {
            var normalized = LovePlusLoverDateAccessories.NormalizeHair(proposedHair);
            if (normalized == -1)
            {
                //417a90's -1 sentinel matches its result: family0/style-1.
                //42520c/425274 still decay the whole matrix, then their raw
                //indexed write lands at214 (one byte BEFORE the matrix).
                if (owner.hair_preferences_215 == null || owner.hair_preferences_215.Length != 72)
                    throw new NotSupportedException("Original hair preference matrix is unavailable.");
                for (var i = 0; i < 72; i++)
                {
                    if (accepted && owner.hair_preferences_215[i] > 0) owner.hair_preferences_215[i]--;
                    else if (!accepted && owner.hair_preferences_215[i] < 0) owner.hair_preferences_215[i]++;
                }
                owner.hair_214 = accepted ? (byte)5 : unchecked((byte)-5);
                if (accepted) owner.hair_212 = -1;
                return;
            }
            var hair = LovePlusLoverDateAccessories.GetOriginalHairBySelector(girl, normalized);
            if (hair == null) return;
            owner.CommitHairPreference(hair.family, hair.style, accepted);
            if (accepted) owner.hair_212 = hair.style == 6 || normalized == 62 || normalized == 70 ? (sbyte)0 : (sbyte)hair.style;
        }

        //421cf0 accepts the proposed RGB or records the current RGB/kind as
        //comparison. It does not choose a new outfit or alter the visible mesh.
        public static void ApplyColor(LovePlusLoverAppearanceState owner, LovePlusCoordinateAppearance temporary, bool accepted)
        {
            if (accepted) owner.AcceptProposedClothing((byte)temporary.Color[0], (byte)temporary.Color[1], (byte)temporary.Color[2]);
            else if (!owner.TryCopyClothingToComparison()) throw new NotSupportedException("Original current clothing color is unavailable.");
        }
    }
}
