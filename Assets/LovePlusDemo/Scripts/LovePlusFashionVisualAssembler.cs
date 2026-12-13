using System;
using System.Collections.Generic;
using System.Linq;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    /// <summary>
    /// Applies one resolved Fashion visual state to the persistent embedded
    /// avatar. The model-test page and normal Scenario presentation must use
    /// this same path so test-only slot or accessory fixes cannot diverge.
    /// </summary>
    public static class LovePlusFashionVisualAssembler
    {
        public static bool TryApplyEmbeddedItems(
            LovePlusCharacterAvatarController avatar,
            LovePlusFashionDocument database,
            LovePlusFashionItemVisualState state,
            out string[] activeRoles,
            out string error)
        {
            if (avatar == null)
            {
                throw new ArgumentNullException(nameof(avatar));
            }
            if (database == null)
            {
                throw new ArgumentNullException(nameof(database));
            }
            if (state == null)
            {
                throw new ArgumentNullException(nameof(state));
            }
            error = null;
            var desiredByRole = new Dictionary<
                string,
                LovePlusFashionItemVisualVariantData>(
                    StringComparer.Ordinal);
            foreach (var selector in state.ActiveItems)
            {
                if (state.HandledByClothSelectors.Contains(selector) ||
                    !database.TryResolveItemVisual(
                        state.StoryGirlAxis,
                        selector,
                        out var visual) ||
                    string.IsNullOrWhiteSpace(visual.replacement_role))
                {
                    continue;
                }
                desiredByRole[visual.replacement_role] = visual;
            }

            var ready = desiredByRole.Values
                .Where(value => value.portable_visual_status == "ready")
                .ToArray();
            var prefabs = new Dictionary<string, GameObject>(
                StringComparer.Ordinal);
            var poses = new Dictionary<string, TextAsset>(
                StringComparer.Ordinal);
            foreach (var visual in ready)
            {
                var prefab = LovePlus.Content.LovePlusResources.Load<GameObject>(
                    visual.unity_resource_path);
                if (prefab == null)
                {
                    activeRoles = avatar.ActiveItemAccessoryRoles
                        .OrderBy(value => value)
                        .ToArray();
                    error =
                        "Portable item visual is unavailable: " +
                        visual.unity_resource_path;
                    return false;
                }
                prefabs[visual.replacement_role] = prefab;
                if (!string.IsNullOrWhiteSpace(
                        visual.portable_pose_resource_path))
                {
                    var pose = LovePlus.Content.LovePlusResources.Load<TextAsset>(
                        visual.portable_pose_resource_path);
                    if (pose == null)
                    {
                        activeRoles = avatar.ActiveItemAccessoryRoles
                            .OrderBy(value => value)
                            .ToArray();
                        error =
                            "Portable item pose is unavailable: " +
                            visual.portable_pose_resource_path;
                        return false;
                    }
                    poses[visual.replacement_role] = pose;
                }
            }

            foreach (var visual in ready)
            {
                var applied = !string.IsNullOrWhiteSpace(
                        visual.portable_source_role)
                    ? avatar.SetSkinnedItemAccessory(
                        visual.replacement_role,
                        checked((uint)visual.selector),
                        prefabs[visual.replacement_role],
                        visual.unity_resource_path,
                        visual.portable_source_role)
                    : avatar.SetItemAccessory(
                        visual.replacement_role,
                        checked((uint)visual.selector),
                        prefabs[visual.replacement_role],
                        visual.unity_resource_path,
                        visual.portable_host_bone_slot,
                        poses.TryGetValue(
                            visual.replacement_role,
                            out var pose) ? pose : null,
                        new Vector3(
                            visual.portable_local_position[0],
                            visual.portable_local_position[1],
                            visual.portable_local_position[2]));
                if (!applied)
                {
                    activeRoles = avatar.ActiveItemAccessoryRoles
                        .OrderBy(value => value)
                        .ToArray();
                    error =
                        "Portable item visual could not be attached: " +
                        visual.unity_resource_path;
                    return false;
                }
            }
            avatar.RetainItemAccessoryRoles(
                ready.Select(value => value.replacement_role));
            activeRoles = avatar.ActiveItemAccessoryRoles
                .OrderBy(value => value)
                .ToArray();
            return true;
        }

        public static bool TryApplyEmbedded(
            LovePlusCharacterAvatarController avatar,
            LovePlusFashionVisualState state,
            out string[] replacementRoles,
            out bool accessoryVisible,
            out string error)
        {
            if (avatar == null)
            {
                throw new ArgumentNullException(nameof(avatar));
            }
            replacementRoles = Array.Empty<string>();
            accessoryVisible = false;
            error = null;

            var resolution = state?.Resolution;
            if (resolution == null)
            {
                error = "The resolved Fashion state is missing.";
                return false;
            }

            var desiredRoles = new HashSet<string>(StringComparer.Ordinal);
            foreach (var clothResolution in state.ClothResolutions)
            {
                var clothVariant = clothResolution.DemoVariant;
                if (clothVariant == null)
                {
                    continue;
                }
                var roles = ReplacementRoles(clothResolution);
                var donor = LovePlus.Content.LovePlusResources.Load<GameObject>(
                    clothVariant.unity_resource_path);
                var clips = LovePlus.Content.LovePlusResources.LoadAll<AnimationClip>(
                    clothVariant.unity_resource_path);
                if (donor == null || !avatar.ApplyFashionSlots(
                        donor,
                        clothVariant.unity_resource_path,
                        clips,
                        roles))
                {
                    error =
                        "Verified embedded body-slot composition is unavailable: " +
                        clothVariant.unity_resource_path;
                    return false;
                }
                desiredRoles.UnionWith(roles);
            }

            if (state.HairResolution != null)
            {
                var hairVariant = state.HairResolution.HairVisualVariant;
                if (hairVariant == null)
                {
                    error =
                        "The resolved hair selector has no portable visual: " +
                        state.HairResolution.Selector;
                    return false;
                }
                var hairDonor = LovePlus.Content.LovePlusResources.Load<GameObject>(
                    hairVariant.unity_resource_path);
                if (hairDonor == null || !avatar.ApplyFashionSlots(
                        hairDonor,
                        hairVariant.unity_resource_path,
                        LovePlus.Content.LovePlusResources.LoadAll<AnimationClip>(
                            hairVariant.unity_resource_path),
                        hairVariant.replacement_role))
                {
                    error =
                        "Verified embedded hair-slot composition is unavailable: " +
                        hairVariant.unity_resource_path;
                    return false;
                }
                desiredRoles.Add(hairVariant.replacement_role);
            }

            avatar.RetainFashionRoles(desiredRoles);
            replacementRoles = desiredRoles.OrderBy(value => value).ToArray();

            var accessoryVariant = state.ClothResolutions
                .Select(value => value.DemoVariant)
                .Where(value => value != null)
                .LastOrDefault(value =>
                    value.AccessoryRequirementsSatisfied(
                        new HashSet<uint>(state.ActiveItems),
                        state.Mp3Equip) &&
                    !string.IsNullOrWhiteSpace(
                        value.accessory_resource_path));
            accessoryVisible = accessoryVariant != null &&
                !string.IsNullOrWhiteSpace(
                    accessoryVariant.accessory_resource_path);
            var accessoryPrefab = accessoryVisible
                ? LovePlus.Content.LovePlusResources.Load<GameObject>(
                    accessoryVariant.accessory_resource_path)
                : null;
            if (!avatar.SetAccessory(
                    accessoryPrefab,
                    accessoryVariant?.accessory_resource_path,
                    accessoryVariant?.accessory_host_bone_slot ?? -1,
                    accessoryVisible))
            {
                error =
                    "Verified embedded accessory composition is unavailable: " +
                    accessoryVariant?.accessory_resource_path;
                return false;
            }

            LovePlusDemoBootstrap.ApplyFashionMaterialState(
                avatar.ActiveVisual,
                state);
            return true;
        }

        public static string[] ReplacementRoles(
            LovePlusFashionResolution resolution)
        {
            if (resolution?.DemoVariant == null)
            {
                return Array.Empty<string>();
            }
            return resolution.DemoVariant.replacement_roles ??
                   Array.Empty<string>();
        }
    }
}
