using System;

namespace LovePlus.Scenario
{
    /// <summary>The common appearance tail at 0x419ee8, after clothing selection.</summary>
    public static class LovePlusCoordinateCommon
    {
        public static LovePlusCoordinateAppearance ApplyFriend(uint girl, int context,
            LovePlusCoordinateAppearance appearance, int initialHair, int family, int bodyStyle, int month,
            int characterType, int runtimeKind, int background, Func<uint, uint> random,
            LovePlusCoordinateAppearance temporary, LovePlusCoordinateAppearance casual,
            out LovePlusCoordinateAppearance snapshotItems, out LovePlusCoordinateAppearance beforeContextClears)
        {
            var result = appearance.Copy();
            var body = LovePlusCoordinateAccessories.GetBody(girl, result.Cloth[0]);
            var accessories = new LovePlusCoordinateAccessories(girl, result.Cloth[0], family, bodyStyle,
                month, characterType, runtimeKind, 0, random);
            var dateOutfit = context == 3 || context == 22;
            if (temporary != null) accessories.Restore(temporary);
            else if (casual != null && !dateOutfit) accessories.Restore(casual);
            accessories.AddSeasonalDefaults(month);
            if (result.Hair == initialHair)
            {
                // Literal branches at 0x41a224..0x41a30c. These selectors are
                // original special resources, independent of scene or heroine names.
                var selected = -1;
                switch (result.Cloth[0])
                {
                    case 529: selected = 997; break;
                    case 595: selected = 998; break;
                    case 659: selected = 999; break;
                    case 1004: selected = family + 1000; break;
                    case 1011: selected = family + 1007; break;
                    case 1018: selected = family + 1014; break;
                }
                if (selected < 0 && body != null)
                {
                    var forced = LovePlusCoordinateAccessories.GetHair(girl, family, body.hair_style);
                    if (forced?.available == true) selected = forced.selector;
                }
                if (selected < 0 && dateOutfit && temporary == null)
                    selected = accessories.SelectHair(bodyStyle, background, runtimeKind);
                if (selected < 0 && (context == 4 || context == 6))
                    selected = LovePlusCoordinateAccessories.GetHair(girl, family, context == 4 ? 5 : 1)?.selector ?? -1;
                if (selected >= 0) result.Hair = selected;
            }
            // Snapshot the chosen accessories before body-bound additions. The
            // original stores this separately so costume props cannot leak into
            // the next casual/date outfit through the history cache.
            snapshotItems = new LovePlusCoordinateAppearance();
            accessories.CopyTo(snapshotItems);
            accessories.AddClothItems();
            accessories.CopyTo(result);
            // These use 0x421d6c (manual insertion), not 0x415968's FSP
            // accessory validation. 729/730 are special non-FSP props.
            if (context == 26 || context == 31 || context == 32)
            {
                var selector = context == 26 ? 729 : 730;
                if (Array.IndexOf(result.Items, selector) < 0)
                {
                    var slot = Array.FindIndex(result.Items, 4, 3, value => value == -1);
                    result.Items[slot < 0 ? 4 : slot] = selector;
                }
            }
            beforeContextClears = result.Copy();
            if (context == 22 || context == 23 || context >= 26 && context <= 32) result.Items[2] = -1;
            if (context == 22)
            {
                result.Cloth[3] = -1;
                result.Variants[3] = 0;
                result.Items[0] = result.Items[1] = -1;
            }
            return result;
        }
    }
}
