using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using LovePlus.Scenario.Editor;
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
    public static class LovePlusNaturalTravelUiSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static LovePlusDemoBootstrap demo;
        private static string output, previousRoot, failure, entryDisk, continuationSource, continuationSourceSha256;
        private static bool previousStartup, previousOptionsEnabled, stopping, cancelled, captured;
        private static EnterPlayModeOptions previousOptions;
        private static int phase, lastFrame, girl, kind, dialogues, choices, completedScripts, archiveIndex, clockAdvances, meals, foodInputs, pointerWaits;
        private static DateTime fixtureClock;
        private static bool returnConfirmed, earlyDepartureChecked, confessionReloadRequested, resumeHandoffCaptured;
        private static bool retiredTravelPageChecked;
        private static Button.ButtonClickedEvent[] retiredResumeControls;
        private static bool retiredResumeChecked;
        private static bool verifyTravelText;
        private static bool homeOnly;
        private static int homeMenuPhase;
        private static readonly List<string> homeTextWarnings = new List<string>();
        private static LovePlusScriptTextBank travelHandoffBank;
        private static LovePlusLoverDateTextScope lastTravelText;
        private static int travelTextHandoffs;
        private const string TravelCandidate = "QA travel candidate";
        private const string TravelTail = "QA travel retained tail";
        private static readonly HashSet<ScenarioRuntime> nameBindingRuntimes = new HashSet<ScenarioRuntime>();
        private static long foodTicket;
        private static int foodPointerPhase;
        private static readonly List<object> boundaries = new List<object>();
        private static double deadline, nextInput, visibleSince, nextStatus;
        private static RenderTexture portraitTarget;
        private static GameObject portraitCameraHost;

        public static void RunFromCommandLine()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                throw new InvalidOperationException("Natural travel requires graphics; no -nographics or -quit.");
            LovePlus.Scenario.Editor.LoverHomeAvailabilitySmokeTest.RunFromCommandLine();
            homeOnly = Environment.GetEnvironmentVariable("LOVEPLUS_TRAVEL_UI_HOME_ONLY") == "1";
            homeMenuPhase = 0; homeTextWarnings.Clear();
            girl = ReadInteger("LOVEPLUS_TRAVEL_UI_GIRL", 0, 0, 2);
            kind = ReadInteger("LOVEPLUS_TRAVEL_UI_KIND", 1, 1, 3);
            continuationSource = Environment.GetEnvironmentVariable("LOVEPLUS_TRAVEL_UI_SOURCE_SAVE");
            continuationSourceSha256 = null;
            output = Path.GetFullPath("build/natural-travel-ui/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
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
            foodTicket = -1; foodPointerPhase = 0; returnConfirmed = earlyDepartureChecked = confessionReloadRequested = resumeHandoffCaptured = false; boundaries.Clear(); nameBindingRuntimes.Clear();
            retiredTravelPageChecked = false;
            retiredResumeControls = null;
            retiredResumeChecked = false;
            verifyTravelText = Environment.GetEnvironmentVariable("LOVEPLUS_TRAVEL_TEXT_HANDOFF") == "1";
            travelHandoffBank = null; lastTravelText = null; travelTextHandoffs = 0;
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
                EditorSettings.enterPlayModeOptionsEnabled = previousOptionsEnabled; EditorSettings.enterPlayModeOptions = previousOptions;
                File.WriteAllText(Path.Combine(output, "report.json"), JsonConvert.SerializeObject(new
                { continuationSource, continuationSourceSha256, homeMenuPhase, homeTextWarnings, passed = failure == null, failure, girl, kind, phase, cancelled, captured, dialogues, choices,
                    completedScripts, clockAdvances, meals, foodInputs, pointerWaits, earlyDepartureChecked, retiredTravelPageChecked, retiredResumeChecked, returnConfirmed, nameBindingRuntimes = nameBindingRuntimes.Count, confessionReloadRequested, returnClock = returnConfirmed ? fixtureClock.ToString("O") : null, boundaries,
                    travelTextHandoffs,
                    scope = homeOnly ? "Isolated departure fixture through real Home travel entry, original due queue, automatic TripHome dispatch and actual first dialogue/model; stop rolls back the unfinished script. No full travel completion or device claim." : kind == 1 ? "Full first-kind natural travel through next-day return, original queue and VM, actual choices, partial-script cancellation, task70 saves and return notice with disk reload. Food input is covered only if reached; inspect meals/foodInputs." : "Departure and first-script route only; other kinds require the unfinished original TripDream presentation." }, Formatting.Indented));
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
                if (demo == null || !Get<bool>("demoInitialized")) return;
                var live = Get<LovePlusPersistentSession>("persistentSession");
                if (phase == 0) { Initialize(live); phase = 1; return; }
                if (EditorApplication.timeSinceStartup >= nextStatus)
                {
                    nextStatus = EditorApplication.timeSinceStartup + 20;
                    var progressVm = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
                    Debug.Log("LOVEPLUS_TRAVEL_UI_PROGRESS phase=" + phase + " completed=" + completedScripts + " wait=" +
                        progressVm?.PendingTicket?.Label + " status=" + progressVm?.Status);
                }
                if (EditorApplication.timeSinceStartup < nextInput) return;
                nextInput = EditorApplication.timeSinceStartup + .12;
                if (phase == 1)
                {
                    if (Get<bool>("scenarioSessionActive"))
                    {
                        var vm=Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
                        if(vm?.PendingTicket?.Kind==ScenarioTicketKind.Dialogue){Call("OnScenarioAdvance");dialogues++;}
                        else if(vm?.PendingTicket?.Kind==ScenarioTicketKind.Choice)
                        {var button=Buttons().FirstOrDefault(value=>value.name=="Scenario Choice 1");if(button!=null&&ClickVisibleChoice(button))choices++;}
                        return;
                    }
                    if(Get<GameObject>("loverHomeRoot")?.activeInHierarchy!=true)
                    {
                        var select=Get<GameObject>("saveSelectRoot");
                        if(select?.activeInHierarchy==true)
                        {
                            var confirm=select.GetComponentsInChildren<Button>().Single(b=>b.name=="Confirm Selected Slot");
                            if(ClickVisibleChoice(confirm))confessionReloadRequested=true;
                        }
                        else if(!confessionReloadRequested&&!Get<bool>("titleLoading"))
                        {
                            Require(live.StoryMode.Phase==LovePlusStoryModePhase.LoverHome&&Get<GameObject>("titleRoot").activeInHierarchy,
                                "Confession did not save Home resume before returning to Title.");
                            Call("ShowSaveSelect");
                        }
                        return;
                    }
                    if (LovePlusLoverTelephoneManagerSession.For(live.ScenarioState).IsRinging) return;
                    Require(Get<int>("loverHomePrimaryChoice") == 0x13, "Travel day did not expose the original trip pane.");
                    if (verifyTravelText && travelHandoffBank == null) SeedTravelTextHandoff();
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
                    if (!retiredTravelPageChecked)
                    {
                        CheckRetiredTravelPage(travel);
                        retiredTravelPageChecked = true;
                    }
                    if (homeOnly && !CheckTravelHomeOverlays(travel)) return;
                    archiveIndex = travel.ArchiveIndex; Capture("departure-home"); AdvanceToDue(travel); entryDisk = ReadDisk();
                    phase = 3; visibleSince = 0; return; // TripHome dispatches when the actual queue becomes due.
                }
                var runtime = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
                if(travel?.HasActiveScript==true && ReferenceEquals(runtime?.GameState,travel.State) &&
                    Get<LovePlusLoverPlayerNameSession>("loverTravelVoiceNames")!=null && nameBindingRuntimes.Add(runtime))
                {
                    NativeNameVoiceSmokeTest.VerifyBoundSceneNameOwner(Get<UnityScenarioPresentationSink>("scenarioPresentation"),
                        travel.State,travel.Progression.LoverMode,travel.Story.Profile);
                    if (verifyTravelText) ObserveTravelTextHandoff();
                }
                if (phase == 3)
                {
                    if (runtime?.PendingTicket?.Kind != ScenarioTicketKind.Dialogue) return;
                    var appearance = Get<LovePlusExternalModelCommandSession>("scenarioFashionSession");
                    var actor = Get<GameObject>("characterRoot");
                    var visibleRenderers = actor.GetComponentsInChildren<Renderer>().Where(r => r.enabled && r.gameObject.activeInHierarchy).ToArray();
                    File.WriteAllText(Path.Combine(output, "first-dialogue-presentation.json"), JsonConvert.SerializeObject(new
                    { appearance.HasLoadedExternalModel, appearance.HasVisiblePublishedAppearance, appearance.IsAppearanceLoading,
                        actor.activeInHierarchy, visibleRenderers = visibleRenderers.Select(r => new { r.name, size = r.bounds.size.ToString() }).ToArray() }, Formatting.Indented));
                    if (!captured) Capture("first-dialogue-presentation-diagnostic");
                    if (appearance.IsAppearanceLoading || !appearance.HasLoadedExternalModel) return;
                    if (visibleSince == 0) visibleSince = EditorApplication.timeSinceStartup;
                    if (EditorApplication.timeSinceStartup - visibleSince < .5) return;
                    Capture("original-dialogue-before-cancel"); captured = true;
                    Require(ReadDisk() == entryDisk, "Partial travel script changed disk state.");
                    if (homeOnly)
                    {
                        Call("StopOriginalScenario", true);
                        Require(ReadDisk() == entryDisk && live.TryLoad(), "Automatic-dispatch cancellation changed the saved departure boundary.");
                        phase = 10; Finish(); return;
                    }
                    Call("StopOriginalScenario", true);
                    Call("ShowTitle");
                    cancelled = true; phase = 4; return;
                }
                if (phase == 4)
                {
                    Require(ReadDisk() == entryDisk, "Cancelling travel published its partial script.");
                    Require(live.TryLoad(), "Departure boundary could not reload.");
                    Call("RecreateStoryModeSession"); Call("StartOrContinueStory", true, true); confessionReloadRequested = false; phase = 5; return;
                }
                if (phase == 5)
                {
                    var select = Get<GameObject>("saveSelectRoot");
                    File.WriteAllText(Path.Combine(output, "travel-resume-ui.json"), JsonConvert.SerializeObject(new
                    { titleLoading = Get<bool>("titleLoading"), title = Get<GameObject>("titleRoot")?.activeInHierarchy,
                        select = select?.activeInHierarchy, buttons = Buttons().Select(b => new { b.name, parent = b.transform.parent.name }).ToArray() }, Formatting.Indented));
                    if (!resumeHandoffCaptured) { Capture("travel-resume-handoff"); resumeHandoffCaptured = true; }
                    if (select?.activeInHierarchy == true)
                    {
                        var confirm = select.GetComponentsInChildren<Button>().Single(b => b.name == "Confirm Selected Slot");
                        if (ClickVisibleChoice(confirm)) confessionReloadRequested = true;
                        return;
                    }
                    if (!Get<bool>("titleLoading") && Get<GameObject>("titleRoot").activeInHierarchy && !confessionReloadRequested)
                    { Call("ShowSaveSelect"); return; }
                    var resume = Get<GameObject>("loverTravelRoot");
                    if (resume?.activeInHierarchy == true && resume.name == "Travel Resume")
                    {
                        retiredResumeControls = TravelControls(resume, "继续旅行", "返回标题");
                        if (Click("继续旅行")) phase = 6;
                    }
                    return;
                }
                if (phase == 6)
                {
                    if (travel?.HomeOpened == true)
                    {
                        if (!retiredResumeChecked)
                        {
                            CheckRetiredTravelControls(travel, Get<GameObject>("loverTravelRoot"), retiredResumeControls);
                            retiredResumeControls = null;
                            retiredResumeChecked = true;
                            if (verifyTravelText)
                            {
                                Require(travelHandoffBank.IsRetired && lastTravelText?.IsDisposed == true &&
                                    Get<LovePlusScriptTextBank>("loverHomeScriptText") == null,
                                    "Travel reload revived its previous text observations.");
                                SeedTravelTextHandoff();
                            }
                        }
                        AdvanceToDue(travel);
                        phase = 7; // The production idle host starts the due event.
                    }
                    return;
                }
                if (phase == 7)
                {
                    if (returnConfirmed && travel == null)
                    {
                        Require(kind == 1 && completedScripts == 24 && clockAdvances > 0 && dialogues > 0 && cancelled,
                            "Full first-kind travel did not exercise all 24 original scripts across both days.");
                        var record = live.StoryMode.LoverTravel.Record(girl, archiveIndex);
                        Require(record.status == 2 && record.events.Length == 24 && live.ScenarioState.ReadU8Flag(0x0400083b) == 0,
                            "Actual return notice did not publish completed travel.");
                        Require(nameBindingRuntimes.Count>=24 && Get<UnityScenarioPresentationSink>("scenarioPresentation").SpecialVoiceResolver==null &&
                            Get<LovePlusLoverPlayerNameSession>("loverTravelVoiceNames")==null,"Travel name bindings were missing or survived return.");
                        if (verifyTravelText)
                        {
                            VerifyTravelTextHandoff();
                            Require(travelTextHandoffs == completedScripts + 1 && lastTravelText?.IsDisposed == true &&
                                Get<LovePlusLoverDateTextScope>("loverTravelText") == null,
                                "Travel return did not retire its final VM's text scope.");
                        }
                        var saved = JsonConvert.SerializeObject(live.StoryMode.LoverTravel.CaptureSnapshot());
                        Require(Get<Canvas>("canvas").GetComponentsInChildren<Transform>(true).All(value => value.name != "Travel Exit"),
                            "Returned Home retained an orphaned travel exit control.");
                        Capture("returned-home");
                        Require(live.TryLoad(), "Returned travel save could not reload from disk.");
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
                        var notice = panel.GetComponentInChildren<LovePlusInformationDialog>();
                        if (notice != null && ClickVisibleChoice(notice.ConfirmButton)) returnConfirmed = true;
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
                            boundaries.Add(new { completedScripts, clock = fixtureClock, token = travel.Queue.FirstToken.ToString("x16") });
                            Capture("completed-event-" + completedScripts);
                            entryDisk = ReadDisk();
                        }
                        if (kind != 1 && completedScripts == 1)
                        {
                            var saved = JsonConvert.SerializeObject(live.StoryMode.LoverTravel.CaptureSnapshot());
                            Call("StopOriginalScenario", true);
                            Require(live.TryLoad() && JsonConvert.SerializeObject(live.StoryMode.LoverTravel.CaptureSnapshot()) == saved,
                                "First-script archive did not reload.");
                            phase = 8; Finish(); return;
                        }
                        if (travel.CanBeginReturn) return; // The idle host opens the original notice.
                        if (travel.Queue.FirstToken == 0)
                        {
                            Require(fixtureClock.Date == travel.Departure.Date, "Empty second-day queue lacked the original return boundary.");
                            fixtureClock = fixtureClock.Date.AddDays(1).AddHours(8); clockAdvances++;
                            return;
                        }
                        AdvanceToDue(travel);
                        return; // Observe the actual automatic dispatch, with no manual Start/Refresh control.
                    }
                    if (DriveFood(travel, runtime)) return;
                    if (runtime?.PendingTicket?.Kind == ScenarioTicketKind.Dialogue) { Call("OnScenarioAdvance"); dialogues++; }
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

        private static void SeedTravelTextHandoff()
        {
            using var scope = (LovePlusLoverDateTextScope)Call("CreateLoverHomeTextScope");
            scope.SetNativeSlot(5, TravelCandidate);
            scope.SetNativeSlot(43, TravelTail);
            travelHandoffBank = Get<LovePlusScriptTextBank>("loverHomeScriptText");
        }

        private static void ObserveTravelTextHandoff()
        {
            VerifyTravelTextHandoff();
            Require(lastTravelText == null || lastTravelText.IsDisposed, "An older Travel VM retained a writable text scope.");
            lastTravelText = Get<LovePlusLoverDateTextScope>("loverTravelText");
            var resolver = Get<LovePlusDialogueTextResolver>("dialogueTextResolver");
            var catalog = LovePlusFriendMailTextCatalog.LoadFromResources();
            Require(lastTravelText?.UsesSharedNativeBank == true &&
                resolver.Resolve(catalog.Resolve(0x200, 5), false).Text == TravelCandidate &&
                resolver.Resolve(catalog.Resolve(0x200, 43), false).Text == TravelTail,
                "The Travel dialogue resolver did not bind retained text.");
            travelTextHandoffs++;
        }

        private static void VerifyTravelTextHandoff()
        {
            Require(ReferenceEquals(Get<LovePlusScriptTextBank>("loverHomeScriptText"), travelHandoffBank) &&
                !travelHandoffBank.IsRetired && travelHandoffBank.TryRead(5, out var candidate) && candidate == TravelCandidate &&
                travelHandoffBank.TryRead(43, out var tail) && tail == TravelTail,
                "The RTM/Travel transition lost retained text.");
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
            if (!string.IsNullOrEmpty(continuationSource))
            {
                continuationSource = Path.GetFullPath(continuationSource);
                var bytes = File.ReadAllBytes(continuationSource);
                using (var hash = System.Security.Cryptography.SHA256.Create())
                    continuationSourceSha256 = BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
                Directory.CreateDirectory(Path.Combine(output, "saves"));
                File.WriteAllBytes(Path.Combine(output, "saves", persistent.SlotName + ".json"), bytes);
                var common = Path.Combine(Path.GetDirectoryName(continuationSource), "common-band-settings.json");
                if (File.Exists(common)) File.Copy(common, Path.Combine(output, "saves", Path.GetFileName(common)), true);
                Require(persistent.TryLoad() && !persistent.HasScheduledEventCheckpoint &&
                    persistent.Progression.LoverMode.GirlId == girl && persistent.ScenarioState.ReadU8Flag(0x04000885) == kind,
                    "Travel continuation must use an actually completed matching initial invitation.");
                var actual = persistent.Progression.LoverMode.Appointments.Record(3);
                Require(actual.IsActive && actual.Date.HasValue && actual.Date.Value.Hour == 8 &&
                    actual.Date.Value > persistent.StoryMode.LoverCurrentDay.ObservedAt,
                    "Travel continuation may not inject or rewind its real appointment.");
                fixtureClock = actual.Date.Value.AddMinutes(-1);
                Call("RecreateStoryModeSession"); Call("StartOrContinueStory", true, true);
                return;
            }
            persistent.StartNewGame(); persistent.Progression.OpeningProfile.SetRoomStyle(1);
            persistent.StoryMode.BeginOpening(); persistent.StoryMode.CompleteOpening();
            persistent.Progression.FriendMode.Complete(girl);
            persistent.Progression.LoverMode.CompleteConfession(girl, persistent.Progression.Relationship((uint)girl), persistent.Progression.Calendar.OriginalDate);
            // The synthetic confession bypasses the native initial nickname selection.
            persistent.Progression.LoverMode.SetCallingName(0);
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

        private static bool CheckTravelHomeOverlays(LovePlusLoverTravelSession travel)
        {
            Require(!travel.HasActiveScript, "A travel overlay dispatched the pending script behind its controls.");
            var page = Get<GameObject>("loverTravelRoot");
            var settings = Get<LovePlusGameSettingsOverlay>("settingsOverlay");
            if (homeMenuPhase == 0)
            {
                if (LovePlusMyroomUiInput.TryClick(Get<Canvas>("canvas"), "Travel Settings")) homeMenuPhase = 1;
                return false;
            }
            if (homeMenuPhase == 1)
            {
                Require(settings.IsVisible && !page.activeSelf, "Travel settings did not hide its own home.");
                Capture("travel-settings"); settings.Close(); homeMenuPhase = 2; return false;
            }
            if (homeMenuPhase == 2)
            {
                if (settings.IsVisible) return false;
                Require(page.activeInHierarchy, "Closing settings failed to restore TripHome.");
                if (LovePlusMyroomUiInput.TryClick(Get<Canvas>("canvas"), "Travel Album")) homeMenuPhase = 3;
                return false;
            }
            if (homeMenuPhase == 3)
            {
                var album = Get<LovePlusPhotoAlbumView>("albumView");
                Require(album != null && album.gameObject.activeInHierarchy && !page.activeSelf, "Travel album did not reuse the actual room album.");
                Capture("travel-album");
                if (ClickVisibleChoice(album.transform.Find("Back Button").GetComponentInChildren<Button>())) homeMenuPhase = 4;
                return false;
            }
            if (homeMenuPhase == 4)
            {
                Require(page.activeInHierarchy && Get<GameObject>("loverInventoryRoot") == null,
                    "Album Back returned to the bedroom instead of TripHome.");
                if (LovePlusMyroomUiInput.TryClick(Get<Canvas>("canvas"), "Travel Save")) homeMenuPhase = 5;
                return false;
            }
            if (homeMenuPhase == 5)
            {
                var popup = page.GetComponent<LovePlusMyroomSaveDialog>();
                Require(popup.IsVisible && popup.Stage == LovePlusMyroomSaveDialogStage.SaveConfirmation,
                    "TripHome did not open the shared save confirmation.");
                Capture("travel-save-confirmation");
                var no = Buttons().Single(button => button.name == "Myroom Save No Button");
                if (ClickVisibleChoice(no)) homeMenuPhase = 6;
                return false;
            }
            if (homeMenuPhase == 6)
            {
                Require(page.activeInHierarchy && !page.GetComponent<LovePlusMyroomSaveDialog>().IsVisible,
                    "Cancelling Save failed to restore the idle home.");
                if (LovePlusMyroomUiInput.TryClick(Get<Canvas>("canvas"), "Travel Save")) homeMenuPhase = 7;
                return false;
            }
            if (homeMenuPhase == 7)
            {
                Require(page.GetComponent<LovePlusMyroomSaveDialog>().Stage == LovePlusMyroomSaveDialogStage.SaveConfirmation,
                    "Second save did not show its confirmation.");
                if (ClickVisibleChoice(Buttons().Single(button => button.name == "Myroom Save Yes Button"))) homeMenuPhase = 8;
                return false;
            }
            if (homeMenuPhase == 8)
            {
                Require(page.GetComponent<LovePlusMyroomSaveDialog>().Stage == LovePlusMyroomSaveDialogStage.ReturnConfirmation,
                    "Shared save did not ask whether to return to Title.");
                if (ClickVisibleChoice(Buttons().Single(button => button.name == "Myroom Save No Button"))) homeMenuPhase = 9;
                return false;
            }
            if (homeMenuPhase == 9)
            {
                if (page.GetComponent<LovePlusMyroomSaveDialog>().IsVisible) return false;
                var saved = new LovePlusJsonSaveStore(Path.Combine(output, "saves")).Load(Get<LovePlusPersistentSession>("persistentSession").SlotName);
                var restored = LovePlusSaveCodec.Restore(saved);
                Require(page.activeInHierarchy && ReferenceEquals(travel, Get<LovePlusLoverTravelSession>("loverTravelSession")) &&
                    restored.ScenarioState.ReadU8Flag(0x0400083b) == kind &&
                    restored.StoryMode.LoverTravel.Record(girl, travel.ArchiveIndex).events.Length == 0,
                    "Manual travel Save lost the active trip or fabricated a completed event.");
                homeMenuPhase = 10;
            }
            return true;
        }

        private static void CheckRetiredTravelPage(LovePlusLoverTravelSession travel)
        {
            var oldPage = Get<GameObject>("loverTravelRoot");
            var callbacks = new[] { oldPage.transform.Find("Travel Main Menu/Travel Sleep").GetComponent<Button>().onClick };
            Call("RenderTravelHome", (object)null);
            var current = Get<GameObject>("loverTravelRoot");
            Require(!ReferenceEquals(oldPage, current), "Travel menu replacement did not retire its old page.");
            CheckRetiredTravelControls(travel, current, callbacks);
        }

        private static Button.ButtonClickedEvent[] TravelControls(GameObject page, params string[] labels) =>
            labels.Select(label => page.GetComponentsInChildren<Button>()
                .Single(button => button.transform.parent.name == label).onClick).ToArray();

        private static void CheckRetiredTravelControls(LovePlusLoverTravelSession travel, GameObject current,
            Button.ButtonClickedEvent[] callbacks)
        {
            Require(current != null && current.activeInHierarchy, "The current travel page is unavailable.");
            var disk = ReadDisk();
            foreach (var callback in callbacks)
            {
                callback.Invoke();
                Require(ReferenceEquals(current, Get<GameObject>("loverTravelRoot")) && current.activeInHierarchy &&
                    ReferenceEquals(travel, Get<LovePlusLoverTravelSession>("loverTravelSession")) &&
                    !travel.HasActiveScript && disk == ReadDisk(),
                    "A retired Travel Home control still affects the current travel.");
            }
        }
        private static bool DriveFood(LovePlusLoverTravelSession travel, ScenarioRuntime runtime)
        {
            if (travel == null || runtime == null) return false;
            var menu = travel.FoodMenu;
            if (menu?.PendingTicket != null)
            {
                Require(ReferenceEquals(menu.PendingTicket, runtime.PendingTicket), "Travel food menu lost its real VM suspension.");
                var confirm = Buttons().FirstOrDefault(value => value.name == "Food Confirm");
                if (confirm != null)
                {
                    var balance = menu.Balance;
                    if (ClickVisibleChoice(confirm))
                    {
                        Require(menu.PendingTicket == null && menu.Balance == balance - menu.Price(menu.SelectedFood),
                            "Travel food confirmation did not charge the original menu price.");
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
        {
            var button = Buttons().FirstOrDefault(value => value.transform.parent.name == label);
            if (label == "退出本段")
            {
                var exit = Get<GameObject>("loverTravelExit");
                File.WriteAllText(Path.Combine(output, "travel-exit-ui.json"), JsonConvert.SerializeObject(new
                { found = button != null, exitActive = exit?.activeInHierarchy,
                    buttons = Get<Canvas>("canvas").GetComponentsInChildren<Button>(true).Where(b => b.transform.parent.name == label).Select(b =>
                        new { b.name, b.enabled, active = b.gameObject.activeInHierarchy, interactable = b.IsInteractable(),
                            parent = b.transform.parent.name, position = b.transform.position.ToString() }).ToArray() }, Formatting.Indented));
            }
            return button != null && ClickVisibleChoice(button);
        }
        private static int ReadInteger(string name, int fallback, int minimum, int maximum)
        {
            var text = Environment.GetEnvironmentVariable(name); if (string.IsNullOrEmpty(text)) return fallback;
            if (!int.TryParse(text, out var value) || value < minimum || value > maximum) throw new ArgumentException(name);
            return value;
        }
        private static string ReadDisk() => string.Join("\n", Directory.GetFiles(Path.Combine(output, "saves"), "*.json").OrderBy(value => value).Select(File.ReadAllText));
        private static void OnLog(string message, string stack, LogType type)
        {
            // This opt-in mode checks menus/dispatch only. Keep unresolved
            // fixture name tokens in the report; the normal full-trip test
            // still rejects them as before and no production warning is hidden.
            if (homeOnly && type == LogType.Warning && message.StartsWith("LOVEPLUS_DIALOGUE_TOKEN_UNRESOLVED:"))
            { if (!homeTextWarnings.Contains(message)) homeTextWarnings.Add(message); return; }
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert || message.StartsWith("LOVEPLUS_TRAVEL_START:") || message.StartsWith("LOVEPLUS_TRAVEL_ABORT:") ||
                message.StartsWith("LOVEPLUS_DIALOGUE_TOKEN_UNRESOLVED:") &&
                new[]{"主人公","彼女＊＊","高嶺＊＊","小早川＊","姉ヶ崎＊"}.Any(marker=>message.Contains(marker)))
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
            if (hits.Count == 0 || hits[0].gameObject.GetComponentInParent<Button>() != button)
            {
                File.WriteAllText(Path.Combine(output, "travel-raycast-miss.json"), JsonConvert.SerializeObject(new
                { button.name, parent = button.transform.parent.name, point = pointer.position.ToString(),
                    hits = hits.Select(h => new { h.gameObject.name, parent = h.gameObject.transform.parent?.name,
                        button = h.gameObject.GetComponentInParent<Button>()?.transform.parent.name }).ToArray() }, Formatting.Indented));
                return false;
            }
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
