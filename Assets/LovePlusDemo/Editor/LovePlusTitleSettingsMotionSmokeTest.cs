using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    // Exercises production navigation over real frames; isolated from user saves.
    public static class LovePlusTitleSettingsMotionSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly List<string> failures = new();
        private static readonly List<object> samples = new();
        private static string output, oldSaveRoot;
        private static bool oldSkip, oldOptionsEnabled, stopping, started;
        private static EnterPlayModeOptions oldOptions;
        private static double deadline;
        private static LovePlusDemoBootstrap host;
        private static LovePlusTitlePresentationController title;
        private static LovePlusGameSettingsOverlay overlay;
        private static int visit;
        private static float elapsed;
        private static object background;

        public static void RunFromCommandLine()
        {
            output = Path.GetFullPath(Environment.GetEnvironmentVariable("LOVEPLUS_TITLE_SETTINGS_MOTION_OUTPUT") ??
                "build/title-settings-motion-20261118/editor");
            Directory.CreateDirectory(output);
            oldSaveRoot = Environment.GetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT");
            Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", Path.Combine(output, "saves"));
            oldSkip = LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests;
            LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests = false;
            oldOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            oldOptions = EditorSettings.enterPlayModeOptions;
            EditorSceneManager.OpenScene("Assets/LovePlusDemo/Scenes/LovePlusDemo.unity");
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            AssetDatabase.DisallowAutoRefresh();
            EditorApplication.LockReloadAssemblies();
            failures.Clear(); samples.Clear(); stopping = started = false;
            host = null;
            EditorApplication.playModeStateChanged += State;
            Application.logMessageReceived += Log;
            EditorApplication.isPlaying = true;
        }

        private static void State(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                Screen.SetResolution(360, 800, false);
                deadline = EditorApplication.timeSinceStartup + 180;
                EditorApplication.update += Tick;
            }
            if (state != PlayModeStateChange.EnteredEditMode || !stopping) return;
            EditorApplication.playModeStateChanged -= State;
            Application.logMessageReceived -= Log;
            EditorApplication.UnlockReloadAssemblies(); AssetDatabase.AllowAutoRefresh();
            Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", oldSaveRoot);
            LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests = oldSkip;
            EditorSettings.enterPlayModeOptionsEnabled = oldOptionsEnabled;
            EditorSettings.enterPlayModeOptions = oldOptions;
            File.WriteAllText(Path.Combine(output, "report.json"), JsonConvert.SerializeObject(new {
                passed = failures.Count == 0, failures, samples,
                scope = "Real cold Title -> options -> sound/font/debug/password -> Back; native strip and menu widths sampled over actual frames, input guard, cancellation, repeated navigation and unchanged Myroom host."
            }, Formatting.Indented));
            Debug.Log("LOVEPLUS_TITLE_SETTINGS_MOTION_" + (failures.Count == 0 ? "OK" : "FAILED") + ": " + output);
            EditorApplication.Exit(failures.Count == 0 ? 0 : 1);
        }

        private static void Tick()
        {
            if (stopping) return;
            if (EditorApplication.timeSinceStartup > deadline)
            {
                failures.Add("Timed out while running motion navigation."); Stop(); return;
            }
            host ??= UnityEngine.Object.FindObjectOfType<LovePlusDemoBootstrap>();
            if (started || host == null || !Get<bool>(host, "demoInitialized")) return;
            title = Get<LovePlusTitlePresentationController>(host, "titlePresentation");
            if (title.OriginalUiState != "Touch") return;
            overlay = Get<LovePlusGameSettingsOverlay>(host, "settingsOverlay");
            started = true;
            host.StartCoroutine(Run());
        }

        private static T Get<T>(object owner, string name) => (T)owner.GetType().GetField(name, Private).GetValue(owner);
        private static object Call(string name, params object[] args) => typeof(LovePlusDemoBootstrap).GetMethod(name, Private).Invoke(host, args);
        private static void Need(bool value, string message) { if (!value) failures.Add(message); }
        private static bool Busy => Get<bool>(host, "titleSettingsTransitionBusy");
        private static GameObject Options => Get<GameObject>(host, "titleOptionsMenu");
        private static LovePlusPasswordPage Password => Get<LovePlusPasswordPage>(host, "titlePasswordPage");
        private static void Click(string name)
        {
            var node = Get<Canvas>(host, "canvas").GetComponentsInChildren<Transform>(true).Single(item => item.name == name);
            Need(node.gameObject.activeInHierarchy, name + " is hidden at click.");
            node.GetComponent<Button>().onClick.Invoke();
        }
        private static void Capture(string name) => LovePlusScenarioCapture.Capture(host, output, name, 720, 1600);
        private static void Log(string message, string stack, LogType kind)
        {
            if (kind != LogType.Exception) return;
            failures.Add(message + "\n" + stack); Stop();
        }
        private static void Stop()
        {
            if (stopping) return;
            stopping = true;
            EditorApplication.update -= Tick;
            EditorApplication.isPlaying = false;
        }
        private static float StripWidth()
        {
            var rect = Get<RectTransform>(host, "titleFullscreenVerticalBarRoot")
                .GetComponentsInChildren<RectTransform>(true).Single(node => node.name == "Pic_Tit_back_WL");
            var corners = new Vector3[4]; rect.GetWorldCorners(corners);
            return corners.Max(point => point.x) - corners.Min(point => point.x);
        }
        private static IEnumerator Transition(string name, Action click, Func<bool> arrived)
        {
            var frames = new List<object>();
            var widths = new List<float>();
            var scales = new List<float>();
            var before = Get<float>(title, "elapsedSeconds");
            var backgroundClock = Get<object>(background, "clock");
            var horizontalBand = Get<LovePlusBclanPanePlayer>(title, "verticalLinePlayer");
            var horizontalBandClock = Get<object>(horizontalBand, "clock");
            click();
            // Main Title confirmation/exit precedes the content entrance.
            while (!Busy) yield return null;
            var captures = 0;
            while (Busy)
            {
                var targets = (RectTransform[])Call("TitleSettingsMotionTargets");
                var scale = targets.Length > 0 ? targets[0].localScale.x : -1;
                var width = StripWidth(); widths.Add(width);
                if (scale >= 0) scales.Add(scale);
                frames.Add(new { elapsed = Get<float>(title, "elapsedSeconds") - before, scale, stripWidth = width });
                Need(Get<GameObject>(host, "titleSettingsInputBlocker").activeInHierarchy, name + " lacks input guard.");
                if (captures < 3 && ((captures == 0 && scale < .1f) ||
                    (captures == 1 && scale > .15f && scale < .85f) || (captures == 2 && scale > .95f)))
                    Capture(name + "-" + captures++);
                yield return null;
            }
            Need(arrived(), name + " arrived at wrong page.");
            Need(widths.Max() - widths.Min() > 20, name + " did not animate the upright white strip.");
            Need(scales.Any(value => value < .15f) && scales.Any(value => value > .15f && value < .9f),
                name + " skipped the narrow/intermediate content poses.");
            Need(!Get<GameObject>(host, "titleSettingsInputBlocker").activeSelf, name + " left input blocked.");
            Need(title.VisitCount == visit && ReferenceEquals(background,
                Get<Dictionary<int, LovePlusBclanPanePlayer>>(host, "titleBackgroundPlayers")[title.BackgroundVariant]),
                name + " restarted the Title background.");
            Need(ReferenceEquals(backgroundClock, Get<object>(background, "clock")) &&
                ReferenceEquals(horizontalBandClock, Get<object>(horizontalBand, "clock")),
                name + " restarted the background/horizontal-band animation.");
            Need(Get<bool>(title, "bgmPlaybackStarted"), name + " stopped Title BGM playback.");
            Need(Get<float>(title, "elapsedSeconds") > before, name + " stopped the Title animation clock.");
            samples.Add(new { name, frames });
            Capture(name + "-ready");
        }

        private static IEnumerator Run()
        {
            title.OnTouchStart();
            while (!title.OriginalMenuReady || !title.ContentWhiteStripFinished) yield return null;
            visit = title.VisitCount;
            elapsed = Get<float>(title, "elapsedSeconds");
            background = Get<Dictionary<int, LovePlusBclanPanePlayer>>(host, "titleBackgroundPlayers")[title.BackgroundVariant];
            yield return Transition("options-enter", () => title.OnMenuButton(0), () => Options.activeInHierarchy);
            yield return Transition("sound-enter", () => Click("Title Sound Display"), () => overlay.IsVisible);
            yield return Transition("font-enter", () => Click("Interface Font Settings"),
                () => Get<GameObject>(overlay, "fontSettingsRoot").activeInHierarchy);
            yield return Transition("font-back", () => Click("Font Settings Cancel"), () => Get<GameObject>(overlay, "currentSubpage") == null);
            yield return Transition("sound-back", overlay.Back, () => Options.activeInHierarchy && !overlay.IsVisible);
            yield return Transition("password-enter", () => Click("Title Password Input"), () => Password.IsVisible);
            yield return Transition("password-back", Password.Back, () => Options.activeInHierarchy && !Password.IsVisible);
            yield return Transition("debug-enter", () => Click("Title Debug Menu"),
                () => Get<GameObject>(overlay, "debugMenuRoot").activeInHierarchy);
            yield return Transition("debug-girls-enter", () => Click("Debug Interaction Test"),
                () => Get<GameObject>(overlay, "interactionTestGirls").activeInHierarchy);
            yield return Transition("debug-girls-back", overlay.Back, () => Get<GameObject>(overlay, "debugMenuRoot").activeInHierarchy);
            yield return Transition("debug-back", overlay.Back, () => Options.activeInHierarchy && !overlay.IsVisible);
            yield return Transition("about-enter", () => Click("Title About"), () => overlay.IsAboutVisible);
            yield return Transition("about-back", overlay.Back, () => Options.activeInHierarchy && !overlay.IsVisible);
            yield return Transition("options-back", () => Click("Title Options Back"), () => title.OriginalMenuReady);
            yield return Transition("options-repeat", () => title.OnMenuButton(0), () => Options.activeInHierarchy);
            // A second navigation while the first holds the pointer guard must
            // not steal its destination or reopen a retired page later.
            Click("Title Sound Display");
            Call("ShowTitleDebugMenu");
            while (Busy) yield return null;
            Need(overlay.IsVisible && Get<GameObject>(overlay, "currentSubpage") == null, "Repeat input stole the destination.");
            overlay.Back();
            yield return null;
            Call("ShowTitleMenu");
            yield return new WaitForSecondsRealtime(.8f);
            Need(!Busy && title.OriginalMenuReady && !overlay.IsVisible &&
                !Get<GameObject>(host, "titleSettingsInputBlocker").activeSelf, "Cancelled transition restored a stale page.");
            overlay.ShowMyroom(null, null);
            Need(overlay.IsVisible && !Busy, "Myroom settings unexpectedly used the Title transition.");
            overlay.Close();
            Need(!overlay.IsVisible && !Busy, "Myroom Back no longer closes immediately.");
            Need(Get<float>(title, "elapsedSeconds") > elapsed, "Title clock did not advance.");
            Stop();
        }
    }
}
