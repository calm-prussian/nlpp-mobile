using System;
using System.Linq;
using LovePlus.Scenario;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusCharacterAvatarSmokeTest
    {
        private const string BaseResource =
            "LovePlusDemo/Characters/manaka_opening_presentation_animated";
        private const string FashionResource =
            "LovePlusDemo/Characters/manaka_selector_078_motion_212_animated";
        private static readonly string[] ManakaHairResources =
        {
            "LovePlusDemo/Characters/manaka_hair_selector_006",
            "LovePlusDemo/Characters/manaka_hair_selector_017",
            "LovePlusDemo/Characters/manaka_hair_selector_025",
        };
        private const string ManakaSummerSlotResource =
            "LovePlusDemo/Characters/manaka_complete_animated";
        private const string ManakaHandItemResource =
            "LovePlusDemo/Characters/manaka_item_hand_005";
        private const string HandItemPoseResource =
            "LovePlusDemo/Animations/m_hand005";
        private const string RinkoBaseResource =
            "LovePlusDemo/Characters/rinko_opening_presentation_animated";
        private const string RinkoSummerResource =
            "LovePlusDemo/Characters/rinko_k000_summer_animated";
        private const string RinkoWatchResource =
            "LovePlusDemo/Characters/rinko_k000_summer_watch";

        [MenuItem("LovePlus/Demo/Run Character Avatar Smoke Test")]
        public static void Run()
        {
            var basePrefab = LovePlus.Content.LovePlusResources.Load<GameObject>(BaseResource);
            var fashionPrefab = LovePlus.Content.LovePlusResources.Load<GameObject>(FashionResource);
            var manakaHairPrefabs = ManakaHairResources
                .Select(LovePlus.Content.LovePlusResources.Load<GameObject>)
                .ToArray();
            var manakaSummerSlotPrefab =
                LovePlus.Content.LovePlusResources.Load<GameObject>(ManakaSummerSlotResource);
            var manakaHandItemPrefab =
                LovePlus.Content.LovePlusResources.Load<GameObject>(ManakaHandItemResource);
            var handItemPose = LovePlus.Content.LovePlusResources.Load<TextAsset>(HandItemPoseResource);
            var rinkoBasePrefab = LovePlus.Content.LovePlusResources.Load<GameObject>(RinkoBaseResource);
            var rinkoSummerPrefab = LovePlus.Content.LovePlusResources.Load<GameObject>(RinkoSummerResource);
            var rinkoWatchPrefab = LovePlus.Content.LovePlusResources.Load<GameObject>(RinkoWatchResource);
            var presentationAsset = LovePlus.Content.LovePlusResources.Load<TextAsset>(
                "LovePlusDemo/Runtime/unity_presentation_v3");
            if (basePrefab == null || fashionPrefab == null ||
                manakaHairPrefabs.Any(value => value == null) ||
                manakaSummerSlotPrefab == null ||
                manakaHandItemPrefab == null ||
                handItemPose == null ||
                rinkoBasePrefab == null || rinkoSummerPrefab == null ||
                rinkoWatchPrefab == null || presentationAsset == null)
            {
                throw new InvalidOperationException(
                    "Character avatar smoke assets are not staged. Run Rebuild Playable Demo first.");
            }

            var root = new GameObject("LovePlus character avatar smoke");
            try
            {
                var presentation =
                    root.AddComponent<LovePlusCharacterPresentationController>();
                presentation.MotionCharacterAxis = 0;
                presentation.MotionModelVariantAxis = 0;
                var avatar = root.AddComponent<LovePlusCharacterAvatarController>();
                avatar.Initialize(
                    presentation,
                    LovePlusDemoBootstrap.ApplyOriginalUnlitMaterials);
                Require(
                    avatar.LoadBaseVisual(
                        basePrefab,
                        BaseResource,
                        LovePlus.Content.LovePlusResources.LoadAll<AnimationClip>(BaseResource)),
                    "base visual was rejected");
                presentation.SetDatabase(
                    LovePlusPresentationDocument.FromJson(presentationAsset.text));

                var animator = avatar.ActiveVisual.GetComponentInChildren<Animator>(true);
                presentation.SeekBodyNormalized(0.35f);
                var playbackTime = presentation.CurrentBodyPlaybackTime;
                var handPoseBones = avatar.ActiveVisual
                    .GetComponentsInChildren<Transform>(true)
                    .Where(value =>
                        int.TryParse(
                            value.name.StartsWith("bone_", StringComparison.Ordinal)
                                ? value.name.Substring(5)
                                : string.Empty,
                            out var slot) &&
                        slot >= 210 && slot <= 224)
                    .OrderBy(value => value.name, StringComparer.Ordinal)
                    .ToArray();
                var handPoseBefore = handPoseBones
                    .Select(value => value.localRotation)
                    .ToArray();
                Require(
                    avatar.SetItemAccessory(
                        "hand_accessory",
                        30,
                        manakaHandItemPrefab,
                        ManakaHandItemResource,
                        203,
                        handItemPose) &&
                    avatar.TryGetItemAccessory(
                        "hand_accessory",
                        out var handSelector,
                        out var handPath) &&
                    handSelector == 30 &&
                    handPath == ManakaHandItemResource &&
                    avatar.ActiveItemAccessoryCount == 1,
                    "Manaka item 30 hand005 was not attached to the " +
                    "persistent avatar.");
                var handItemRoot = avatar.ActiveVisual
                    .GetComponentsInChildren<Transform>(true)
                    .Single(value => value.name.StartsWith(
                        "LovePlus item hand_accessory #30",
                        StringComparison.Ordinal));
                Require(
                    handItemRoot.parent != null &&
                    handItemRoot.parent.name == "bone_203",
                    "Manaka hand005 was attached to the wrist root instead of " +
                    "the palm/finger parent, placing the hand inside the item.");
                Require(
                    handPoseBones.Select((value, index) =>
                            Quaternion.Angle(
                                handPoseBefore[index],
                                value.localRotation))
                        .Count(value => value > 0.1f) >= 10,
                    "Manaka hand005 did not apply its recovered 15-bone " +
                    "finger pose, leaving the hand through the item mesh.");
                Require(
                    avatar.ApplyFashionSlots(
                        fashionPrefab,
                        FashionResource,
                        LovePlus.Content.LovePlusResources.LoadAll<AnimationClip>(FashionResource),
                        "body",
                        "lower_06"),
                    "fashion slots were rejected");
                Require(
                    avatar.ActiveItemAccessoryCount == 1 &&
                    avatar.ActiveItemAccessoryRoles.Contains(
                        "hand_accessory"),
                    "clothing slot replacement cleared the active hand item.");
                avatar.RetainItemAccessoryRoles(Array.Empty<string>());
                Require(
                    avatar.ActiveItemAccessoryCount == 0 &&
                    handPoseBones.Select((value, index) =>
                        Quaternion.Angle(
                            handPoseBefore[index],
                            value.localRotation)).All(value => value < 0.01f),
                    "explicit item role retention did not remove hand005 " +
                    "and restore the prior finger pose.");

                Require(
                    ReferenceEquals(
                        animator,
                        avatar.ActiveVisual.GetComponentInChildren<Animator>(true)),
                    "fashion replacement recreated the Animator");
                Require(
                    Math.Abs(presentation.CurrentBodyPlaybackTime - playbackTime) < 0.001d,
                    "fashion replacement reset body playback time");
                Require(avatar.OverrideRoleCount == 2, "body/lower slot count is not two");
                Require(
                    avatar.ApplyFashionSlots(
                        manakaHairPrefabs[0],
                        ManakaHairResources[0],
                        Array.Empty<AnimationClip>(),
                        "hair"),
                    "Manaka selector 6 hair slot was rejected");
                avatar.RetainFashionRoles(new[] { "body", "lower_06", "hair" });
                Require(
                    avatar.OverrideRoleCount == 3 &&
                    avatar.ActiveFashionRoles.Contains("body") &&
                    avatar.ActiveFashionRoles.Contains("lower_06") &&
                    avatar.ActiveFashionRoles.Contains("hair") &&
                    avatar.ActiveVisual.GetComponentsInChildren<Renderer>(true)
                        .Count(value =>
                            value.gameObject.activeInHierarchy &&
                            value.transform.parent != null &&
                            value.transform.parent.name.StartsWith(
                                "Fashion slot hair",
                                StringComparison.Ordinal)) == 5,
                    "hair replacement cleared the persistent clothing slots");
                RequireHairBindposesRebased(avatar, 5, "selector 6");
                for (var index = 1; index < manakaHairPrefabs.Length; index++)
                {
                    Require(
                        avatar.ApplyFashionSlots(
                            manakaHairPrefabs[index],
                            ManakaHairResources[index],
                            Array.Empty<AnimationClip>(),
                            "hair"),
                        $"Manaka hair slot {ManakaHairResources[index]} was rejected");
                    avatar.RetainFashionRoles(
                        new[] { "body", "lower_06", "hair" });
                    RequireHairBindposesRebased(
                        avatar,
                        4,
                        $"selector {(index == 1 ? 17 : 25)}");
                }

                var overrideRenderers = avatar.ActiveVisual
                    .GetComponentsInChildren<SkinnedMeshRenderer>(true)
                    .Where(value =>
                        value.transform.parent != null &&
                        value.transform.parent.name.StartsWith(
                            "Fashion slot ", StringComparison.Ordinal))
                    .ToArray();
                Require(overrideRenderers.Length > 0, "fashion slots contain no skinned renderers");
                Require(
                    overrideRenderers.All(renderer =>
                        renderer.bones.All(bone =>
                            bone != null && bone.IsChildOf(avatar.ActiveVisual.transform))),
                    "fashion renderer bones were not rebound to the persistent skeleton");

                presentation.RequestMotion(0x212, false);
                Require(
                    presentation.CurrentMotionSelector == 0x212 &&
                    presentation.CurrentBodyClipName == "m_00030_40",
                    $"motion 0x212 did not resolve after slot import: " +
                    $"selector={presentation.CurrentMotionSelector}, " +
                    $"clip={presentation.CurrentBodyClipName}");

                presentation.RequestFace(5, false);
                presentation.RequestMotion(45, true, new uint[] { 45 });
                presentation.RequestFace(10, true);
                Require(
                    presentation.CurrentFaceSelector == 5 &&
                    presentation.HasQueuedMotion,
                    "setNextFace changed the active face before nextMotion started");
                presentation.SeekBodyNormalized(1f);
                presentation.SendMessage("Update");
                Require(
                    presentation.CurrentMotionSelector == 45 &&
                    presentation.CurrentFaceSelector == 10 &&
                    !presentation.HasQueuedMotion,
                    "queued motion/face were not applied together in FIFO order");

                Require(
                    avatar.LoadBaseVisual(
                        basePrefab,
                        BaseResource,
                        LovePlus.Content.LovePlusResources.LoadAll<AnimationClip>(BaseResource)),
                    "Manaka base visual reload was rejected");
                Require(
                    avatar.ApplyFashionSlots(
                        manakaSummerSlotPrefab,
                        ManakaSummerSlotResource,
                        LovePlus.Content.LovePlusResources.LoadAll<AnimationClip>(
                            ManakaSummerSlotResource),
                        "body",
                        "lower_body"),
                    "Manaka summer body/lower-body slots were rejected");
                avatar.SetBaseRolesVisible(
                    false,
                    "lower_00",
                    "lower_01",
                    "lower_02",
                    "lower_03",
                    "lower_04",
                    "lower_05",
                    "lower_06");
                var summerRenderers = avatar.ActiveVisual
                    .GetComponentsInChildren<Renderer>(true);
                Require(
                    avatar.OverrideRoleCount == 2 &&
                    summerRenderers.Any(value =>
                        value.transform.parent != null &&
                        value.transform.parent.name.StartsWith(
                            "Fashion slot lower_body",
                            StringComparison.Ordinal)) &&
                    summerRenderers
                        .Where(value =>
                            value.name.StartsWith(
                                "lower_",
                                StringComparison.Ordinal) &&
                            (value.transform.parent == null ||
                             !value.transform.parent.name.StartsWith(
                                 "Fashion slot ",
                                 StringComparison.Ordinal)))
                        .All(value => !value.enabled),
                    "Manaka summer slot composition retained base lower layers " +
                    "or omitted the verified lower-body donor.");

                Require(
                    avatar.ApplyFashionSlots(
                        fashionPrefab,
                        FashionResource,
                        LovePlus.Content.LovePlusResources.LoadAll<AnimationClip>(FashionResource),
                        "body",
                        "lower_06"),
                    "fashion slots after Manaka summer composition were rejected");
                avatar.RetainFashionRoles(new[] { "body", "lower_06" });
                var switchedRenderers = avatar.ActiveVisual
                    .GetComponentsInChildren<Renderer>(true);
                Require(
                    avatar.OverrideRoleCount == 2 &&
                    switchedRenderers.Any(value =>
                        value.enabled &&
                        value.transform.parent != null &&
                        value.transform.parent.name.StartsWith(
                            "Fashion slot lower_06",
                            StringComparison.Ordinal)) &&
                    switchedRenderers.Any(value =>
                        value.enabled &&
                        value.name.StartsWith(
                            "lower_0",
                            StringComparison.Ordinal) &&
                        (value.transform.parent == null ||
                         !value.transform.parent.name.StartsWith(
                             "Fashion slot ",
                             StringComparison.Ordinal))),
                    "switching away from the Manaka summer composition left " +
                    "the base leg roles hidden.");

                presentation.MotionCharacterAxis = 2;
                Require(
                    avatar.LoadBaseVisual(
                        rinkoBasePrefab,
                        RinkoBaseResource,
                        LovePlus.Content.LovePlusResources.LoadAll<AnimationClip>(RinkoBaseResource)),
                    "Rinko base visual was rejected");
                Require(
                    avatar.ApplyFashionSlots(
                        rinkoSummerPrefab,
                        RinkoSummerResource,
                        LovePlus.Content.LovePlusResources.LoadAll<AnimationClip>(RinkoSummerResource),
                        "body",
                        "lower_06",
                        "neck_accessory"),
                    "Rinko k000 summer slots were rejected");
                Require(
                    avatar.SetAccessory(
                        rinkoWatchPrefab,
                        RinkoWatchResource,
                        194,
                        true),
                    "Rinko k000 summer watch was rejected");
                Require(
                    avatar.OverrideRoleCount == 3 &&
                    avatar.ActiveAccessoryPath == RinkoWatchResource,
                    "Rinko k000 summer composite did not retain the three " +
                    "Fashion slots plus watch");
                Require(
                    avatar.ApplyFashionSlots(
                        rinkoSummerPrefab,
                        RinkoSummerResource,
                        LovePlus.Content.LovePlusResources.LoadAll<AnimationClip>(RinkoSummerResource),
                        "body",
                        "lower_06",
                        "neck_accessory"),
                    "Rinko season switch after an attached accessory was rejected");
                Require(
                    avatar.ActiveAccessoryPath == RinkoWatchResource &&
                    avatar.OverrideRoleCount == 3,
                    "slot replacement unexpectedly cleared the owned accessory");
                Require(
                    avatar.SetAccessory(null, null, -1, false) &&
                    avatar.ActiveAccessoryPath == null,
                    "explicit accessory clear did not remove the Rinko watch");
                Require(
                    avatar.SetAccessory(
                        rinkoWatchPrefab,
                        RinkoWatchResource,
                        194,
                        true),
                    "Rinko watch could not be restored after the season switch");
                Require(
                    LovePlusDemoBootstrap.IsOriginalFaceOverlayTextureName(
                        "Textures__r_face_col") &&
                    LovePlusDemoBootstrap.IsOriginalFaceOverlayTextureName(
                        "Textures__m_face_col") &&
                    LovePlusDemoBootstrap.IsOriginalFaceOverlayTextureName(
                        "Textures__n_face_col_2") &&
                    !LovePlusDemoBootstrap.IsOriginalFaceOverlayTextureName(
                        "Textures__r_face_01"),
                    "original face overlay naming variants are not classified");
                var materials = avatar.ActiveVisual
                    .GetComponentsInChildren<Renderer>(true)
                    .SelectMany(renderer => renderer.sharedMaterials)
                    .Where(material => material != null)
                    .Distinct()
                    .ToArray();
                var hair = materials.SingleOrDefault(material =>
                    material.mainTexture != null &&
                    material.mainTexture.name ==
                    "Textures__r_00_200_ha1");
                Require(
                    hair != null &&
                    hair.shader.name == "LovePlus/Character Unlit Hair" &&
                    hair.GetTexture("_HairSpecTex") != null &&
                    hair.GetTexture("_HairSpecTex").name ==
                    "Textures__r_00_200_spe" &&
                    hair.mainTexture.filterMode == FilterMode.Point &&
                    hair.mainTexture.wrapMode == TextureWrapMode.Repeat &&
                    hair.GetTexture("_HairSpecTex").filterMode ==
                        FilterMode.Point &&
                    hair.GetTexture("_HairSpecTex").wrapMode ==
                        TextureWrapMode.Repeat &&
                    ColorClose(
                        hair.GetColor("_HairColor"),
                        new Color32(38, 38, 51, 255)),
                    "Rinko k000 hair did not recover its code.bin color and spe layer");
                var faceOverlay = materials.SingleOrDefault(material =>
                    material.mainTexture != null &&
                    material.mainTexture.name == "Textures__r_face_col");
                Require(
                    faceOverlay != null &&
                    faceOverlay.shader.name ==
                    "LovePlus/Character Unlit Face Overlay" &&
                    faceOverlay.GetTexture("_FaceDetailTex") != null &&
                    faceOverlay.GetTexture("_FaceDetailTex").name == "r_face_02" &&
                    ColorClose(
                        faceOverlay.color,
                        Color.white),
                    "Rinko face_col + face_02 two-texture material was not recovered");
                var faceBase = materials.FirstOrDefault(material =>
                    material.mainTexture != null &&
                    material.mainTexture.name == "Textures__r_face_01");
                Require(
                    faceBase != null &&
                    ColorClose(faceBase.color, faceOverlay.color),
                    "Rinko face base and brow overlay use different skin tints");
                var skin = materials.FirstOrDefault(material =>
                    material.mainTexture != null &&
                    material.mainTexture.name == "Textures__r_04_000_le");
                Require(
                    skin != null &&
                    ColorClose(
                        skin.color,
                        Color.white),
                    "Rinko lower skin did not preserve the original neutral material tint");
                var collarClosures = avatar.ActiveVisual
                    .GetComponentsInChildren<SkinnedMeshRenderer>(true)
                    .Where(renderer =>
                        renderer.name.StartsWith(
                            "body::mesh_1_", StringComparison.Ordinal) &&
                        renderer.GetComponentsInParent<Transform>(true)
                            .Any(parent =>
                                parent.name.StartsWith(
                                    "Fashion slot body",
                                    StringComparison.Ordinal)))
                    .ToArray();
                Require(
                    collarClosures.Length > 0 &&
                    collarClosures.All(renderer =>
                        renderer.sharedMesh != null &&
                        renderer.sharedMesh.triangles.Length == 56 * 3),
                    "Rinko k000 summer composite did not retain exactly the " +
                    "52-triangle front and 4-triangle back collar closures");

                Debug.Log(
                    "LOVEPLUS_CHARACTER_AVATAR_SMOKE_COMPLETE: " +
                    $"resource={RinkoSummerResource}, overrides={avatar.OverrideRoleCount}, " +
                    $"accessory={avatar.ActiveAccessoryPath}, " +
                    $"motion={presentation.CurrentMotionSelector}, " +
                    $"clip={presentation.CurrentBodyClipName}, " +
                    $"playbackBeforeSwap={playbackTime:0.000000}");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        public static void RunFromCommandLine()
        {
            Run();
            EditorApplication.Exit(0);
        }

        private static float MatrixDifference(Matrix4x4 left, Matrix4x4 right)
        {
            var maximum = 0f;
            for (var index = 0; index < 16; index++)
            {
                maximum = Math.Max(maximum, Math.Abs(left[index] - right[index]));
            }
            return maximum;
        }

        private static void RequireHairBindposesRebased(
            LovePlusCharacterAvatarController avatar,
            int expectedRendererCount,
            string label)
        {
            var baseSkin = avatar.ActiveVisual
                .GetComponentsInChildren<SkinnedMeshRenderer>(true)
                .First(value =>
                    value.transform.parent == null ||
                    !value.transform.parent.name.StartsWith(
                        "Fashion slot ",
                        StringComparison.Ordinal));
            var baseBindposes = baseSkin.bones
                .Select((bone, index) => new
                {
                    bone.name,
                    Bindpose = baseSkin.sharedMesh.bindposes[index],
                })
                .ToDictionary(value => value.name, value => value.Bindpose);
            var hairSkins = avatar.ActiveVisual
                .GetComponentsInChildren<SkinnedMeshRenderer>(true)
                .Where(value =>
                    value.gameObject.activeInHierarchy &&
                    value.transform.parent != null &&
                    value.transform.parent.name.StartsWith(
                        "Fashion slot hair",
                        StringComparison.Ordinal))
                .ToArray();
            Require(
                hairSkins.Length == expectedRendererCount &&
                hairSkins.All(value =>
                    value.bones.Select((bone, index) =>
                        MatrixDifference(
                            value.sharedMesh.bindposes[index],
                            baseBindposes[bone.name] *
                            baseSkin.transform.worldToLocalMatrix *
                            value.transform.localToWorldMatrix))
                        .Max() < 0.00001f),
                $"Manaka {label} retained donor bindposes instead of " +
                "rebasing them onto the persistent skeleton");
        }

        private static void Require(bool condition, string message)
        {
            if (!condition)
            {
                throw new InvalidOperationException(message);
            }
        }

        private static bool ColorClose(Color left, Color right) =>
            Mathf.Abs(left.r - right.r) < 0.005f &&
            Mathf.Abs(left.g - right.g) < 0.005f &&
            Mathf.Abs(left.b - right.b) < 0.005f &&
            Mathf.Abs(left.a - right.a) < 0.005f;
    }
}
