using System;

namespace LovePlus.Scenario
{
    /// <summary>Independent Lover record fields +70..77 and +84..97, used by
    /// 26c054/26c478. These are not the Fashion owner's +70 change flags.</summary>
    [Serializable]
    public sealed partial class LovePlusLoverFashionRelationship
    {
        public short value_70;
        public short previous_72;
        public short lower_74;
        public short upper_76;
        //The independent +7c scalar controls hair length requests. Missing
        //legacy values remain unknown instead of being reset on load.
        public short? growth_value_7c, growth_previous_7e, growth_lower_80, growth_upper_82;
        public sbyte[] flags_84;

        public static LovePlusLoverFashionRelationship CreateNew() => new LovePlusLoverFashionRelationship
        {
            upper_76 = 255,
            growth_value_7c = 0, growth_previous_7e = 0, growth_lower_80 = 0, growth_upper_82 = 32,
            flags_84 = new sbyte[20]
        };

        public LovePlusLoverFashionRelationship Copy()
        {
            if (flags_84?.Length != 20) throw new FormatException("Lover fashion relationship requires twenty signed flags.");
            var copy = (LovePlusLoverFashionRelationship)MemberwiseClone();
            copy.flags_84 = (sbyte[])flags_84.Clone();
            return copy;
        }

        public void ApplyClothing(LovePlusLoverDateClothing.Result result)
        {
            if (result == null) throw new ArgumentNullException(nameof(result));
            RequireFlags();
            if (result.ClearRelationshipFlags4And5) flags_84[4] = flags_84[5] = 0;
            if (result.RelationshipFlag6.HasValue) flags_84[6] = result.RelationshipFlag6.Value ? (sbyte)1 : (sbyte)0;
        }

        public void ApplyCoordinate(LovePlusLoverDateCoordinate.Result result)
        {
            if (result == null) throw new ArgumentNullException(nameof(result));
            RequireFlags();
            if (!result.ResetHairRelationship) return;
            ResetHairValue();
            flags_84[2] = 0;
        }

        // 26c054 saves the old value and clips zero to the configured bounds.
        // It does not clamp the previous value or assume nonnegative bounds.
        public void ResetHairValue()
        {
            previous_72 = value_70;
            value_70 = upper_76 > 0 ? (short)Math.Max(0, (int)lower_74) : upper_76;
        }

        private void RequireFlags()
        {
            if (flags_84?.Length != 20) throw new InvalidOperationException("Original Lover fashion flags are unavailable.");
        }
    }
}
