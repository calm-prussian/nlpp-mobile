using System;

namespace LovePlus.Scenario
{
    /// <summary>412ddc + 41ec18 after releasing both temporary descriptors.
    /// The actual equipment byte and explicit tan override belong to Fashion.</summary>
    public static class LovePlusLoverOrdinaryAppearance
    {
        public sealed class Result
        {
            public LovePlusCoordinateAppearance Appearance;
            public int BodyStyle;
        }

        public static Result Rebuild(uint girl, LovePlusLoverAppearanceState owner,
            LovePlusLoverFashionRelationship relationship, byte equipment,
            sbyte suntanOverride = -1, byte overrideStrength = 0)
        {
            if (girl >= 3 || owner == null || relationship == null) throw new ArgumentException();
            if (!owner.clothing_25d.HasValue || !owner.clothing_25e.HasValue ||
                !owner.clothing_25f.HasValue || !owner.clothing_kind_2b6.HasValue)
                throw new InvalidOperationException("Ordinary appearance requires saved hair color.");
            var output = new LovePlusCoordinateAppearance();
            if (owner.casual_descriptor_0c?.IsValid == true)
            {
                //412ef4 copies clothes only, never the saved item's accessories.
                Array.Copy(owner.casual_descriptor_0c.Cloth, output.Cloth, 4);
                Array.Copy(owner.casual_descriptor_0c.Variants, output.Variants, 4);
            }
            else
            {
                //4208cc selector0: Rinko equipment1 tests phase >=2. Lover's
                //726aa0 returns3; the existing native stage2 metadata has the
                //same body/linked-leg result, verified against live Lover here.
                var fallback = LovePlusNativeFriendPrelude.Resolve(girl, equipment, 2);
                output.Cloth[0] = (int)fallback.Body;
                output.Cloth[2] = fallback.Leg;
                output.Variants[2] = fallback.LegVariant;
            }
            output.Hair = LovePlusLoverDateHair.Selector((int)girl, owner.hair_210, owner.hair_212);
            output.HairVariant = unchecked((ushort)relationship.value_70);
            output.Color = new uint[] { owner.clothing_25d.Value, owner.clothing_25e.Value, owner.clothing_25f.Value };
            output.ColorKind = owner.clothing_kind_2b6.Value;
            if (suntanOverride != -1)
            {
                output.SuntanMode = unchecked((byte)suntanOverride);
                output.SuntanStrength = overrideStrength;
            }
            else
            {
                var tan = Math.Min(3, owner.progress_26c * 171 >> 10);
                if ((owner.flags_20c & 1) != 0) tan--;
                output.SuntanStrength = unchecked((byte)tan);
                output.SuntanMode = tan == 0 ? 0 : unchecked((byte)owner.suntan_26b);
            }
            return new Result { Appearance = output,
                BodyStyle = LovePlusLoverDateAccessories.GetBody(girl, output.Cloth[0])?.style ?? -1 };
        }
    }
}
