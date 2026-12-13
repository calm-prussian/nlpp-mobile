using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    //Legal initial slot3 fixture; all later departure, cancellation, script
    //choices and publication use the actual production UI/runtime.
    public static class LovePlusNaturalTravelDreamUiSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static LovePlusDemoBootstrap demo;
        private static string output, previousRoot, failure, entryDisk, resumeCheckpoint;
        private static bool previousStartup, previousOptionsEnabled, stopping, cancelled, captured;
        private static EnterPlayModeOptions previousOptions;
        private static int phase, lastFrame, girl, kind, dialogues, choices, completedScripts, archiveIndex, clockAdvances, meals, foodInputs, pointerWaits;
        private static DateTime fixtureClock;
        private static bool returnConfirmed, earlyDepartureChecked;
        private static bool requirePreface, prefaceVisible;
        private static byte prefaceArchiveIndex;
        private static int dreamBlows;
        private static readonly List<int> dreamScenes = new List<int>();
        private static int dreamCaptureScene;
        private static double dreamVisibleSince;
        private static long foodTicket;
        private static int foodPointerPhase;
        private static LovePlusPhotographySession photographedOwner;
        private static int photographs;
        private static readonly List<ulong> homeEventTokens = new List<ulong>();
        private static readonly HashSet<ScenarioRuntime> homeEventSeen = new HashSet<ScenarioRuntime>();
        private static LovePlusRenewalUiInputDriver homeEventInput;
        private static int homeEventAdvances, homeEventChoices;
        private static double nextHomeEventInput;
        private static uint photographCountBefore;
        private static bool photographyCancelled;
        private static readonly List<object> boundaries = new List<object>();
        private static double deadline, nextInput, visibleSince, nextStatus;
        private static RenderTexture portraitTarget;
        private static GameObject portraitCameraHost;

        public static void RunFromCommandLine()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                throw new InvalidOperationException("Natural travel requires graphics; no -nographics or -quit.");
            LovePlus.Scenario.Editor.LoverHomeAvailabilitySmokeTest.RunFromCommandLine();
            girl = ReadInteger("LOVEPLUS_TRAVEL_UI_GIRL", 0, 0, 2);
            kind = ReadInteger("LOVEPLUS_TRAVEL_UI_KIND", 2, 2, 3);
            requirePreface = ReadInteger("LOVEPLUS_TRAVEL_UI_REQUIRE_PREFACE", 0, 0, 1) == 1;
            resumeCheckpoint = Environment.GetEnvironmentVariable("LOVEPLUS_TRAVEL_UI_RESUME_CHECKPOINT");
            prefaceArchiveIndex = (byte)(kind == 2 ? 57 : 83); // Original 59fe38 index.
            prefaceVisible = false;
            output = Path.GetFullPath("build/natural-travel-dream-ui/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(output);
            previousRoot = Environment.GetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT");
            Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", Path.Combine(output, "saves"));
            previousStartup = LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests;
            LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests = false;
            previousOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled; previousOptions = EditorSettings.enterPlayModeOptions;
            EditorSceneManager.OpenScene("Assets/LovePlusDemo/Scenes/LovePlusDemo.unity");
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            fixtureClock = new DateTime(2012, 4, 15, 7, 59, 0);
            completedScripts = clockAdvances = meals = foodInputs = pointerWaits = 0;
            dreamScenes.Clear(); dreamCaptureScene = dreamBlows = 0; dreamVisibleSince = 0;
            foodTicket = -1; foodPointerPhase = 0; returnConfirmed = earlyDepartureChecked = false; boundaries.Clear();
            photographedOwner = null; photographs = 0; photographyCancelled = false;
            homeEventTokens.Clear(); homeEventSeen.Clear(); homeEventInput = null;
            homeEventAdvances = homeEventChoices = 0; nextHomeEventInput = 0;
            nextStatus = 0; phase = 0; lastFrame = -1; dialogues = choices = 0; stopping = cancelled = captured = false; failure = null; demo = null;
            AssetDatabase.DisallowAutoRefresh(); EditorApplication.LockReloadAssemblies();
            Application.logMessageReceived += OnLog; EditorApplication.playModeStateChanged += StateChanged;
            EditorApplication.isPlaying = true;
        }
        private static void StateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode)
            { deadline = EditorApplication.timeSinceStartup + 2400; EditorApplication.update += Tick; }
            else if (state == PlayModeStateChange.EnteredEditMode && stopping)
            {
                EditorApplication.playModeStateChanged -= StateChanged; Application.logMessageReceived -= OnLog;
                EditorApplication.UnlockReloadAssemblies(); AssetDatabase.AllowAutoRefresh();
                Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", previousRoot);
                LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests = previousStartup;
                LovePlusRecipeBankUiProbe.Flush(output);
                EditorSettings.enterPlayModeOptionsEnabled = previousOptionsEnabled; EditorSettings.enterPlayModeOptions = previousOptions;
                File.WriteAllText(Path.Combine(output, "report.json"), JsonConvert.SerializeObject(new
                { passed = failure == null, failure, girl, kind, phase, cancelled, captured, dialogues, choices,
                    completedScripts, clockAdvances, meals, foodInputs, pointerWaits, earlyDepartureChecked, returnConfirmed, returnClock = returnConfirmed ? fixtureClock.ToString("O") : null, boundaries,
                    dreamScenes, dreamBlows, photographs, photographyCancelled, homeEventTokens, homeEventAdvances, homeEventChoices, requirePreface, prefaceVisible, resumedCheckpoint = resumeCheckpoint != null, completedTrip=returnConfirmed && failure==null, scope = "Original due queue with TripDream visuals, actual choices, touch blow input when reached, and disk reload. Fresh runs also validate departure and cancellation. Food and photography inputs are covered only if reached." }, Formatting.Indented));
                EditorApplication.Exit(failure == null ? 0 : 1);
            }
        }
        private static void Tick()
        {
            try
            {
                if (failure != null) { Finish(); return; }
                if (Time.frameCount == lastFrame) return; lastFrame = Time.frameCount;
                if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("Natural travel UI timed out at phase " + phase);
                if (demo == null) demo = UnityEngine.Object.FindObjectOfType<LovePlusDemoBootstrap>();
                LovePlusRecipeBankUiProbe.Observe(demo, output);
                if (demo == null || !Get<bool>("demoInitialized")) return;
                var live = Get<LovePlusPersistentSession>("persistentSession");
                if (phase == 0) { Initialize(live); phase = resumeCheckpoint == null ? 1 : 5; return; }
                if (EditorApplication.timeSinceStartup >= nextStatus)
                {
                    nextStatus = EditorApplication.timeSinceStartup + 20;
                    var progressVm = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
                    Debug.Log("LOVEPLUS_TRAVEL_UI_PROGRESS phase=" + phase + " completed=" + completedScripts + " wait=" +
                        progressVm?.PendingTicket?.Label + " status=" + progressVm?.Status +
                        " title=" + Get<LovePlusTitlePresentationController>("titlePresentation")?.Phase +
                        " buttons=" + string.Join(",", Buttons().Take(16).Select(button => button.transform.parent.name)));
                }
                if ((phase == 1 || phase == 7 && returnConfirmed && Get<LovePlusLoverTravelSession>("loverTravelSession") == null) &&
                    DriveHomeEvent()) return;
                if (EditorApplication.timeSinceStartup < nextInput) return;
                nextInput = EditorApplication.timeSinceStartup + .12;
                if (phase == 1)
                {
                    if (LovePlusLoverTelephoneManagerSession.For(live.ScenarioState).IsRinging) return;
                    Require(Get<int>("loverHomePrimaryChoice") == 0x13, "Travel day did not expose the original trip pane.");
                    if (LovePlusMyroomUiInput.TryClick(Get<Canvas>("canvas"), "Room Bar main_btn00")) phase = earlyDepartureChecked ? 2 : 9;
                    return;
                }
                if (phase == 9)
                {
                    if (Get<LovePlusMyroomMenuTransition>("roomMenuTransition").IsPlaying) return;
                    Require(Get<GameObject>("loverHomeRoot").activeInHierarchy && Get<LovePlusLoverTravelSession>("loverTravelSession") == null &&
                        Get<LovePlusSkipSession>("skipSession") == null && live.Progression.LoverMode.Appointments.Record(3).IsActive &&
                        live.ScenarioState.ReadU8Flag(0x0400083b) == 0, "Early trip click consumed the appointment or entered a different mode.");
                    earlyDepartureChecked = true; Capture("early-departure-home");
                    fixtureClock = fixtureClock.Date.AddHours(8); phase = 1; return;
                }
                var travel = Get<LovePlusLoverTravelSession>("loverTravelSession");
                if (phase == 2)
                {
                    Require(Get<LovePlusSkipSession>("skipSession") == null, "Trip pane incorrectly dispatched SkipModeHome.");
                    if (travel?.HomeOpened != true) return;
                    Require(!live.Progression.LoverMode.Appointments.Record(3).IsActive && live.ScenarioState.ReadU8Flag(0x0400083b) == kind,
                        "Actual departure did not publish slot3 consumption/travel flag.");
                    Require(live.StoryMode.LoverTravel.Record(girl, travel.ArchiveIndex).events.Length == 0, "Departure fabricated a completed event.");
                    archiveIndex = travel.ArchiveIndex; Capture("departure-home"); AdvanceToDue(travel); entryDisk = ReadDisk();
                    if (Click("开始当前行程")) { phase = 3; visibleSince = 0; } return;
                }
                var runtime = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
                if (phase == 3)
                {
                    if (runtime?.PendingTicket?.Kind != ScenarioTicketKind.Dialogue || !Get<LovePlusExternalModelCommandSession>("scenarioFashionSession").HasLoadedExternalModel) return;
                    if (visibleSince == 0) visibleSince = EditorApplication.timeSinceStartup;
                    if (EditorApplication.timeSinceStartup - visibleSince < .5) return;
                    Capture("original-dialogue-before-cancel"); captured = true;
                    Require(ReadDisk() == entryDisk, "Partial travel script changed disk state.");
                    if (Click("退出本段")) { cancelled = true; phase = 4; } return;
                }
                if (phase == 4)
                {
                    //The real exit starts asynchronous Title preparation.
                    //FileSelect cannot resume until Title is ready; exercising
                    //its touch/menu boundary prevents a late Title publication
                    //from replacing this fixture's direct-load resume prompt.
                    var title = Get<LovePlusTitlePresentationController>("titlePresentation");
                    if (Get<bool>("titleLoading")) return;
                    if (title.Phase == LovePlusTitlePhase.TouchStart)
                    {
                        var touch = Buttons().FirstOrDefault(button => button.transform.parent.name == "Title Fullscreen Touch Surface");
                        if (touch != null) ClickVisibleChoice(touch);
                        return;
                    }
                    if (title.Phase != LovePlusTitlePhase.Menu) return;
                    Debug.Log("LOVEPLUS_TRAVEL_TITLE_RESUME_READY actual touch/menu boundary before direct disk reload");
                    Require(ReadDisk() == entryDisk, "Cancelling travel published its partial script.");
                    Require(live.TryLoad(), "Departure boundary could not reload.");
                    // This fixture reloads its saved boundary directly. Retire
                    // the Title page started by the real exit before resuming,
                    // just as the normal FileSelect caller does.
                    Get<LovePlusTitlePresentationController>("titlePresentation").Hide();
                    Call("RecreateStoryModeSession"); Call("StartOrContinueStory", true, true); phase = 5; return;
                }
                if (phase == 5) { if (Click("继续旅行")) phase = 6; return; }
                if (phase == 6)
                {
                    if (travel?.HomeOpened == true)
                    {
                        AdvanceToDue(travel);
                        if (resumeCheckpoint != null) entryDisk = ReadDisk();
                        if (Click("开始当前行程")) phase = 7;
                    }
                    return;
                }
                if (phase == 7)
                {
                    if (returnConfirmed && travel == null)
                    {
                        Require(completedScripts > 0 && clockAdvances > 0 && dialogues > 0 &&
                            (cancelled || resumeCheckpoint != null) && dreamScenes.Count > 0,
                            "Actual travel return lacked original scripts, dream presentation or cancellation coverage.");
                        var record = live.StoryMode.LoverTravel.Record(girl, archiveIndex);
                        Require(record.status == 2 && record.events.Length == completedScripts && live.ScenarioState.ReadU8Flag(0x0400083b) == 0,
                            "Actual return notice did not publish completed travel.");
                        if (requirePreface)
                            Require(prefaceVisible && record.events.Count(item => item.second_day == 1 &&
                                item.script_index == prefaceArchiveIndex) == 1,
                                "The second-day preface did not display and record exactly once.");
                        var saved = JsonConvert.SerializeObject(live.StoryMode.LoverTravel.CaptureSnapshot());
                        Require(Get<Canvas>("canvas").GetComponentsInChildren<Transform>(true).All(value => value.name != "Travel Exit"),
                            "Returned Home retained an orphaned travel exit control.");
                        Capture("returned-home");
                        Require(live.TryLoad(), "Returned travel save could not reload from disk.");
                        VerifyPublishedPhotographs(live);
                        Require(JsonConvert.SerializeObject(live.StoryMode.LoverTravel.CaptureSnapshot()) == saved &&
                            live.ScenarioState.ReadU8Flag(0x0400083b) == 0, "Return archive/flags changed on disk reload.");
                        phase = 8; Finish(); return;
                    }
                    var panel = Get<GameObject>("loverTravelRoot");
                    if (travel?.ReturnNoticePending == true)
                    {
                        Require(panel.GetComponentsInChildren<Text>().Any(text => text.name == "Original Notice" &&
                            text.text == LovePlusFriendMailTextCatalog.LoadFromResources().Resolve(0x1901,
                                LovePlusLoverTravelReturn.CompletionNoticeTextIndex)),
                            "Travel return notice lost its original group52/item5 text.");
                        Capture("original-return-notice");
                        if (Click("确定")) returnConfirmed = true;
                        return;
                    }
                    if (travel != null && !travel.HasActiveScript && panel?.activeInHierarchy == true)
                    {
                        var exits = Get<Canvas>("canvas").GetComponentsInChildren<Transform>(true).Where(value => value.name == "Travel Exit").ToArray();
                        Require(exits.Length <= 1 && exits.All(value => !value.gameObject.activeInHierarchy),
                            "Travel Home retained duplicate or visible per-script exit controls.");
                        var recorded = live.StoryMode.LoverTravel.Record(girl, archiveIndex).events.Length;
                        if (recorded > completedScripts)
                        {
                            Require(recorded == completedScripts + 1 && ReadDisk() != entryDisk,
                                "A natural travel script was skipped or did not publish its own task70 boundary.");
                            completedScripts = recorded;
                            VerifyPublishedPhotographs(live);
                            boundaries.Add(new { completedScripts, clock = fixtureClock, token = travel.Queue.FirstToken.ToString("x16") });
                            Capture("completed-event-" + completedScripts);
                            entryDisk = ReadDisk();
                        }
                        if (travel.CanBeginReturn) { Click("结束旅行"); return; }
                        if (travel.Queue.FirstToken == 0)
                        {
                            Require(fixtureClock.Date == travel.Departure.Date, "Empty second-day queue lacked the original return boundary.");
                            // The first second-day event expires at 06:29:59. Starting
                            // after that window can produce an empty original queue.
                            fixtureClock = fixtureClock.Date.AddDays(1).AddHours(requirePreface ? 6 : 8); clockAdvances++;
                            Require(Click("刷新行程"), "Actual travel refresh button was not pointer reachable.");
                            return;
                        }
                        AdvanceToDue(travel);
                        Click("开始当前行程"); return;
                    }
                    var dream=Get<LovePlusTravelDreamSession>("travelDreamSession");
                    if (dream?.Frame?.GameRequested == true)
                    {
                        var blow = Buttons().FirstOrDefault(button => button.name == "Travel Dream Blow");
                        if (blow != null && ClickVisibleChoice(blow))
                        {
                            if (dreamBlows++ == 0) Capture("trip-dream-blow-input");
                        }
                        return;
                    }
                    if(dream?.Frame?.State==2 && runtime?.PendingTicket?.Kind==ScenarioTicketKind.Dialogue)
                    {
                        var scene=(int)dream.Frame.Scene;
                        if(dreamCaptureScene!=scene){dreamCaptureScene=scene;dreamVisibleSince=EditorApplication.timeSinceStartup;}
                        if(!dreamScenes.Contains(scene))
                        {
                            if(EditorApplication.timeSinceStartup-dreamVisibleSince<.6)return;
                            Require(Get<Canvas>("canvas").GetComponentsInChildren<Transform>().Any(t=>t.name=="Original TripDream Portrait Aperture"),"Active TripDream has no real graph aperture.");
                            Capture("original-dream-scene-"+scene);dreamScenes.Add(scene);
                        }
                    }
                    if (DrivePhotography(travel, runtime)) return;
                    if (DriveFood(travel, runtime)) return;
                    if (runtime?.PendingTicket?.Kind == ScenarioTicketKind.Dialogue)
                    {
                        if (Get<UnityScenarioPresentationSink>("scenarioPresentation").ForceAutoMessage)
                        {
                            if (!prefaceVisible && Get<LovePlusCapsuleStaffRoll>("loverTravelPreface")?.VisibleModeForCapture() == 2)
                            { prefaceVisible = true; Capture("second-day-preface"); }
                            return;
                        }
                        Call("OnScenarioAdvance"); dialogues++;
                    }
                    else if (runtime?.PendingTicket?.Kind == ScenarioTicketKind.Choice)
                    { var button = Buttons().FirstOrDefault(value => value.name == "Scenario Choice 1"); if (button != null && ClickVisibleChoice(button)) choices++; }
                    else if (runtime?.PendingTicket?.Kind == ScenarioTicketKind.Touch)
                    {
                        Require(Get<LovePlusExternalModelCommandSession>("scenarioFashionSession").HasLoadedExternalModel,
                            "Travel raw-touch wait has no visible original actor.");
                        if (ScenarioTouchUiDriver.TryPressBody(Get<UnityScenarioTouchSink>("touchPresentation"))) pointerWaits++;
                    }
                }
            }
            catch (Exception error) { failure = error.ToString(); Finish(); }
        }
        private static bool DriveHomeEvent()
        {
            var scheduler = Get<LovePlusStoryModeSession>("storyModeSession");
            if (scheduler?.IsExecutingLoverHomeInterrupt != true) return false;
            var token = scheduler.CurrentExecutingEvent.Token;
            if (!homeEventTokens.Contains(token)) homeEventTokens.Add(token);
            var runtime = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
            Require(runtime?.Status != ScenarioRuntimeStatus.Faulted, "Home event around travel failed: " + runtime?.Error);
            if (runtime == null) return true;
            if (homeEventInput == null) homeEventInput = new LovePlusRenewalUiInputDriver(demo, Capture);
            homeEventInput.Tick();
            if (EditorApplication.timeSinceStartup < nextHomeEventInput) return true;
            nextHomeEventInput = EditorApplication.timeSinceStartup + .12;
            var ticket = runtime.PendingTicket;
            if (ticket?.Kind == ScenarioTicketKind.Dialogue)
            {
                if (homeEventSeen.Add(runtime)) Capture("travel-home-event-" + token.ToString("x16"));
                homeEventAdvances++; Call("OnScenarioAdvance");
            }
            else if (ticket?.Kind == ScenarioTicketKind.Choice)
            {
                var button = Buttons().FirstOrDefault(value => value.name == "Scenario Choice 1");
                if (button != null && ClickVisibleChoice(button)) homeEventChoices++;
            }
            else if (ticket?.Kind == ScenarioTicketKind.Touch &&
                !ReferenceEquals(ticket, Get<LovePlusLoverScheduledSkinshipSession>("scheduledInteraction")?.Host.ResultTicket))
                ScenarioTouchUiDriver.TryPressBody(Get<UnityScenarioTouchSink>("touchPresentation"));
            return true;
        }

        private static void Initialize(LovePlusPersistentSession persistent)
        {
            typeof(LovePlusDemoBootstrap).GetField("loverEditorClock", Private).SetValue(demo, (Func<DateTime>)(() => fixtureClock));
            portraitTarget = new RenderTexture(720, 1592, 24);
            portraitCameraHost = new GameObject("Travel Portrait Input", typeof(Camera));
            var camera = portraitCameraHost.GetComponent<Camera>(); camera.enabled = false; camera.targetTexture = portraitTarget;
            camera.transform.position = new Vector3(0, 0, -10);
            var canvas = Get<Canvas>("canvas"); canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1;
            Call("StopOriginalScenario", true);
            if (resumeCheckpoint != null)
            {
                var saves = Path.Combine(output, "saves");
                Directory.CreateDirectory(saves);
                File.Copy(resumeCheckpoint, Path.Combine(saves, persistent.SlotName + ".json"));
                Require(persistent.TryLoad(), "The original travel checkpoint could not be loaded.");
                archiveIndex = (int)persistent.ScenarioState.ReadU8Flag(0x04000889);
                Require(persistent.Progression.LoverMode.GirlId == girl && persistent.ScenarioState.ReadU8Flag(0x0400083b) == kind &&
                    persistent.StoryMode.LoverTravel.Record(girl, archiveIndex).status == 1,
                    "The original checkpoint does not belong to the requested active trip.");
                fixtureClock = persistent.StoryMode.LoverCurrentDay.CalendarObservedAt.Value;
                completedScripts = persistent.StoryMode.LoverTravel.Record(girl, archiveIndex).events.Length;
                photographCountBefore = new LovePlusCameraWork(persistent.ScenarioState).ReadOriginalField(0x34);
                Call("RecreateStoryModeSession"); Call("StartOrContinueStory", true, true);
                return;
            }
            persistent.StartNewGame(); persistent.Progression.OpeningProfile.SetRoomStyle(1);
            photographCountBefore = new LovePlusCameraWork(persistent.ScenarioState).ReadOriginalField(0x34);
            persistent.StoryMode.BeginOpening(); persistent.StoryMode.CompleteOpening();
            persistent.Progression.FriendMode.Complete(girl);
            persistent.Progression.LoverMode.CompleteConfession(girl, persistent.Progression.Relationship((uint)girl), persistent.Progression.Calendar.OriginalDate);
            LovePlusLoverActivityStatistics.InitializeNewRelationship(persistent.ScenarioState);
            LovePlusRenewalRomanticStatistics.InitializeNewRelationship(persistent.ScenarioState, girl);
            persistent.StoryMode.CompleteFriendMode();
            persistent.ScenarioState.WriteBitFlag(LovePlusLoverHomeInterruptResolver.TutorialStartedFlag, 1); LovePlusLoverHomeInterruptResolver.MarkInitialFirstDateSeen(persistent.ScenarioState);
            new LovePlusStoryModeSession(persistent.Progression, persistent.ScenarioState, persistent.StoryMode,
                LovePlusStoryModeDemoContent.Create()).InitializeLoverHome(observedTime: fixtureClock);
            persistent.Progression.LoverMode.ApplyClockFeeling(255);
            persistent.ScenarioState.WriteU8Flag(0x04000885, (uint)kind);
            var appointment = persistent.Progression.LoverMode.Appointments;
            appointment.BeginDraft(3); appointment.SelectDate(fixtureClock.Date.AddHours(8)); appointment.CommitDraft(false);
            var document = LovePlusSaveCodec.Capture(persistent.Progression, persistent.ScenarioState, 1, DateTimeOffset.UtcNow, persistent.StoryMode);
            document.progression.profile_confession_date = fixtureClock.Date.AddDays(-7).ToString("O");
            new LovePlusJsonSaveStore(Path.Combine(output, "saves")).Save(persistent.SlotName, document);
            Require(persistent.TryLoad(), "Initial travel appointment did not load.");
            Call("StartOrContinueStory", true, true);
        }
        private static void AdvanceToDue(LovePlusLoverTravelSession travel)
        {
            if (travel.Queue.FirstToken == 0) return;
            var due = fixtureClock.Date.AddSeconds(travel.Queue.Entries[0].DueSeconds);
            if (due > fixtureClock) { fixtureClock = due; clockAdvances++; }
        }
        private static bool DrivePhotography(LovePlusLoverTravelSession travel, ScenarioRuntime runtime)
        {
            var shutter = Buttons().FirstOrDefault(value => value.name == "Photography Shutter");
            if (shutter == null) return false;
            var owner = Get<LovePlusPhotographySession>("loverPhotography");
            Require(owner != null && ReferenceEquals(owner, travel?.Photography) && owner.IsReady &&
                runtime?.PendingTicket?.Label == "lover-photography", "Travel photography lost its ready transaction/ticket owner.");
            if (!photographyCancelled)
            {
                Capture("photography-before-cancel");
                Require(ReadDisk() == entryDisk, "Photography preparation published a partial travel script.");
                if (Click("退出本段")) { photographyCancelled = true; phase = 4; }
                return true;
            }
            if (!ReferenceEquals(photographedOwner, owner))
            {
                Capture("photography-before-shutter-" + photographs);
                var before = owner.CompletedPhotographs;
                if (!ClickVisibleChoice(shutter)) return true;
                Require(owner.CompletedPhotographs == before + 1, "Actual travel shutter did not save exactly one photograph.");
                photographs++;
                var album = new LovePlusPhotoAlbum(Path.Combine(Get<string>("gallerySaveRoot"), "photographs"));
                var entries = album.Read();
                Require(entries.Count == photographs && entries.All(entry => entry.IsAvailable), "Travel album lost or duplicated a photograph.");
                var image = new Texture2D(2, 2);
                try
                {
                    Require(image.LoadImage(File.ReadAllBytes(entries[0].ImagePath)) &&
                        image.width == entries[0].Record.width && image.height == entries[0].Record.height &&
                        entries[0].Record.girl == girl, "Travel photograph metadata/pixels did not reload.");
                    Require(image.GetPixels32().Select(pixel => (pixel.r << 16) | (pixel.g << 8) | pixel.b).Distinct().Take(64).Count() == 64,
                        "Travel photograph is blank.");
                }
                finally { UnityEngine.Object.Destroy(image); }
                photographedOwner = owner; Capture("photography-after-shutter-" + photographs); return true;
            }
            var finish = Buttons().FirstOrDefault(value => value.name == "Photography Finish");
            if (finish != null) ClickVisibleChoice(finish);
            return true;
        }
        private static void VerifyPublishedPhotographs(LovePlusPersistentSession live)
        {
            Require(new LovePlusCameraWork(live.ScenarioState).ReadOriginalField(0x34) == photographCountBefore + photographs,
                "Travel photograph count was lost or duplicated at publication/reload.");
        }
        private static bool DriveFood(LovePlusLoverTravelSession travel, ScenarioRuntime runtime)
        {
            if (travel == null || runtime == null) return false;
            var menu = travel.FoodMenu;
            if (menu?.PendingTicket != null)
            {
                Require(menu.OwnsProcess(runtime) && runtime.RegisteredAsyncCommands.Contains(816u) &&
                    Get<ScenarioAllPresentationBarrier>("allPresentationBarrier").OwnsScopedWait(runtime, runtime.PendingTicket),
                    "Travel food menu lost its actual registered wait.");
                var confirm = Buttons().FirstOrDefault(value => value.name == "Food Confirm");
                if (confirm != null)
                {
                    var balance = menu.Balance;
                    var previousFood = menu.SelectedFood;
                    var selected = confirm.transform.parent.GetComponentsInChildren<Button>().Single(value =>
                        value.name.StartsWith("Food Menu Item ", StringComparison.Ordinal) &&
                        value.GetComponentInChildren<Text>().text.StartsWith("✓", StringComparison.Ordinal));
                    var food = int.Parse(selected.name.Substring("Food Menu Item ".Length));
                    if (ClickVisibleChoice(confirm))
                    {
                        Require(menu.PendingTicket == null && menu.SelectedFood == previousFood &&
                            menu.Balance == balance - menu.Price(food),
                            "Travel food confirmation changed Process KVS or did not charge the original menu price.");
                        meals++;
                    }
                }
                else
                {
                    var item = Buttons().FirstOrDefault(value => value.name.StartsWith("Food Menu Item ", StringComparison.Ordinal));
                    if (item != null) { Capture("food-menu-" + completedScripts); ClickVisibleChoice(item); }
                }
                return true;
            }
            var input = travel.FoodInput?.Input;
            if (runtime.PendingTicket?.Label?.StartsWith("food-input", StringComparison.Ordinal) != true ||
                input == null || (!input.FromMe && !input.FromHer)) return false;
            var surface = Get<LovePlusFoodPointerSurface>("travelFoodPointer");
            if (surface == null || !surface.gameObject.activeInHierarchy) return true;
            if (foodTicket != runtime.PendingTicket.Id) { foodTicket = runtime.PendingTicket.Id; foodPointerPhase = 0; }
            if (foodPointerPhase >= 3) return true;
            var rect = (RectTransform)surface.transform;
            var local = rect.rect.center + (input.FromMe && foodPointerPhase > 0 ? new Vector2(rect.rect.width * .05f, 0) : Vector2.zero);
            var pointer = new PointerEventData(EventSystem.current)
            {
                position = RectTransformUtility.WorldToScreenPoint(Get<Canvas>("canvas").worldCamera, rect.TransformPoint(local)),
                button = PointerEventData.InputButton.Left
            };
            if (foodPointerPhase == 0)
            {
                var hits = new List<RaycastResult>(); EventSystem.current.RaycastAll(pointer, hits);
                Require(hits.Count > 0 && hits[0].gameObject == surface.gameObject, "Travel food input surface is obstructed.");
                ExecuteEvents.Execute(surface.gameObject, pointer, ExecuteEvents.pointerDownHandler);
            }
            else if (foodPointerPhase == 1 && input.FromMe) ExecuteEvents.Execute(surface.gameObject, pointer, ExecuteEvents.dragHandler);
            else if (foodPointerPhase == 2) { ExecuteEvents.Execute(surface.gameObject, pointer, ExecuteEvents.pointerUpHandler); foodInputs++; }
            foodPointerPhase++; return true;
        }
        private static T Get<T>(string name) => (T)typeof(LovePlusDemoBootstrap).GetField(name, Private).GetValue(demo);
        private static object Call(string name, params object[] values) => typeof(LovePlusDemoBootstrap).GetMethod(name, Private).Invoke(demo, values);
        private static IEnumerable<Button> Buttons() => Get<Canvas>("canvas").GetComponentsInChildren<Button>().Where(value => value.IsActive() && value.IsInteractable());
        private static bool Click(string label)
        { var button = Buttons().FirstOrDefault(value => value.transform.parent.name == label); return button != null && ClickVisibleChoice(button); }
        private static int ReadInteger(string name, int fallback, int minimum, int maximum)
        {
            var text = Environment.GetEnvironmentVariable(name); if (string.IsNullOrEmpty(text)) return fallback;
            if (!int.TryParse(text, out var value) || value < minimum || value > maximum) throw new ArgumentException(name);
            return value;
        }
        private static string ReadDisk() => string.Join("\n", Directory.GetFiles(Path.Combine(output, "saves"), "*.json").OrderBy(value => value).Select(File.ReadAllText));
        private static void OnLog(string message, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert || message.StartsWith("LOVEPLUS_TRAVEL_START:") || message.StartsWith("LOVEPLUS_TRAVEL_ABORT:"))
                failure = message + "\n" + stack;
        }
        private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
        private static void Finish() { if (stopping) return; stopping = true; EditorApplication.update -= Tick; EditorApplication.isPlaying = false; }
        private static bool ClickVisibleChoice(Button button)
        {
            Canvas.ForceUpdateCanvases();
            var canvas = button.GetComponentInParent<Canvas>().rootCanvas;
            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            var rect = (RectTransform)button.transform;
            var pointer = new PointerEventData(EventSystem.current)
            {
                position = RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(rect.rect.center)),
                button = PointerEventData.InputButton.Left
            };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, hits);
            if (hits.Count == 0 || hits[0].gameObject.GetComponentInParent<Button>() != button) return false;
            pointer.pointerCurrentRaycast = hits[0];
            ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerClickHandler);
            return true;
        }

        private static void Capture(string name)
        {
            // ScreenCapture has no backbuffer in batch mode. Render the actual
            // heroine camera, then the existing UI on the same portrait target.
            var canvas = Get<Canvas>("canvas");
            var world = Get<Camera>("worldCamera");
            var oldMode = canvas.renderMode; var oldCamera = canvas.worldCamera;
            var oldPlane = canvas.planeDistance; var oldActive = RenderTexture.active;
            var oldTarget = world.targetTexture; var oldAspect = world.aspect;
            var oldWorldMask = world.cullingMask;
            var uiObjects = canvas.GetComponentsInChildren<Transform>(true);
            var uiLayers = uiObjects.Select(value => value.gameObject.layer).ToArray();
            var target = new RenderTexture(720, 1280, 24);
            var pixels = new Texture2D(720, 1280, TextureFormat.RGBA32, false);
            var cameraHost = new GameObject("Ordinary UI capture", typeof(Camera));
            var camera = cameraHost.GetComponent<Camera>();
            try
            {
                camera.enabled = false; camera.targetTexture = target;
                camera.clearFlags = CameraClearFlags.Depth;
                // External heroine renderers can remain on default layer0;
                // isolate only this capture's Canvas to avoid a second model
                // rendered with the UI camera's unrelated perspective.
                camera.cullingMask = 1 << 31;
                foreach (var item in uiObjects) item.gameObject.layer = 31;
                camera.transform.position = new Vector3(0, 0, -10);
                canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1;
                canvas.GetComponent<CanvasScaler>().SendMessage("Update", SendMessageOptions.DontRequireReceiver);
                Canvas.ForceUpdateCanvases();
                world.targetTexture = target; world.aspect = 720f / 1280;
                Get<LovePlusCameraPresentationController>("cameraPresentation").RefreshViewport();
                world.cullingMask &= ~(1 << 31);
                world.Render(); camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 720, 1280), 0, 0); pixels.Apply();
                File.WriteAllBytes(Path.Combine(output, name + ".png"), pixels.EncodeToPNG());
                if(name.StartsWith("original-dream-scene-",StringComparison.Ordinal))
                {
                    var colors=pixels.GetPixels32();var visible=0;
                    for(var y=250;y<1050;y++)for(var x=40;x<680;x++)
                    {var c=colors[y*720+x];if(Math.Max(c.r,Math.Max(c.g,c.b))-Math.Min(c.r,Math.Min(c.g,c.b))>25)visible++;}
                    Require(visible>10000,"TripDream composed artwork is not visibly rendered: "+visible);
                }
            }
            finally
            {
                world.targetTexture = oldTarget; world.aspect = oldAspect;
                Get<LovePlusCameraPresentationController>("cameraPresentation").RefreshViewport();
                world.cullingMask = oldWorldMask;
                for (var index = 0; index < uiObjects.Length; index++) uiObjects[index].gameObject.layer = uiLayers[index];
                canvas.renderMode = oldMode; canvas.worldCamera = oldCamera; canvas.planeDistance = oldPlane;
                RenderTexture.active = oldActive; camera.targetTexture = null;
                target.Release(); UnityEngine.Object.DestroyImmediate(cameraHost);
                UnityEngine.Object.DestroyImmediate(target); UnityEngine.Object.DestroyImmediate(pixels);
            }
        }
    }
}
