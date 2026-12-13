using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario
{
    public static class LovePlusVisibleFashion
    {
        private sealed class Data
        {
            public string schema, code_sha256, background_masks, special_body_clear;
            public int[][][] bodies, legs;
            public int[][] hair;
        }
        private static Data data;
        private static byte[] masks, specialBodyClear;

        public static bool IsRecordedSwimsuit(uint girl, LovePlusCoordinateAppearance appearance)
        {
            if (girl >= 3 || appearance?.IsValid != true) return false;
            Load();
            return Body(girl, appearance.Cloth[0], 0) == 4;
        }

        // 0x41d7ac copies the owner before filtering the displayed descriptor.
        // This Friend path has no Lover/owned collection or weather-mask owner.
        public static LovePlusCoordinateAppearance PrepareFriend(uint girl, LovePlusCoordinateAppearance owner,
            int background, int appearanceMode, uint coatEquip, uint outerEquip, LovePlusFashionDocument database,
            byte specialItemMask = 0, bool filterBackground = true)
            => Prepare(girl, owner, background, appearanceMode, coatEquip, outerEquip, database,
                specialItemMask, null, filterBackground);

        public static LovePlusCoordinateAppearance PrepareLover(uint girl, LovePlusCoordinateAppearance owner,
            int background, int appearanceMode, uint coatEquip, uint outerEquip, LovePlusFashionDocument database,
            LovePlusLoverAppearanceState lover, byte specialItemMask = 0, bool filterBackground = true)
        {
            if (lover == null) throw new ArgumentNullException(nameof(lover));
            return Prepare(girl, owner, background, appearanceMode, coatEquip, outerEquip, database,
                specialItemMask, lover, filterBackground);
        }

        private static LovePlusCoordinateAppearance Prepare(uint girl, LovePlusCoordinateAppearance owner,
            int background, int appearanceMode, uint coatEquip, uint outerEquip, LovePlusFashionDocument database,
            byte specialItemMask, LovePlusLoverAppearanceState lover, bool filterBackground)
        {
            Load();
            var result = owner.Copy();
            var body = result.Cloth[0];
            if (girl == 2 && (body == 252 || body == 617)) result.Hair = Hair(result.Hair, 1);
            if (lover != null && (body == 486 || body == 488 || body == 489 || body == 550 ||
                body == 552 || body == 553 || body == 615 || body == 616 || body == 618 || body == 619))
                lover.flags_20c |= 0x200;
            if (filterBackground)
            {
            if (background == 206 && lover?.casual_descriptor_0c?.IsValid == true)
            {
                var casual = lover.casual_descriptor_0c;
                result.Hair = casual.Hair; result.HairVariant = casual.HairVariant;
                result.Color = (uint[])casual.Color.Clone(); result.ColorKind = casual.ColorKind;
            }
            var index = unchecked((short)background) + 32768;
            var mask = (int)masks[index];
            // Literal body cases at 0x41dcd4, followed by the original FSP type.
            var clearAll = body == 395 || body == 411 || body == 426 || body == 484 || body == 548 || body == 614;
            if (clearAll || Body(girl, body, 0) == 4)
            {
                mask = 0;
                if (clearAll || specialBodyClear[index] != 0)
                {
                    Array.Fill(result.Items, -1);
                    Array.Fill(result.GeneratedItems, -1);
                }
            }
            if (lover == null) mask &= ~12; //0x41dd3c only clears these for an absent Lover.
            if (appearanceMode == 3) mask &= ~16;
            mask &= ~specialItemMask;
            if (((mask & 1) == 0 && coatEquip == 0) || coatEquip == 1)
            {
                mask &= ~12;
                result.Cloth[3] = -1;
            }
            if (result.Cloth[3] != -1) body = result.Cloth[3];
            var forcedItem = Body(girl, body, 2);
            if (forcedItem < 728) result.Items[2] = forcedItem;
            if (Body(girl, body, 1) == -1) mask &= ~44;
            if (owner.Cloth[3] != -1 && result.Cloth[3] == -1) mask &= ~12;
            if (outerEquip == 0 && database.TryResolveOuterUnequippedCloth(
                LovePlusCharacterAxes.PresentationAxisFromStoryGirl(girl), unchecked((uint)result.Cloth[0]),
                result.Variants[0], out var outerBase))
            {
                result.Cloth[0] = (int)outerBase.Selector;
                result.Variants[0] = outerBase.Variant;
            }
            for (var slot = 0; slot < 4; slot++)
                if ((mask & new[] { 4, 8, 16, 2 }[slot]) == 0) result.Items[slot] = -1;
            if ((mask & 32) == 0)
            {
                var generated = Array.FindIndex(result.GeneratedItems,
                    item => LovePlusCoordinateAccessories.GetItem(item)?.category == 2);
                if (generated >= 0) result.GeneratedItems[generated] = -1;
                result.Hair = Hair(result.Hair, 0);
            }
            if ((mask & 64) == 0)
            {
                var leg = data.legs[girl].FirstOrDefault(row => row[0] == result.Cloth[2]);
                if (leg != null) { result.Cloth[2] = leg[1]; result.Variants[2] = (uint)leg[2]; }
            }
            }
            //41df4c adds the currently held special accessory, then records
            //its display in the original separate16-bit wardrobe history.
            if (lover != null && (result.Items[2] == 109 || result.Items[2] == 110 || result.Items[2] == 111))
            {
                if (!lover.display_accessory_330.HasValue)
                    throw new InvalidOperationException("Original displayed accessory owner is unavailable.");
                var item = lover.display_accessory_330.Value;
                if (item != -1)
                {
                    var slot = Array.FindIndex(result.Items, 4, 3, value => value == -1);
                    if (slot >= 0)
                    {
                        var bit = item == 421 || item == 436 || item == 451 ? 0 :
                            item >= 683 && item <= 727 ? (item - 683) / 3 + 1 : -1;
                        if (bit >= 0 && !lover.display_accessory_seen_32c.HasValue)
                            throw new InvalidOperationException("Original displayed accessory history is unavailable.");
                        result.Items[slot] = item;
                        if (bit >= 0) lover.display_accessory_seen_32c |= 1u << bit;
                    }
                }
            }
            // 0x41df4c..0x41e170: manual attachments/coat win over generated
            // items. Hair-dependent accessories are checked after normalization.
            var allowedAttachments = Enumerable.Repeat(true, 10).ToArray();
            for (var slot = 4; slot < 7; slot++)
            {
                var item = LovePlusCoordinateAccessories.GetItem(result.Items[slot]);
                if (item != null && item.attachment < 10) allowedAttachments[item.attachment] = false;
            }
            var shownBody = result.Cloth[3] == -1 ? result.Cloth[0] : result.Cloth[3];
            if (result.Cloth[3] != -1) { allowedAttachments[6] = false; allowedAttachments[1] = false; }
            else if (result.Items[1] != -1) allowedAttachments[6] = false;
            var style = Body(girl, shownBody, 1);
            var restrictedHair = appearanceMode == 3 && (style == -1 || style > 2);
            if (restrictedHair) result.Hair = Hair(result.Hair, 0);
            for (var slot = 0; slot < 3; slot++)
            {
                var item = LovePlusCoordinateAccessories.GetItem(result.GeneratedItems[slot]);
                if (item == null) continue;
                if ((item.attachment < 10 && !allowedAttachments[item.attachment]) ||
                    (item.hair >= 0 && item.hair != result.Hair) ||
                    ((item.selector == 26 || item.selector == 27) && Hair(result.Hair, 2) == 0) ||
                    (restrictedHair && item.category != 1)) result.GeneratedItems[slot] = -1;
            }
            return result;
        }

        public static int BodyFamily(uint girl, int selector)
        {
            if (girl >= 3) return -1;
            Load();
            return Body(girl, unchecked((short)selector), 0);
        }

        private static int Body(uint girl, int selector, int field) => selector >= 0 && selector < 1021
            ? data.bodies[girl][selector][field] : field == 2 ? 728 : -1;
        private static int Hair(int selector, int field) => selector >= 0 && selector < data.hair.Length
            ? data.hair[selector][field] : field == 2 ? 0 : selector;

        public static bool PrepareResourceData(string json)
        {
            if (data != null) return true;
            var source = JsonConvert.DeserializeObject<Data>(json);
            if (source?.schema != "loveplus-visible-fashion-v1" ||
                source.code_sha256 != "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c" ||
                source.bodies?.Length != 3 || source.legs?.Length != 3 || source.hair?.Length != 1021)
                throw new InvalidDataException("Invalid original visible Fashion rules.");
            var decodedMasks = Convert.FromBase64String(source.background_masks);
            var decodedClear = Convert.FromBase64String(source.special_body_clear);
            if (decodedMasks.Length != 65536 || decodedClear.Length != 65536)
                throw new InvalidDataException("Visible Fashion requires the original signed-short background domain.");
            masks = decodedMasks;
            specialBodyClear = decodedClear;
            data = source;
            return true;
        }

        private static void Load()
        {
            if (data != null) return;
            var asset = LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/NativeVisibleFashion");
            if (asset == null) throw new InvalidDataException("Missing original visible Fashion rules.");
            PrepareResourceData(asset.text);
        }
    }
}
