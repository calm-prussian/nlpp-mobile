using System;

namespace LovePlus.Scenario
{
    /// <summary>1055: 421f7c actual Lover source, then 41d6e8/418a60 selection.</summary>
    public static class LovePlusDramaHair
    {
        public static LovePlusLoverAppearanceState AcquireLover(uint girl, LovePlusLoverModeState relationship)
        {
            if (girl >= 3) throw new ArgumentOutOfRangeException(nameof(girl));
            //72693c selects a Lover only in native mode2. A portable normal
            //bank can remain IsActive during mode3, but that is not this gate.
            if (relationship == null || relationship.NativeMode != 2 || relationship.GirlId != girl) return null;
            if (!relationship.HasNativeRecord || relationship.Appearance == null || !relationship.CharacterType.HasValue)
                throw new NotSupportedException("Original drama hair Lover Style is unavailable.");
            relationship.Appearance.EnsureInitializedForFashion(girl, checked((uint)relationship.CharacterType.Value));
            return relationship.Appearance;
        }

        public static int Resolve(uint girl, int? loverFamily, out int family, out int style)
        {
            if (girl >= 3) throw new ArgumentOutOfRangeException(nameof(girl));
            family = loverFamily ?? LovePlusLoverClothingSelection.DefaultHair(girl);
            style = family == 2 && girl == 1 ? 0x11 : family == 2 && girl == 2 ? 0x12 : 0x14;
            return LovePlusLoverDateHair.Selector((int)girl, family, style);
        }
    }
}
