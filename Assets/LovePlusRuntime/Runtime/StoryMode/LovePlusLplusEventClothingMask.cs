using System;

namespace LovePlus.Scenario
{
    /// <summary>41e268/677bfc(category2): read the actual SpecialItem enabled
    /// bank in native table order. Acquisition and notification are separate.</summary>
    public static class LovePlusLplusEventClothingMask
    {
        //A caller may pass false only for an observed NULL Fashion+a0 owner.
        //Unknown portable records must not be mapped to absent or all-false.
        public static uint Read(uint originalGirl, bool ownerPresent, Func<uint, bool> itemEnabled)
        {
            if (!ownerPresent) return 0;
            if (itemEnabled == null) throw new ArgumentNullException(nameof(itemEnabled));
            var girl = originalGirl & 255;
            var rows = LovePlusLplusEventClothingRows.Values;
            uint mask = 0;
            for (var i = 0; i < rows.Length; i += 3)
                if ((rows[i] == girl || rows[i] == 3) && itemEnabled(rows[i + 1]))
                    mask |= 1u << rows[i + 2];
            return mask;
        }

        public static uint ReadFromPresentOwner(uint originalGirl, LovePlusLoverSpecialItemState owner)
        {
            if (owner == null) throw new ArgumentNullException(nameof(owner));
            return Read(originalGirl, true, item =>
            {
                if (!owner.TryEnabled(item, out var enabled))
                    throw new NotSupportedException("Original L+ clothing selection requires its observed SpecialItem enabled bank.");
                return enabled;
            });
        }
    }
}
