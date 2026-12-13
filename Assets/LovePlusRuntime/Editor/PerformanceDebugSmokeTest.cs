using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using GLTFast;
using LovePlus.Content;
using LovePlus.Demo;
using LovePlus.Models;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class PerformanceDebugSmokeTest
    {
        [MenuItem("LovePlus/Verify Performance Debugger M7")]
        public static async void RunFromMenu()
        {
            await RunAll();
            EditorUtility.DisplayDialog("LovePlus", "Performance Debugger M7 passed.", "OK");
        }

        public static void RunFromCommandLine()
        {
            RunFromCommandLineAsync();
        }

        private static async void RunFromCommandLineAsync()
        {
            try
            {
                await RunAll();
                Debug.Log("LOVEPLUS_PERFORMANCE_DEBUGGER_M7_OK");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        private static async Task RunAll()
        {
            var repository = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var contentRoot = Path.Combine(repository, "build", "LovePlusContentM7", "v1");
            var scan = LovePlusExternalContentScanner.Scan(contentRoot, true);
            Require(scan.Status == LovePlusContentScanStatus.Available, "M7 content scan");
            var performancePackage = scan.FindPackage("performance-debug");
            Require(scan.Packages.Count == 15 &&
                    scan.AvailableFileCount == scan.Files.Count &&
                    performancePackage != null &&
                    performancePackage.Files.Count == 7,
                "M7 package/file closure");
            Require(LovePlusPerformanceLibrary.TryCreate(scan, out var library, out var error),
                "performance library: " + error);
            Require(
                LovePlusModelDebugLibrary.TryCreate(
                    scan,
                    out var baselineModels,
                    out error),
                "legacy baseline model library: " + error);
            Require(
                baselineModels.Assets.Count == 3 &&
                baselineModels.Document.previewable_count == 3 &&
                baselineModels.Assets.All(asset => asset.IsAvailable),
                "legacy baseline model inventory");
            foreach (var asset in baselineModels.Assets)
            {
                var bytes = asset.ReadModelBytes();
                Require(
                    bytes.Length == asset.ModelFile.ActualSize &&
                    bytes.Length > 12 &&
                    bytes[0] == (byte)'g' &&
                    bytes[1] == (byte)'l' &&
                    bytes[2] == (byte)'T' &&
                    bytes[3] == (byte)'F',
                    asset.Entry.id + " legacy direct GLB payload");
            }
            Require(library.Characters.Count == 3, "three performance characters");
            Require(library.Presentation.motion_selector_count == 1370, "1370 motion selectors");
            Require(library.Presentation.face_presets.Length == 64, "64 face presets");
            Require(library.Fashion.selector_count == 996, "996 fashion selectors");

            foreach (var character in library.Characters)
            {
                var baseline = library.VariantsFor(character.id).Single(value => value.selector < 0);
                await VerifyBaseline(library, character, baseline);
            }
        }

        private static async Task VerifyBaseline(
            LovePlusPerformanceLibrary library,
            LovePlusPerformanceCharacterEntry character,
            LovePlusPerformanceVisualVariantEntry variant)
        {
            var parent = new GameObject("M7 Smoke Parent " + character.id);
            LovePlusLoadedPerformanceModel model = null;
            try
            {
                model = await LovePlusLoadedPerformanceModel.LoadAsync(
                    library.CreateAsset(character.id, variant.id),
                    library.Presentation,
                    parent.transform,
                    9,
                    false,
                    CancellationToken.None,
                    new UninterruptedDeferAgent());
                Require(model.AnimationClips.Length == character.animation_count,
                    character.id + " animation count");
                Require(model.AnimationClips.All(value =>
                        value != null && value.legacy && !value.empty),
                    character.id + " populated legacy clips");
                Require(model.Presentation.MotionCharacterAxis == character.character_axis,
                    character.id + " presentation axis");
                VerifyOriginalFaceMaterial(model, character.id);
                VerifyOriginalHairMaterial(model, character.id);

                foreach (var selector in character.opening_motion_selectors)
                {
                    Require(library.Presentation.TryGetMotionTarget(
                            (uint)selector, character.character_axis, 0, out var target),
                        character.id + " selector " + selector + " target");
                    foreach (var phaseIndex in target.portable_distinct_phase_sequence)
                    {
                        var phase = target.phase_groups[phaseIndex - 1];
                        Require(model.HasClip(phase.primary),
                            character.id + " selector " + selector + " primary " + phase.primary);
                        Require(phase.auxiliaries.All(model.HasClip),
                            character.id + " selector " + selector + " auxiliaries");
                    }
                    var missingBefore = model.Presentation.MissingMotionClipCount;
                    model.Presentation.RequestMotion((uint)selector, false);
                    Require(model.Presentation.CurrentMotionSelector == selector,
                        character.id + " selector " + selector + " applied");
                    Require(model.Presentation.MissingMotionClipCount == missingBefore,
                        character.id + " selector " + selector + " no missing clip");
                }

                if (character.id == "nene")
                {
                    VerifyLegacyFaceOverlay(
                        model,
                        (uint)character.opening_motion_selectors[0]);
                }
                foreach (var preset in library.Presentation.face_presets)
                {
                    var missingBefore = model.Presentation.MissingFaceClipCount;
                    model.Presentation.RequestFace(preset.selector, false);
                    Require(model.Presentation.CurrentFaceSelector == preset.selector,
                        character.id + " face " + preset.selector + " applied");
                    Require(model.Presentation.MissingFaceClipCount == missingBefore,
                        character.id + " face " + preset.selector + " no missing clip");
                }
                for (var mouth = 0; mouth <= 5; mouth++)
                {
                    model.Presentation.SetMouthOpenType(mouth);
                    Require(model.Presentation.MouthOpenType == mouth,
                        character.id + " mouth " + mouth);
                }

                model.Presentation.SetPlaybackSpeed(2.25f);
                Require(Math.Abs(model.Presentation.PlaybackSpeed - 2.25f) < 0.001f,
                    character.id + " playback speed");
                model.Presentation.SetPlaybackPaused(true);
                Require(model.Presentation.PlaybackPaused, character.id + " pause");
                model.Presentation.SetPlaybackPaused(false);
                model.Presentation.SetDebugLoopMotion(true);
                Require(model.Presentation.DebugLoopMotion, character.id + " loop");
                var poseBones = model.Container.GetComponentsInChildren<Transform>(true)
                    .Where(value => value.name.StartsWith("bone_", StringComparison.Ordinal))
                    .ToArray();
                var positionsBeforeSeek = poseBones.Select(value => value.localPosition).ToArray();
                var rotationsBeforeSeek = poseBones.Select(value => value.localRotation).ToArray();
                model.Presentation.SeekBodyNormalized(0.4f);
                Require(Math.Abs(model.Presentation.CurrentBodyNormalizedTime - 0.4f) < 0.02f,
                    character.id + " seek");
                Require(Enumerable.Range(0, poseBones.Length).Any(index =>
                        Vector3.Distance(positionsBeforeSeek[index], poseBones[index].localPosition) > 0.0001f ||
                        Quaternion.Angle(rotationsBeforeSeek[index], poseBones[index].localRotation) > 0.01f),
                    character.id + " seek changes skeleton pose");

                if (character.opening_motion_selectors.Length >= 2)
                {
                    var first = (uint)character.opening_motion_selectors[0];
                    var second = (uint)character.opening_motion_selectors[1];
                    model.Presentation.SetDebugLoopMotion(false);
                    model.Presentation.RequestMotion(first, false);
                    model.Presentation.RequestMotion(second, true);
                    Require(model.Presentation.HasQueuedMotion &&
                            model.Presentation.QueuedMotionSelector == second,
                        character.id + " queued motion");
                    model.Presentation.SeekBodyNormalized(1f);
                    typeof(LovePlusCharacterPresentationController)
                        .GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic)
                        ?.Invoke(model.Presentation, null);
                    Require(!model.Presentation.HasQueuedMotion &&
                            model.Presentation.CurrentMotionSelector == second,
                        character.id + " queue applied after hold");
                }

                var unavailable = library.Presentation.motion_selectors
                    .Select(value => value.selector)
                    .First(selector =>
                    {
                        if (!library.Presentation.TryGetMotionTarget(
                                selector, character.character_axis, 0, out var target) ||
                            target.portable_distinct_phase_sequence.Length == 0)
                        {
                            return false;
                        }
                        var firstPhase = target.phase_groups[
                            target.portable_distinct_phase_sequence[0] - 1];
                        return !model.HasClip(firstPhase.primary);
                    });
                var missingMotionBefore = model.Presentation.MissingMotionClipCount;
                model.Presentation.RequestMotion(unavailable, false);
                Require(model.Presentation.MissingMotionClipCount == missingMotionBefore + 1,
                    character.id + " resolved-not-imported counter");
            }
            finally
            {
                model?.Dispose();
                UnityEngine.Object.DestroyImmediate(parent);
            }
        }

        private static void VerifyOriginalFaceMaterial(
            LovePlusLoadedPerformanceModel model,
            string characterId)
        {
            var prefix = LovePlusDemoBootstrap.OriginalCharacterPrefix(characterId);
            var expectedMaskName = prefix == 'n'
                ? $"Textures__{prefix}_face_col_2"
                : $"Textures__{prefix}_face_col";
            var faceMaterial = model.Container
                .GetComponentsInChildren<Renderer>(true)
                .SelectMany(value => value.sharedMaterials)
                .Where(value => value != null)
                .Distinct()
                .SingleOrDefault(value =>
                    value.shader.name == "LovePlus/Character Unlit Face Overlay");
            Require(
                faceMaterial != null,
                characterId + " external face overlay material");
            Require(
                faceMaterial.mainTexture != null &&
                faceMaterial.mainTexture.name == expectedMaskName,
                characterId + " external face_col mask");
            Require(
                faceMaterial.GetTexture("_FaceDetailTex") != null &&
                faceMaterial.GetTexture("_FaceDetailTex") != Texture2D.whiteTexture,
                characterId + " external face_02 detail");
            var baseFaceMaterial = model.Container
                .GetComponentsInChildren<Renderer>(true)
                .SelectMany(value => value.sharedMaterials)
                .Where(value => value != null)
                .Distinct()
                .FirstOrDefault(value =>
                    value.mainTexture != null &&
                    value.mainTexture.name ==
                    $"Textures__{prefix}_face_01");
            Require(
                baseFaceMaterial != null &&
                baseFaceMaterial.HasProperty("_FragmentPrimary") &&
                ColorClose(
                    baseFaceMaterial.GetColor("_FragmentPrimary"),
                    faceMaterial.GetColor("_FaceFragmentPrimary")),
                characterId +
                " external face_01 and material-3 scalp use different " +
                "fragment-primary skin inputs");
            Require(
                ColorClose(
                    faceMaterial.GetColor("_FaceConstant1"),
                    Color.black) &&
                ColorClose(
                    faceMaterial.GetColor("_FaceFragmentSecondary"),
                    Color.clear),
                characterId + " external face TEV inputs");
        }

        private static void VerifyOriginalHairMaterial(
            LovePlusLoadedPerformanceModel model,
            string characterId)
        {
            var expected = characterId switch
            {
                "manaka" => (
                    Base: "Textures__m_00_000_ha1",
                    Auxiliary: "Textures__m_00_000_ha2",
                    Specular: "Textures__m_00_000_spe",
                    Color: (Color)new Color32(38, 38, 41, 255),
                    StateColorBaseScale: 1f),
                "rinko" => (
                    Base: "Textures__r_00_200_ha1",
                    Auxiliary: string.Empty,
                    Specular: "Textures__r_00_200_spe",
                    Color: (Color)new Color32(38, 38, 51, 255),
                    StateColorBaseScale: 0f),
                "nene" => (
                    Base: "Textures__nene_hairA4_alb",
                    Auxiliary: string.Empty,
                    Specular: "Textures__nene_hairA_sp",
                    Color: (Color)new Color32(76, 51, 43, 255),
                    StateColorBaseScale: 1f),
                _ => throw new ArgumentOutOfRangeException(nameof(characterId))
            };
            var materials = model.Container
                .GetComponentsInChildren<Renderer>(true)
                .SelectMany(value => value.sharedMaterials)
                .Where(value => value != null)
                .Distinct()
                .ToArray();
            var hair = materials.SingleOrDefault(value =>
                value.mainTexture != null &&
                value.mainTexture.name == expected.Base);
            Require(
                hair != null &&
                hair.shader.name == "LovePlus/Character Unlit Hair" &&
                hair.GetTexture("_HairSpecTex") != null &&
                hair.GetTexture("_HairSpecTex").name == expected.Specular &&
                ColorClose(hair.GetColor("_HairColor"), expected.Color) &&
                ColorClose(
                    hair.GetColor("_HairFragmentPrimary"),
                    Color.white) &&
                ColorClose(
                    hair.GetColor("_HairFragmentSecondary"),
                    Color.clear) &&
                Mathf.Abs(
                    hair.GetFloat("_HairStateColorBaseScale") -
                    expected.StateColorBaseScale) < 0.005f,
                characterId +
                " external initial hair did not restore the decoded " +
                "ha1/constant1/primary + spe/secondary inputs");

            if (!string.IsNullOrEmpty(expected.Auxiliary))
            {
                var auxiliary = materials.SingleOrDefault(value =>
                    value.mainTexture != null &&
                    value.mainTexture.name == expected.Auxiliary);
                Require(
                    auxiliary != null &&
                    auxiliary.shader.name != "LovePlus/Character Unlit Hair",
                    characterId +
                    " colored hair ornament/tie ha2 was incorrectly recolored");
            }
            if (characterId == "rinko")
            {
                var backHead = materials.SingleOrDefault(value =>
                    value.mainTexture != null &&
                    value.mainTexture.name == "Textures__r_backhead");
                Require(
                    backHead != null &&
                    backHead.shader.name == "LovePlus/Character Unlit Hair" &&
                    backHead.GetTexture("_HairSpecTex") != null &&
                    backHead.GetTexture("_HairSpecTex").name ==
                    "Textures__r_backhead_spe" &&
                    ColorClose(
                        backHead.GetColor("_HairColor"),
                        expected.Color),
                    "Rinko base back-head material lost its original hair " +
                    "color/specular program");
            }
        }

        private static bool ColorClose(Color left, Color right) =>
            Mathf.Abs(left.r - right.r) < 0.005f &&
            Mathf.Abs(left.g - right.g) < 0.005f &&
            Mathf.Abs(left.b - right.b) < 0.005f &&
            Mathf.Abs(left.a - right.a) < 0.005f;

        private static void VerifyLegacyFaceOverlay(
            LovePlusLoadedPerformanceModel model,
            uint motionSelector)
        {
            const string eyeClipName = "n__eye__n_eye_00";
            const string closedEyeClipName = "n__eye__n_eye_02";
            var animation = model.Container.GetComponentInChildren<Animation>(true);
            Require(animation != null, "nene legacy animation component");
            var eyeClips = model.AnimationClips
                .Where(value => value.name == eyeClipName || value.name == closedEyeClipName)
                .ToArray();
            Require(eyeClips.Length == 2, "nene open and closed eye clips");
            var paths = eyeClips
                .SelectMany(UnityEditor.AnimationUtility.GetCurveBindings)
                .Where(value => value.type == typeof(Transform))
                .Select(value => value.path)
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            var transforms = paths.Select(animation.transform.Find).ToArray();
            Require(transforms.All(value => value != null), "nene face binding paths");

            model.Presentation.RequestMotion(motionSelector, false);
            model.Presentation.RequestFace(0, false);
            model.Presentation.SeekBodyNormalized(1f);
            var openPositions = transforms.Select(value => value.localPosition).ToArray();
            var openRotations = transforms.Select(value => value.localRotation).ToArray();
            var openScales = transforms.Select(value => value.localScale).ToArray();
            var controllerType = typeof(LovePlusCharacterPresentationController);
            var applyEyeClosedWeight = controllerType.GetMethod(
                "ApplyEyeClosedWeight",
                BindingFlags.Instance | BindingFlags.NonPublic);
            var sampleLegacyAnimation = controllerType.GetMethod(
                "SampleLegacyAnimation",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Require(applyEyeClosedWeight != null && sampleLegacyAnimation != null,
                "nene legacy blink test hooks");

            applyEyeClosedWeight.Invoke(model.Presentation, new object[] { 1f });
            sampleLegacyAnimation.Invoke(model.Presentation, null);
            Require(Enumerable.Range(0, transforms.Length).Any(index =>
                    Vector3.Distance(openPositions[index], transforms[index].localPosition) > 0.0001f ||
                    Quaternion.Angle(openRotations[index], transforms[index].localRotation) > 0.01f ||
                    Vector3.Distance(openScales[index], transforms[index].localScale) > 0.0001f),
                "nene closed eye changes the open pose");

            applyEyeClosedWeight.Invoke(model.Presentation, new object[] { 0f });
            sampleLegacyAnimation.Invoke(model.Presentation, null);
            Require(Enumerable.Range(0, transforms.Length).All(index =>
                    Vector3.Distance(openPositions[index], transforms[index].localPosition) < 0.0001f &&
                    Quaternion.Angle(openRotations[index], transforms[index].localRotation) < 0.01f &&
                    Vector3.Distance(openScales[index], transforms[index].localScale) < 0.0001f),
                "nene blink returns every eye channel to the open pose");
            model.Presentation.RequestMotion(motionSelector, false);
        }

        private static void Require(bool condition, string label)
        {
            if (!condition)
            {
                throw new InvalidOperationException(
                    "Performance Debugger M7 smoke failed: " + label);
            }
        }
    }
}
