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
    public static class LovePlusLoverIncomingTelephoneUiSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static string output, previousRoot, previousContentRoot, failure, runtimeError, mailId, friendBaseline, loverBaseline;
        private static bool previousStartup, previousOptionsEnabled, stopping, invitationDone;
        private static int invitationSelectors, retiredSelectorCallbacks;
        private static readonly HashSet<ScenarioAsyncTicket> checkedSelectorTickets = new HashSet<ScenarioAsyncTicket>();
        private static EnterPlayModeOptions previousOptions;
        private static LovePlusDemoBootstrap host;
        private static double deadline;
        private static int stage, dialogueLines, choiceClicks, fixtureGirl;
        private static bool outgoingMeetingOnly, extraDateOnly, extraDateCancelled, travelChangeOnly;
        private static DateTime? travelOriginalDate, travelTargetDate;
        private static DateTime? meetingClock;
        private static int meetingMapPhase;
        private static string extraDateCancel;
        private static int outgoingActiveBefore, extraReschedulePhase;
        private static bool extraReschedule;
        private static DateTime? extraOriginalDate;
        private static bool outgoingDone, answerphoneDone, answerphoneSaveFailed, answerphoneRetried;
        private static bool answerphoneMissingRouteChecked, answerphoneFaultChecked;
        private const string AnswerphoneFault = "Injected answerphone presentation fault.";
        private static string answerphoneSaveBlocker;
        private static int answerphoneWrites;
        private static uint answerphoneWrittenOwnerRevision;
        private static GameObject answerphoneClosingPage;
        private static LovePlusScenarioPlayerCatalogDocument answerphoneSavedCatalog;
        private static long answerphoneStartingRevision;
        private static bool answerphoneMotionChecked;
        private static LovePlusScriptTextBank telephoneTextBank;
        private static double nextHomeNotice;
        private static byte expectedIncoming=17;
        private static double ringingStarted;
        private static double ringPauseUntil, ringPausedSeconds;
        private static GameObject cameraRoot;
        private static RenderTexture target;
        private static readonly Dictionary<ScenarioRuntime, LovePlus.Scenario.Editor.NativeNameVoiceSmokeTest.SceneNameBindingProbe> nameRuntimes =
            new Dictionary<ScenarioRuntime, LovePlus.Scenario.Editor.NativeNameVoiceSmokeTest.SceneNameBindingProbe>();
        private static readonly HashSet<ScenarioAsyncTicket> capturedReadySelectors = new HashSet<ScenarioAsyncTicket>();

        //No -quit; this enters actual Play Mode and exits after verification.
        public static void RunFromCommandLine()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                throw new InvalidOperationException("Incoming UI smoke needs a graphics device; omit -nographics.");
            output=Path.GetFullPath("build/lover-incoming-ui/"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(output);
            previousContentRoot=Environment.GetEnvironmentVariable("LOVEPLUS_EXTERNAL_CONTENT_ROOT");
            if(string.IsNullOrWhiteSpace(previousContentRoot))
            {
                var full=Path.GetFullPath("build/LovePlusContentFull/v1");
                Environment.SetEnvironmentVariable("LOVEPLUS_EXTERNAL_CONTENT_ROOT",Directory.Exists(full)
                    ? full : Path.GetFullPath("build/LovePlusContent/v1"));
            }
            previousRoot=Environment.GetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT");
            Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT",Path.Combine(output,"saves"));
            previousStartup=LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests;
            LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests=false;
            previousOptionsEnabled=EditorSettings.enterPlayModeOptionsEnabled;
            previousOptions=EditorSettings.enterPlayModeOptions;
            EditorSceneManager.OpenScene("Assets/LovePlusDemo/Scenes/LovePlusDemo.unity");
            EditorSettings.enterPlayModeOptionsEnabled=true;
            EditorSettings.enterPlayModeOptions=EnterPlayModeOptions.DisableDomainReload;
            retiredSelectorCallbacks=0;checkedSelectorTickets.Clear();
            capturedReadySelectors.Clear();
            stage=0;invitationDone=false;invitationSelectors=0;expectedIncoming=17;dialogueLines=0;choiceClicks=0;ringingStarted=0;host=null;stopping=false;failure=null;runtimeError=null;
            fixtureGirl = int.TryParse(Environment.GetEnvironmentVariable("LOVEPLUS_TELEPHONE_UI_GIRL"), out var girl) ? girl : 0;
            Require(fixtureGirl >= 0 && fixtureGirl < 3, "Invalid telephone girl fixture.");
            outgoingMeetingOnly = Environment.GetEnvironmentVariable("LOVEPLUS_TELEPHONE_UI_MEETING") == "1";
            var meetingTime = Environment.GetEnvironmentVariable("LOVEPLUS_TELEPHONE_UI_MEETING_CLOCK");
            meetingClock = string.IsNullOrWhiteSpace(meetingTime) ? (DateTime?)null : DateTime.Parse(meetingTime,
                System.Globalization.CultureInfo.InvariantCulture);
            Require(!meetingClock.HasValue || outgoingMeetingOnly, "Meeting clock fixture requires outgoing meeting mode.");
            meetingMapPhase = 0;
            travelChangeOnly = Environment.GetEnvironmentVariable("LOVEPLUS_TELEPHONE_UI_TRAVEL") == "1";
            travelOriginalDate=travelTargetDate=null;
            extraDateOnly = Environment.GetEnvironmentVariable("LOVEPLUS_TELEPHONE_UI_EXTRA") == "1";
            extraDateCancel = Environment.GetEnvironmentVariable("LOVEPLUS_TELEPHONE_UI_EXTRA_CANCEL") ?? "";
            Require(extraDateCancel=="" || extraDateCancel=="ticket" || extraDateCancel=="date", "Unknown extra-date cancel stage.");
            extraDateCancelled=false;outgoingActiveBefore=0;extraReschedulePhase=0;extraOriginalDate=null;
            extraReschedule = Environment.GetEnvironmentVariable("LOVEPLUS_TELEPHONE_UI_EXTRA_RESCHEDULE") == "1";
            Require(!extraReschedule || extraDateOnly, "Reschedule fixture needs the real extra-date booking first.");
            outgoingDone = answerphoneDone = answerphoneSaveFailed = answerphoneRetried = false; nextHomeNotice = 0;
            answerphoneMissingRouteChecked = answerphoneFaultChecked = false;
            answerphoneSaveBlocker = null;
            answerphoneClosingPage = null;
            answerphoneSavedCatalog = null;
            answerphoneMotionChecked = false;
            answerphoneWrites = 0;
            answerphoneWrittenOwnerRevision = 0;
            nameRuntimes.Clear();
            telephoneTextBank=null;
            Application.logMessageReceived+=OnLog;
            AssetDatabase.DisallowAutoRefresh();EditorApplication.LockReloadAssemblies();
            EditorApplication.playModeStateChanged+=Changed;
            EditorApplication.isPlaying=true;
        }

        private static void Changed(PlayModeStateChange change)
        {
            if(change==PlayModeStateChange.EnteredPlayMode)
            { deadline=EditorApplication.timeSinceStartup+600;EditorApplication.update+=Tick; }
            else if(change==PlayModeStateChange.EnteredEditMode && stopping)
            {
                EditorApplication.playModeStateChanged-=Changed;
                Application.logMessageReceived-=OnLog;
                Environment.SetEnvironmentVariable("LOVEPLUS_EXTERNAL_CONTENT_ROOT",previousContentRoot);
                EditorApplication.UnlockReloadAssemblies();AssetDatabase.AllowAutoRefresh();
                Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT",previousRoot);
                LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests=previousStartup;
                EditorSettings.enterPlayModeOptionsEnabled=previousOptionsEnabled;
                EditorSettings.enterPlayModeOptions=previousOptions;
                LovePlusScriptTextBankUiProbe.Flush(output);
                File.WriteAllText(Path.Combine(output,"report.json"),JsonConvert.SerializeObject(new
                { passed=failure==null,failure,fixtureGirl,meetingClock,meetingMapPhase,outgoingDone,travelChangeOnly,travelOriginalDate,travelTargetDate,outgoingMeetingOnly,extraDateOnly,extraDateCancel,extraDateCancelled,outgoingActiveBefore,extraReschedule,extraReschedulePhase,extraOriginalDate,answerphoneDone,answerphoneRetried,answerphoneMotionChecked,mailId,dialogueLines,choiceClicks,invitationDone,invitationSelectors,retiredSelectorCallbacks, nameBindings=nameRuntimes.Count,sharedText=telephoneTextBank!=null, scope=travelChangeOnly ? "Actual Home ChangeTravel menu, original outgoing7 and native122(6), date selector stale callbacks, slot3/count/08:00 and independent disk reload. Explicit active trip fixture; original travel playthrough remains separate." : extraDateOnly ? "Actual Home ExtraDate menu pointer, original outgoing3 VM, visible ticket/date/time selectors or cancellation, original slot1/cost/ticket preservation and independent disk reload; explicit owned ticket and ability fixture, special DatePlay journey separate." : outgoingMeetingOnly ? "Actual Home telephone menu InviteOut pointer, original outgoing1 VM and selectors, completion and disk appointment; explicit relationship fixture, full CallingDate return separate." : "Actual Bootstrap Home telephone conversation, answerphone transition input locks, return, playback and isolated write failure/retry with disk reload, Home HD ringing indication/retirement/20s timeout/telephone-pointer answer, ordinary next-day reminder10, quarrel31 and late-arrival14, fixture incoming2 ring with original invitation VM/selectors/commit; passive same-Home shared-text identity, original scheduler and VM, visible pointer clicks, saved acceptance flags/reload; fixture appointments, no naturalDate playthrough" },Formatting.Indented));
                Debug.Log((failure==null?"LOVEPLUS_LOVER_INCOMING_UI_OK: ":"LOVEPLUS_LOVER_INCOMING_UI_FAILED: "+failure)+output);
                EditorApplication.Exit(failure==null?0:1);
            }
        }

        private static void VerifyTelephoneNames(ScenarioRuntime runtime, LovePlusPersistentSession session)
        {
            if (runtime == null || nameRuntimes.ContainsKey(runtime)) return;
            var text=Get<LovePlusLoverDateTextScope>("loverTelephoneText");
            var bank=Get<LovePlusScriptTextBank>("loverHomeScriptText");
            Require(text!=null&&text.UsesSharedNativeBank&&!text.IsDisposed&&bank!=null&&!bank.IsRetired,
                "Actual telephone VM did not borrow live Home text.");
            if(telephoneTextBank==null)telephoneTextBank=bank;
            Require(ReferenceEquals(telephoneTextBank,bank),"A later call discarded the same Home text observations.");
            foreach (var probe in nameRuntimes.Values) probe.VerifyReleased(Get<UnityScenarioPresentationSink>("scenarioPresentation"));
            nameRuntimes.Add(runtime, new LovePlus.Scenario.Editor.NativeNameVoiceSmokeTest.SceneNameBindingProbe(
                Get<UnityScenarioPresentationSink>("scenarioPresentation"), Get<LovePlusDialogueTextResolver>("dialogueTextResolver"),
                runtime.GameState, session.Progression.LoverMode, session.StoryMode.Profile,
                runtime.ScriptInputClock.Value, false));
        }

        private static void OnLog(string message,string stack,LogType type)
        {
            if (stage == 47 && type == LogType.Error && message == "LOVEPLUS_LOVER_TELEPHONE_FAILED: " + AnswerphoneFault)
                return;
            if (stage == 46 && !answerphoneSaveFailed && type == LogType.Error &&
                message == "LOVEPLUS_MOBILE_SAVE_FAILED: reason=lover-telephone, error=A save file path is occupied by a directory.")
            {
                answerphoneSaveFailed = true;
                return;
            }
            if (stage == 46 && message.StartsWith("LOVEPLUS_MOBILE_SAVE_WRITTEN: reason=lover-telephone,", StringComparison.Ordinal))
            {
                answerphoneWrites++;
                var state = Get<LovePlusPersistentSession>("persistentSession").ScenarioState;
                answerphoneWrittenOwnerRevision = LovePlusLoverTelephoneManagerSession.For(state).Revision;
            }
            if(type==LogType.Error||type==LogType.Exception||type==LogType.Assert)
                runtimeError=message+"\n"+stack;
        }

        private static void Tick()
        {
            try
            {
                Require(runtimeError==null,"Runtime error: "+runtimeError);
                Require(EditorApplication.timeSinceStartup<deadline,"Incoming UI timeout at "+stage);
                if(host==null)host=UnityEngine.Object.FindObjectOfType<LovePlusDemoBootstrap>();
                if(host==null||!Get<bool>("demoInitialized"))return;
                LovePlusScriptTextBankUiProbe.Observe(host,output);
                var session=Get<LovePlusPersistentSession>("persistentSession");
                if(stage==0)
                {
                    target=new RenderTexture(720,1592,24);
                    cameraRoot=new GameObject("Incoming UI Input Camera",typeof(Camera));
                    var camera=cameraRoot.GetComponent<Camera>();camera.enabled=false;camera.targetTexture=target;
                    camera.transform.position=new Vector3(0,0,-10);
                    var canvas=Get<Canvas>("canvas");canvas.renderMode=RenderMode.ScreenSpaceCamera;
                    canvas.worldCamera=camera;canvas.planeDistance=1;
                    Call("StopOriginalScenario",true);session.StartNewGame();
                    session.Progression.OpeningProfile.SetRoomStyle(1);
                    session.StoryMode.BeginOpening();session.StoryMode.CompleteOpening();
                    session.Progression.FriendMode.Complete(fixtureGirl);
                    session.Progression.LoverMode.CompleteConfession(fixtureGirl,session.Progression.Relationship((uint)fixtureGirl),session.Progression.Calendar.OriginalDate);
                    session.StoryMode.CompleteFriendMode();
                    session.ScenarioState.WriteBitFlag(LovePlusLoverHomeInterruptResolver.TutorialStartedFlag,1); LovePlusLoverHomeInterruptResolver.MarkInitialFirstDateSeen(session.ScenarioState);
                    var scheduler=new LovePlusStoryModeSession(session.Progression,session.ScenarioState,session.StoryMode,LovePlusStoryModeDemoContent.Create());
                    //This explicit fixture starts after confession/title handoff,
                    //like the Quiz fixture. Natural confession is a separate test.
                    LovePlusLoverActivityStatistics.InitializeNewRelationship(session.ScenarioState);
                    LovePlusRenewalRomanticStatistics.InitializeNewRelationship(session.ScenarioState, fixtureGirl);
                    scheduler.InitializeLoverHome(observedTime: meetingClock);
                    if (meetingClock.HasValue) Set("loverEditorClock", (Func<DateTime>)(() => meetingClock.Value));
                    if(travelChangeOnly)
                    {
                        var now=DateTime.Now; var calendar=new LovePlusLoverCalendar(session.StoryMode.Profile,
                            session.Progression.ProfileConfessionDate,fixtureGirl);
                        var dates=Enumerable.Range(3,53).Select(offset=>now.Date.AddDays(offset))
                            .Where(day=>calendar.TravelPermittedBands(now,day)!=0).ToArray();
                        Require(dates.Length>=2,"Travel UI needs a real invitation window with two future start dates.");
                        travelOriginalDate=dates[0].AddHours(8);travelTargetDate=dates[1].AddHours(8);
                        var appointment=session.Progression.LoverMode.Appointments;
                        appointment.BeginDraft(0);appointment.SelectSpot(201);appointment.SelectDate(travelTargetDate.Value.Date.AddHours(18));appointment.CommitDraft(false);
                        appointment.BeginDraft(3);appointment.SelectSpot(2);appointment.SelectDate(travelOriginalDate.Value);appointment.CommitDraft(false);
                        session.ScenarioState.WriteU8Flag(0x04000885,1);
                        new LovePlusLoverDateParentReturn(session.ScenarioState).SetFlag(42,0);
                        session.Progression.LoverMode.ApplyClockFeeling(240);
                    }
                    if(extraDateOnly)
                    {
                        new LovePlusLoverSharedStock(session.ScenarioState,session.Progression.LoverMode.Inventory).Acquire(2,2,DateTime.Now);
                        var ability=new LovePlusPlayerAbilityState(session.ScenarioState);
                        for(var axis=0;axis<4;axis++)ability.Set(axis,252);
                        session.Progression.LoverMode.ApplyClockFeeling(240);
                    }
                    var doc=LovePlusSaveCodec.Capture(session.Progression,session.ScenarioState,1,DateTimeOffset.UtcNow,session.StoryMode);
                    doc.progression.profile_confession_date=DateTime.SpecifyKind(DateTime.Now,DateTimeKind.Unspecified).ToString("O");
                    new LovePlusJsonSaveStore(Path.Combine(output,"saves")).Save(session.SlotName,doc);
                    Require(session.TryLoad(),"UI fixture save did not load");
                    Call("StartOrContinueStory",true,true);stage=1;return;
                }
                var activeScheduler = Get<LovePlusStoryModeSession>("storyModeSession");
                if (activeScheduler?.IsExecutingLoverHomeInterrupt == true)
                {
                    var homeVm = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
                    Require(homeVm?.Status != ScenarioRuntimeStatus.Faulted, "Home event around phone failed: " + homeVm?.Error);
                    if (EditorApplication.timeSinceStartup < nextHomeNotice) return;
                    nextHomeNotice = EditorApplication.timeSinceStartup + .12;
                    if (homeVm?.PendingTicket?.Kind == ScenarioTicketKind.Dialogue) Call("OnScenarioAdvance");
                    return;
                }
                var homePanel=Get<GameObject>("loverHomeRoot");
                if (stage == 40)
                {
                    var telephone = Get<GameObject>("loverTelephoneRoot");
                    if (telephone == null || !telephone.activeInHierarchy) return;
                    // Explicit outgoing9 fixture; the original menu has no conversation row.
                    if (outgoingMeetingOnly || extraDateOnly || travelChangeOnly)
                    {
                        outgoingActiveBefore=session.Progression.PlayerActive.Current;
                        if (!Click(telephone, travelChangeOnly ? "Telephone ChangeTravel" : extraDateOnly ? extraReschedulePhase==1 ? "Telephone ChangeDate" : "Telephone ExtraDate" : "Telephone InviteOut")) return;
                    }
                    else Call("StartLoverTelephoneConversation");
                    stage = 41;
                    return;
                }
                if (stage == 41)
                {
                    if (outgoingMeetingOnly || extraDateOnly || travelChangeOnly)
                    {
                        var invitation = Get<LovePlusLoverInvitationTransaction>("loverInvitationTransaction");
                        if (invitation == null)
                        {
                            var disk = new LovePlusPersistentSession(new LovePlusJsonSaveStore(Path.Combine(output,"saves")), session.SlotName);
                            Require(disk.TryLoad(), "Outgoing invitation did not save.");
                            if(travelChangeOnly)
                            {
                                var cancelled=extraDateCancel=="date";
                                var record=disk.Progression.LoverMode.Appointments.Record(3);
                                Require(extraDateCancelled==cancelled && record.Date==(cancelled?travelOriginalDate:travelTargetDate) &&
                                    record.Status==(cancelled?1:2) && record.Spot==2 &&
                                    disk.Progression.PlayerActive.Current==outgoingActiveBefore && disk.ScenarioState.ReadU8Flag(0x04000885)==1 &&
                                    disk.Progression.LoverMode.Appointments.Record(0).Date==travelTargetDate.Value.Date.AddHours(18),
                                    "Travel date/count/Active/trip kind/ordinary appointment did not persist.");
                                Capture(cancelled?"travel-change-cancelled-return":"travel-changed-return");
                            }
                            else if(extraDateOnly)
                            {
                                var record=disk.Progression.LoverMode.Appointments.Record(1);
                                if(extraReschedulePhase==1)
                                {
                                    var cancelled=extraDateCancel!="";
                                    Require(extraDateCancelled==cancelled && record.IsActive && record.Spot==3 &&
                                        record.Status==(cancelled?1:2) && (cancelled ? record.Date==extraOriginalDate : record.Date>extraOriginalDate) &&
                                        disk.Progression.PlayerActive.Current==outgoingActiveBefore,
                                        "Extra-date reschedule did not persist its original date/count or charged again.");
                                }
                                else
                                {
                                    var accepted=extraReschedule || extraDateCancel=="";
                                    Require(extraDateCancelled==!accepted && record.IsActive==accepted &&
                                        (!accepted || record.Spot==3 && record.Date.Value.Date>DateTime.Now.Date) &&
                                        disk.Progression.PlayerActive.Current==outgoingActiveBefore-(accepted?20:0),
                                        "Extra-date original result/cost did not persist.");
                                }
                                Require(new LovePlusLoverSharedStock(disk.ScenarioState,disk.Progression.LoverMode.Inventory).IsOwned(2,2),
                                    "Extra-date booking/reschedule consumed its ticket.");
                                Capture(extraReschedulePhase==1 ? "extra-date-rescheduled-return" : "extra-date-return");
                                if(extraReschedule && extraReschedulePhase==0)
                                {
                                    extraOriginalDate=record.Date;
                                    if(!LovePlusMyroomUiInput.TryClick(Get<Canvas>("canvas"),"Room Bar main_btn02"))return;
                                    extraReschedulePhase=1;stage=40;return;
                                }
                            }
                            else Require(disk.Progression.LoverMode.Appointments.Record(2).IsActive,
                                "Outgoing meeting did not save its slot2 appointment.");
                            Require(homePanel != null && homePanel.activeInHierarchy || Get<object>("callingDateSession") != null,
                                "Outgoing meeting did not return Home or begin its due continuation.");
                            outgoingDone = true;
                            Finish();
                            return;
                        }
                        var phone = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
                        Require(phone?.Status != ScenarioRuntimeStatus.Faulted, "Outgoing meeting failed: " + phone?.Error);
                        if (phone?.PendingTicket?.Kind == ScenarioTicketKind.Dialogue)
                        { dialogueLines++; Call("OnScenarioAdvance"); }
                        else if (Get<ScenarioAsyncTicket>("loverInvitationSelectorTicket") != null) DriveInvitationSelector(invitation);
                        else if (phone?.PendingTicket?.Kind == ScenarioTicketKind.Choice)
                        {
                            var choice = Get<Canvas>("canvas").GetComponentsInChildren<Button>()
                                .FirstOrDefault(value => value.name == "Scenario Choice 1" && value.gameObject.activeInHierarchy);
                            if (choice != null && Pointer(choice)) choiceClicks++;
                        }
                        return;
                    }
                    if (Get<LovePlusLoverTelephoneTransaction>("loverTelephoneTransaction") == null)
                    {
                        Require(homePanel != null && homePanel.activeInHierarchy, "Outgoing conversation did not return Home.");
                        Require(session.TryLoad(), "Outgoing conversation did not survive disk reload.");
                        foreach (var probe in nameRuntimes.Values) probe.VerifyReleased(Get<UnityScenarioPresentationSink>("scenarioPresentation"));
                        Call("RecreateStoryModeSession"); Capture("outgoing-conversation-reloaded");
                        outgoingDone = true; stage = 1; return;
                    }
                    var driver = Get<ScenarioRuntimeDriver>("scenarioDriver");
                    VerifyTelephoneNames(driver?.Runtime, session);
                    Require(driver?.Runtime?.Status != ScenarioRuntimeStatus.Faulted, "Outgoing phone VM failed: " + driver?.Runtime?.Error);
                    if (driver?.Runtime?.PendingTicket?.Kind == ScenarioTicketKind.Dialogue)
                    { dialogueLines++; Call("OnScenarioAdvance"); }
                    else if (driver?.Runtime?.PendingTicket?.Kind == ScenarioTicketKind.Choice)
                    {
                        var choice = Get<Canvas>("canvas").GetComponentsInChildren<Button>()
                            .FirstOrDefault(value => value.name == "Scenario Choice 1" && value.gameObject.activeInHierarchy);
                        if (choice != null && Pointer(choice)) choiceClicks++;
                    }
                    return;
                }
                if (stage >= 42 && stage <= 45)
                {
                    var page = Get<GameObject>("loverTelephoneRoot");
                    if (stage == 42)
                    {
                        if (page != null && page.activeInHierarchy && Click(page, "Telephone CallHistory"))
                        {
                            var entering = Get<GameObject>("loverTelephoneRoot");
                            VerifyAnswerphoneMotionLocked(entering);
                            Require(((RectTransform)entering.transform).anchoredPosition.x == 400 &&
                                entering.GetComponent<CanvasGroup>().alpha == 0, "History did not start at its original hidden slide endpoint.");
                            stage = 43;
                        }
                    }
                    else if (stage == 43)
                    {
                        if (page == null || page.name != "Lover Call History") return;
                        if (!page.GetComponent<CanvasGroup>().interactable) return;
                        var clock = page.transform.Find("Answerphone Panel/Received At");
                        Require(clock != null, "Call history did not display its saved time.");
                        Require(clock.GetComponent<Text>().text == "11月03日  AM 08:12" &&
                            clock.GetComponent<Text>().alignment == TextAnchor.MiddleCenter &&
                            clock.GetComponentsInChildren<RawImage>().Length == 0,
                            "Call history did not preserve its saved time as live text.");
                        VerifyAnswerphonePlayArtwork(page);
                        Capture("answerphone-menu");
                        if (!Pointer(page.transform.Find("Back Button").GetComponent<Button>())) return;
                        VerifyAnswerphoneMotionLocked(page);
                        answerphoneMotionChecked = true;
                        Require(new LovePlusLoverDateParentReturn(session.ScenarioState).TryReadRecentCall(out var priority, out _) &&
                            priority == 4, "Returning from call history consumed the message.");
                        session.ScenarioState.CopyNativeValue(0x4c50000a, 0x4c500006);
                        stage = 44;
                    }
                    else if (stage == 44)
                    {
                        if (page != null && page.name == "Lover Telephone" && page.activeInHierarchy &&
                            Click(page, "Telephone CallHistory")) stage = 45;
                    }
                    else if (page != null && page.activeInHierarchy)
                    {
                        if (!page.GetComponent<CanvasGroup>().interactable) return;
                        if (!answerphoneMissingRouteChecked)
                        {
                            Require(page.transform.Find("Answerphone Panel/Received At") == null,
                                "Call history displayed a time from a partial record.");
                            answerphoneSavedCatalog = Get<LovePlusScenarioPlayerCatalogDocument>("scriptBankCatalog");
                            answerphoneStartingRevision = session.Revision;
                            Set("scriptBankCatalog", new LovePlusScenarioPlayerCatalogDocument());
                            if (!Click(page, "播放留言"))
                            {
                                Set("scriptBankCatalog", answerphoneSavedCatalog);
                                answerphoneSavedCatalog = null;
                                return;
                            }
                            answerphoneClosingPage = page;
                            VerifyAnswerphoneMotionLocked(page);
                            stage = 48;
                            return;
                        }
                        if (!Click(page, "播放留言")) return;
                        VerifyAnswerphoneMotionLocked(page);
                        stage = 49;
                    }
                    return;
                }
                if (stage == 48)
                {
                    if (ReferenceEquals(Get<GameObject>("loverTelephoneRoot"), answerphoneClosingPage)) return;
                    Set("scriptBankCatalog", answerphoneSavedCatalog);
                    answerphoneSavedCatalog = null;
                    VerifyAnswerphoneFailure(session, answerphoneStartingRevision);
                    answerphoneMissingRouteChecked = true;
                    ReopenWithSeparateAnswerphoneMessage(session);
                    return;
                }
                if (stage == 49)
                {
                    if (Get<LovePlusLoverTelephoneTransaction>("loverTelephoneTransaction") == null) return;
                    if (!answerphoneFaultChecked) stage = 47;
                    else
                    {
                        answerphoneSaveBlocker = Path.Combine(output, "saves", session.SlotName + ".tmp");
                        Directory.CreateDirectory(answerphoneSaveBlocker);
                        stage = 46;
                    }
                    return;
                }
                if (stage == 47)
                {
                    var runtime = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
                    if (runtime?.PendingTicket?.Kind != ScenarioTicketKind.Dialogue) return;
                    var revision = session.Revision;
                    Call("ShowScenarioFailure", AnswerphoneFault);
                    VerifyAnswerphoneFailure(session, revision);
                    Require(runtime.Status == ScenarioRuntimeStatus.Faulted && runtime.PendingTicket == null,
                        "Failed answerphone left a dialogue ticket active.");
                    answerphoneFaultChecked = true;
                    ReopenWithSeparateAnswerphoneMessage(session);
                    return;
                }
                if (stage == 46)
                {
                    if (answerphoneSaveFailed && !answerphoneRetried)
                    {
                        var savePage = Get<GameObject>("loverTelephoneRoot");
                        Require(savePage != null && savePage.name == "Save Telephone Result" &&
                            Get<bool>("loverTelephoneSavePending"), "Failed save did not retain its retry page.");
                        var store = new LovePlusJsonSaveStore(Path.Combine(output, "saves"));
                        Require(store.TryLoad(session.SlotName, out var before) &&
                            new LovePlusLoverDateParentReturn(LovePlusSaveCodec.Restore(before).ScenarioState)
                                .TryReadRecentCall(out var pendingPriority, out _) && pendingPriority == 4,
                            "Failed save changed the message on disk.");
                        var call = Get<LovePlusLoverTelephoneTransaction>("loverTelephoneTransaction");
                        Require(call != null && call.IsCommitted, "Failed save discarded its finished transaction.");
                        var owner = LovePlusLoverTelephoneManagerSession.For(session.ScenarioState);
                        var ownerRevision = owner.Revision;
                        if (Directory.Exists(answerphoneSaveBlocker)) Directory.Delete(answerphoneSaveBlocker);
                        if (!Click(savePage, "重试保存")) return;
                        Require(!Get<bool>("loverTelephoneSavePending") && answerphoneWrittenOwnerRevision == ownerRevision &&
                            answerphoneWrites == 1 && store.TryLoad(session.SlotName, out var after) &&
                            after.revision > before.revision,
                            "Retry did not save exactly once without publishing the manager again.");
                        answerphoneRetried = true;
                        return;
                    }
                    if (Get<LovePlusLoverTelephoneTransaction>("loverTelephoneTransaction") == null)
                    {
                        Require(answerphoneMissingRouteChecked && answerphoneFaultChecked && answerphoneRetried,
                            "Answerphone recovery cases were not exercised.");
                        Require(homePanel != null && homePanel.activeInHierarchy && session.TryLoad(),
                            "Answerphone did not return Home and reload.");
                        Require(new LovePlusLoverDateParentReturn(session.ScenarioState).TryReadRecentCall(out var priority, out _) &&
                            priority == 0, "Consumed message returned after save reload.");
                        foreach (var probe in nameRuntimes.Values) probe.VerifyReleased(Get<UnityScenarioPresentationSink>("scenarioPresentation"));
                        Call("RecreateStoryModeSession");
                        answerphoneDone = true;
                        stage = 1;
                        return;
                    }
                    var runtime = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
                    VerifyTelephoneNames(runtime, session);
                    Require(runtime?.Status != ScenarioRuntimeStatus.Faulted, "Answerphone VM failed: " + runtime?.Error);
                    if (runtime?.PendingTicket?.Kind == ScenarioTicketKind.Dialogue)
                    { dialogueLines++; Call("OnScenarioAdvance"); }
                    return;
                }

                var manager=LovePlusLoverTelephoneManagerSession.For(session.ScenarioState);
                if(stage==1 || stage==3 || stage==5)
                {
                    if(homePanel==null||!homePanel.activeInHierarchy)return;
                    if (stage == 1 && !outgoingDone)
                    {
                        if (LovePlusMyroomUiInput.TryClick(Get<Canvas>("canvas"), "Room Bar main_btn02")) stage = 40;
                        return;
                    }
                    if (stage == 1 && !answerphoneDone)
                    {
                        new LovePlusLoverDateParentReturn(session.ScenarioState).ObserveRecentCall(4,
                            LovePlusLoverTelephoneManagerSession.NativeClock(new DateTime(2026, 11, 3, 8, 12, 0)));
                        session.Save();
                        if (LovePlusMyroomUiInput.TryClick(Get<Canvas>("canvas"), "Room Bar main_btn02")) stage = 42;
                        return;
                    }
                    expectedIncoming=17;SeedFollowup(session,manager);
                    stage++;return;
                }
                var ringingPhone = homePanel?.GetComponentsInChildren<LovePlusMyroomButtonAnimator>()
                    .FirstOrDefault(value => value.name == "Room Bar main_btn02");
                if(stage==2)
                {
                    if(homePanel?.activeInHierarchy!=true || ringingPhone?.IsAttentionPlaying!=true)return;
                    Require(manager.IncomingKind==17,"Wrong original incoming kind");
                    Require(!Get<Canvas>("canvas").GetComponentsInChildren<Transform>()
                        .Any(value => value.name == "Incoming Telephone"), "Incoming call replaced the actual Home with a popup.");
                    var audio = Get<UnityScenarioAudioSink>("audioPresentation");
                    Require(audio.Document.TryResolveDynamic(1001, (uint)fixtureGirl, out var ring),
                        "Original incoming music is missing.");
                    if (audio.ActiveBackgroundMusicSelector != ring.selector) return;
                    Capture("ring");
                    Call("HideLoverIncomingTelephone");
                    Require(manager.IsRinging && !ringingPhone.Attention,"UI retirement changed the original pending call.");
                    Require(audio.ActiveBackgroundMusicSelector == LovePlusLoverHomeBgmResolver.ResolveSelector(
                        session.StoryMode.LoverCurrentDay.ObservedAt.Value), "Retiring ring presentation did not restore room music.");
                    Set("nextLoverIncomingUpdate",0f); Call("UpdateLoverIncomingTelephone");
                    Require(ringingPhone.Attention,"Original pending call did not restore its Home indication.");
                    ringPausedSeconds=manager.IncomingRingSeconds;
                    Set("applicationPaused",true);
                    ringPauseUntil=Time.realtimeSinceStartupAsDouble+1;
                    stage=19;return;
                }
                if(stage==19)
                {
                    if(Time.realtimeSinceStartupAsDouble<ringPauseUntil)return;
                    Require(manager.IsRinging && Math.Abs(manager.IncomingRingSeconds-ringPausedSeconds)<0.05,
                        "Busy Home consumed the original ringing countdown");
                    Set("applicationPaused",false);
                    stage=4;return;
                }
                if(stage==4)
                {
                    if(ringingStarted==0)
                    {
                        if(homePanel?.activeInHierarchy!=true || ringingPhone?.IsAttentionPlaying!=true)return;
                        ringingStarted=Time.realtimeSinceStartupAsDouble;return;
                    }
                    if(manager.IsRinging)
                    {
                        Require(Time.realtimeSinceStartupAsDouble-ringingStarted<23,"Original20-second ring never expired");
                        return;
                    }
                    Require(Time.realtimeSinceStartupAsDouble-ringingStarted>=19.5,"Ring expired before original20 seconds");
                    Require(homePanel!=null&&homePanel.activeInHierarchy,"Expired call did not return Home");
                    Require(!ringingPhone.Attention && !ringingPhone.IsAttentionPlaying,"Expired call retained its ringing animation");
                    Require(Get<UnityScenarioAudioSink>("audioPresentation").ActiveBackgroundMusicSelector ==
                        LovePlusLoverHomeBgmResolver.ResolveSelector(session.StoryMode.LoverCurrentDay.ObservedAt.Value),
                        "Timed-out call did not restore the room BGM");
                    stage=5;return;
                }
                if(stage==6 || stage==9 || stage==12 || stage==15)
                {
                    if(homePanel?.activeInHierarchy!=true || ringingPhone?.IsAttentionPlaying!=true)return;
                    Require(manager.IncomingKind==expectedIncoming,"Unexpected informational call: "+manager.IncomingKind+" expected="+expectedIncoming);
                    if(!LovePlusMyroomUiInput.TryClick(Get<Canvas>("canvas"),"Room Bar main_btn02"))return;
                    stage++;return;
                }
                if(stage==7 || stage==10 || stage==13 || stage==16)
                {
                    if(Get<LovePlusMyroomMenuTransition>("roomMenuTransition").IsPlaying)return;
                    var transaction=Get<LovePlusLoverIncomingTelephoneTransaction>("loverIncomingTelephoneTransaction");
                    if(transaction!=null)
                    {
                        var driver=Get<ScenarioRuntimeDriver>("scenarioDriver");
                        VerifyTelephoneNames(driver?.Runtime, session);
                        if(driver?.Runtime?.PendingTicket?.Kind==ScenarioTicketKind.Dialogue)
                        { dialogueLines++;Call("OnScenarioAdvance"); }
                        else if(driver?.Runtime?.PendingTicket?.Kind==ScenarioTicketKind.Choice)
                        {
                            //Bootstrap creates Canvas as a separate root, so its
                            //actual visible choices are not host descendants.
                            var choice=Get<Canvas>("canvas").GetComponentsInChildren<Button>()
                                .FirstOrDefault(value=>value.name=="Scenario Choice 1"&&value.gameObject.activeInHierarchy);
                            if(choice!=null && Pointer(choice)) choiceClicks++;
                        }
                        return;
                    }
                    Require(homePanel!=null&&homePanel.activeInHierarchy || stage==16&&Get<object>("loverDateSession")!=null,
                        "Completed incoming did not return Home or its due Date continuation");
                    Require(dialogueLines>0,"Original incoming did not speak");
                    var disk=new LovePlusPersistentSession(new LovePlusJsonSaveStore(Path.Combine(output,"saves")),session.SlotName);
                    Require(disk.TryLoad(),"Incoming completion did not save");
                    var record=new LovePlusLoverDateParentReturn(disk.ScenarioState);
                    var acceptedBit=expectedIncoming==17?11:expectedIncoming==10?6:expectedIncoming==31?21:9;
                    Require(record.TryReadFlag(acceptedBit,out var answered)&&answered,"Original acceptance flag did not persist: "+acceptedBit);
                    if(expectedIncoming==17) Require(record.TryReadFlag(40,out var selected)&&selected,"Original followup-selection flag40 did not persist");
                    Require(!LovePlusLoverTelephoneManagerSession.For(disk.ScenarioState).IsRinging,"Reload fabricated pending call");
                    if(stage==16) { foreach (var probe in nameRuntimes.Values) probe.VerifyReleased(Get<UnityScenarioPresentationSink>("scenarioPresentation")); Require(nameRuntimes.Count >= 6 && outgoingDone,"Incoming call cases did not bind their own name owners."); Require(choiceClicks>0,"Late-arrival script choice was not clicked.");Finish();return; }
                    stage++;return;
                }
                if(stage==20)
                {
                    if(homePanel?.activeInHierarchy!=true || ringingPhone?.IsAttentionPlaying!=true)return;
                    Require(manager.IncomingKind==2,"Invitation fixture lost actual ring");
                    if(!LovePlusMyroomUiInput.TryClick(Get<Canvas>("canvas"),"Room Bar main_btn02"))return;
                    stage=21;return;
                }
                if(stage==21)
                {
                    if(Get<LovePlusMyroomMenuTransition>("roomMenuTransition").IsPlaying)return;
                    var invitation=Get<LovePlusLoverInvitationTransaction>("loverInvitationTransaction");
                    if(invitation!=null)
                    {
                        var driver=Get<ScenarioRuntimeDriver>("scenarioDriver");
                        VerifyTelephoneNames(driver?.Runtime, session);
                        var ticket=driver?.Runtime?.PendingTicket;
                        if(ticket?.Kind==ScenarioTicketKind.Dialogue)
                        { dialogueLines++;Call("OnScenarioAdvance"); }
                        else if(ticket?.Kind==ScenarioTicketKind.Choice)
                        {
                            var choice=Get<Canvas>("canvas").GetComponentsInChildren<Button>()
                                .FirstOrDefault(value=>value.name=="Scenario Choice 1"&&value.gameObject.activeInHierarchy);
                            if(choice!=null&&Pointer(choice))choiceClicks++;
                        }
                        else if(Get<ScenarioAsyncTicket>("loverInvitationSelectorTicket")!=null)
                            DriveInvitationSelector(invitation);
                        return;
                    }
                    Require(homePanel!=null&&homePanel.activeInHierarchy,"Invitation did not return Home");
                    var disk=new LovePlusPersistentSession(new LovePlusJsonSaveStore(Path.Combine(output,"saves")),session.SlotName);
                    Require(disk.TryLoad(),"Incoming invitation completion did not save");
                    Require(disk.Progression.LoverMode.Appointments.Record(0).IsActive,
                        "Incoming invitation did not persist actual119 appointment");
                    Require(invitationSelectors>0,"No actual invitation selector click");
                    Require(new LovePlusLoverMailNotificationState(disk.ScenarioState).TryReadPrivateFlag(61,out var mailFlag)&&mailFlag,
                        "Incoming invitation Mail+410c bit29 did not persist");
                    Capture("incoming-invitation-complete");
                    invitationDone=true;stage=11;return;
                }
                if(stage==8 || stage==11 || stage==14)
                {
                    if(homePanel==null||!homePanel.activeInHierarchy)return;
                    if(stage==11&&!invitationDone)
                    { SeedInvitation(session,manager);stage=20;return; }
                    expectedIncoming=stage==8?(byte)10:stage==11?(byte)31:(byte)14;
                    if(expectedIncoming==31) SeedQuarrel(session,manager);
                    else SeedAppointment(session,manager,expectedIncoming);
                    stage++;return;
                }

            }
            catch(Exception error){failure=error.ToString();Finish();}
        }

        private static void SeedInvitation(LovePlusPersistentSession session,LovePlusLoverTelephoneManagerSession manager)
        {
            var now=DateTime.Now;
            Require(LovePlusLoverTelephoneRules.IsIncomingTimeAllowed(2,LovePlusLoverTelephoneRules.TimeBandForHour(now.Hour)),
                "Incoming2 UI fixture requires original allowed time band");
            var appointments=session.Progression.LoverMode.Appointments.CaptureSnapshot();
            foreach(var record in appointments.records)record.status=0;
            session.Progression.LoverMode.CommitAppointments(LovePlusLoverAppointmentState.Restore(appointments));
            session.Progression.LoverMode.ApplyClockFeeling(240);
            var abilities=new LovePlusPlayerAbilityState(session.ScenarioState);
            for(var axis=0;axis<4;axis++)abilities.Set(axis,252);
            var recordOwner=new LovePlusLoverDateParentReturn(session.ScenarioState);
            foreach(var bit in new[]{6,7,8,9,10,25,26,28,29,30,31,39,40,41,42})recordOwner.SetFlag(bit,0);
            //Qualification is independently compared against1177 complete ARM
            //cases. This fixture publishes a genuine20-second manager ring so
            //UI validation is possible on Sunday afternoons too.
            typeof(LovePlusLoverTelephoneManagerSession).GetMethod("BeginRinging",Private)
                .Invoke(manager,new object[]{(byte)2,now,recordOwner});
            Set("nextLoverIncomingUpdate",0f);
        }

        private static bool VerifySchoolMap(LovePlusLoverInvitationTransaction transaction)
        {
            if (Get<LovePlusScreenTransition>("townMapTransition")?.IsRunning == true) return false;
            var map = Get<GameObject>("loverTownMapRoot");
            if (map?.activeInHierarchy != true) return false;
            var view = map.GetComponent<LovePlusTownMapView>();
            if (!view.Presentation.IsReady) return false;
            var areas = transaction.MeetingPlaces.Select(row => row.Spot / 100).Distinct().ToArray();
            var area = Get<int>("townMapSelectedArea");
            if (meetingMapPhase == 0)
            {
                Require(areas.Contains(5), "School fixture did not produce real school candidates.");
                Require(area == (areas.Length == 1 ? areas[0] : -1), "Meeting map ignored native initial region.");
                if (areas.Length > 1)
                {
                    Require(!map.GetComponentsInChildren<Button>().Any(button => button.name == "Town Map Area 5"),
                        "School leaked into the town overview.");
                    Capture("school-hidden-from-overview");
                    if (Click(map, "Town Map Area 0")) meetingMapPhase = 1;
                    return false;
                }
                meetingMapPhase = 2;
            }
            if (meetingMapPhase == 1)
            {
                if (area != 0) return false;
                if (Click(map, "Town Map Area 5")) meetingMapPhase = 2;
                return false;
            }
            if (meetingMapPhase == 2)
            {
                if (area != 5) return false;
                var expected = transaction.MeetingPlaces.Where(row => row.Spot / 100 == 5).Select(row => row.Spot).OrderBy(spot => spot);
                var actual = map.GetComponentsInChildren<Button>(true).Where(button => button.name.StartsWith("Telephone Place "))
                    .Select(button => int.Parse(button.name.Substring("Telephone Place ".Length))).OrderBy(spot => spot);
                Capture("school-region");
                Require(actual.SequenceEqual(expected) && !view.HasInformation,
                    "School labels or initial information card differ: " + string.Join(",", actual) + " / " + string.Join(",", expected) + "; information=" + view.HasInformation);
                Require(map.GetComponentsInChildren<Button>().Single(button => button.name == "Town Map Back") is LovePlusTexturedButton,
                    "Meeting map back did not use the shared arced button.");
                if (Click(map, "Town Map List")) meetingMapPhase = 3;
                return false;
            }
            if (meetingMapPhase == 3)
            {
                Require(view.HasPlaceList, "School list did not open from the pointer input.");
                Capture("school-place-list");
                if (Click(map, "Town Map List")) meetingMapPhase = 4;
                return false;
            }
            Require(!view.HasPlaceList, "School list did not close.");
            return true;
        }

        private static void DriveInvitationSelector(LovePlusLoverInvitationTransaction transaction)
        {
            VerifyRetiredInvitationCallbacks(transaction);
            var root=Get<GameObject>("loverTelephoneRoot");
            if(root==null||!root.activeInHierarchy)return;
            var titleBar=Get<LovePlusTitleBar>("loverTelephoneTitleBar");
            var title=root.GetComponentsInChildren<Text>().FirstOrDefault(text=>text.name=="Title")?.text ?? titleBar?.Label?.text;
            var buttons=root.GetComponentsInChildren<Button>();
            string desired;
            var selector=Get<ScenarioAsyncTicket>("loverInvitationSelectorTicket");
            if (Get<LovePlusStartupSequenceController>("startupSequence")?.IsLoading == true) return;
            if (selector.Payload is 124 or 125)
            {
                var visibleMap = Get<GameObject>("loverTownMapRoot");
                if (Get<LovePlusScreenTransition>("townMapTransition")?.IsRunning == true ||
                    visibleMap?.activeInHierarchy != true ||
                    visibleMap.GetComponent<LovePlusTownMapView>()?.Presentation.IsReady != true) return;
            }
            //The stale-page check deliberately rebuilds the map. Capture its
            //replacement only after the white cover and actual map load end.
            if (capturedReadySelectors.Add(selector)) Capture("invitation-selector-"+selector.Payload);
            if(selector.Payload==122)
            {
                if(extraDateCancel=="date" && !extraDateCancelled &&
                    (travelChangeOnly || extraDateOnly && (!extraReschedule || extraReschedulePhase==1)))
                {
                    if(Click(root,"Back Button"))extraDateCancelled=true;
                    return;
                }
                var now=transaction.Now.Date;
                var end=new DateTime(now.Year,now.Month,1).AddMonths(2);
                var start=extraReschedulePhase==1 ? extraOriginalDate.Value.Date.AddDays(1) : now;
                var date=transaction.IsTravelChange ? travelTargetDate.Value : Enumerable.Range(0, (end-start).Days)
                    .Select(offset=>start.AddDays(offset)).First(day=>transaction.BandsFor(day)!=0);
                var control=LovePlusMyroomUiInput.AppointmentCalendarControl(root,date);
                if(Pointer(control)&&control.name=="Confirm Date")invitationSelectors++;
                return;
            }
            if(selector.Payload==125)
            {
                var map=Get<GameObject>("loverTownMapRoot");
                if(map?.activeInHierarchy==true && Click(map,"Continue Place"))invitationSelectors++;
                return;
            }
            if(selector.Payload==124)
            {
                if (meetingClock.HasValue && !VerifySchoolMap(transaction)) return;
                var place=transaction.IsMeeting ? transaction.MeetingPlaces.First().Spot :
                    LovePlusLoverAppointmentCatalog.Entries.First(row=>LovePlusFriendSpotHistory.ReadLevel(transaction.State,row.Spot)>0).Spot;
                var control=LovePlusMyroomUiInput.AppointmentMapControl(Get<GameObject>("loverTownMapRoot"),place/100,place);
                if(control!=null&&Pointer(control)&&control.name=="Information Confirm")invitationSelectors++;
                return;
            }
            if(extraDateOnly && (!extraReschedule || extraReschedulePhase==1) && !extraDateCancelled &&
                extraDateCancel=="ticket" && (title=="约会票据" || title=="约会票券"))
            {
                if(Click(root,"Cancel Extra Date Ticket") || Click(root,"取消"))extraDateCancelled=true;
                return;
            }
            if(selector.Payload==126)
            {
                var evening=(Func<DateTime,bool>)typeof(LovePlusLoverInvitationTransaction)
                    .GetField("eveningParkOpen",Private).GetValue(transaction);
                var draft=transaction.Appointments.Draft;
                DateTime? desiredTime=null;
                for(var time=transaction.MinimumSelectableTime;time<=transaction.Now.Date.AddHours(20);time=time.AddMinutes(10))
                {
                    var selected=draft.Date.Value.Date.Add(time.TimeOfDay);
                    if((transaction.IsExtraDate ? LovePlusLoverExtraDateRules.CheckTime(selected.Hour) :
                        LovePlusLoverAppointmentTime.CheckTime(transaction.Now,selected,
                        transaction.PermittedBands,draft.Spot,evening(selected)))!=0)continue;
                    desiredTime=selected;break;
                }
                Require(desiredTime.HasValue,"Original proposal has no valid time");
                var control=LovePlusMyroomUiInput.AppointmentTimeControl(root,desiredTime.Value.TimeOfDay);
                if(Pointer(control)&&control.name=="Confirm Time")invitationSelectors++;
                return;
            }
            desired=buttons.Select(button=>button is LovePlusTexturedButton ? button.name : button.transform.parent.name)
                .First(name=>name!="取消"&&name!="Cancel Extra Date Ticket"&&name!="上一页"&&name!="下一页");
            if(Click(root,desired))invitationSelectors++;
        }

        private static void VerifyRetiredInvitationCallbacks(LovePlusLoverInvitationTransaction transaction)
        {
            var runtime=Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
            var ticket=runtime?.PendingTicket;
            var selector=Get<ScenarioAsyncTicket>("loverInvitationSelectorTicket");
            var page=Get<GameObject>("loverTelephoneRoot");
            if(selector==null || page?.activeInHierarchy!=true || !checkedSelectorTickets.Add(selector))return;
            var id=selector.Payload;
            var map=Get<GameObject>("loverTownMapRoot");
            var isMap=id==124 || id==125;
            if(isMap && map?.activeInHierarchy!=true) { checkedSelectorTickets.Remove(selector); return; }
            Require(runtime!=null && runtime.RegisteredAsyncCommands.Contains(id) &&
                Get<ScenarioAllPresentationBarrier>("allPresentationBarrier").OwnsScopedWait(runtime,ticket),
                "Telephone selector did not suspend at its original wait boundary.");
            var callbacks=(isMap ? map : page).GetComponentsInChildren<Button>().Select(button=>button.onClick).ToArray();
            var state=JsonConvert.SerializeObject(transaction.State.CaptureSnapshot());
            var appointments=JsonConvert.SerializeObject(transaction.Appointments.CaptureSnapshot());
            var active=transaction.Active.Current;
            // Replace only the actual visible view. Keep this VM, ticket and
            // transaction, so the old buttons cannot rely on a different ticket
            // to reject stale selection, cancellation and pagination callbacks.
            Call("ShowLoverInvitationPage",id,selector,0);
            var current=Get<GameObject>("loverTelephoneRoot");
            Require(!ReferenceEquals(page,current),"Selector lifecycle fixture did not retire its old page.");
            foreach(var callback in callbacks)callback.Invoke();
            Require(ReferenceEquals(current,Get<GameObject>("loverTelephoneRoot")) &&
                ReferenceEquals(runtime,Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime) &&
                ReferenceEquals(ticket,runtime.PendingTicket) && runtime.Status==ScenarioRuntimeStatus.Suspended &&
                ReferenceEquals(transaction,Get<LovePlusLoverInvitationTransaction>("loverInvitationTransaction")) &&
                state==JsonConvert.SerializeObject(transaction.State.CaptureSnapshot()) &&
                appointments==JsonConvert.SerializeObject(transaction.Appointments.CaptureSnapshot()) &&
                active==transaction.Active.Current,"Retired selector callbacks changed the current page, VM or invitation owners.");
            retiredSelectorCallbacks+=callbacks.Length;
        }

        private static void SeedFollowup(LovePlusPersistentSession session,LovePlusLoverTelephoneManagerSession manager)
        {
            var now=DateTime.Now;
            Require(LovePlusLoverTelephoneRules.IsIncomingTimeAllowed(17,LovePlusLoverTelephoneRules.TimeBandForHour(now.Hour)),
                "This production-clock UI check requires original incoming17 availability (08:00..23:59 local)");
            session.Progression.LoverMode.ApplyClockFeeling(240);
            var appointment=session.Progression.LoverMode.Appointments.CaptureSnapshot();
            appointment.records[0].status=6;appointment.records[0].date=now.AddHours(-1).ToString("O"); appointment.records[0].native_empty_date_known=false;appointment.records[0].spot=201;
            session.Progression.LoverMode.CommitAppointments(LovePlusLoverAppointmentState.Restore(appointment));
            var record=new LovePlusLoverDateParentReturn(session.ScenarioState);
            foreach(var bit in new[]{25,26,28,29,30,31,40,41,42})record.SetFlag(bit,bit==25?1u:0u);
            var incoming=new LovePlusLoverIncomingTelephoneState(session.ScenarioState);
            incoming.ObserveLastFollowup(0);incoming.ObserveClock(now);
            //Only the scheduler's elapsed monotonic fixture is accelerated.
            //Production UI then performs the actual poll/ring/20-second timeout.
            manager.PollDateFollowup(session.ScenarioState,session.Progression.LoverMode,now,
                Time.realtimeSinceStartupAsDouble-600,false);
            Set("nextLoverIncomingUpdate",0f);
        }
        private static void SeedQuarrel(LovePlusPersistentSession session,LovePlusLoverTelephoneManagerSession manager)
        {
            var now=DateTime.Now;
            var appointment=session.Progression.LoverMode.Appointments.CaptureSnapshot();
            foreach(var record in appointment.records)record.status=0;
            session.Progression.LoverMode.CommitAppointments(LovePlusLoverAppointmentState.Restore(appointment));
            var native=new LovePlusLoverDateParentReturn(session.ScenarioState);
            foreach(var bit in new[]{9,10,18,21,22,23,24,39,40,41,42})native.SetFlag(bit,bit==18?1u:0u);
            native.ObserveTimeBand(7);
            session.ScenarioState.WriteBitFlag(0x04000397u + (uint)fixtureGirl,1);
            session.ScenarioState.WriteU8Flag(0x04000220u + (uint)fixtureGirl,3);
            session.ScenarioState.WriteU8Flag(0x0400080du + (uint)fixtureGirl,0);
            new LovePlusLoverIncomingTelephoneState(session.ScenarioState).ObserveClock(now);
            manager.PollDateFollowup(session.ScenarioState,session.Progression.LoverMode,now,Time.realtimeSinceStartupAsDouble-600,false);
            Set("nextLoverIncomingUpdate",0f);
        }
        private static void SeedAppointment(LovePlusPersistentSession session,LovePlusLoverTelephoneManagerSession manager,byte kind)
        {
            var now=DateTime.Now;var lover=session.Progression.LoverMode;
            var band=LovePlusLoverTelephoneRules.TimeBandForHour(now.Hour);
            Require(band>=2&&band<6,"Reminder/late-call UI check requires original availability08:00..20:59 local");
            lover.ApplyClockFeeling(240);
            var scheduled=now.AddDays(1);
            if(kind==14)
            {
                var calendar=new LovePlusLoverCalendar(session.StoryMode.Profile,session.Progression.ProfileConfessionDate,lover.GirlId);
                scheduled=now;
                for(var i=0;i<3;i++)
                {
                    var patience=LovePlusLoverDateEnvironment.PatienceMinutes(lover.GirlId,lover.CharacterType.Value,4,201,
                        scheduled.Month,scheduled.Hour,calendar);
                    scheduled=now.AddMinutes(-patience).AddSeconds(-2);
                }
            }
            var appointment=lover.Appointments.CaptureSnapshot();
            appointment.records[0].status=1;appointment.records[0].date=scheduled.ToString("O"); appointment.records[0].native_empty_date_known=false;appointment.records[0].spot=201;
            lover.CommitAppointments(LovePlusLoverAppointmentState.Restore(appointment));
            var record=new LovePlusLoverDateParentReturn(session.ScenarioState);
            foreach(var bit in new[]{6,7,8,9,10,25,26,28,29,30,31,39,40,41,42})record.SetFlag(bit,0);
            record.ObserveTimeBand(7);
            new LovePlusLoverIncomingTelephoneState(session.ScenarioState).ObserveClock(now);
            manager.PollDateFollowup(session.ScenarioState,lover,now,Time.realtimeSinceStartupAsDouble-600,false);
            Set("nextLoverIncomingUpdate",0f);
        }
        private static void VerifyAnswerphonePlayArtwork(GameObject page)
        {
            var panel = page.transform.Find("Answerphone Panel");
            var button = panel.Find("播放留言").GetComponent<LovePlusTexturedButton>();
            Require(panel.GetComponent<LovePlusWindowFrame>() != null &&
                panel.Find("Title").GetComponent<Text>().text == "最新的来电" &&
                button.Label.text == "播放电话留言" &&
                button.GetComponentsInChildren<LovePlusPlayTriangleGraphic>().Length == 1 &&
                panel.GetComponentsInChildren<RawImage>().Length == 0,
                "Answerphone bypassed shared components or used baked text artwork.");
            button.Selected = true;
            Require(button.transform.Find("Face/Selected Shading").gameObject.activeSelf,
                "Answerphone lost the common button pressed styling.");
            button.Selected = false;
        }

        private static void VerifyAnswerphoneFailure(LovePlusPersistentSession session, long revision)
        {
            var store = new LovePlusJsonSaveStore(Path.Combine(output, "saves"));
            Require(Get<GameObject>("loverHomeRoot")?.activeInHierarchy == true &&
                Get<Text>("loverHomeStatus").text == "留言播放已中断。" &&
                Get<LovePlusLoverTelephoneTransaction>("loverTelephoneTransaction") == null &&
                !Get<bool>("loverTelephoneSavePending") && session.Revision > revision &&
                store.TryLoad(session.SlotName, out var saved) &&
                new LovePlusLoverDateParentReturn(LovePlusSaveCodec.Restore(saved).ScenarioState)
                    .TryReadRecentCall(out var priority, out _) && priority == 0,
                "Stopped answerphone task did not clear and save the message.");
        }

        private static void ReopenWithSeparateAnswerphoneMessage(LovePlusPersistentSession session)
        {
            new LovePlusLoverDateParentReturn(session.ScenarioState).ObserveRecentCall(4,
                LovePlusLoverTelephoneManagerSession.NativeClock(new DateTime(2026, 11, 3, 8, 12, 0)));
            session.Save();
            Call("ShowLoverTelephone");
            stage = 44;
        }

        private static void VerifyAnswerphoneMotionLocked(GameObject page)
        {
            Require(page != null && ReferenceEquals(Get<GameObject>("loverTelephoneRoot"), page) &&
                !page.GetComponent<CanvasGroup>().interactable && Get<Coroutine>("loverTelephoneHistoryMotion") != null,
                "Telephone history motion did not lock its input.");
            var play = page.transform.Find("Answerphone Panel/播放留言")?.GetComponent<LovePlusTexturedButton>();
            foreach (var button in page.GetComponentsInChildren<Button>())
            {
                ExecuteEvents.Execute(button.gameObject, new PointerEventData(EventSystem.current)
                    { button = PointerEventData.InputButton.Left }, ExecuteEvents.pointerDownHandler);
                button.onClick.Invoke();
            }
            Require(ReferenceEquals(Get<GameObject>("loverTelephoneRoot"), page) &&
                Get<LovePlusLoverTelephoneTransaction>("loverTelephoneTransaction") == null &&
                ReferenceEquals(page.transform.Find("Answerphone Panel/播放留言")?.GetComponent<LovePlusTexturedButton>(), play),
                "A locked history button replaced its page or started a duplicate call.");
        }

        private static bool Click(GameObject root,string label)
        {
            Require(root!=null && root.activeInHierarchy,"Expected visible panel for "+label+
                "; scenario="+Get<bool>("scenarioSessionActive"));
            //CreateSizedTextButton keeps Label beside its transparent Button,
            //inside the named parent. Match the real active hit target.
            var buttons=root.GetComponentsInChildren<Button>();
            var matches=buttons.Where(button=>button.name==label || button.transform.parent.name==label).ToArray();
            Require(matches.Length==1,"Expected one visible "+label+"; actual="+
                string.Join(",",buttons.Select(b=>b.transform.parent.name+":"+b.IsInteractable())));
            return Pointer(matches[0]);
        }
        private static bool Pointer(Button button)
        {
            if(!button.IsInteractable())return false;
            Canvas.ForceUpdateCanvases();var rect=(RectTransform)button.transform;
            var pointer=new PointerEventData(EventSystem.current){button=PointerEventData.InputButton.Left,
                position=RectTransformUtility.WorldToScreenPoint(Get<Canvas>("canvas").worldCamera,rect.TransformPoint(rect.rect.center))};
            var hits=new List<RaycastResult>();EventSystem.current.RaycastAll(pointer,hits);
            if(hits.Count==0||hits[0].gameObject.GetComponentInParent<Button>()!=button)return false;
            pointer.pointerCurrentRaycast=hits[0];ExecuteEvents.Execute(button.gameObject,pointer,ExecuteEvents.pointerClickHandler);return true;
        }
        private static void Capture(string name)
        {
            var map = Get<GameObject>("loverTownMapRoot");
            foreach (var height in new[] {1280,1592})
                LovePlusScenarioCapture.Capture(host, output, name + "-" + height, 720, height,
                    verify: map?.activeInHierarchy == true ? (Action)(() => LovePlusLoverHomeUiSmokeTest.VerifyTownMapRender(map)) : null);
        }

        private static T Get<T>(string name)=>(T)typeof(LovePlusDemoBootstrap).GetField(name,Private).GetValue(host);
        private static void Set(string name,object value)=>typeof(LovePlusDemoBootstrap).GetField(name,Private).SetValue(host,value);
        private static object Call(string name,params object[] arguments)=>typeof(LovePlusDemoBootstrap).GetMethod(name,Private).Invoke(host,arguments);
        private static void Require(bool value,string message){if(!value)throw new InvalidOperationException(message);}
        private static void Finish()
        {
            if(stopping)return;stopping=true;EditorApplication.update-=Tick;
            if(cameraRoot!=null){cameraRoot.GetComponent<Camera>().targetTexture=null;UnityEngine.Object.DestroyImmediate(cameraRoot);}
            if(target!=null){target.Release();UnityEngine.Object.DestroyImmediate(target);}
            EditorApplication.isPlaying=false;
        }
    }
}
