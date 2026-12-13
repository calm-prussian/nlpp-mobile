using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusStartupSequenceSmokeTest
    {
        private static readonly List<LovePlusStartupPhase> Phases = new List<LovePlusStartupPhase>();
        private static readonly HashSet<int> HeartFrames = new HashSet<int>();
        private static bool stopping;
        private static string failure;
        private static double deadline;
        private static double settleUntil;
        private static string oldSaveRoot;
        private static bool oldPlayModeOptionsEnabled;
        private static EnterPlayModeOptions oldPlayModeOptions;

        public static void Run()
        {
            oldSaveRoot = Environment.GetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT");
            if (Environment.GetEnvironmentVariable("LOVEPLUS_STARTUP_SMOKE_KEEP_SAVE_ROOT") != "1" ||
                string.IsNullOrWhiteSpace(oldSaveRoot))
            {
                Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT",
                    Path.GetFullPath("Builds/tmp/startup-smoke/" + Guid.NewGuid().ToString("N")));
            }
            LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests = false;
            EditorSceneManager.OpenScene("Assets/LovePlusDemo/Scenes/LovePlusDemo.unity");
            oldPlayModeOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            oldPlayModeOptions = EditorSettings.enterPlayModeOptions;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.isPlaying = true;
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                stopping = false;
                failure = null;
                settleUntil = 0;
                Phases.Clear();
                HeartFrames.Clear();
                deadline = EditorApplication.timeSinceStartup + 120;
                Application.logMessageReceived += OnLogMessage;
                EditorApplication.update += Tick;
            }
            else if (state == PlayModeStateChange.EnteredEditMode && stopping)
            {
                Application.logMessageReceived -= OnLogMessage;
                EditorApplication.playModeStateChanged -= OnPlayModeChanged;
                Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", oldSaveRoot);
                EditorSettings.enterPlayModeOptionsEnabled = oldPlayModeOptionsEnabled;
                EditorSettings.enterPlayModeOptions = oldPlayModeOptions;
                if (failure != null) Debug.LogError("LOVEPLUS_STARTUP_SEQUENCE_FAILED: " + failure);
                else Debug.Log("LOVEPLUS_STARTUP_SEQUENCE_OK: " + string.Join(" -> ", Phases));
                EditorApplication.Exit(failure == null ? 0 : 1);
            }
        }

        private static void Tick()
        {
            try
            {
                Require(EditorApplication.timeSinceStartup < deadline, "Startup timed out.");
                var startup = UnityEngine.Object.FindObjectOfType<LovePlusStartupSequenceController>();
                Require(startup != null && startup.UsesOriginalResources,
                    "Startup controller or recovered textures are missing.");
                if (Phases.Count == 0 || Phases[Phases.Count - 1] != startup.Phase)
                {
                    var expected = startup.HasLocalizedPatchNotice
                        ? new[] { LovePlusStartupPhase.Konami, LovePlusStartupPhase.Production,
                            LovePlusStartupPhase.PatchNotice, LovePlusStartupPhase.Loading, LovePlusStartupPhase.Hidden }
                        : new[] { LovePlusStartupPhase.Konami, LovePlusStartupPhase.Production,
                            LovePlusStartupPhase.Loading, LovePlusStartupPhase.Hidden };
                    Require(Phases.Count < expected.Length && startup.Phase == expected[Phases.Count],
                        "Incorrect startup order: " + string.Join(" -> ", Phases) + " -> " + startup.Phase);
                    Phases.Add(startup.Phase);
                }
                if (startup.Phase == LovePlusStartupPhase.PatchNotice)
                {
                    Require(startup.HasLocalizedPatchNotice, "PatchNotice phase entered without a localized patch CESA texture.");
                    var logo = ActiveRawImage("Startup Logo");
                    Require(logo.texture != null && logo.uvRect.xMin > 0f && logo.uvRect.yMax <= 1f,
                        "PatchNotice logo texture or cropped UV rect is invalid.");
                    var bootstrap = UnityEngine.Object.FindObjectOfType<LovePlusDemoBootstrap>();
                    var initialized = (bool)typeof(LovePlusDemoBootstrap).GetField("demoInitialized",
                        BindingFlags.Instance | BindingFlags.NonPublic).GetValue(bootstrap);
                    Require(!initialized, "Initialization ran before PatchNotice completed.");
                }
                else if (startup.Phase == LovePlusStartupPhase.Konami ||
                    startup.Phase == LovePlusStartupPhase.Production)
                {
                    var logo = ActiveRawImage("Startup Logo");
                    var expectedTexture = startup.Phase == LovePlusStartupPhase.Konami
                        ? "KONAMI_CI_240X400" : "ProductionLogo_240X320";
                    var original = LovePlus.Content.LovePlusResources.Load<Texture2D>("LovePlusDemo/UI/Startup/" + expectedTexture);
                    var hd = LovePlusHighDefinitionUi.ResolveEmbedded("LovePlusDemo/UI/Startup/" + expectedTexture);
                    if (LovePlusHighDefinitionUi.Enabled)
                        Require(hd?.Texture != null && hd.Texture.width > original.width,
                            "The high-resolution copyright artwork is missing from the app.");
                    Require(logo.texture == (hd?.Texture ?? original), "Wrong copyright texture.");
                    if (hd != null)
                        Require(logo.uvRect == new Rect(hd.targetBounds.x, hd.targetBounds.y,
                            hd.targetBounds.width, hd.targetBounds.height), "Logo geometry and artwork differ.");
                    else Require(logo.uvRect.xMin > 0 && logo.uvRect.yMax < 1, "Logo samples padded edges.");
                    var bootstrap = UnityEngine.Object.FindObjectOfType<LovePlusDemoBootstrap>();
                    var initialized = (bool)typeof(LovePlusDemoBootstrap).GetField("demoInitialized",
                        BindingFlags.Instance | BindingFlags.NonPublic).GetValue(bootstrap);
                    Require(!initialized, "Initialization ran before the copyright pages completed.");
                }
                else if (startup.Phase == LovePlusStartupPhase.Loading)
                {
                    var heart = ActiveRawImage("Original Loading Heart");
                    Require(heart.texture.name == "loadingicon_00" && heart.texture.width == 256 &&
                        heart.texture.height == 32, "Loading does not use the original heart strip.");
                    HeartFrames.Add(startup.LoadingFrameIndex);
                }
                else
                {
                    Require(HeartFrames.Count >= 2, "Post-copyright loading heart never animated.");
                    var title = UnityEngine.Object.FindObjectOfType<LovePlusTitlePresentationController>(true);
                    Require(title != null && title.Phase != LovePlusTitlePhase.Hidden,
                        "Loading ended before the title was ready.");
                    Require(!startup.IsLoading, "Startup leaked a loading hold.");
                    Require(startup.LoadingPresentationCount == 1, "Startup displayed loading more than once.");
                    if (double.TryParse(Environment.GetEnvironmentVariable("LOVEPLUS_STARTUP_SMOKE_SETTLE_SECONDS"), out var settle) && settle > 0)
                    {
                        if (settleUntil <= 0) settleUntil = EditorApplication.timeSinceStartup + settle;
                        if (EditorApplication.timeSinceStartup < settleUntil) return;
                    }
                    Finish();
                }
            }
            catch (Exception exception) { failure = exception.ToString(); Finish(); }
        }

        private static void OnLogMessage(string condition, string stackTrace, LogType type)
        {
            if (type == LogType.Exception && failure == null)
            {
                failure = condition + "\n" + stackTrace;
                Finish();
            }
        }

        private static RawImage ActiveRawImage(string name) =>
            UnityEngine.Object.FindObjectsOfType<RawImage>(true)
                .Single(value => value.name == name && value.gameObject.activeInHierarchy);

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new UnityException(message);
        }

        private static void Finish()
        {
            if (stopping) return;
            stopping = true;
            EditorApplication.update -= Tick;
            EditorApplication.isPlaying = false;
        }
    }
}
