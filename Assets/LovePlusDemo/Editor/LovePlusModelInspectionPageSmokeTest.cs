using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusModelInspectionPageSmokeTest
    {
        private const string ScenePath =
            "Assets/LovePlusDemo/Scenes/LovePlusDemo.unity";
        private static int stage;
        private static int matrixIndex;
        private static double nextActionTime;
        private static bool stopping;
        private static string failure;
        private static readonly RuntimeMatrixCase[] RuntimeMatrix =
        {
            new RuntimeMatrixCase(
                "manaka-snapshot", 0, -1, null, false),
            new RuntimeMatrixCase(
                "manaka-spring", 0, 0,
                "manaka_selector_106_animated", false),
            new RuntimeMatrixCase(
                "manaka-summer", 0, 1,
                "manaka_complete_animated", false),
            new RuntimeMatrixCase(
                "manaka-autumn", 0, 2,
                "manaka_selector_077_animated", false),
            new RuntimeMatrixCase(
                "manaka-winter", 0, 3,
                "manaka_selector_077_animated", false),
            new RuntimeMatrixCase(
                "rinko-snapshot", 1, -1, null, false),
            new RuntimeMatrixCase(
                "rinko-spring", 1, 0,
                "rinko_selector_161_animated", true),
            new RuntimeMatrixCase(
                "rinko-summer", 1, 1,
                "rinko_k000_summer_animated", false),
            new RuntimeMatrixCase(
                "rinko-autumn", 1, 2,
                "rinko_selector_161_animated", true),
            new RuntimeMatrixCase(
                "rinko-winter", 1, 3,
                "rinko_selector_161_animated", true),
            new RuntimeMatrixCase(
                "nene-snapshot", 2, -1, null, false),
            new RuntimeMatrixCase(
                "nene-spring", 2, 0,
                "nene_a000_dixies_animated", true),
            new RuntimeMatrixCase(
                "nene-summer", 2, 1,
                "nene_a000_dixies_animated", true),
            new RuntimeMatrixCase(
                "nene-autumn", 2, 2,
                "nene_a000_dixies_animated", false),
            new RuntimeMatrixCase(
                "nene-winter", 2, 3,
                "nene_a000_dixies_animated", true),
        };

        private sealed class RuntimeMatrixCase
        {
            public RuntimeMatrixCase(
                string id,
                int girl,
                int season,
                string fashionResourceSuffix,
                bool accessoryVisible)
            {
                Id = id;
                Girl = girl;
                Season = season;
                FashionResourceSuffix = fashionResourceSuffix;
                AccessoryVisible = accessoryVisible;
            }

            public string Id { get; }
            public int Girl { get; }
            public int Season { get; }
            public string FashionResourceSuffix { get; }
            public bool AccessoryVisible { get; }
        }

        public static void Run()
        {
            EditorSceneManager.OpenScene(ScenePath);
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions =
                EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.isPlaying = true;
        }

        public static void RunFromCommandLine()
        {
            Run();
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                stage = 0;
                stopping = false;
                failure = null;
                nextActionTime = EditorApplication.timeSinceStartup + 1.5;
                EditorApplication.update += Tick;
            }
            else if (state == PlayModeStateChange.EnteredEditMode && stopping)
            {
                EditorApplication.playModeStateChanged -= OnPlayModeChanged;
                if (failure != null)
                {
                    Debug.LogError(
                        $"LOVEPLUS_MODEL_INSPECTION_SMOKE_FAILED: {failure}");
                    EditorApplication.Exit(1);
                    return;
                }
                Debug.Log("LOVEPLUS_MODEL_INSPECTION_SMOKE_COMPLETE");
                EditorApplication.Exit(0);
            }
        }

        private static void Tick()
        {
            if (EditorApplication.timeSinceStartup < nextActionTime)
            {
                return;
            }

            try
            {
                switch (stage)
                {
                    case 0:
                        RequireButton("Touch Anywhere").onClick.Invoke();
                        Advance(0.3);
                        return;
                    case 1:
                        RequireButton("Button", "模型测试").onClick.Invoke();
                        Advance(0.8);
                        return;
                    case 2:
                        ValidateManakaAndControls();
                        Advance(0.3);
                        return;
                    case 3:
                        BeginRinkoValidation();
                        Advance(1.0);
                        return;
                    case 4:
                        ValidateRinkoSummerAndBeginWinter();
                        Advance(1.0);
                        return;
                    case 5:
                        ValidateRinkoWinterAndContinue();
                        Advance(0.3);
                        return;
                    case 6:
                        ValidateNeneAndBeginMatrix();
                        Advance(1.0);
                        return;
                    case 7:
                        ValidateRuntimeMatrixCase();
                        return;
                }
            }
            catch (Exception exception)
            {
                failure = exception.ToString();
                Finish();
            }
        }

        private static void ValidateManakaAndControls()
        {
            var page = UnityEngine.Object.FindObjectOfType<
                LovePlusModelInspectionPage>();
            var avatar = UnityEngine.Object.FindObjectOfType<
                LovePlusCharacterAvatarController>();
            var presentation = UnityEngine.Object.FindObjectOfType<
                LovePlusCharacterPresentationController>();
            var camera = UnityEngine.Object.FindObjectOfType<Camera>();
            Require(page != null && page.IsVisible,
                "Model inspection page is not visible.");
            Require(page.SelectedGirl == 0,
                $"Expected Manaka, got story girl {page.SelectedGirl}.");
            Require(
                avatar != null &&
                avatar.ActiveResourcePath.EndsWith(
                    "manaka_opening_presentation_animated",
                    StringComparison.Ordinal),
                $"Unexpected Manaka resource: {avatar?.ActiveResourcePath}");
            Require(
                avatar.ActiveFashionResourcePath == null &&
                avatar.OverrideRoleCount == 0 &&
                avatar.ActiveAccessoryPath == null,
                "Model inspection opened with a scenario fashion override.");
            Require(
                page.AppearanceSummary.Contains("m_00_000") &&
                page.AppearanceSummary.Contains("RGB 38/38/41") &&
                page.AppearanceSummary.Contains("无剧情覆盖"),
                $"Manaka initial fashion summary is wrong: {page.AppearanceSummary}");
            Require(
                !page.IsSelectionMenuVisible,
                "Character/season selectors should be hidden by default.");
            RequireButton("Selection Menu").onClick.Invoke();
            Require(
                page.IsSelectionMenuVisible,
                "Character/season selector menu did not open.");
            for (var index = 0; index < 7; index++)
            {
                RequireButton($"Appearance Mode {index}");
            }
            ValidateOriginalInitialMaterials(
                avatar,
                "Textures__m_00_000_ha1",
                "Textures__m_00_000_spe",
                new Color32(38, 38, 41, 255),
                1f,
                Color.clear,
                Color.white,
                "Textures__m_face_col",
                "m_face_02",
                new[]
                {
                    "Textures__m_face_01",
                    "Textures__m_face_col",
                    "Textures__m_hand",
                    "Textures__m_01_000_ne",
                    "Textures__m_04_000_wa",
                    "Textures__m_04_000_le",
                    "Textures__m_04_000_fo",
                });
            Require(camera != null && camera.orthographic,
                "Model inspection camera is not orthographic.");
            ValidateInspectionCameraViewport(camera);
            Require(presentation != null && presentation.PlaybackPaused,
                "Model inspection did not freeze the initialization pose.");

            var wholeBodySize = camera.orthographicSize;
            RequireButton("Face Focus").onClick.Invoke();
            Require(page.IsFaceFocus, "Face focus did not activate.");
            Require(
                camera.orthographicSize < wholeBodySize,
                "Face focus did not move to a tighter camera frame.");
            page.RotateByScreenDelta(120f);
            Require(
                Mathf.Abs(page.YawDegrees) > 1f,
                "Horizontal drag did not rotate the character.");
            var faceSize = camera.orthographicSize;
            page.ZoomByFactor(0.8f);
            Require(
                page.ZoomMultiplier < 1f &&
                camera.orthographicSize < faceSize,
                "Zoom-in did not reduce the camera frame.");
            RequireButton("Reset View").onClick.Invoke();
            Require(
                Mathf.Abs(page.YawDegrees) < 0.01f &&
                Mathf.Abs(page.ZoomMultiplier - 1f) < 0.01f,
                "Reset did not restore rotation and zoom.");
            RequireButton("Whole Body").onClick.Invoke();
            Require(!page.IsFaceFocus, "Whole-body view did not activate.");

            RequireButton("Appearance Mode 2").onClick.Invoke();
            Require(
                page.SelectedSeason == 1 &&
                page.AppearanceSummary.Contains("夏季 t000/object1") &&
                page.AppearanceSummary.Contains("cloth 78"),
                $"Manaka summer fashion mapping is wrong: {page.AppearanceSummary}");
            RequireButton("Appearance Mode 0").onClick.Invoke();
            Require(
                page.SelectedSeason == -1 &&
                page.AppearanceSummary.Contains("原版画面对照基础"),
                "Visual-baseline mode did not restore after Manaka summer.");
            RequireButton("Appearance Mode 5").onClick.Invoke();
            Require(
                page.SelectedSeason == 4 &&
                page.AppearanceSummary.Contains(
                    "fashionSetHairType(6)") &&
                page.AppearanceSummary.Contains("selector 6") &&
                page.AppearanceSummary.Contains("m_00_013"),
                "Manaka explicit hair command mode is not traceable.");
            RequireButton("Appearance Mode 6").onClick.Invoke();
            Require(
                page.SelectedSeason == 5 &&
                page.AppearanceSummary.Contains("非首帧结论") &&
                page.AppearanceSummary.Contains("body 78") &&
                page.AppearanceSummary.Contains("leg 660") &&
                page.AppearanceSummary.Contains("hair 0") &&
                page.AppearanceSummary.Contains("m_00_007") &&
                page.AppearanceSummary.Contains("m_00_004") &&
                page.AppearanceSummary.Contains("Package 00243") &&
                page.AppearanceSummary.Contains(
                    "共享 draw 保留，重复 association=0") &&
                page.AppearanceSummary.Contains("RGB 38/38/41"),
                "Manaka native descriptor fallback mode is not traceable: " +
                page.AppearanceSummary);
            RequireButton("Appearance Mode 0").onClick.Invoke();
            RequireButton("Girl 1").onClick.Invoke();
            RequireButton("Selection Done").onClick.Invoke();
            Require(
                !page.IsSelectionMenuVisible,
                "Character/season selector menu did not close.");
        }

        private static void BeginRinkoValidation()
        {
            var page = UnityEngine.Object.FindObjectOfType<
                LovePlusModelInspectionPage>();
            var avatar = UnityEngine.Object.FindObjectOfType<
                LovePlusCharacterAvatarController>();
            Require(page != null && page.SelectedGirl == 1,
                "Rinko selection did not persist.");
            Require(
                avatar.ActiveResourcePath.EndsWith(
                    "rinko_opening_presentation_animated",
                    StringComparison.Ordinal),
                $"Unexpected Rinko resource: {avatar.ActiveResourcePath}");
            Require(
                avatar.ActiveFashionResourcePath == null &&
                avatar.OverrideRoleCount == 0,
                "Rinko inspection inherited a fashion override.");
            Require(
                page.AppearanceSummary.Contains("r_00_200") &&
                page.AppearanceSummary.Contains("RGB 38/38/51") &&
                page.AppearanceSummary.Contains("原版画面对照基础") &&
                page.AppearanceSummary.Contains("晒黑 0") &&
                page.AppearanceSummary.Contains("无剧情覆盖"),
                $"Rinko initial fashion summary is wrong: {page.AppearanceSummary}");
            RequireButton("Selection Menu").onClick.Invoke();
            RequireButton("Appearance Mode 2").onClick.Invoke();
            Require(
                page.SelectedSeason == 1 &&
                page.AppearanceSummary.Contains("夏季 k000/object1") &&
                page.AppearanceSummary.Contains("cloth 161") &&
                page.AppearanceSummary.Contains("MP3 2") &&
                page.AppearanceSummary.Contains("原始 IR 重放"),
                $"Rinko summer fashion mapping is wrong: {page.AppearanceSummary}");
            RequireButton("Fashion Trace");
            Require(
                page.FashionTraceCommandCount == 6 &&
                page.FashionTraceSummary.Contains(
                    "0x052e fashionSetCloth(161,1)") &&
                page.FashionTraceSummary.Contains(
                    "0x0544 fashionSetMP3Equip(2)") &&
                page.FashionTraceSummary.Contains("pending=1") &&
                page.FashionTraceSummary.Contains("committed=1"),
                $"k000/object1 Fashion trace is incomplete: " +
                page.FashionTraceSummary);
            RequireButton("Fashion Trace").onClick.Invoke();
            Require(
                page.IsFashionTraceVisible &&
                !page.IsSelectionMenuVisible,
                "Fashion trace panel did not replace the selection menu.");
            RequireButton("Close Fashion Trace").onClick.Invoke();
            Require(!page.IsFashionTraceVisible,
                "Fashion trace panel did not close.");
            RequireButton("Selection Menu").onClick.Invoke();
        }

        private static void ValidateRinkoSummerAndBeginWinter()
        {
            var page = UnityEngine.Object.FindObjectOfType<
                LovePlusModelInspectionPage>();
            var avatar = UnityEngine.Object.FindObjectOfType<
                LovePlusCharacterAvatarController>();
            Require(
                avatar != null &&
                avatar.ActiveFashionResourcePath.EndsWith(
                    "rinko_k000_summer_animated",
                    StringComparison.Ordinal) &&
                avatar.OverrideRoleCount == 3 &&
                avatar.ActiveAccessoryPath == null,
                "Rinko summer did not apply the verified short-sleeve " +
                $"body/lower/neck donor: {avatar?.ActiveFashionResourcePath}");
            RequireRinkoBaseLegsVisible(avatar, "summer");
            RequireButton("Appearance Mode 4").onClick.Invoke();
            Require(
                page.SelectedSeason == 3 &&
                page.AppearanceSummary.Contains("冬季 k000/object3") &&
                page.AppearanceSummary.Contains("cloth 160") &&
                page.AppearanceSummary.Contains("MP3 2"),
                $"Rinko winter fashion mapping is wrong: {page.AppearanceSummary}");
        }

        private static void ValidateRinkoWinterAndContinue()
        {
            var avatar = UnityEngine.Object.FindObjectOfType<
                LovePlusCharacterAvatarController>();
            Require(
                avatar != null &&
                avatar.ActiveFashionResourcePath.EndsWith(
                    "rinko_selector_161_animated",
                    StringComparison.Ordinal) &&
                avatar.OverrideRoleCount == 2,
                "Rinko winter did not apply the verified long-sleeve " +
                $"body/lower donor: {avatar?.ActiveFashionResourcePath}");
            RequireRinkoBaseLegsVisible(avatar, "winter");
            RequireButton("Appearance Mode 0").onClick.Invoke();
            ValidateOriginalInitialMaterials(
                avatar,
                "Textures__r_00_200_ha1",
                "Textures__r_00_200_spe",
                new Color32(38, 38, 51, 255),
                0f,
                Color.clear,
                Color.white,
                "Textures__r_face_col",
                "r_face_02",
                new[]
                {
                    "Textures__r_face_01",
                    "Textures__r_face_col",
                    "Textures__r_hand",
                    "Textures__r_01_000_ne",
                    "Textures__r_04_000_wa",
                    "Textures__r_04_000_le",
                    "Textures__r_04_000_fo",
                });
            RequireButton("Girl 2").onClick.Invoke();
            RequireButton("Selection Done").onClick.Invoke();
        }

        private static void ValidateNeneAndBeginMatrix()
        {
            var page = UnityEngine.Object.FindObjectOfType<
                LovePlusModelInspectionPage>();
            var avatar = UnityEngine.Object.FindObjectOfType<
                LovePlusCharacterAvatarController>();
            Require(page != null && page.SelectedGirl == 2,
                "Nene selection did not persist.");
            Require(
                avatar.ActiveResourcePath.EndsWith(
                    "nene_opening_presentation_animated",
                    StringComparison.Ordinal),
                $"Unexpected Nene resource: {avatar.ActiveResourcePath}");
            Require(
                page.AppearanceSummary.Contains("n_00_100") &&
                page.AppearanceSummary.Contains("RGB 76/51/43") &&
                page.AppearanceSummary.Contains("无剧情覆盖"),
                $"Nene initial fashion summary is wrong: {page.AppearanceSummary}");
            RequireButton("Selection Menu").onClick.Invoke();
            RequireButton("Appearance Mode 2").onClick.Invoke();
            Require(
                page.SelectedSeason == 1 &&
                page.AppearanceSummary.Contains("夏季 a000/object1") &&
                page.AppearanceSummary.Contains("cloth 252") &&
                page.AppearanceSummary.Contains("item 8") &&
                page.AppearanceSummary.Contains("原始 IR 重放") &&
                page.FashionTraceCommandCount == 3 &&
                page.FashionTraceSummary.Contains(
                    "0x04b6 fashionSetCloth(252,2)") &&
                page.FashionTraceSummary.Contains(
                    "0x04d2 fashionAddItem(8,2)") &&
                page.FashionTraceSummary.Contains("items=8"),
                $"a000/object1 Fashion trace is wrong: " +
                page.FashionTraceSummary);
            RequireButton("Appearance Mode 3").onClick.Invoke();
            Require(
                page.SelectedSeason == 2 &&
                page.AppearanceSummary.Contains("秋季 a000/object2") &&
                page.AppearanceSummary.Contains("cloth 252") &&
                !page.AppearanceSummary.Contains("item 8"),
                $"Nene autumn fashion mapping is wrong: {page.AppearanceSummary}");
            RequireButton("Appearance Mode 1").onClick.Invoke();
            Require(
                page.SelectedSeason == 0 &&
                page.AppearanceSummary.Contains("春季 a000/object0") &&
                page.AppearanceSummary.Contains("item 8"),
                $"Nene spring fashion mapping is wrong: {page.AppearanceSummary}");
            RequireButton("Appearance Mode 0").onClick.Invoke();
            RequireButton("Selection Done").onClick.Invoke();
            ValidateOriginalInitialMaterials(
                avatar,
                "Textures__nene_hairA4_alb",
                "Textures__nene_hairA_sp",
                new Color32(76, 51, 43, 255),
                1f,
                Color.clear,
                Color.white,
                "Textures__n_face_col_2",
                "n_face_02",
                new[]
                {
                    "Textures__n_face_01",
                    "Textures__n_face_col_2",
                    "Textures__n_hand",
                    "Textures__n_01_000_ne",
                    "Textures__n_04_000_wa",
                    "Textures__n_04_000_le",
                    "Textures__n_04_000_fo",
                });

            matrixIndex = 0;
            BeginRuntimeMatrixCase();
        }

        private static void BeginRuntimeMatrixCase()
        {
            var page = UnityEngine.Object.FindObjectOfType<
                LovePlusModelInspectionPage>();
            Require(page != null && page.IsVisible,
                "Model inspection page closed before runtime matrix validation.");
            var current = RuntimeMatrix[matrixIndex];
            page.SelectAppearanceMode(-1);
            page.SelectGirl(current.Girl);
            page.SelectAppearanceMode(current.Season);
        }

        private static void ValidateRuntimeMatrixCase()
        {
            var current = RuntimeMatrix[matrixIndex];
            var page = UnityEngine.Object.FindObjectOfType<
                LovePlusModelInspectionPage>();
            var avatar = UnityEngine.Object.FindObjectOfType<
                LovePlusCharacterAvatarController>();
            Require(
                page != null &&
                page.IsVisible &&
                page.SelectedGirl == current.Girl &&
                page.SelectedSeason == current.Season,
                $"{current.Id} did not become the active inspection state.");
            Require(avatar != null && avatar.ActiveVisual != null,
                $"{current.Id} has no active runtime visual.");
            if (current.Season < 0)
            {
                Require(
                    avatar.ActiveFashionResourcePath == null &&
                    avatar.ActiveAccessoryPath == null,
                    $"{current.Id} inherited a seasonal visual.");
            }
            else
            {
                Require(
                    avatar.ActiveFashionResourcePath != null &&
                    avatar.ActiveFashionResourcePath.EndsWith(
                        current.FashionResourceSuffix,
                        StringComparison.Ordinal),
                    $"{current.Id} loaded the wrong fashion resource: " +
                    avatar.ActiveFashionResourcePath);
                Require(
                    current.AccessoryVisible
                        ? avatar.ActiveAccessoryPath != null &&
                          avatar.ActiveAccessoryPath.EndsWith(
                              current.Girl == 1
                                  ? "rinko_mp3_neck005"
                                  : "nene_a000_dixies_cap",
                              StringComparison.Ordinal)
                        : avatar.ActiveAccessoryPath == null,
                    $"{current.Id} accessory visibility is wrong: " +
                    avatar.ActiveAccessoryPath);
            }
            ValidateVisibleRuntimeBody(avatar, current);
            ValidateRuntimeIdentityMaterials(avatar, current);

            matrixIndex++;
            if (matrixIndex < RuntimeMatrix.Length)
            {
                BeginRuntimeMatrixCase();
                nextActionTime = EditorApplication.timeSinceStartup + 1.0;
                return;
            }

            var presentation = UnityEngine.Object.FindObjectOfType<
                LovePlusCharacterPresentationController>();
            RequireButton("Back").onClick.Invoke();
            Require(!page.IsVisible, "Back did not close model inspection.");
            Require(
                presentation != null && !presentation.PlaybackPaused,
                "Leaving model inspection did not restore animation playback.");
            RequireButton("Button", "模型测试");
            Finish();
        }

        private static void ValidateVisibleRuntimeBody(
            LovePlusCharacterAvatarController avatar,
            RuntimeMatrixCase current)
        {
            var renderers = avatar.ActiveVisual
                .GetComponentsInChildren<Renderer>(true)
                .Where(renderer =>
                    renderer.enabled &&
                    renderer.gameObject.activeInHierarchy)
                .ToArray();
            Require(renderers.Length > 0,
                $"{current.Id} has no visible renderers.");
            var roles = renderers
                .Select(renderer =>
                    renderer.name.Split(new[] { "::" },
                        StringSplitOptions.None)[0])
                .ToHashSet(StringComparer.Ordinal);
            foreach (var role in new[] { "body", "hair", "face", "hands" })
            {
                Require(roles.Contains(role),
                    $"{current.Id} is missing visible role {role}.");
            }
            var hasCompleteLowerBody =
                roles.Contains("lower_body") ||
                Enumerable.Range(0, 7).All(index =>
                    roles.Contains($"lower_{index:00}"));
            Require(hasCompleteLowerBody,
                $"{current.Id} does not expose a complete lower-body closure: " +
                string.Join(",", roles.OrderBy(value => value)));

            var bounds = renderers[0].bounds;
            for (var index = 1; index < renderers.Length; index++)
            {
                bounds.Encapsulate(renderers[index].bounds);
            }
            Require(
                bounds.size.y > 1.5f &&
                bounds.size.y > bounds.size.x * 1.2f,
                $"{current.Id} runtime bounds are not full-body: {bounds}.");
        }

        private static void ValidateRuntimeIdentityMaterials(
            LovePlusCharacterAvatarController avatar,
            RuntimeMatrixCase current)
        {
            var prefixes = new[] { "m", "r", "n" };
            var prefix = prefixes[current.Girl];
            var hairTexture = new[]
            {
                "Textures__m_00_000_ha1",
                "Textures__r_00_200_ha1",
                "Textures__nene_hairA4_alb",
            }[current.Girl];
            var faceTexture = new[]
            {
                "Textures__m_face_col",
                "Textures__r_face_col",
                "Textures__n_face_col_2",
            }[current.Girl];
            var faceDetail = new[]
            {
                "m_face_02",
                "r_face_02",
                "n_face_02",
            }[current.Girl];
            var hairColor = new[]
            {
                new Color32(38, 38, 41, 255),
                new Color32(38, 38, 51, 255),
                new Color32(76, 51, 43, 255),
            }[current.Girl];
            var hairFragmentSecondary = new[]
            {
                Color.clear,
                Color.clear,
                Color.clear,
            }[current.Girl];
            var hairStateColorBaseScale = new[] { 1f, 0f, 1f }[
                current.Girl];
            var skinFragmentPrimary = Color.white;
            var materials = avatar.ActiveVisual
                .GetComponentsInChildren<Renderer>(true)
                .Where(renderer =>
                    renderer.enabled &&
                    renderer.gameObject.activeInHierarchy)
                .SelectMany(renderer => renderer.sharedMaterials)
                .Where(material => material != null)
                .Distinct()
                .ToArray();
            var hair = materials.SingleOrDefault(material =>
                material.mainTexture != null &&
                material.mainTexture.name == hairTexture);
            Require(
                hair != null &&
                hair.shader.name == "LovePlus/Character Unlit Hair" &&
                hair.mainTexture.filterMode == FilterMode.Point &&
                hair.mainTexture.wrapMode == TextureWrapMode.Repeat &&
                hair.GetTexture("_HairSpecTex") != null &&
                hair.GetTexture("_HairSpecTex").filterMode ==
                    FilterMode.Point &&
                hair.GetTexture("_HairSpecTex").wrapMode ==
                    TextureWrapMode.Repeat &&
                ColorClose(hair.GetColor("_HairColor"), hairColor) &&
                ColorClose(
                    hair.GetColor("_HairFragmentPrimary"),
                    Color.white) &&
                ColorClose(
                    hair.GetColor("_HairFragmentSecondary"),
                    hairFragmentSecondary),
                $"{current.Id} lost its original hair material state.");
            var face = materials.SingleOrDefault(material =>
                material.mainTexture != null &&
                material.mainTexture.name == faceTexture);
            Require(
                face != null &&
                face.shader.name ==
                "LovePlus/Character Unlit Face Overlay" &&
                face.GetTexture("_FaceDetailTex") != null &&
                face.GetTexture("_FaceDetailTex").name == faceDetail &&
                ColorClose(
                    face.GetColor("_FaceFragmentPrimary"),
                    skinFragmentPrimary),
                $"{current.Id} lost its original face overlay state.");
            if (current.Id == "rinko-summer")
            {
                var armAtlasMaterials = materials
                    .Where(material =>
                        material.mainTexture != null &&
                        material.mainTexture.name ==
                        "Textures__r_01_005_ar")
                    .ToArray();
                Require(
                    armAtlasMaterials.Length >= 2 &&
                    armAtlasMaterials.All(material => ColorClose(
                        material.GetColor("_FragmentPrimary"), Color.white)),
                    "Neutral arm atlas materials acquired different fragment lighting inputs.");
            }
            Require(
                materials
                    .Where(material =>
                        material.mainTexture != null &&
                        IsSkinTexture(
                            material.mainTexture.name,
                            prefix))
                    .All(material =>
                        ColorClose(material.color, Color.white)),
                $"{current.Id} contains a non-neutral skin material tint.");
        }

        private static bool IsSkinTexture(string textureName, string prefix)
        {
            if (string.IsNullOrWhiteSpace(textureName) ||
                !textureName.StartsWith(
                    $"Textures__{prefix}_",
                    StringComparison.Ordinal))
            {
                return false;
            }
            return textureName.Contains("_face_01") ||
                   textureName.EndsWith("_hand", StringComparison.Ordinal) ||
                   textureName.Contains("_ne") ||
                   textureName.Contains("_wa") ||
                   textureName.Contains("_le") ||
                   textureName.Contains("_fo");
        }

        private static void ValidateOriginalInitialMaterials(
            LovePlusCharacterAvatarController avatar,
            string hairTextureName,
            string hairSpecularTextureName,
            Color hairColor,
            float hairStateColorBaseScale,
            Color hairFragmentSecondary,
            Color skinFragmentPrimary,
            string faceOverlayTextureName,
            string faceDetailTextureName,
            string[] expectedNeutralSkinTextures)
        {
            var materials = avatar.ActiveVisual
                .GetComponentsInChildren<Renderer>(true)
                .SelectMany(renderer => renderer.sharedMaterials)
                .Where(material => material != null)
                .Distinct()
                .ToArray();
            var hair = materials.SingleOrDefault(material =>
                material.mainTexture != null &&
                material.mainTexture.name == hairTextureName);
            Require(
                hair != null &&
                hair.shader.name == "LovePlus/Character Unlit Hair" &&
                hair.GetTexture("_HairSpecTex") != null &&
                hair.GetTexture("_HairSpecTex").name ==
                hairSpecularTextureName &&
                ColorClose(hair.GetColor("_HairColor"), hairColor) &&
                ColorClose(
                    hair.GetColor("_HairFragmentPrimary"),
                    Color.white) &&
                ColorClose(
                    hair.GetColor("_HairFragmentSecondary"),
                    hairFragmentSecondary),
                $"{hairTextureName} did not use its code.bin color for " +
                "the original SMAT constant1 input.");

            var faceOverlay = materials.SingleOrDefault(material =>
                material.mainTexture != null &&
                material.mainTexture.name == faceOverlayTextureName);
            Require(
                faceOverlay != null &&
                faceOverlay.shader.name ==
                "LovePlus/Character Unlit Face Overlay" &&
                faceOverlay.GetTexture("_FaceDetailTex") != null &&
                faceOverlay.GetTexture("_FaceDetailTex").name ==
                faceDetailTextureName &&
                ColorClose(
                    faceOverlay.GetColor("_FaceConstant1"),
                    hairColor) &&
                ColorClose(
                    faceOverlay.GetColor("_FaceFragmentPrimary"),
                    skinFragmentPrimary) &&
                ColorClose(
                    faceOverlay.GetColor("_FaceFragmentSecondary"),
                    Color.clear),
                $"{faceOverlayTextureName} did not use the original face " +
                "material-3 TEV inputs.");

            var skinMaterials = materials
                .Where(material =>
                    material.mainTexture != null &&
                    expectedNeutralSkinTextures.Contains(
                        material.mainTexture.name))
                .ToArray();
            var skinDiagnostics = string.Join(
                " | ",
                skinMaterials.Select(material =>
                    $"{material.name}/{material.mainTexture.name} " +
                    $"color={material.color} " +
                    $"primary={(material.HasProperty("_FragmentPrimary") ? material.GetColor("_FragmentPrimary").ToString() : material.HasProperty("_FaceFragmentPrimary") ? material.GetColor("_FaceFragmentPrimary").ToString() : "<missing>")}"));
            Require(
                expectedNeutralSkinTextures.All(textureName =>
                    skinMaterials.Any(material =>
                        material.mainTexture.name == textureName)) &&
                skinMaterials.All(material =>
                    ColorClose(material.color, Color.white) &&
                    (material.HasProperty("_FragmentPrimary") ||
                     material.HasProperty("_FaceFragmentPrimary")) &&
                    ColorClose(
                        material.HasProperty("_FragmentPrimary")
                            ? material.GetColor("_FragmentPrimary")
                            : material.GetColor("_FaceFragmentPrimary"),
                        skinFragmentPrimary)),
                "Resource-baseline face/neck/hands/waist/legs/feet were " +
                "contaminated by a non-neutral material tint: " +
                skinDiagnostics);
        }

        private static Button RequireButton(string name, string label = null)
        {
            var result = Resources.FindObjectsOfTypeAll<Button>()
                .FirstOrDefault(candidate =>
                    candidate.gameObject.name == name &&
                    candidate.gameObject.activeInHierarchy &&
                    (label == null ||
                     candidate.transform.parent?.gameObject.name == label ||
                     candidate.GetComponentInChildren<Text>(true)?.text == label));
            if (result == null)
            {
                throw new InvalidOperationException(
                    $"Active button is missing: {name}/{label ?? "*"}.");
            }
            return result;
        }

        private static void ValidateInspectionCameraViewport(Camera camera)
        {
            var viewportObject = GameObject.Find("Model Gesture Viewport");
            var viewport = viewportObject == null
                ? null
                : viewportObject.GetComponent<RectTransform>();
            Require(viewport != null,
                "Model inspection gesture viewport is missing.");
            Canvas.ForceUpdateCanvases();
            var corners = new Vector3[4];
            viewport.GetWorldCorners(corners);
            var expected = Rect.MinMaxRect(
                corners[0].x / Screen.width,
                corners[0].y / Screen.height,
                corners[2].x / Screen.width,
                corners[2].y / Screen.height);
            var actual = camera.rect;
            const float tolerance = 0.002f;
            Require(
                Mathf.Abs(actual.xMin - expected.xMin) <= tolerance &&
                Mathf.Abs(actual.yMin - expected.yMin) <= tolerance &&
                Mathf.Abs(actual.xMax - expected.xMax) <= tolerance &&
                Mathf.Abs(actual.yMax - expected.yMax) <= tolerance,
                "Model inspection camera does not respect the unobstructed " +
                $"gesture viewport. Expected {expected}, got {actual}.");
        }

        private static bool ColorClose(Color left, Color right) =>
            Mathf.Abs(left.r - right.r) < 0.005f &&
            Mathf.Abs(left.g - right.g) < 0.005f &&
            Mathf.Abs(left.b - right.b) < 0.005f &&
            Mathf.Abs(left.a - right.a) < 0.005f;

        private static void RequireRinkoBaseLegsVisible(
            LovePlusCharacterAvatarController avatar,
            string season)
        {
            var renderers = avatar.ActiveVisual
                .GetComponentsInChildren<Renderer>(true);
            foreach (var role in new[]
                     {
                         "lower_00",
                         "lower_01",
                         "lower_02",
                         "lower_03",
                         "lower_04",
                         "lower_05"
                     })
            {
                Require(
                    renderers.Any(renderer =>
                        renderer.enabled &&
                        (renderer.name == role ||
                         renderer.name.StartsWith(
                             role + "::",
                             StringComparison.Ordinal))),
                    $"Rinko {season} slot composition hid base leg role {role}.");
            }
        }

        private static void Advance(double delay)
        {
            stage++;
            nextActionTime = EditorApplication.timeSinceStartup + delay;
        }

        private static void Finish()
        {
            if (stopping)
            {
                return;
            }
            stopping = true;
            EditorApplication.update -= Tick;
            EditorApplication.isPlaying = false;
        }

        private static void Require(bool condition, string message)
        {
            if (!condition)
            {
                throw new InvalidOperationException(message);
            }
        }
    }
}
