using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverFashionRelationship
    {
        //26bc58, invoked by4d10b8(mode1) and4d28bc(mode0). Native signed
        //short conversion happens BEFORE the bounded scalar virtual clips it.
        public void AdvanceDays(int days, bool realTime)
        {
            if (days <= 0) return;
            RequireFlags();
            if (flags_84[19] != 0)
            {
                SetHairValue(unchecked((short)(value_70 - 36)));
                flags_84[19] = 0;
            }
            if (flags_84[17] == 0)
            {
                var increment = unchecked(days * 8);
                if (!realTime) increment = unchecked(increment - (increment >> 31)) >> 1;
                SetHairValue(unchecked((short)(value_70 + (short)increment)));
            }
            //A pre-growth save can still advance its known+70 owner. Preserve
            //the missing independent+7c owner instead of inventing its history.
            if (!growth_value_7c.HasValue || !growth_previous_7e.HasValue ||
                !growth_lower_80.HasValue || !growth_upper_82.HasValue) return;
            growth_previous_7e = growth_value_7c;
            growth_value_7c = Clip(unchecked((short)(growth_value_7c.Value + (short)days)),
                growth_lower_80.Value, growth_upper_82.Value);
            if (growth_value_7c.Value == growth_upper_82.Value) flags_84[1] = 1;
        }

        // 26c238: adds to bounded hair-length growth gauge (+7c) and sets flags_84[1] when maxed.
        public void AddGrowthValue(short delta)
        {
            RequireFlags();
            if (!growth_value_7c.HasValue || !growth_lower_80.HasValue || !growth_upper_82.HasValue) return;
            growth_previous_7e = growth_value_7c;
            growth_value_7c = Clip(unchecked((short)(growth_value_7c.Value + delta)),
                growth_lower_80.Value, growth_upper_82.Value);
            if (growth_value_7c.Value == growth_upper_82.Value) flags_84[1] = 1;
        }

        // 26c278: resets bounded hair-length growth gauge (+7c) to zero (clipped) and clears flags_84[1].
        public void ResetGrowthValue()
        {
            RequireFlags();
            if (!growth_value_7c.HasValue || !growth_lower_80.HasValue || !growth_upper_82.HasValue) return;
            growth_previous_7e = growth_value_7c;
            growth_value_7c = growth_upper_82.Value > 0
                ? (short)Math.Max(0, (int)growth_lower_80.Value)
                : growth_upper_82.Value;
            flags_84[1] = 0;
        }

        private void SetHairValue(short value)
        {
            previous_72 = value_70;
            value_70 = Clip(value, lower_74, upper_76);
        }

        private static short Clip(short value, short lower, short upper) =>
            value < upper ? (short)Math.Max((int)value, lower) : upper;
    }
}
