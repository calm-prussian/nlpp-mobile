using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    /// <summary>Actual Title/import/room/mail review with an isolated copy of the supplied 3DS data.</summary>
    public static class LovePlusSaveImportReviewSmokeTest
    {
        private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        private static LovePlusDemoBootstrap host;
        private static string output, oldRoot, saveRoot;
        private static object archive;
        private static bool stopping, started, oldSkip, oldOptionsEnabled, hadSelection;
        private static int oldSelection;
        private static EnterPlayModeOptions oldOptions;
        private static double deadline;
        private static string failure;

        public static void RunFromCommandLine()
        {
            output = Path.GetFullPath(Environment.GetEnvironmentVariable("LOVEPLUS_IMPORT_REVIEW_OUTPUT") ??
                "build/original-3ds-import-review-20261121/render");
            Directory.CreateDirectory(output);
            LovePlusDataManagementArtPreprocessor.Check();
            saveRoot = Path.Combine(output, "isolated-saves-" + Guid.NewGuid().ToString("N"));
            var source = Environment.GetEnvironmentVariable("LOVEPLUS_ORIGINAL_SAVE_FIXTURE");
            Require(!string.IsNullOrEmpty(source), "A read-only original ZIP fixture is required.");
            var assembly = typeof(LovePlusJsonSaveStore).Assembly;
            var archiveType = assembly.GetType("LovePlus.Scenario.LovePlusOriginal3dsArchive", true);
            archive = archiveType.GetMethod("Read", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { source, null });
            var converter = assembly.GetType("LovePlus.Scenario.LovePlusOriginal3dsSaveImporter", true)
                .GetMethod("Convert", BindingFlags.Static | BindingFlags.NonPublic);
            var store = new LovePlusJsonSaveStore(saveRoot);
            for (var index = 0; index < 2; index++)
                Require(store.TryImportEmptySlot("save0" + (index + 1), (LovePlusSaveDocument)converter.Invoke(null,
                    new object[] { archive, index, store })), "Seed isolated occupied slots.");
            store.TryLoad("save01", out var first);
            Require(store.TryImportEmptySlot("save03", first), "Seed slot three without changing the input.");
            oldRoot = Environment.GetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT");
            Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", saveRoot);
            hadSelection = PlayerPrefs.HasKey("LovePlus.FileSelect.LastSelectedSlot");
            oldSelection = PlayerPrefs.GetInt("LovePlus.FileSelect.LastSelectedSlot");
            PlayerPrefs.DeleteKey("LovePlus.FileSelect.LastSelectedSlot");
            oldSkip = LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests;
            LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests = false;
            oldOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            oldOptions = EditorSettings.enterPlayModeOptions;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            // FileSelect's existing verification creates fixtures beneath this directory.
            Environment.SetEnvironmentVariable("LOVEPLUS_TITLE_STORY_OUTPUT", output);
            EditorSceneManager.OpenScene("Assets/LovePlusDemo/Scenes/LovePlusDemo.unity");
            AssetDatabase.DisallowAutoRefresh();
            EditorApplication.LockReloadAssemblies();
            EditorApplication.playModeStateChanged += State;
            Application.logMessageReceived += Log;
            deadline = EditorApplication.timeSinceStartup + 300;
            EditorApplication.update += Tick;
            EditorApplication.isPlaying = true;
        }

        private static T Get<T>(object owner, string name) => (T)owner.GetType().GetField(name, Hidden).GetValue(owner);
        private static void Call(string method, params object[] args) => typeof(LovePlusDemoBootstrap)
            .GetMethod(method, Hidden).Invoke(host, args);
        private static bool Navigating => Get<bool>(host, "titleSettingsTransitionBusy");
        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException("Import review: " + message); }

        private static void Tick()
        {
            if (stopping) return;
            if (EditorApplication.timeSinceStartup > deadline) { Stop("Review timed out."); return; }
            if (started || !EditorApplication.isPlaying) return;
            host = UnityEngine.Object.FindObjectOfType<LovePlusDemoBootstrap>();
            if (host == null || !Get<bool>(host, "demoInitialized")) return;
            started = true;
            Screen.SetResolution(360, 800, false);
            host.StartCoroutine(Review());
        }

        private static IEnumerator Review()
        {
            var title = Get<LovePlusTitlePresentationController>(host, "titlePresentation");
            while (title.OriginalUiState != "Touch" && !title.OriginalMenuReady) yield return null;
            if (!title.OriginalMenuReady) title.OnTouchStart();
            while (!title.OriginalMenuReady) yield return null;
            title.OnMenuButton(1);
            while (Navigating || !Get<GameObject>(host, "saveSelectRoot").activeInHierarchy) yield return null;
            yield return null;
            LovePlusFileSelectUiSmokeTest.Check(host, Capture);
            Call("ReturnFromSaveSelect");
            while (Navigating || !title.OriginalMenuReady) yield return null;
            title.OnMenuButton(3);
            while (Navigating || Get<LovePlusDataManagementUi>(host, "dataManagementUi")?.IsVisible != true) yield return null;
            var ui = Get<LovePlusDataManagementUi>(host, "dataManagementUi");
            Capture("data-management-home");
            ui.ShowImport();
            while (Navigating) yield return null;
            yield return null;
            Capture("import-empty");
            Click(ui, "Import Copy Instructions");
            yield return null;
            var instructions = ui.GetComponentsInChildren<LovePlusWindowFrame>()
                .Single(frame => frame.name == "Import Instructions Panel");
            Require(Get<LovePlusWindowStyle>(instructions, "style") == LovePlusWindowStyle.PlayData,
                "Long instructions use the PlayData window.");
            var instructionsScroll = instructions.GetComponentInChildren<ScrollRect>();
            var instructionsBody = instructionsScroll.content.GetComponent<Text>();
            Require(instructionsBody.fontSize == 9 && instructionsBody.alignment == TextAnchor.UpperLeft &&
                instructionsBody.text.Contains("LP_PHOTO_MAIL") && instructionsBody.text.EndsWith("再检查游戏内容。"),
                "Compact left-aligned instructions retain the complete copy guidance.");
            Require(Button(ui, "Import Instructions Close") is LovePlusTexturedButton,
                "The acknowledgement uses the shared textured button.");
            Capture("import-instructions");
            instructionsScroll.verticalNormalizedPosition = 0;
            yield return null;
            Capture("import-instructions-bottom");
            Click(ui, "Import Instructions Close");
            Require(Get<GameObject>(ui, "importConfirmation") == null, "The acknowledgement closes the instructions.");
            typeof(LovePlusDataManagementUi).GetMethod("UseImportArchive", Hidden).Invoke(ui, new[] { archive });
            Canvas.ForceUpdateCanvases();
            Require(ui.GetComponentsInChildren<ScrollRect>().Length == 0, "All six destination buttons are shown without a scroll list.");
            Require(Enumerable.Range(0, 6).All(index => Button(ui, "Destination Slot " + index) is LovePlusTexturedButton),
                "Destination buttons use the same shared style as the original slots.");
            Require(Enumerable.Range(0, 3).All(index => !Button(ui, "Destination Slot " + index).IsInteractable()),
                "Occupied saves cannot be selected.");
            Click(ui, "Original Slot 1");
            Click(ui, "Destination Slot 5");
            yield return null;
            Require(!ui.GetComponentsInChildren<Text>(true).Any(text => text.text.Contains("Unity")),
                "Player-facing import wording uses this game.");
            Capture("import-selected");
            if (Environment.GetEnvironmentVariable("LOVEPLUS_IMPORT_REVIEW_LAYOUT_ONLY") == "1")
            {
                Stop(null);
                yield break;
            }
            Click(ui, "Import Save");
            yield return null;
            Capture("import-confirmation");
            var store = Get<LovePlusJsonSaveStore>(host, "saveStore");
            Require(!store.SlotHasFiles("save06"), "Opening confirmation does not publish a save.");
            ui.Back();
            Require(!store.SlotHasFiles("save06"), "Cancelling confirmation keeps the destination empty.");
            Click(ui, "Import Save");
            ui.GetComponentInChildren<LovePlusInformationDialog>().ConfirmButton.onClick.Invoke();
            while (Get<bool>(ui, "importBusy")) yield return null;
            yield return null;
            var result = ui.GetComponentInChildren<LovePlusInformationDialog>();
            Require(result != null && result.TitleLabel.text == "导入完成", "A successful import displays its result dialog.");
            Capture("import-result");
            var session = new LovePlusPersistentSession(store, "save06");
            Require(session.TryLoad() && session.Progression.LoverMode.IsActive && session.Progression.OpeningProfile.RoomStyle == 1,
                "Imported lover save cold-loads the source room type.");
            Require(session.Progression.FriendMode.Communications.Mail.Count(mail => mail.Direction == LovePlusFriendMailDirection.Incoming) == 63 &&
                session.Progression.FriendMode.Communications.Mail.Count(mail => mail.Direction == LovePlusFriendMailDirection.Outgoing) == 43,
                "The supplied lover save retains all 63 inbox and 43 outbox records.");
            ui.Back();
            Require(!Button(ui, "Destination Slot 5").IsInteractable(), "The imported target immediately becomes occupied.");
            Capture("import-after");
            ui.Back();
            while (Navigating) yield return null;
            ui.Back();
            while (Navigating || !title.OriginalMenuReady) yield return null;
            title.OnMenuButton(1);
            while (Navigating || !Get<GameObject>(host, "saveSelectRoot").activeInHierarchy) yield return null;
            typeof(LovePlusDemoBootstrap).GetField("selectedSaveSlot", Hidden).SetValue(host, 5);
            typeof(LovePlusDemoBootstrap).GetField("previousSaveSlot", Hidden).SetValue(host, 5);
            typeof(LovePlusDemoBootstrap).GetField("saveSlotTransition", Hidden).SetValue(host, 1f);
            Call("RefreshSaveSelect");
            while (!Get<LovePlusFileSelectTransition>(host, "saveSelectTransition").IsOpen) yield return null;
            Call("ConfirmSaveSlot");
            while (Get<Coroutine>(host, "saveSlotLoadCoroutine") != null ||
                !Get<GameObject>(host, "loverHomeRoot").activeInHierarchy) yield return null;
            while (Get<LovePlusHomeSdPresenter>(host, "loverHomeSd")?.IsReady != true)
            {
                var sd = Get<LovePlusHomeSdPresenter>(host, "loverHomeSd");
                Require(sd == null || string.IsNullOrEmpty(sd.LoadError), "Room SD loads successfully.");
                yield return null;
            }
            yield return null;
            Require(!string.IsNullOrEmpty(Get<string>(host, "roomBackgroundResourcePath")), "Room has a real background resource instead of an error block.");
            Capture("imported-lover-room");
            Call("ShowLoverNativeMail");
            while (Get<GameObject>(host, "loverNativeMailRoot")?.activeInHierarchy != true) yield return null;
            var mailUi = Get<LovePlusFriendMailUi>(host, "loverNativeMailUi");
            mailUi.ShowInbox();
            yield return null;
            // The retail inbox first opens only its newest unread letter.
            // Returning from that letter reveals the actual list.
            if (mailUi.CurrentPage == LovePlusFriendMailUi.Page.Letter)
            {
                mailUi.Back();
                yield return null;
            }
            Require(mailUi.CurrentPage == LovePlusFriendMailUi.Page.Inbox, "The inbox list is displayed.");
            Capture("imported-inbox");
            var received = Get<LovePlusPersistentSession>(host, "persistentSession").Progression.FriendMode.Communications
                .NativeOrder(LovePlusFriendMailDirection.Incoming).First(mail => mail.Id.StartsWith("3ds-mail:0:", StringComparison.Ordinal));
            mailUi.SelectMail(received.Id);
            yield return null;
            Capture("imported-letter");
            Stop(null);
        }

        private static Button Button(Component root, string name) => root.GetComponentsInChildren<Button>().Single(button => button.name == name);
        private static void Click(Component root, string name)
        {
            var button = Button(root, name);
            Require(button.IsInteractable(), "Clickable " + name);
            button.onClick.Invoke();
        }
        private static void Capture(string name)
        {
            foreach (var size in new[] { new Vector2Int(720, 1600), new Vector2Int(768, 1024) })
                LovePlusScenarioCapture.Capture(host, output, name + $"-{size.x}x{size.y}", size.x, size.y,
                    reflow: () =>
                    {
                        var ui = Get<LovePlusDataManagementUi>(host, "dataManagementUi");
                        if (ui != null && ui.IsVisible)
                        {
                            typeof(LovePlusDataManagementUi).GetMethod("FitBody", Hidden).Invoke(ui, null);
                            Canvas.ForceUpdateCanvases();
                            var scroll = Get<ScrollRect>(ui, "importInstructionsScroll");
                            if (scroll != null && scroll.gameObject.activeInHierarchy && name == "import-instructions-bottom")
                            {
                                var content = new Vector3[4];
                                var viewport = new Vector3[4];
                                scroll.content.GetWorldCorners(content);
                                scroll.viewport.GetWorldCorners(viewport);
                                Require(Mathf.Abs(content[0].y - viewport[0].y) < 1,
                                    "The final instruction lines stay at the viewport bottom after resizing.");
                            }
                        }
                        var mail = Get<LovePlusFriendMailUi>(host, "loverNativeMailUi");
                        if (mail != null && mail.gameObject.activeInHierarchy)
                        {
                            typeof(LovePlusFriendMailUi).GetMethod("Render", Hidden).Invoke(mail, null);
                            Canvas.ForceUpdateCanvases();
                        }
                    });
        }
        private static void Log(string message, string stack, LogType kind)
        {
            if (kind == LogType.Exception || message.StartsWith("LOVEPLUS_FRIEND_MODE_HOME_ROOM_MISSING:")) Stop(message + "\n" + stack);
        }
        private static void Stop(string error)
        {
            if (stopping) return;
            stopping = true;
            failure = error;
            EditorApplication.update -= Tick;
            EditorApplication.isPlaying = false;
        }
        private static void State(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredEditMode || !stopping) return;
            EditorApplication.playModeStateChanged -= State;
            Application.logMessageReceived -= Log;
            EditorApplication.UnlockReloadAssemblies();
            AssetDatabase.AllowAutoRefresh();
            EditorSettings.enterPlayModeOptionsEnabled = oldOptionsEnabled;
            EditorSettings.enterPlayModeOptions = oldOptions;
            LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests = oldSkip;
            Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", oldRoot);
            if (hadSelection) PlayerPrefs.SetInt("LovePlus.FileSelect.LastSelectedSlot", oldSelection);
            else PlayerPrefs.DeleteKey("LovePlus.FileSelect.LastSelectedSlot");
            PlayerPrefs.Save();
            File.WriteAllText(Path.Combine(output, "report.json"), JsonConvert.SerializeObject(new
            { passed = failure == null, failure, saveRoot,
                layoutOnly = Environment.GetEnvironmentVariable("LOVEPLUS_IMPORT_REVIEW_LAYOUT_ONLY") == "1",
                scope = Environment.GetEnvironmentVariable("LOVEPLUS_IMPORT_REVIEW_LAYOUT_ONLY") == "1"
                    ? "Editor Title/FileSelect/import layout only; isolated fixtures; no import publication, phone or APK"
                    : "Editor only; input ZIP read-only; isolated saves; no phone or APK" }, Formatting.Indented));
            Debug.Log("LOVEPLUS_SAVE_IMPORT_REVIEW_" + (failure == null ? "OK" : "FAILED") + ": " + output);
            EditorApplication.Exit(failure == null ? 0 : 1);
        }
    }
}
