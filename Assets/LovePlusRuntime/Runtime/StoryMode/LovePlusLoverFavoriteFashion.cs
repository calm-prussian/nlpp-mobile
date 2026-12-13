using System;

namespace LovePlus.Scenario
{
    /// <summary>Native346's421b64 preference request. This adjusts the persistent
    /// style scores and request flags; it does not choose or render a garment.</summary>
    public static class LovePlusLoverFavoriteFashion
    {
        public static void Apply(uint girl, sbyte preference, LovePlusLoverModeState lover)
        {
            if (girl >= 3 || lover?.IsActive != true || lover.GirlId != girl) return;
            if (lover.Appearance == null || lover.FashionRelationship?.flags_84?.Length != 20 ||
                !lover.CharacterType.HasValue || !lover.Feeling.HasValue)
                throw new NotSupportedException("Native346 requires its actual matching Lover appearance and relationship.");
            var owner = lover.Appearance;
            var flags = lover.FashionRelationship.flags_84;
            owner.EnsureInitializedForFashion(girl, (uint)lover.CharacterType.Value);
            var preferred = LovePlusLoverDateClothing.PreferredStyle((int)girl, lover.CharacterType.Value, owner);
            var requestedStyle = preference >= 0 && preference < 3 ? preference : preference == 3 ? 0 :
                owner.style_263 ?? throw new NotSupportedException("Native346's current raw style is unknown.");
            flags[4] = 0;
            if (preference == 3)
            {
                if (LovePlusGirlFeelingRules.Level(lover.CharacterType.Value, lover.Feeling.Value) == 4) preferred = 3;
            }
            else
            {
                var style = requestedStyle;
                if (flags[5] == 0 && style >= 0 && style < 3)
                {
                    var scores = new[] { owner.style_score_265, owner.style_score_266, owner.style_score_267 };
                    if (!scores[style].HasValue) throw new NotSupportedException("Native346's original style score is unknown.");
                    var value = (byte)Math.Min(128, scores[style].Value + (preference >= 0 && preference < 3 ? 60 : 20));
                    if (style == 0) owner.style_score_265 = value;
                    else if (style == 1) owner.style_score_266 = value;
                    else owner.style_score_267 = value;
                }
            }
            if (preferred == preference)
            {
                owner.preference_264 = unchecked((sbyte)preferred);
                flags[5] = 1; flags[12] = 0;
            }
            flags[4] = 0;
        }
    }
}
