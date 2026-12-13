using System;

namespace LovePlus.Scenario
{
    /// <summary>0x422984 literal non-FSP accessories (selectors 729 and 730)
    /// resolved from img.bin packages 02423 (0x097f) and 05672 (0x1696).</summary>
    public static class LovePlusNativeSpecialItem
    {
        public const uint TravelSpecialNeckSelector = 729u;
        public const uint TravelNeckSelector = 730u;

        private static readonly string[] Characters = { "manaka", "rinko", "nene" };
        private static readonly string[] Prefixes = { "m", "r", "n" };

        private static readonly int[][] LogicalMeshIds729 =
        {
            new[] { 13210, 13261 },
            new[] { 13265, 13266 },
            new[] { 13271, 13272 }
        };

        private static readonly int[][] LogicalMeshIds730 =
        {
            new[] { 14734 },
            new[] { 14738 },
            new[] { 14736 }
        };

        public static bool Contains(uint selector) =>
            selector == TravelSpecialNeckSelector || selector == TravelNeckSelector;

        public static bool TryResolve(
            uint storyGirl,
            uint selector,
            out LovePlusFashionItemVisualVariantData visual)
        {
            if (storyGirl >= LovePlusCharacterAxes.CharacterCount || !Contains(selector))
            {
                visual = null;
                return false;
            }
            var girlIndex = checked((int)storyGirl);
            var character = Characters[girlIndex];
            var prefix = Prefixes[girlIndex];
            var is729 = selector == TravelSpecialNeckSelector;
            // 0x422984: 729 binds logical node 0x015 (slot 21 on all three girls);
            // 730 binds logical node 0x021 (slot 64 on all three girls).
            var physicalPackage = is729 ? 2423 : 5672;
            var modelBase = is729 ? $"{prefix}_i_neck_028_00" : $"{prefix}_i_neck_032_00";
            var component = $"Package_{physicalPackage:D5}/{modelBase}.bone";
            var hostBoneSlot = is729 ? 21 : 64;
            var logicalMeshIds = is729 ? LogicalMeshIds729[girlIndex] : LogicalMeshIds730[girlIndex];
            visual = new LovePlusFashionItemVisualVariantData
            {
                selector = checked((int)selector),
                story_girl_axis = girlIndex,
                character_axis = LovePlusCharacterAxes.PresentationAxisFromStoryGirl(storyGirl),
                character = character,
                record_character_axis_hint = -1,
                record_axis_matches_story_girl = true,
                item_index = is729 ? 28 : 32,
                accessory_family_code = 0,
                accessory_family = "neck",
                replacement_role = "neck_accessory",
                status = "resolved",
                physical_package = physicalPackage,
                model_base = modelBase,
                model_component = component,
                logical_mesh_ids = (int[])logicalMeshIds.Clone(),
                resolution_confidence = "exact_code_bin_special_literal_item_match",
                portable_visual_status = "ready",
                unity_resource_path = $"LovePlusDemo/Characters/{character}_item_{modelBase}",
                portable_host_bone_slot = hostBoneSlot,
                portable_pose_resource_path = string.Empty,
                portable_local_position = new[] { 0f, 0f, 0f },
                portable_source_role = string.Empty,
                portable_source_model_component = string.Empty,
                present_box_aux_physical_package = -1
            };
            return true;
        }
    }
}
