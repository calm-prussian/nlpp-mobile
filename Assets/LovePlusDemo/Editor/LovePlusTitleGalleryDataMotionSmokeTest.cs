using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using LovePlus.Scenario;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    // Exercises production navigation over real frames; isolated from user saves.
    public static class LovePlusTitleGalleryDataMotionSmokeTest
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
        private static Dictionary<string, string> saveFilesBefore;
        private static string saveDirectory;
        private static LovePlusEventGalleryUi Gallery => Get<LovePlusEventGalleryUi>(host, "eventGalleryUi");
        private static LovePlusDataManagementUi Data => Get<LovePlusDataManagementUi>(host, "dataManagementUi");
        private static int visit;
        private static float elapsed;
        private static object background;
        private static bool entrySizingPreview;
        private static bool heroineSizingPreview;

        public static void RenderHeroineMenuSizingFromCommandLine()
        {
            RunFromCommandLine();
            heroineSizingPreview = true;
        }

        public static void RenderEntrySizingFromCommandLine()
        {
            RunFromCommandLine();
            entrySizingPreview = true;
        }

        public static void RunFromCommandLine()
        {
            entrySizingPreview = heroineSizingPreview = false;
            output = Path.GetFullPath(Environment.GetEnvironmentVariable("LOVEPLUS_TITLE_GALLERY_DATA_MOTION_OUTPUT") ??
                "build/title-gallery-data-20261118/editor");
            Directory.CreateDirectory(output);
            oldSaveRoot = Environment.GetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT");
            saveDirectory = Path.Combine(output, "saves");
            Directory.CreateDirectory(saveDirectory);
            var now = new DateTime(2026, 11, 18, 11, 0, 0);
            var store = new LovePlusJsonSaveStore(saveDirectory);
            var profile = new LovePlusPlayerProfile("相川", "太郎", "あいかわ", "たろう", 5, 19);
            var friend = new LovePlusPersistentSession(store, "save01", () => now);
            friend.StartNewGame(profile, now); friend.Save();
            var lover = new LovePlusPersistentSession(store, "save02", () => now);
            lover.StartNewGame(profile, now);
            lover.Progression.FriendMode.Complete(0);
            lover.Progression.LoverMode.CompleteConfession(0, lover.Progression.Relationship(0), lover.Progression.Calendar.OriginalDate);
            lover.ScenarioState.WriteNativeValue(LovePlusLoverStatisticsState.ClockTotalsKnownKey, 7);
            lover.ScenarioState.WriteNativeValue(LovePlusLoverStatisticsState.ClockTotalsKnownKey + 1, 9);
            lover.Save();
            Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", saveDirectory);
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
                scope = heroineSizingPreview ? "Formal Title gallery entrances, shared heroine menu layout and portrait capture." :
                    "Real cold Title -> Gallery category/girl/list branches and Data Management selection/cancel; both native strip and content widths sampled over real frames. Shared title/info/buttons/dialog, background clocks and BGM retained. Two isolated save fixtures remain unchanged; no final delete or player save modification."
            }, Formatting.Indented));
            Debug.Log("LOVEPLUS_TITLE_GALLERY_DATA_MOTION_" + (failures.Count == 0 ? "OK" : "FAILED") + ": " + output);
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

            started = true;
            host.StartCoroutine(Run());
        }

        private static T Get<T>(object owner, string name) => (T)owner.GetType().GetField(name, Private).GetValue(owner);
        private static object Call(string name, params object[] args) => typeof(LovePlusDemoBootstrap).GetMethod(name, Private).Invoke(host, args);
        private static void Need(bool value, string message) { if (!value) failures.Add(message); }
        private static bool Busy => Get<bool>(host, "titleSettingsTransitionBusy");
        private static void ClickGallery(string label)
        {
            var buttons = Gallery.GetComponentsInChildren<Button>();
            var button = buttons.Single(item => item.name == label || item.transform.parent.name == label ||
                item.GetComponentsInChildren<Text>().Any(text => text.text == label));
            Need(button.IsInteractable(), "Gallery button is not interactive: " + label);
            button.onClick.Invoke();
        }
        private static void SaveSnapshot() => saveFilesBefore = Directory.GetFiles(saveDirectory, "save0*.*")
            .ToDictionary(Path.GetFileName, File.ReadAllText);
        private static void CheckSaves()
        {
            var after = Directory.GetFiles(saveDirectory, "save0*.*").ToDictionary(Path.GetFileName, File.ReadAllText);
            Need(saveFilesBefore.Count == after.Count && saveFilesBefore.All(pair => after.TryGetValue(pair.Key, out var text) && text == pair.Value),
                "Gallery navigation or cancelled deletion changed isolated save fixtures.");
        }
        private static void CheckOverlay(GameObject page, string name)
        {
            Need(page.transform.IsChildOf(Get<GameObject>(host, "titleRoot").transform), name + " is outside the Title host.");
            Need(page.GetComponentsInChildren<LovePlusTitleBar>().Any(), name + " lacks the common title bar.");
            Need(!page.GetComponentsInChildren<Transform>().Any(item => item.name == "Pts_C_Title_Bg00" ||
                item.name == "Vertical White" || item.name == "Horizontal White" || item.name == "Horizontal White Band" || item.name == "Vertical White Band"),
                name + " still owns a duplicate Title background or strip.");
        }
        private static void Capture(string name) => LovePlusScenarioCapture.Capture(host, output, name, 720, 1600,
            verify: () =>
            {
                if (Data?.IsVisible != true || Busy) return;
                var layout = Data.GetComponentsInChildren<RectTransform>().Single(rect => rect.name == "Data Management Layout");
                var corners = new Vector3[4]; layout.GetWorldCorners(corners);
                var canvas = Get<Canvas>(host, "canvas");
                var projected = corners.Select(point => RectTransformUtility.WorldToScreenPoint(canvas.worldCamera, point).x).ToArray();
                Need(projected.Max() - projected.Min() > 570, "Data body shrank below the readable portrait width.");
            });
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

        private static IEnumerator WaitForNavigation()
        {
            while (Busy) yield return null;
        }

        private static IEnumerator CheckHeroineMenu(string category, LovePlusEventGalleryUi.Page expected, bool capture = false)
        {
            ClickGallery(category);
            yield return WaitForNavigation();
            var rows = Gallery.GetComponentsInChildren<LovePlusIconMenuItem>()
                .OrderByDescending(row => ((RectTransform)row.transform).anchoredPosition.y).ToArray();
            var dimensions = rows.Select(row => new { row.Label.text, row.Label.fontSize,
                height = ((RectTransform)row.transform).rect.height,
                y = ((RectTransform)row.transform).anchoredPosition.y }).ToArray();
            Need(Gallery.CurrentPage == expected && rows.Length == 3, category + " should display three heroine rows.");
            Need(dimensions.Select(row => row.text).SequenceEqual(new[] { "高岭 爱花", "小早川 凛子", "姊崎 宁宁" }),
                category + " should preserve heroine names and ordering.");
            Need(dimensions.All(row => row.fontSize == 14 && Mathf.Approximately(row.height, 52)) &&
                dimensions.Select(row => row.y).SequenceEqual(new[] { 54f, 0f, -54f }) &&
                rows.All(row => row.Label.resizeTextMaxSize == 14 && row.IsInteractable()),
                category + " should use the shared compact heroine layout.");
            samples.Add(new { category, dimensions });
            if (capture) LovePlusScenarioCapture.Capture(host, output, "gallery-heroine-menu", 720, 1592);
            Gallery.Back();
            yield return WaitForNavigation();
        }

        private static IEnumerator Run()
        {
            title.OnTouchStart();
            while (!title.OriginalMenuReady || !title.ContentWhiteStripFinished) yield return null;
            visit = title.VisitCount;
            elapsed = Get<float>(title, "elapsedSeconds");
            background = Get<Dictionary<int, LovePlusBclanPanePlayer>>(host, "titleBackgroundPlayers")[title.BackgroundVariant];
            SaveSnapshot();
            var originalDispatch = Get<Action<LovePlusTitleDispatch>>(title, "dispatch");
            typeof(LovePlusTitlePresentationController).GetField("dispatch", Private).SetValue(title,
                (Action<LovePlusTitleDispatch>)(dispatch =>
                {
                    if (dispatch.Selection == 2 || dispatch.Selection == 3)
                    {
                        var closed = Get<LovePlusBclanPanePlayer>(title, "horizontalLinePlayer").Finished;
                        Need(closed && StripWidth() < .5f, "Gallery/Data native dispatch cut the white-strip close short.");
                    }
                    originalDispatch(dispatch);
                }));
            yield return Transition("gallery-enter", () => title.OnMenuButton(2),
                () => Gallery != null && Gallery.IsVisible && Gallery.CurrentPage == LovePlusEventGalleryUi.Page.Home);
            CheckOverlay(Gallery.gameObject, "Gallery");
            yield return Transition("gallery-events", () => ClickGallery("事件画廊"),
                () => Gallery.CurrentPage == LovePlusEventGalleryUi.Page.Events);
            var eventCategories = Gallery.GetComponentsInChildren<LovePlusOptionMenuItem>().Select(item => item.name);
            Need(eventCategories.SequenceEqual(new[] { "回忆画廊", "梦境之后的画廊", "迷你剧画廊" }),
                "The event gallery should show only the three replay categories.");
            if (heroineSizingPreview)
            {
                yield return CheckHeroineMenu("回忆画廊", LovePlusEventGalleryUi.Page.Girls, capture: true);
                yield return CheckHeroineMenu("梦境之后的画廊", LovePlusEventGalleryUi.Page.Girls);
                yield return CheckHeroineMenu("迷你剧画廊", LovePlusEventGalleryUi.Page.CapsuleGirls);
                Gallery.Back();
                yield return WaitForNavigation();
                ClickGallery("插画画廊");
                yield return WaitForNavigation();
                yield return CheckHeroineMenu("梦境画廊", LovePlusEventGalleryUi.Page.DreamGirls);
                CheckSaves();
                Stop();
                yield break;
            }
            yield return Transition("gallery-memory-girls", () => ClickGallery("回忆画廊"),
                () => Gallery.CurrentPage == LovePlusEventGalleryUi.Page.Girls);
            yield return Transition("gallery-memory-list", () => ClickGallery("Gallery Girl 0"),
                () => Gallery.CurrentPage == LovePlusEventGalleryUi.Page.Entries);
            if (entrySizingPreview)
            {
                var rows = Gallery.GetComponentsInChildren<LovePlusOptionMenuItem>();
                var selected = Mathf.Min(8, rows.Length - 1);
                if (selected >= 0) Gallery.SelectEntry(selected);
                LovePlusScenarioCapture.Capture(host, output, "event-list-sizing", 720, 1600, verify: () =>
                {
                    // Rebuild after Capture has established its final portrait
                    // canvas size; batch-mode's temporary desktop rect is shorter.
                    typeof(LovePlusEventGalleryUi).GetMethod("Render", Private).Invoke(Gallery, null);
                    Canvas.ForceUpdateCanvases();
                    Gallery.GetComponentInChildren<ScrollRect>().verticalNormalizedPosition = .94f;
                });
                CheckSaves();
                Stop();
                yield break;
            }
            CheckOverlay(Gallery.gameObject, "Gallery entry list");
            yield return Transition("gallery-list-back", () => Gallery.Back(), () => Gallery.CurrentPage == LovePlusEventGalleryUi.Page.Girls);
            yield return Transition("gallery-girls-back", () => Gallery.Back(), () => Gallery.CurrentPage == LovePlusEventGalleryUi.Page.Events);
            yield return Transition("gallery-capsule-girls", () => ClickGallery("迷你剧画廊"),
                () => Gallery.CurrentPage == LovePlusEventGalleryUi.Page.CapsuleGirls);
            yield return Transition("gallery-capsule-list", () => ClickGallery("Gallery Girl 1"),
                () => Gallery.CurrentPage == LovePlusEventGalleryUi.Page.CapsuleEntries);
            var capsuleFilesBefore = Directory.GetFiles(saveDirectory, "common-*.json*")
                .ToDictionary(Path.GetFileName, File.ReadAllText);
            var capsuleRows = Gallery.DisplayedCapsuleEntries;
            Need(capsuleRows.Count == 24 && capsuleRows.All(row => !row.Hidden), "The test list should expose the 24 playable Capsule rows.");
            var testRow = capsuleRows.Select((row, index) => (row, index)).Single(pair => pair.row.Index == 11);
            Gallery.SelectCapsuleEntry(testRow.index);
            Gallery.ConfirmCapsuleSelection();
            while (Get<LovePlusCapsulePlaybackSession>(host, "capsulePlayback")?.Runtime == null)
            {
                if (!Busy && Get<LovePlusCapsulePlaybackSession>(host, "capsulePlayback") == null)
                {
                    Need(false, "The locked Capsule did not start its private test replay.");
                    Stop();
                    yield break;
                }
                yield return null;
            }
            Need(Get<bool>(host, "capsuleTestPlayback"), "The locked Capsule must use the test playback path.");
            Get<Button>(host, "capsuleExitButton").onClick.Invoke();
            while (Busy || !Gallery.IsVisible) yield return null;
            Need(Gallery.CurrentPage == LovePlusEventGalleryUi.Page.CapsuleEntries &&
                Gallery.SelectedCapsuleEntry == testRow.row, "Test playback must restore the Capsule selection.");
            var capsuleFilesAfter = Directory.GetFiles(saveDirectory, "common-*.json*")
                .ToDictionary(Path.GetFileName, File.ReadAllText);
            Need(capsuleFilesBefore.Count == capsuleFilesAfter.Count &&
                capsuleFilesBefore.All(pair => capsuleFilesAfter.TryGetValue(pair.Key, out var record) && record == pair.Value),
                "Locked test playback changed shared history, unlocks, or Band.");
            // Playback retires Title. The returned list starts a fresh visit,
            // and subsequent in-Title navigation must preserve that visit.
            visit = title.VisitCount;
            background = Get<Dictionary<int, LovePlusBclanPanePlayer>>(host, "titleBackgroundPlayers")[title.BackgroundVariant];
            yield return Transition("gallery-capsule-list-back", () => Gallery.Back(),
                () => Gallery.CurrentPage == LovePlusEventGalleryUi.Page.CapsuleGirls);
            yield return Transition("gallery-capsule-girls-back", () => Gallery.Back(),
                () => Gallery.CurrentPage == LovePlusEventGalleryUi.Page.Events);
            yield return Transition("gallery-events-back", () => Gallery.Back(), () => Gallery.CurrentPage == LovePlusEventGalleryUi.Page.Home);
            yield return Transition("gallery-illustrations", () => ClickGallery("插画画廊"),
                () => Gallery.CurrentPage == LovePlusEventGalleryUi.Page.Illustrations);
            yield return Transition("gallery-dream-girls", () => ClickGallery("梦境画廊"),
                () => Gallery.CurrentPage == LovePlusEventGalleryUi.Page.DreamGirls);
            yield return Transition("gallery-dream-grid", () => ClickGallery("Gallery Girl 0"),
                () => Gallery.CurrentPage == LovePlusEventGalleryUi.Page.DreamGrid);
            yield return Transition("gallery-dream-grid-back", () => Gallery.Back(), () => Gallery.CurrentPage == LovePlusEventGalleryUi.Page.DreamGirls);
            yield return Transition("gallery-dream-girls-back", () => Gallery.Back(), () => Gallery.CurrentPage == LovePlusEventGalleryUi.Page.Illustrations);
            yield return Transition("gallery-illustrations-back", () => Gallery.Back(), () => Gallery.CurrentPage == LovePlusEventGalleryUi.Page.Home);
            yield return Transition("gallery-back", () => Gallery.Back(), () => title.OriginalMenuReady && !Gallery.IsVisible);
            CheckSaves();

            yield return Transition("data-enter", () => title.OnMenuButton(3), () => Data != null && Data.IsVisible);
            CheckOverlay(Data.gameObject, "Data Management");
            yield return Transition("data-game-slots", () => Data.ShowSlots(), () => Data.IsVisible && Data.TitleMotionTargets.Length > 0);
            Data.SelectSlot(0);
            yield return WaitForNavigation();
            Need(Data.SelectedSlot == 0, "Data selection failed to retain the chosen save.");
            var information = Data.GetComponentInChildren<LovePlusFileSelectInformationPanel>();
            Need(information != null && information.gameObject.activeInHierarchy, "Selected save lacks the shared information panel.");
            if (information != null)
            {
                var values = Get<Text[]>(information, "values");
                Need(values[0].text == "01" && values[2].text == "相川\n太郎" && values[3].text == "あいかわ\nたろう", "Shared information flattened or lost profile fields.");
                Need(!values[9].gameObject.activeInHierarchy, "Friend save shows the lover-only title field.");
            }
            var selectedBorders = Data.GetComponentsInChildren<LovePlusDataSlotSelection>().Where(border => border.Selected).ToArray();
            Need(selectedBorders.Length == 1, "Selected save must own exactly one pulsing blue border.");
            var opacity = selectedBorders.Length == 1 ? selectedBorders[0].Opacity : 0f;
            if (selectedBorders.Length == 1)
            {
                var tint = Get<Color>(selectedBorders[0].GetComponent<LovePlusRoundedRectGraphic>(), "borderColor");
                Color shared = LovePlusTexturedButton.HighlightBorderColor;
                Need(Mathf.Abs(tint.r - shared.r) < .001f && Mathf.Abs(tint.g - shared.g) < .001f &&
                    Mathf.Abs(tint.b - shared.b) < .001f, "Save selection uses a different highlight RGB from the common button.");
            }
            if (information != null && selectedBorders.Length == 1)
            {
                var infoCorners = new Vector3[4]; var slotCorners = new Vector3[4];
                ((RectTransform)information.transform).GetWorldCorners(infoCorners);
                ((RectTransform)selectedBorders[0].transform).GetWorldCorners(slotCorners);
                Need(infoCorners.Min(point => point.y) > slotCorners.Max(point => point.y),
                    "Selected save information does not sit above the save list.");
            }
            Capture("data-friend-selected");
            yield return new WaitForSecondsRealtime(.4f);
            Need(selectedBorders.Length == 1 && selectedBorders[0].Opacity < opacity - .02f,
                "Selected save border does not slowly pulse.");
            Capture("data-friend-blink");
            Data.SelectSlot(1);
            yield return WaitForNavigation();
            information = Data.GetComponentInChildren<LovePlusFileSelectInformationPanel>();
            Need(information != null && Get<Text[]>(information, "values")[9].gameObject.activeInHierarchy,
                "Lover save does not show the shared lover information.");
            Need(Data.GetComponentsInChildren<LovePlusTexturedButton>().Length >= 2, "Data action buttons are not shared textured controls.");
            Capture("data-lover-selected");
            Data.AskDelete();
            yield return WaitForNavigation();
            Need(Data.ConfirmationVisible && Data.GetComponentInChildren<LovePlusInformationDialog>() != null,
                "Delete confirmation does not use the shared Information dialog.");
            Capture("data-delete-confirmation");
            Data.Back();
            yield return WaitForNavigation();
            Need(!Data.ConfirmationVisible && Data.SelectedSlot == 1, "Cancel lost the selected save or retained the confirmation.");
            CheckSaves();
            yield return Transition("data-slots-back", () => Data.Back(), () => Data.IsVisible && Data.SelectedSlot < 0);
            yield return Transition("data-back", () => Data.Back(), () => title.OriginalMenuReady && !Data.IsVisible);
            CheckSaves();

            // A confirmed gallery launch leaves Title inside the swap callback.
            // The coordinator must not try to animate a new Title content page.
            yield return Transition("gallery-repeat", () => title.OnMenuButton(2), () => Gallery.IsVisible);
            Call("NavigateTitleSettings", (Action)(() => Call("SetPrimaryPanelsInactive", false)), false);
            yield return WaitForNavigation();
            Need(title.Phase == LovePlusTitlePhase.Hidden && !Get<GameObject>(host, "titleSettingsInputBlocker").activeSelf,
                "Playback handoff reopened Title or retained its input blocker.");
            Call("ShowTitleMenu");
            while (!title.OriginalMenuReady || !title.ContentWhiteStripFinished) yield return null;
            visit = title.VisitCount;
            background = Get<Dictionary<int, LovePlusBclanPanePlayer>>(host, "titleBackgroundPlayers")[title.BackgroundVariant];

            // A forced non-Title destination during a close cancels its pending
            // page switch and must never reopen the strip or block the new page.
            yield return Transition("gallery-cancel-fixture", () => title.OnMenuButton(2), () => Gallery.IsVisible);
            Gallery.ShowEvents();
            yield return null;
            Call("SetPrimaryPanelsInactive", false);
            yield return new WaitForSecondsRealtime(.6f);
            Need(!Busy && title.Phase == LovePlusTitlePhase.Hidden && !Get<GameObject>(host, "titleSettingsInputBlocker").activeSelf,
                "Retiring Title kept an obsolete page transition/input blocker alive.");
            CheckSaves();
            Stop();
        }
    }
}
