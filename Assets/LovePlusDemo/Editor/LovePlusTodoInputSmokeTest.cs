using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using LovePlus.Scenario;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    /// <summary>Real raycasts through the room and ToDo UI using an isolated copy of a captured save.</summary>
    public static class LovePlusTodoInputSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly List<(Action Run, Func<bool> Ready)> Steps = new();
        private static readonly List<string> Completed = new();
        private static LovePlusDemoBootstrap host;
        private static LovePlusLoadedSave expected;
        private static string output, source, sourceHash, oldRoot, failure;
        private static bool stopping, oldOptionsEnabled;
        private static EnterPlayModeOptions oldOptions;
        private static int stage, step, nextFrame;
        private static double deadline;
        private static object[] gridAudit;
        private static Camera inputCamera, previousCamera;
        private static RenderTexture inputTarget;
        private static RenderMode previousMode;
        private static float previousPlane;

        // Metal graphics, no -quit. The fixture is read only; all writes go to this run's private store.
        private static bool tutorialReview, homeHelpReview;
        private static bool sawWhiteSaveTransition;

        public static void RunTutorialReviewFromCommandLine()
        {
            tutorialReview = true;
            RunFromCommandLine();
        }

        public static void RunHomeHelpReviewFromCommandLine()
        {
            homeHelpReview = true;
            RunFromCommandLine();
        }

        public static void RunFromCommandLine()
        {
            source = tutorialReview || homeHelpReview ? null : Path.GetFullPath(Environment.GetEnvironmentVariable("LOVEPLUS_TODO_INPUT_SAVE") ??
                "build/friend-todo-input/evidence/day46-todo-freeze-save.json");
            sourceHash = source == null ? null : Hash(source);
            output = Path.GetFullPath("build/friend-todo-input/run-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(output);
            oldRoot = Environment.GetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT");
            Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", Path.Combine(output, "saves"));
            oldOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            oldOptions = EditorSettings.enterPlayModeOptions;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorSceneManager.OpenScene("Assets/LovePlusDemo/Scenes/LovePlusDemo.unity");
            stage = step = 0; stopping = false; failure = null; host = null;
            Steps.Clear(); Completed.Clear(); gridAudit = null;
            Application.logMessageReceived += Log;
            EditorApplication.playModeStateChanged += PlayState;
            EditorApplication.isPlaying = true;
        }

        private static void PlayState(PlayModeStateChange value)
        {
            if (value == PlayModeStateChange.EnteredPlayMode)
            {
                deadline = EditorApplication.timeSinceStartup + 300;
                EditorApplication.update += Tick;
            }
            if (value != PlayModeStateChange.EnteredEditMode || !stopping) return;
            EditorApplication.playModeStateChanged -= PlayState;
            Application.logMessageReceived -= Log;
            Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", oldRoot);
            EditorSettings.enterPlayModeOptionsEnabled = oldOptionsEnabled;
            EditorSettings.enterPlayModeOptions = oldOptions;
            if (source != null && Hash(source) != sourceHash) failure ??= "Source evidence was modified";
            File.WriteAllText(Path.Combine(output, "report.json"), JsonConvert.SerializeObject(new
            {
                passed = failure == null, failure, source, sourceHash, stage, step, gridAudit,
                completed = Completed,
                scope = homeHelpReview ? "Friend Home one-time Help, forward menu animations, white manual save transition and save reload." :
                    tutorialReview ? "Actual Friend room My Data input, tutorial buttons, normal save and reload." :
                    "Real EventSystem raycast/down/up/click; active/history/status, details, back/reopen, " +
                    "state/RNG comparison with existing NEW bookkeeping (excluding two empty-mail frame-clock fields), " +
                    "manual save/reload, natural sleep"
            }, Formatting.Indented));
            Debug.Log("LOVEPLUS_TODO_INPUT_" + (failure == null ? "OK" : "FAILED") + ": " + output);
            EditorApplication.Exit(failure == null ? 0 : 1);
        }

        private static LovePlusPersistentSession Persistent => Get<LovePlusPersistentSession>(host, "persistentSession");
        private static GameObject Todo => Get<GameObject>(host, "todoRoot");
        private static GameObject Room => Get<GameObject>(host, "roomRoot");

        private static void Tick()
        {
            try
            {
                if (failure != null) { Finish(); return; }
                Need(EditorApplication.timeSinceStartup < deadline, "timeout");
                if (host == null) host = UnityEngine.Object.FindObjectOfType<LovePlusDemoBootstrap>();
                if (host == null || !Get<bool>(host, "demoInitialized")) return;
                if (stage == 0)
                {
                    gridAudit = Todo.GetComponentsInChildren<LovePlusWindowFrame>(true).Select(g => (object)new
                    {
                        g.name, rendererCount = g.GetComponents<CanvasRenderer>().Length,
                        cachedRendererIsManagedNull = ReferenceEquals(typeof(Graphic).GetField("m_CanvasRenderer", Private).GetValue(g), null)
                    }).ToArray();
                    Debug.Log("LOVEPLUS_TODO_INPUT_GRID_AUDIT: " + JsonConvert.SerializeObject(gridAudit));
                    // Batch-mode Game View stays landscape. Use the established Home UI test
                    // portrait camera path so lower controls are inside the input viewport.
                    var canvas = Get<Canvas>(host, "canvas");
                    previousMode = canvas.renderMode; previousCamera = canvas.worldCamera; previousPlane = canvas.planeDistance;
                    inputTarget = new RenderTexture(540, 960, 24);
                    inputCamera = new GameObject("ToDo Portrait Input Camera", typeof(Camera)).GetComponent<Camera>();
                    inputCamera.enabled = false; inputCamera.targetTexture = inputTarget;
                    inputCamera.transform.position = new Vector3(0, 0, -10);
                    canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = inputCamera; canvas.planeDistance = 1;
                    LoadFixture(); stage = 1; return;
                }
                if (stage == 1)
                {
                    if (!Room.activeInHierarchy || Get<LovePlusStartupSequenceController>(host, "startupSequence").IsLoading) return;
                    if (homeHelpReview) BuildHomeHelpSteps();
                    else if (tutorialReview) BuildTutorialSteps();
                    else
                    {
                        Need(Persistent.StoryMode.Phase == LovePlusStoryModePhase.DayComplete, "fixture is at the nighttime room boundary");
                        expected = LovePlusSaveCodec.Restore(Capture());
                        Need(expected.Progression.FriendMode.Communications.PendingMail.Count == 0,
                            "fixture has an empty mail queue, so frame-clock comparisons cannot hide delivery changes");
                        BuildSteps();
                    }
                    nextFrame = Time.frameCount + 30; stage = 2; return;
                }
                var white = Get<Canvas>(host, "canvas").GetComponent<LovePlusScreenTransition>();
                if (Get<LovePlusMyroomSaveDialog>(host, "roomSaveDialog").Stage == LovePlusMyroomSaveDialogStage.Saving &&
                    white?.IsRunning == true && white.CurrentColor == LovePlusScreenTransition.TransitionColor.White)
                    sawWhiteSaveTransition = true;
                if (Time.frameCount < nextFrame) return;
                if (Get<LovePlusMyroomMenuTransition>(host, "roomMenuTransition").IsPlaying ||
                    Todo.GetComponentsInChildren<LovePlusMenuSlide>().Any(slide => LovePlusMenuSlide.IsPlaying(slide.transform)))
                    return;
                if (step == Steps.Count) { Finish(); return; }
                if (Steps[step].Ready != null && !Steps[step].Ready()) return;
                Steps[step++].Run(); nextFrame = Time.frameCount + 30;
            }
            catch (Exception error) { failure = error.ToString(); Finish(); }
        }

        private static void LoadFixture()
        {
            Call("StopOriginalScenario", true);
            if (tutorialReview || homeHelpReview)
            {
                Persistent.StartNewGame(new LovePlusPlayerProfile("教程", "玩家", "きょう", "がく", 4, 6),
                    new DateTime(2026, 4, 6));
                Persistent.Progression.OpeningProfile.SetRoomStyle(1);
                Persistent.StoryMode.BeginOpening();
                Persistent.StoryMode.CompleteOpening();
                Persistent.Save();
            }
            else
            {
                var fixture = LovePlusSaveCodec.Deserialize(File.ReadAllText(source));
                // Ordinary ToDo browsing starts after the separate tutorial.
                var guide = LovePlusGuideState.Restore(fixture.guide) ?? LovePlusGuideState.CreateNew();
                guide.MarkTutorialSeen(36);
                fixture.guide = guide.Capture();
                Get<LovePlusJsonSaveStore>(host, "saveStore").Save(Persistent.SlotName, fixture);
            }
            Reload();
        }

        private static void Reload()
        {
            Need(Persistent.TryLoad(), "saved slot loads");
            Call("RecreateStoryModeSession");
            Call("StartOrContinueStory", true, false);
        }

        private static void BuildSteps()
        {
            // Two complete visits catch activation and destroyed-row registration regressions.
            for (var visit = 0; visit < 2; visit++)
            {
                var number = visit;
                Add("room My Data " + number, () => Click(Room, "Room Icon btn07"));
                if (number == 0) Add("acknowledge My Data Help", () => AcknowledgeHomeHelp(8, required: false));
                Add("ToDo overview " + number, () => Click(Todo, "ToDo List Button"));
                Add("active list " + number, () => Click(Todo, "Active ToDo Button"));
                if (number == 0) Add("active capture", () => CaptureImage("active"));
                Add("active tasks " + number, () =>
                {
                    AssertPage("ToDo Active Page"); AssertState();
                    var items = LovePlusTodoCatalog.Active(Persistent.ScenarioState, Persistent.Progression.Calendar.Day);
                    Need(items.Count > 0, "captured save has active tasks");
                    MarkAndClick(items[0], "ToDo Active Page");
                });
                if (number == 0) Add("detail capture", () => CaptureImage("detail"));
                Add("close active detail " + number, () =>
                {
                    Need(Find(Todo, "ToDo Detail Overlay").activeInHierarchy, "task opens detail");
                    AssertState();
                    Click(Todo, "Close Detail");
                });
                Add("second active task " + number, () =>
                {
                    var items = LovePlusTodoCatalog.Active(Persistent.ScenarioState, Persistent.Progression.Calendar.Day);
                    MarkAndClick(items[items.Count - 1], "ToDo Active Page");
                });
                Add("close second detail " + number, () => { AssertState(); Click(Todo, "Close Detail"); });
                Add("active back " + number, () => Click(Find(Todo, "ToDo Active Page"), "Back Button"));
                Add("history " + number, () => Click(Todo, "History ToDo Button"));
                if (number == 0) Add("history capture", () => CaptureImage("history"));
                Add("history back " + number, () =>
                {
                    AssertPage("ToDo History Page"); AssertState();
                    Click(Find(Todo, "ToDo History Page"), "Back Button");
                });
                Add("overview back " + number, () => Click(Find(Todo, "ToDo Overview Page"), "Back Button"));
                Add("status " + number, () => Click(Todo, "Status Button"));
                Add("status scroll " + number, () =>
                {
                    AssertPage("Achievement Status Page"); AssertState();
                    var scroll = Find(Todo, "Achievement Grid Panel").GetComponent<ScrollRect>();
                    var pointer = Pointer((RectTransform)scroll.transform);
                    pointer.scrollDelta = new Vector2(0, -3);
                    var hits = Raycast(pointer);
                    Need(ExecuteEvents.ExecuteHierarchy(hits[0].gameObject, pointer, ExecuteEvents.scrollHandler) != null,
                        "status receives raycast scroll");
                    if (number == 0) CaptureImage("status");
                });
                Add("status back " + number, () => Click(Find(Todo, "Achievement Status Page"), "Back Button"));
                Add("return room " + number, () => Click(Find(Todo, "ToDo Main Page"), "Back Button"));
                Add("room usable " + number, () =>
                {
                    Need(Room.activeInHierarchy && !Todo.activeInHierarchy, "back returns to room"); AssertState();
                    Need(Todo.GetComponentsInChildren<LovePlusWindowFrame>(true).All(g =>
                        g.GetComponents<CanvasRenderer>().Length == 1), "every shared grid has one renderer");
                });
            }
            Add("open manual save", () => Click(Room, "Room Icon btn08"));
            Add("acknowledge Save Help", () => AcknowledgeHomeHelp(12, required: false));
            Add("confirm manual save", () => Click(Get<Canvas>(host, "canvas").gameObject, "Myroom Save Yes Button"));
            Add("save without returning to title", () =>
            {
                Need(Get<LovePlusMyroomSaveDialog>(host, "roomSaveDialog").Stage ==
                    LovePlusMyroomSaveDialogStage.ReturnConfirmation, "save return question shown");
                Click(Get<Canvas>(host, "canvas").gameObject, "Myroom Save No Button");
            });
            Add("restore saved room", () => { AssertState(); Reload(); },
                () => !Get<LovePlusMyroomSaveDialog>(host, "roomSaveDialog").IsVisible);
            Add("restored My Data", () => { AssertState(); Click(Room, "Room Icon btn07"); });
            Add("restored overview", () => Click(Todo, "ToDo List Button"));
            Add("restored active list", () => Click(Todo, "Active ToDo Button"));
            Add("restored list back", () =>
            {
                AssertPage("ToDo Active Page"); AssertState();
                Click(Find(Todo, "ToDo Active Page"), "Back Button");
            });
            Add("restored overview back", () => Click(Find(Todo, "ToDo Overview Page"), "Back Button"));
            Add("restored room back", () => Click(Find(Todo, "ToDo Main Page"), "Back Button"));
            Add("natural sleep", () => { AssertState(); Click(Room, "Room Bar main_btn00"); });
            Add("acknowledge Sleep Help", () => AcknowledgeHomeHelp(10, required: false));
            Add("next day playable", () =>
            {
                Need(Persistent.Progression.Calendar.Day == expected.Progression.Calendar.Day + 1,
                    "sleep advances exactly one day");
                Need(Room.activeInHierarchy && Persistent.StoryMode.Phase == LovePlusStoryModePhase.Planning,
                    "natural sleep returns to next day's planning room");
                Click(Room, "Room Bar main_btn00");
            }, () => Persistent.Progression.Calendar.Day > expected.Progression.Calendar.Day && Room.activeInHierarchy);
            Add("acknowledge next day schedule help", () =>
            {
                var help = Get<RectTransform>(host, "roomHelp");
                if (help != null) Click(help.gameObject, "Information Confirm");
            });
            AddFriendScheduleTutorialSteps(capture: false);
            Add("next day schedule", () =>
            {
                Need(Get<GameObject>(host, "dailyRoot").activeInHierarchy, "next-day schedule opens");
                CaptureImage("next-day-schedule");
            }, () => !Get<LovePlusMyroomMenuTransition>(host, "roomMenuTransition").IsPlaying);
        }

        private static void BuildHomeHelpSteps()
        {
            Get<LovePlusGameSettingsState>(host, "gameSettings").ShowHelpEveryTime = false;
            sawWhiteSaveTransition = false;
            foreach (var (title, control, index, destination, back) in new[]
            {
                ("schedule", "Room Bar main_btn00", 7, "dailyRoot", "返回"),
                ("mail", "Room Bar main_btn01", 9, "friendMailRoot", "返回")
            })
            {
                GameObject Destination() => Get<GameObject>(host, destination);
                Add("open " + title + " help", () => Click(Room, control), () => Room.activeInHierarchy);
                Add("acknowledge " + title + " help", () =>
                {
                    var help = Get<RectTransform>(host, "roomHelp");
                    Need(help != null && help.GetComponentInChildren<LovePlusInformationDialog>().name == "Room Help " + index &&
                        Persistent.Guide.HasSeenHelp(index) && !Destination().activeInHierarchy, "original one-time Help before destination");
                    CaptureImage("friend-" + title + "-help");
                    Click(help.gameObject, "Information Confirm");
                });
                if (title == "schedule") AddFriendScheduleTutorialSteps(capture: true);
                if (title == "mail") AddMailSlideSteps();
                Add("return from " + title, () => Click(Destination(), back), () => Destination().activeInHierarchy);
                Add("reopen " + title, () => Click(Room, control), () => Room.activeInHierarchy);
                Add("return from " + title + " without another Help", () =>
                    Click(Destination(), back), () => Destination().activeInHierarchy);
            }
            Add("open first Settings Help", () => Click(Room, "Room Icon btn09"));
            Add("acknowledge Settings Help", () =>
            {
                AcknowledgeHomeHelp(11);
                Need(Get<LovePlusMyroomMenuTransition>(host, "roomMenuTransition").IsPlaying,
                    "Settings must start the room departure animation before opening");
            });
            var settings = Get<LovePlusGameSettingsOverlay>(host, "settingsOverlay");
            Add("return from Settings", () => Click(Get<Canvas>(host, "canvas").gameObject, "Settings Back Button"),
                () => settings.IsVisible);
            Add("reopen Settings without Help", () =>
            {
                Click(Room, "Room Icon btn09");
                Need(Get<RectTransform>(host, "roomHelp") == null, "Settings Help must be shown once");
            }, () => !settings.IsVisible);
            Add("return from Settings again", () => Click(Get<Canvas>(host, "canvas").gameObject, "Settings Back Button"),
                () => settings.IsVisible);

            Add("open first My Data Help", () => Click(Room, "Room Icon btn07"), () => !settings.IsVisible);
            Add("acknowledge My Data Help", () =>
            {
                AcknowledgeHomeHelp(8);
                Need(Get<LovePlusMyroomMenuTransition>(host, "roomMenuTransition").IsPlaying,
                    "My Data must start the room departure animation before opening");
            });
            Add("decline ToDo tutorial", () => Click(Todo, "Information Cancel"), () => Todo.activeInHierarchy);
            foreach (var (page, button, destination) in new[]
            {
                ("ToDo Main Page", "ToDo List Button", "ToDo Overview Page"),
                ("ToDo Overview Page", "Active ToDo Button", "ToDo Active Page"),
                ("ToDo Overview Page", "History ToDo Button", "ToDo History Page"),
                ("ToDo Main Page", "Status Button", "Achievement Status Page")
            })
            {
                Add("slide to " + destination, () =>
                {
                    Click(Find(Todo, page), button);
                    Need(LovePlusMenuSlide.IsPlaying(Find(Todo, page).transform) &&
                        !Todo.transform.Find(destination).gameObject.activeInHierarchy, "menu slides before its destination is visible");
                });
                if (button == "ToDo List Button") continue;
                Add("return from " + destination, () => Click(Find(Todo, destination), "Back Button"),
                    () => Find(Todo, destination).activeInHierarchy);
                if (button == "History ToDo Button")
                    Add("return from ToDo overview", () => Click(Find(Todo, "ToDo Overview Page"), "Back Button"));
            }
            Add("return from My Data", () => Click(Find(Todo, "ToDo Main Page"), "Back Button"));
            AddSaveAndReloadSteps();
            Add("saved new Home Help flags", () =>
                Need(new[] { 8, 11, 12 }.All(Persistent.Guide.HasSeenHelp), "manual save retains all three Help flags"));
            Add("open schedule after reload", () => Click(Room, "Room Bar main_btn00"), () => Room.activeInHierarchy);
            var schedule = Get<GameObject>(host, "dailyRoot");
            Add("saved schedule tutorial suppressed", () =>
            {
                Need(new[] { 16, 17, 18 }.All(Persistent.Guide.HasSeenTutorial) &&
                    !schedule.GetComponentsInChildren<LovePlusInformationDialog>().Any(), "read-back guide suppresses all three pages");
                Click(schedule, "返回");
            }, () => schedule.activeInHierarchy);
            Add("reopen Save without Help", () =>
            {
                sawWhiteSaveTransition = false;
                Click(Room, "Room Icon btn08");
                Need(Get<RectTransform>(host, "roomHelp") == null, "Save Help must be shown once");
            }, () => Room.activeInHierarchy);
            var canvas = Get<Canvas>(host, "canvas");
            var save = Get<LovePlusMyroomSaveDialog>(host, "roomSaveDialog");
            Add("save from the room again", () => Click(canvas.gameObject, "Myroom Save Yes Button"),
                () => save.Stage == LovePlusMyroomSaveDialogStage.SaveConfirmation);
            Add("request title after saving", () => Click(canvas.gameObject, "Myroom Save Yes Button"),
                () => save.Stage == LovePlusMyroomSaveDialogStage.ReturnConfirmation);
            Add("return to title through white cover", () =>
                Need(sawWhiteSaveTransition && !Room.activeInHierarchy, "Save and Return also uses the white cover"),
                () => Get<GameObject>(host, "titleRoot").activeInHierarchy &&
                    canvas.GetComponent<LovePlusScreenTransition>()?.IsRunning != true);
        }

        private static void AddMailSlideSteps()
        {
            var ui = Get<LovePlusFriendMailUi>(host, "friendMailUi");
            foreach (var (name, destination) in new[]
            {
                ("Pts_MailBtn00", LovePlusFriendMailUi.Page.Inbox),
                ("Pts_MailBtn01", LovePlusFriendMailUi.Page.Contacts)
            })
            {
                Add("slide Mail to " + destination, () =>
                {
                    Click(ui.gameObject, name);
                    Need(ui.CurrentPage == LovePlusFriendMailUi.Page.Menu &&
                        LovePlusMenuSlide.IsPlaying(Find(ui.gameObject, "Mail Menu").transform),
                        "Mail menu must slide before replacing the page");
                }, () => ui.gameObject.activeInHierarchy);
                Add("return from " + destination, () => Click(ui.gameObject, "返回"),
                    () => ui.CurrentPage == destination);
            }
        }

        private static void AcknowledgeHomeHelp(int index, bool required = true)
        {
            var help = Get<RectTransform>(host, "roomHelp");
            if (!required && help == null) return;
            Need(help != null && help.GetComponentInChildren<LovePlusInformationDialog>().name == "Room Help " + index &&
                Persistent.Guide.HasSeenHelp(index), "original one-time Help " + index);
            if (!required) expected.Guide.MarkHelpSeen(index);
            Click(help.gameObject, "Information Confirm");
        }

        private static void AddFriendScheduleTutorialSteps(bool capture)
        {
            var schedule = Get<GameObject>(host, "dailyRoot");
            foreach (var page in new[] { 1, 2, 3 })
            {
                Add("schedule tutorial page " + page, () =>
                {
                    var tutorial = schedule.GetComponentsInChildren<LovePlusInformationDialog>().SingleOrDefault();
                    if (!capture && tutorial == null) return;
                    Need(tutorial != null && tutorial.name == "Tutorial Page " + page && Persistent.Guide.HasSeenTutorial(15 + page),
                        "Friend Schedule tutorial page order and seen on appearance");
                    if (capture)
                    {
                        var debug = Get<GameObject>(host, "scenarioDebugToggleRoot");
                        var active = debug != null && debug.activeSelf;
                        if (active) debug.SetActive(false);
                        try { CaptureImage("friend-schedule-tutorial-" + page); }
                        finally { if (active) debug.SetActive(true); }
                    }
                    Click(tutorial.gameObject, "Information Confirm");
                }, () => schedule.activeInHierarchy);
            }
        }

        private static void BuildTutorialSteps()
        {
            Add("open room My Data", () => Click(Room, "Room Icon btn07"));
            Add("acknowledge My Data Help", () => AcknowledgeHomeHelp(8));
            foreach (var page in new[] { 1, 2, 3, 5 })
            {
                Add("tutorial page " + page, () =>
                {
                    var dialog = Todo.GetComponentsInChildren<LovePlusInformationDialog>().Single();
                    Need(dialog.name == "Tutorial Page " + page, "tutorial page is in original order");
                    Need(Persistent.Guide.HasSeenTutorial(35 + page) && !Persistent.Guide.HasSeenTutorial(39),
                        "shown page is marked on entry and removed page remains unread");
                    Need(dialog.ConfirmButton.Label.text == (page == 1 ? "是" : page == 5 ? "O K" : "下一步") &&
                        dialog.CancelButton.gameObject.activeInHierarchy == (page == 1), "tutorial uses the original button kind");
                    CaptureImage("todo-tutorial-" + page);
                    Click(dialog.gameObject, "Information Confirm");
                }, () => Todo.activeInHierarchy);
            }
            Add("tutorial releases My Data", () =>
            {
                Need(!Todo.GetComponentsInChildren<LovePlusInformationDialog>().Any(), "tutorial overlay closed");
                CaptureImage("todo-menu-after-tutorial");
                Click(Todo, "ToDo List Button");
            });
            Add("return from ToDo list", () => Click(Find(Todo, "ToDo Overview Page"), "Back Button"));
            Add("return to room", () => Click(Find(Todo, "ToDo Main Page"), "Back Button"));
            AddSaveAndReloadSteps();
            Add("open My Data after reload", () => Click(Room, "Room Icon btn07"), () => Room.activeInHierarchy);
            Add("saved tutorial suppressed", () =>
            {
                Need(new[] { 36, 37, 38, 40 }.All(Persistent.Guide.HasSeenTutorial) && !Persistent.Guide.HasSeenTutorial(39) &&
                    !Todo.GetComponentsInChildren<LovePlusInformationDialog>().Any(), "saved per-page history suppresses replay");
                Click(Todo, "ToDo List Button");
            }, () => Todo.activeInHierarchy);
        }

        private static void AddSaveAndReloadSteps()
        {
            Add("open manual save", () => Click(Room, "Room Icon btn08"));
            Add("acknowledge Save Help", () => AcknowledgeHomeHelp(12));
            Add("confirm manual save", () => Click(Get<Canvas>(host, "canvas").gameObject, "Myroom Save Yes Button"),
                () => Get<LovePlusMyroomSaveDialog>(host, "roomSaveDialog").Stage == LovePlusMyroomSaveDialogStage.SaveConfirmation);
            Add("stay in room", () => Click(Get<Canvas>(host, "canvas").gameObject, "Myroom Save No Button"),
                () => Get<LovePlusMyroomSaveDialog>(host, "roomSaveDialog").Stage == LovePlusMyroomSaveDialogStage.ReturnConfirmation);
            Add("reload actual save", () =>
            {
                if (homeHelpReview) Need(sawWhiteSaveTransition, "saving must show the common white cover before returning");
                Reload();
            }, () => !Get<LovePlusMyroomSaveDialog>(host, "roomSaveDialog").IsVisible &&
                Get<Canvas>(host, "canvas").GetComponent<LovePlusScreenTransition>()?.IsRunning != true);
        }

        private static void MarkAndClick(LovePlusTodoSnapshot item, string page)
        {
            LovePlusTodoCatalog.MarkSeen(expected.ScenarioState, item);
            Click(Find(Todo, page), "ToDo " + item.Definition.QuestId);
        }

        private static LovePlusSaveDocument Capture() => LovePlusSaveCodec.Capture(Persistent.Progression,
            Persistent.ScenarioState, 0, DateTimeOffset.UnixEpoch, Persistent.StoryMode, Persistent.Guide);

        private static void AssertState()
        {
            var want = LovePlusSaveCodec.Capture(expected.Progression, expected.ScenarioState, 0,
                DateTimeOffset.UnixEpoch, expected.StoryMode, expected.Guide);
            var actual = JObject.FromObject(Capture());
            var target = JObject.FromObject(want);
            // The real Home owner keeps ticking even with an empty mail queue. Do not pause the
            // host or alter that production state to make UI comparisons deterministic.
            foreach (var snapshot in new[] { actual, target })
            {
                var friend = (JObject)snapshot["progression"]["friend_mode"];
                friend.Remove("pending_mail_elapsed_units");
                friend.Remove("pending_mail_suppress_next_pulse");
            }
            var same = JToken.DeepEquals(actual, target);
            if (!same)
            {
                File.WriteAllText(Path.Combine(output, "state-actual.json"), actual.ToString());
                File.WriteAllText(Path.Combine(output, "state-expected.json"), target.ToString());
            }
            Need(same,
                "browsing preserves progression, quest records, story, flags, Guide and RNG; only existing viewed-NEW and empty-mail clock bookkeeping change");
        }

        private static void AssertPage(string name) => Need(Find(Todo, name).activeInHierarchy, name + " visible");
        private static void CaptureImage(string name) => LovePlusScenarioCapture.Capture(host, output, name, 540, 960);
        private static void Add(string name, Action action, Func<bool> ready = null) => Steps.Add((() =>
        { action(); Completed.Add(name); Debug.Log("LOVEPLUS_TODO_INPUT_STEP: " + name); }, ready));

        private static PointerEventData Pointer(RectTransform rect)
        {
            var canvas = rect.GetComponentInParent<Canvas>().rootCanvas;
            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            if (camera != null) camera.Render();
            return new PointerEventData(EventSystem.current)
            {
                position = RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(rect.rect.center)),
                button = PointerEventData.InputButton.Left
            };
        }

        private static List<RaycastResult> Raycast(PointerEventData pointer)
        {
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, hits);
            Need(hits.Count > 0, "pointer hits a graphic");
            pointer.pointerCurrentRaycast = hits[0];
            return hits;
        }

        private static void Click(GameObject parent, string name)
        {
            Canvas.ForceUpdateCanvases();
            var expectedTarget = Find(parent, name);
            if (expectedTarget.TryGetComponent<LovePlusMyroomButtonAnimator>(out _) &&
                expectedTarget.GetComponentInChildren<LovePlusIconMenuItem>() is LovePlusIconMenuItem shared)
                expectedTarget = shared.gameObject;
            var pointer = Pointer((RectTransform)expectedTarget.transform);
            var hit = Raycast(pointer)[0].gameObject;
            var target = ExecuteEvents.GetEventHandler<IPointerClickHandler>(hit);
            Need(target == expectedTarget, name + " is the first raycast click target, got " + target?.name);
            ExecuteEvents.ExecuteHierarchy(hit, pointer, ExecuteEvents.pointerDownHandler);
            ExecuteEvents.ExecuteHierarchy(hit, pointer, ExecuteEvents.pointerUpHandler);
            ExecuteEvents.Execute(target, pointer, ExecuteEvents.pointerClickHandler);
        }

        private static GameObject Find(GameObject root, string name) => root.GetComponentsInChildren<Transform>(true)
            .Single(t => t.name == name && t.gameObject.activeInHierarchy).gameObject;
        private static T Get<T>(object owner, string field) => (T)owner.GetType().GetField(field, Private).GetValue(owner);
        private static object Call(string name, params object[] args) => typeof(LovePlusDemoBootstrap)
            .GetMethod(name, Private).Invoke(host, args);
        private static void Need(bool value, string message)
        { if (!value) throw new InvalidOperationException("ToDo input: " + message); }
        private static string Hash(string path) => BitConverter.ToString(SHA256.Create().ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant();
        private static void Log(string message, string stack, LogType type)
        { if (type is LogType.Exception or LogType.Assert) failure ??= message + "\n" + stack; }
        private static void Finish()
        {
            if (stopping) return;
            if (inputCamera != null)
            {
                var canvas = Get<Canvas>(host, "canvas");
                canvas.renderMode = previousMode; canvas.worldCamera = previousCamera; canvas.planeDistance = previousPlane;
                inputCamera.targetTexture = null;
                UnityEngine.Object.DestroyImmediate(inputCamera.gameObject); inputCamera = null;
            }
            if (inputTarget != null)
            {
                inputTarget.Release(); UnityEngine.Object.DestroyImmediate(inputTarget); inputTarget = null;
            }
            stopping = true; EditorApplication.update -= Tick; EditorApplication.isPlaying = false;
        }
    }
}
