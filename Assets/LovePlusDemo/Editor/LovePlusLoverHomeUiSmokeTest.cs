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
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static string previousRoot, output, failure;
        private static bool previousStartup, previousOptionsEnabled, stopping;
        private static EnterPlayModeOptions previousOptions;
        private static LovePlusDemoBootstrap host;
        private static double deadline;
        private static int stage;
        private static bool testActivities, testScheduleOnly;
        private static double nextInput;
        private static int planningActive, planningCost;
        private static string activityCalendarBaseline;
        private static int blockedClicks;
        private static GameObject portraitCameraHost;
        private static RenderTexture portraitTarget;

        // Use -executeMethod without -quit; the harness exits after Play Mode.
        public static void RunFromCommandLine()
        {
            Run(false);
        }

        public static void RunActivitiesFromCommandLine()
        {
            RunRtmOuting(true);
        }

        public static void RunScheduleFromCommandLine()
        {
            LovePlus.Scenario.Editor.LoverDateAppearanceSmokeTest.RunFromCommandLine();
            LovePlus.Scenario.Editor.LoverQuestAgeSmokeTest.RunFromCommandLine();
            LovePlus.Scenario.Editor.LoverDiarySmokeTest.RunFromCommandLine();
            LovePlus.Scenario.Editor.LoverOfflineScheduleSmokeTest.RunFromCommandLine();
            LovePlusBackgroundOwnerSmokeTest.RunFromCommandLine();
            Run(false, true);
        }

        private static void Run(bool activities, bool scheduleOnly = false, bool clockSynchronization = false, bool retrospect = false, bool inventory = false, bool photography = false, bool archiveReplay = false, bool deferred = false, bool allowance = false)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                throw new InvalidOperationException("UI captures require a graphics device; omit -nographics.");
            testInitialTravel = false; testEnoshima = false;
            testPasswordRewards = false;
            testTitleSpecialDay = false;
            testStoryPhotography = false;
            testAllowance = allowance;
            testCapsuleYouth = false; testHomeGuides = false; testSchedulePhoneGuides = false; testYouthBand = false; testPrimaryInventory = false; testHomeRtc = false; rtcFixedBirthday = 0; testRtmOuting = false; testQuizOnly = false; quizMealDiagnostic = false; quizScheduled = false; quizFaultCase = false;
            testStandaloneShop = false; shopLifetimeChecks = shopPaginationChecks = 0; retiredShopInputs.Clear();
            testArchiveReplay = archiveReplay;
            testDeferred = deferred;
            testPhotography = photography;
            testFoodCollection = false;
            testTownMap = false;
            testTownMapPartialHistory = false;
            testWeather = false;
            testSharedInventory = inventory; sharedInventoryCategory = 0;
            testRetrospect = retrospect;
            testClockSynchronization = clockSynchronization;
            testScheduleOnly = scheduleOnly;
            testActivities = activities; activityCalendarBaseline = null; nextInput = 0; blockedClicks = 0;
            output = Path.GetFullPath("Builds/tmp/lover-home-ui/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
            if (testArchiveReplay && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("LOVEPLUS_ARCHIVE_REPLAY_UI_OUTPUT")))
                output = Path.GetFullPath(Environment.GetEnvironmentVariable("LOVEPLUS_ARCHIVE_REPLAY_UI_OUTPUT"));
            if (testDeferred && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("LOVEPLUS_DEFERRED_UI_OUTPUT")))
                output = Path.GetFullPath(Environment.GetEnvironmentVariable("LOVEPLUS_DEFERRED_UI_OUTPUT"));
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("LOVEPLUS_CAPSULE_YOUTH_OUTPUT")))
                output = Path.GetFullPath(Environment.GetEnvironmentVariable("LOVEPLUS_CAPSULE_YOUTH_OUTPUT"));
            Directory.CreateDirectory(output);
            previousRoot = Environment.GetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT");
            Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", Path.Combine(output, "saves"));
            previousStartup = LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests;
            // Exercise normal asynchronous resource preparation; synchronous smoke
            // startup cannot advance frame-budgeted model imports.
            LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests = false;
            previousOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            previousOptions = EditorSettings.enterPlayModeOptions;
            EditorSceneManager.OpenScene("Assets/LovePlusDemo/Scenes/LovePlusDemo.unity");
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            stage = 0; host = null; stopping = false; failure = null;
            // Keep this run on its compiled code while parallel implementation
            // continues; release both guards when leaving Play Mode.
            AssetDatabase.DisallowAutoRefresh();
            EditorApplication.LockReloadAssemblies();
            Application.logMessageReceived += OnRuntimeException;
            EditorApplication.playModeStateChanged += StateChanged;
            EditorApplication.isPlaying = true;
        }

        private static void StateChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.EnteredPlayMode)
            {
                deadline = EditorApplication.timeSinceStartup + 600;
                Screen.SetResolution(360, 796, false);
                EditorApplication.update += Tick;
            }
            else if (change == PlayModeStateChange.EnteredEditMode && stopping)
            {
                EditorApplication.playModeStateChanged -= StateChanged;
                Application.logMessageReceived -= OnRuntimeException;
                StopQuizChoiceObserver();
                EditorApplication.UnlockReloadAssemblies();
                AssetDatabase.AllowAutoRefresh();
                Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", previousRoot);
                LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests = previousStartup;
                EditorSettings.enterPlayModeOptionsEnabled = previousOptionsEnabled;
                EditorSettings.enterPlayModeOptions = previousOptions;
                if (testArchiveReplay)
                {
                    try { RestoreArchiveReplayEnvironment(); }
                    catch (Exception error) { failure = "Archive QA environment restore failed: " + error; }
                }
                if (testDeferred || deferredOutingRtmRegression)
                {
                    try { RestoreDeferredEnvironment(); }
                    catch (Exception error) { failure = "Deferred QA environment restore failed: " + error; }
                }
                File.WriteAllText(Path.Combine(output, "report.json"), JsonConvert.SerializeObject(new
                {
                    deferred = DeferredReport, titleSpecialDay = TitleSpecialDayReport, initialTravel = InitialTravelReport, extraTicketPurchase = ExtraTicketPurchaseReport,
                    allowance = testAllowance ? new { allowanceNotices, allowanceRolledBack, allowanceReloaded } : null,
                    homeGuides = testHomeGuides ? new { testedRoomHelpVisits = roomHelpVisits, youthGuidePages } : null,
                    schedulePhoneGuides = testSchedulePhoneGuides ? new { schedulePhoneVisit, schedulePhonePages, guideTicket } : null,
                    passed = failure == null, failure, retrospect = RetrospectReport, skip = SkipReport, archiveReplay = ArchiveReplayReport, homeRtc = HomeRtcReport, christmas = ChristmasReport, primaryInventory = PrimaryInventoryReport, quiz = QuizReport, youthBand = YouthBandReport, roomSubpageSamples, roomSubpagesAudioAdvances, testHeaderVisual, testRtmOuting, rtmOutingGirl, rtmOutingArchivedRoots, rtmOutingPrimaryMask, rtmOutingShopSpot, rtmOutingShoppingToken, rtmOutingPurchases, rtmDiaryCapacity = RtmDiaryCapacityReport, testActivities, testStandaloneShop, shopGirl, shopRound, shopLifetimeChecks, shopPaginationChecks, testStoryPhotography, testPhotography, testFoodCollection, testTownMap, testTownMapPartialHistory, testWeather, photographyZeroDurationFrames,
                    scope = testRoomSurfaces ? "Isolated fixed-clock relationship; fourteen actual main-menu entries/returns across seven first-level pages, Mail nested ringtone selection/cancel, one unchanged room background and BGM. No player save or Android performance claim." : testRoomNavigationReuse ? "Isolated fixed-clock relationship fixture; real pointer loading-page cancellation plus six Schedule/Mail/Telephone entries and returns, unchanged SD model reuse, background/BGM continuity and private-plan isolation. No player save or Android performance claim." : testInitialTravel ? InitialTravelScope : testStoryPhotography ? "Explicit retail t097/object0 selector, production scheduled checkpoint, right-top button, camera/drag/cancel/reopen/shutter, original dialogue and photo readback. The calendar trigger and Android sensors are separate." : testTitleSpecialDay ? TitleSpecialScope : testActivities ? "Explicit completed-confession fixture, Title handoff and slot confirmation, read-only combined calendar, current RTM schedule and public shop, ordinary archives and disk reload." : testStandaloneShop ? "Explicit completed-relationship fixture, direct retained standalone shop start, original p939 cancel/buy/re-entry/END and disk reload. Public map entry and natural unlock are not asserted." : testArchiveReplay ? ArchiveReplayScope : testHomeRtc && rtcChristmas ? "Explicit Christmas clock/profile/relationship with original Home RTC selection, actual input and checkpoint rollback/retry, formal return and disk reload; held gifts come from an unchanged actual shopping save or the complete original p939 purchase component, not injected eligibility/results. No from-zero unlock or Android proof." : testHomeRtc && rtcWhiteDay ? "Actual completed Valentine QA save, unchanged source hash, normal28-day clock/calendar transition, real schedule cancel/reopen/confirm and checkpoint retry, original present selector/sender, return and formal disk reload preserving the original receipt. Controlled initial relationship and clock, no qualification/result injection or Android proof." : testHomeRtc && rtcFixedBirthday != 0 ? "Actual unfiltered fixed birthday/anniversary calendar root; explicit initial profile/date, original p939 gift component, plan cancel/confirm, full checkpoint rollback/retry and saved Diary/rewards; no token/result/eligibility injection." : testHomeRtc && rtcSeasonal ? "Explicit fixed-date/profile/relationship/personality fixture; actual calendar/refine schedule directory, real cancel/reopen/confirm, original due action and full checkpoint cancellation/retry, actual gift and formal return/disk reload. No selected-token/result injection, natural relationship unlock or Android proof." : testPrimaryInventory ? "Explicit old inventory missing-field fixture, actual held/given/detail/return UI and formal disk reload at fixed clock, two portrait heights; no invented missing history or Android proof." : testHomeRtc ? "Explicit initial birthday-or-annual-anniversary/profile/relationship fixture; actual Home RTC graph selection, formal original parent/child scripts, cancellation checkpoint rollback, actual gift/interaction and full return/disk reload; no injected selected token, gift, event result, player save or Android proof." : quizFaultCase ? "Explicit injected native370 failure during the actual costume wait, after schedule cancellation/retry. Requires real VM fault, disposal, exact rollback, no late timer RNG and disk checkpoint reload. No successful Quiz END, natural qualification or Android claim." : quizScheduled ? "Explicit original study parent selector fixture; real LoverAction checkpoint and interaction owner, original parent/quiz/meal waits, cancellation rollback, complete return and disk reload. No natural study qualification grant or Android proof." : quizMealDiagnostic ? "Opt-in actual meal diagnostic; stops before Quiz END without publishing an activity result. Isolated fixture, no player save or device." : testQuizOnly ? "Isolated post-confession fixture at fixed2026-10-30 09:00; formal Bootstrap StartLoverQuiz, original937 waits, actual cancellation/retry/answer and reward controls, portrait PNG actor RGB, full return and disk reload. Tutorial is explicitly skipped; no natural relationship unlock, physical Home quiz menu click or Android proof." : roomSubpageSamples > 0 ? "Isolated fixed-clock relationship fixture; actual 11 Home entrances plus four original/HD repeats, two portrait aspect ratios, Web nested returns, same room image/geometry and BGM handle with actual AudioSource progress; no player save or Android deployment." : testHeaderVisual ? "Isolated relationship fixture at 2026-10-28 11:57; actual Home, original/HD captures at both portrait heights, SD resource readiness, schedule pointer click and cancel return. No player save, device deployment or gameplay unlock proof." : testRetrospect ? "Actual Retrospect entry and independent save; return proof (when enabled) uses explicit day100 original ending boundary, see retrospect-return-report.json." : photographyMaskedProof ? "Explicit actor/background fixture; four equipped scene9 filters, actual shutter PNGs, original camera completion, album and save restoration." : testWeather ? "Actual four-page local Web, news pagination/full articles, programme dates, seven-day weather, profile blood fortune, original read/update owner and disk reload." : testTownMap ? "Actual Home/area/page/detail/return pointer clicks; original local map names and cached new-place markers; immediate save and disk reload, both portrait heights." : testFoodCollection ? "Actual Home/category/list/paging/detail rendering, original879 fixture, original names/descriptions/dates, read-bit save and reload; natural meal reachability separate." : photographyBackgroundProof ? "Explicit903/pose8 dynamic-room483 fixture; actual constructor reset, stationary photo and907 completion restore; separate cancellation restore, disk count and normal owner isolation." : testPhotography ? "Explicit loaded actor/background fixture; actual camera VM loading/completion tickets, write-failure and successful PNG, album, equipment save/reload, zero-duration completion. Natural Date entrance is a separate proof." : "Fresh relationship boundary fixture through actual Bootstrap Home button, live original condition resolver, disk save, return and resume; no forced eligibility"
                }, Formatting.Indented));
                Debug.Log((failure == null ? "LOVEPLUS_LOVER_HOME_UI_OK: " : "LOVEPLUS_LOVER_HOME_UI_FAILED: " + failure) + output);
                EditorApplication.Exit(failure == null ? 0 : 1);
            }
        }

        private static void OnRuntimeException(string message, string stack, LogType type)
        {
            if (type == LogType.Log && skipContinuousProof) RecordSkipResultGradeRequest(message);
            if (quizFaultCase && message.Contains(ExpectedQuizFault)) return;
            if (type == LogType.Exception && failure == null) failure = message + "\n" + stack;
        }

        private static void Tick()
        {
            try
            {
                if (failure != null) throw new InvalidOperationException(failure);
                Require(EditorApplication.timeSinceStartup < deadline, "Home UI timeout at stage " + stage);
                if (host == null) host = UnityEngine.Object.FindObjectOfType<LovePlusDemoBootstrap>();
                if (host == null || !Get<bool>("demoInitialized")) return;
                //demoInitialized is published before the startup coroutine
                //opens Title. A source fixture must wait for its actual input
                //gate, otherwise late startup can replace FileSelect.
                if (stage == 0 &&
                    (Get<LovePlusStartupSequenceController>("startupSequence")?.IsLoading == true ||
                     Get<LovePlusTitlePresentationController>("titlePresentation")?.Phase != LovePlusTitlePhase.TouchStart)) return;
                var persistent = Get<LovePlusPersistentSession>("persistentSession");
                if (stage > 0 && testTitleSpecialDay) { TickTitleSpecialDay(persistent); return; }
                if (stage > 0) { ObserveHomeMapQa(); ObserveFoodOwnerQa(); LovePlusRecipeBankUiProbe.Observe(host, output); }
                if (stage == 0)
                {
                    // Batch-mode Game View stays 640x480 even after SetResolution.
                    // Use the same portrait render path as the layout captures
                    // for pointer hit-testing, without changing editor presets.
                    portraitTarget = new RenderTexture(720, 1592, 24);
                    portraitCameraHost = new GameObject("Lover UI Portrait Input Camera", typeof(Camera));
                    var camera = portraitCameraHost.GetComponent<Camera>();
                    camera.enabled = false;
                    camera.targetTexture = portraitTarget;
                    camera.transform.position = new Vector3(0, 0, -10);
                    var canvas = Get<Canvas>("canvas");
                    canvas.renderMode = RenderMode.ScreenSpaceCamera;
                    canvas.worldCamera = camera;
                    canvas.planeDistance = 1;
                    Call("StopOriginalScenario", true);
                    if ((testSkip || testRetrospect) && persistent.SlotName == "title-preview-empty")
                    {
                        // The Skip/Retrospect fixtures reload through the real FileSelect
                        // card after confession. Seed that slot, not Title's preview.
                        var slot = $"save{(int)Call("ReadDefaultSaveSlot") + 1:00}";
                        persistent = new LovePlusPersistentSession(
                            new LovePlusJsonSaveStore(Path.Combine(output, "saves")), slot,
                            localNowProvider: () => testRetrospect ? retrospectFixtureClock : testSkipElectronics ? skipElectronicsClock : DateTime.Now);
                        typeof(LovePlusDemoBootstrap).GetField("persistentSession", Private).SetValue(host, persistent);
                    }
                    if (testFriendRoomAudio) { InitializeFriendRoomAudio(persistent); stage = 1; return; }
                    if (testFriendSleepTransition) { InitializeFriendSleepTransition(persistent); stage = 1; return; }
                    if (testRtmSleepTransition) { InitializeRtmSleepTransition(persistent); stage = 1; return; }
                    if (legacyRtmSource != null) { InitializeLegacyRtm(persistent); stage = 1; return; }
                    if (settingsLegacySource != null) { InitializeLegacySkipSettings(persistent); stage = 1; return; }
                    if (testTitleSpecialDay) { InitializeTitleSpecialDay(); stage = 1; return; }
                    if (testDeferred)
                    { InitializeDeferredSource(persistent); stage = 1; return; }
                    if (testCapsuleYouth)
                    { InitializeCapsuleYouth(persistent); stage = 1; return; }
                    if (testYouthBand)
                    { InitializeYouthBandSource(persistent); stage = 1; return; }
                    if (testArchiveReplay)
                    {
                        InitializeArchiveReplaySource(persistent);
                        stage = 1; return;
                    }
                    if (testEnoshima) { InitializeEnoshima(persistent); stage = 1; return; }
                    if (testHomeRtc && rtcChristmas && !string.IsNullOrEmpty(rtcChristmasSource))
                    {
                        InitializeChristmasSource(persistent);
                        stage = 1; return;
                    }
                    if (testHomeRtc && rtcWhiteDay)
                    {
                        InitializeWhiteDayFixture(persistent);
                        stage = 1; return;
                    }
                    var useFixedRoomClock = testRoomSubpages || testTownMap || testWeather || testSharedInventory ||
                        (!testStoryPhotography && !testHomeRtc && !testSkipElectronics && !testRetrospect &&
                         !testQuizOnly && !testRtmOuting && !testStandaloneShop && !testHeaderVisual &&
                         !testAllowance && !testPhotography);
                    var fixedRoomClock = (testRoomSubpages || testTownMap || testWeather || testSharedInventory ||
                                          testClockSynchronization || testScheduleOnly || testPrimaryInventory)
                        ? (testRoomGridReturn ? roomGridClock : RoomSubpagesClock)
                        : new DateTime(2026, 10, 28, 22, 30, 0);
                    if (testSkipElectronics)
                        typeof(LovePlusDemoBootstrap).GetField("loverEditorClock", Private).SetValue(host, (Func<DateTime>)(() => skipElectronicsClock));
                    else if (testRetrospect)
                        typeof(LovePlusDemoBootstrap).GetField("loverEditorClock", Private).SetValue(host, (Func<DateTime>)(() => retrospectFixtureClock));
                    else if (useFixedRoomClock)
                        typeof(LovePlusDemoBootstrap).GetField("loverEditorClock", Private).SetValue(host, (Func<DateTime>)(() => fixedRoomClock));
                    if (testStoryPhotography) persistent.StartNewGame(new LovePlusPlayerProfile("测试", "玩家", "てすと", "たろう", 10, 30), storyPhotographyClock);
                    else if (testHomeRtc) persistent.StartNewGame(new LovePlusPlayerProfile("测试", "玩家", "てすと", "たろう", rtcFixedBirthday != 0 ? FixedBirthdayBirthMonth : rtcAnniversary || rtcSeasonal || rtcChristmas || rtcGirlBirthday ? 1 : 10, rtcFixedBirthday != 0 ? FixedBirthdayBirthDay : rtcAnniversary || rtcSeasonal || rtcChristmas || rtcGirlBirthday ? 1 : 30), rtcClock);
                    else if (useFixedRoomClock) persistent.StartNewGame(new LovePlusPlayerProfile("测试", "玩家", "てすと", "たろう", 1, 1), fixedRoomClock);
                    else persistent.StartNewGame();
                    // The skipped opening includes the player's room selection.
                    // Preserve that explicit fixture owner for original bg489.
                    persistent.Progression.OpeningProfile.SetRoomStyle(1);
                    persistent.StoryMode.BeginOpening(); persistent.StoryMode.CompleteOpening();
                    var selectedGirl = testHomeRtc ? rtcGirl : testQuizOnly ? quizGirl : testStandaloneShop ? shopGirl : testRtmOuting ? rtmOutingGirl : 0;
                    if (testHomeRtc)
                    {
                        persistent.Progression.Relationship((uint)selectedGirl).SetCharacterType(rtcCharacterType);
                        typeof(LovePlusDemoBootstrap).GetField("loverEditorClock", Private).SetValue(host, (Func<DateTime>)(() => rtcClock));
                    }
                    if (testQuizOnly) typeof(LovePlusDemoBootstrap).GetField("loverEditorClock", Private).SetValue(host, (Func<DateTime>)(() => quizClock));
                    persistent.Progression.FriendMode.Complete(selectedGirl);
                    persistent.Progression.LoverMode.CompleteConfession(selectedGirl,
                        persistent.Progression.Relationship((uint)selectedGirl), rtcFixedBirthday != 0 ?
                            new LovePlusOriginalCalendarDate(rtcFixedConfession.Year, rtcFixedConfession.Month, rtcFixedConfession.Day, LovePlusOriginalCalendarDateSeed.Id) : rtcSeasonal ?
                            new LovePlusOriginalCalendarDate(2025, 1, 1, LovePlusOriginalCalendarDateSeed.Id) : persistent.Progression.Calendar.OriginalDate);
                    persistent.StoryMode.CompleteFriendMode();
                    // These fixtures bypass the real confession script, so run
                    // its new-relationship constructors explicitly for all modes.
                    LovePlusLoverActivityStatistics.InitializeNewRelationship(persistent.ScenarioState);
                    LovePlusRenewalRomanticStatistics.InitializeNewRelationship(persistent.ScenarioState, selectedGirl);
                    // This harness starts after the tutorial. The independent
                    // original-script and tutorial UI checks cover that path.
                    persistent.ScenarioState.WriteBitFlag(LovePlusLoverHomeInterruptResolver.TutorialStartedFlag, 1); LovePlusLoverHomeInterruptResolver.MarkInitialFirstDateSeen(persistent.ScenarioState);
                    var scheduler = new LovePlusStoryModeSession(persistent.Progression, persistent.ScenarioState,
                        persistent.StoryMode, LovePlusStoryModeDemoContent.Create());
                    if (testStoryPhotography) scheduler.InitializeLoverHome(observedTime: storyPhotographyClock);
                    else if (testHomeRtc) scheduler.InitializeLoverHome(enterHome: !rtcSeasonal, observedTime: rtcClock);
                    //Match the saved confession handoff: LoverHome, before any RTM poll.
                    else if (testRetrospect) scheduler.InitializeLoverHome(observedTime: retrospectFixtureClock);
                    else if (testRtmOuting) InitializeRtmOutingFixture(persistent, scheduler);
                    else if (testStandaloneShop) InitializeShopFixture(host, scheduler);
                    else if (testHeaderVisual || testAllowance) InitializeHeaderVisual(scheduler, persistent.ScenarioState);
                    else if (testRoomSubpages || testTownMap || testWeather) InitializeRoomSubpages(persistent, scheduler);
                    else if (testPhotography) scheduler.InitializeLoverHome();
                    else if (testQuizOnly)
                    {
                        scheduler.InitializeLoverHome(observedTime: quizClock);
                        persistent.Progression.LoverMode.ApplyClockFeeling(quizFeeling);
                    }
                    else if (useFixedRoomClock) scheduler.InitializeLoverHome(enterHome: false, observedTime: fixedRoomClock);
                    else scheduler.InitializeLoverHome(enterHome: false);
                    if (testAllowance)
                    {
                        persistent.Progression.LoverMode.Wallet.work_count_2c = 80;
                        new LovePlusPlayerEventCounterState(persistent.ScenarioState).AddOriginal(11, false, false);
                    }
                    InitializeInitialTravel(persistent);
                    if (testHomeRtc && rtcChristmas) InitializeChristmasPurchase(persistent);
                    if (testHomeRtc && (rtcGirlBirthday || rtcFixedBirthday == 5)) InitializeRtcPresentPurchase(persistent);
                    if (testPhotography)
                    {
                        var cameraStock = new LovePlusLoverSharedStock(persistent.ScenarioState, persistent.Progression.LoverMode.Inventory);
                        foreach (var item in new[] { 41, 20, 28, 0, 14 }) cameraStock.Acquire(0, item, new DateTime(2026, 10, 25));
                    }
                    if (testSharedInventory)
                    {
                        var stock = new LovePlusLoverSharedStock(persistent.ScenarioState, persistent.Progression.LoverMode.Inventory);
                        for (var category = 0; category < 3; category++) stock.Acquire(category, category + 1, new DateTime(2026, 10, 25));
                        if (testFoodCollection) InitializeFoodCollectionFixture(persistent);
                    }
                    if (testTownMap) InitializeTownMapFixture(persistent);
                    if (testPrimaryInventory) InitializePrimaryInventory(persistent);
                    // Profile date is an explicit fixture value, not synthetic play history.
                    var document = LovePlusSaveCodec.Capture(persistent.Progression, persistent.ScenarioState,
                        1, DateTimeOffset.UtcNow, persistent.StoryMode);
                    document.progression.profile_confession_date = testHomeRtc ? (rtcFixedBirthday != 0 ? rtcFixedConfession : rtcSeasonal ? new DateTime(2025, 1, 1) : rtcAnniversary ? rtcAnniversaryConfession.Value : rtcClock.AddDays(-7)).ToString("O") : testQuizOnly ? quizClock.AddDays(-7).ToString("O") : testRtmOuting ? rtmOutingClock.ToString("O") : DateTime.SpecifyKind(testSkipElectronics ? skipElectronicsClock : testRetrospect ? retrospectFixtureClock : useFixedRoomClock ? fixedRoomClock : DateTime.Now, DateTimeKind.Unspecified).ToString("O");
                    if (testPrimaryInventory) document = RemovePrimaryInventoryFields(document);
                    new LovePlusJsonSaveStore(Path.Combine(output, "saves")).Save(persistent.SlotName, document);
                    Call("InvalidateTitleSaveSummaries", -1);
                    Require(persistent.TryLoad(), "Fresh fixture did not load.");
                    if (testStoryPhotography) { BeginStoryPhotographyProof(persistent); stage = 1; return; }
                    if (testRetrospect) Call("ShowSaveSelect");
                    else if (testPhotography)
                    {
                        //This is the explicit loaded-scene photography fixture.
                        //Its separate NaturalDate proof owns the real Home/date
                        //entrance; unrelated RTC mail must not take this scene.
                        Call("RecreateStoryModeSession");
                        BeginPhotographyProof(persistent);
                        stage = 120;
                        return;
                    }
                    else Call("StartOrContinueStory", true, true);
                    stage = 1;
                    return;
                }
                var root = Get<GameObject>("loverHomeRoot");
                if (testPasswordRewards) { TickPasswordRewards(persistent); return; }
                if (testStoryPhotography) { TickStoryPhotographyProof(persistent); return; }
                if (testAllowance) { TickAllowance(persistent, root); return; }
                if (testSchedulePhoneGuides) { TickSchedulePhoneGuides(persistent, root); return; }
                if (testHomeGuides && roomHelpVisits < RoomHelpVisitCount) { TickRoomHelp(persistent, root); return; }
                if (testCapsuleYouth) { TickCapsuleYouth(persistent, root); return; }
                if (testYouthBand) { TickYouthBand(persistent, root); return; }
                if (testFriendSleepTransition) { TickFriendSleepTransition(persistent); return; }
                var homeHelp = Get<RectTransform>("roomHelp");
                if (homeHelp != null && homeHelp.gameObject.activeInHierarchy)
                {
                    // Other routes exercise the selected destination after normal Help input.
                    TryClick(homeHelp.GetComponentInChildren<LovePlusInformationDialog>().ConfirmButton);
                    return;
                }
                if (HandleSchedulePhoneTutorial(Get<Canvas>("canvas").gameObject)) return;
                if (testPhotography && stage >= 120) { TickPhotography(persistent); return; }
                if (testFriendRoomAudio) { TickFriendRoomAudio(persistent); return; }
                if (testRtmSleepTransition) { TickRtmSleepTransition(persistent, root); return; }
                if (Get<LovePlusMyroomMenuTransition>("roomMenuTransition").IsPlaying) return;
                if (Get<LovePlusMyroomSaveDialog>("endingSaveDialog")?.IsVisible == true) return;
                if (Get<Canvas>("canvas")?.GetComponent<LovePlusScreenTransition>()?.IsRunning == true) return;
                if (legacyRtmSource != null) { TickLegacyRtm(persistent); return; }
                if (settingsLegacySource != null) { TickLegacySkipSettings(persistent); return; }
                if (testDeferred) { TickDeferred(persistent); return; }
                if (testArchiveReplay) { TickArchiveReplay(persistent); return; }
                if (testPrimaryInventory) { TickPrimaryInventory(persistent, root); return; }
                if (testInitialTravel) { TickInitialTravel(persistent, root); return; }
                if (testEnoshima) { TickEnoshima(persistent, root); return; }
                if (testHomeRtc) { TickBirthday(persistent, root); return; }
                if (testQuizOnly) { TickQuizOnly(persistent, root); return; }
                if (testTitleV12) { TickTitleV12(persistent); return; }
                if (testVersion12) { TickVersion12(persistent); return; }
                if (testHeaderVisual) { TickHeaderVisual(persistent); return; }
                if (testRoomSubpages) { TickRoomSubpages(persistent); return; }
                if (testMailV12) { TickMailV12(persistent); return; }
                if (testCollectionsV12) { TickCollectionsV12(persistent); return; }
                if (testSkip && stage == 1) { TickSkipEntry(persistent, root); return; }
                if (testRetrospect && stage == 1) { TickRetrospectFileSelect(); return; }
                if (testStandaloneShop && stage >= 1) { TickStandaloneShop(persistent); return; }
                if (testActivities && stage < 150) { TickActivitiesEntry(persistent, root); return; }
                if (testRtmOuting && stage >= 150) { TickRtmOuting(persistent); return; }
                if (weatherDebugReview) { TickWeatherDebugReview(); return; }
                if (testWeather)
                {
                    if (stage >= 140) TickWeatherUi(persistent);
                    else if (root != null && root.activeInHierarchy)
                    {
                        if (BeginWeatherUi(persistent)) stage = 140;
                    }
                    else OpenWeatherHome();
                    return;
                }
                if (testTownMap) { TickTownMapV12(persistent); return; }
                if (stage >= 120) { TickPhotography(persistent); return; }
                if (stage >= 109) { TickSharedInventory(persistent); return; }
                if (stage >= 90) { TickSkip(persistent); return; }
                if (stage >= 80) { TickRetrospect(persistent); return; }
                if (stage >= 70) { TickClockSynchronization(persistent); return; }
                if (stage >= 10)
                {
                    TickActivities(persistent, root);
                    return;
                }
                if (stage == 2 && persistent.Progression.LoverMode.CurrentSleep?.IsComplete != true)
                {
                    // Activities can make a real pre-sleep candidate eligible.
                    // Drive its dialogue/choices until the saved night completes.
                    TickActivities(persistent, root);
                    return;
                }
                if (stage == 3)
                {
                    Require(!root.activeSelf, "Lover panel covers title after returning.");
                    if (Get<bool>("titleLoading")) return;
                    Call("StartOrContinueStory", true, true);
                    stage = 4;
                    return;
                }
                if (root == null || !root.activeInHierarchy)
                {
                    if (AdvanceHomeEntryScenario()) return;
                    if (stage == 1 && !Get<bool>("titleLoading") &&
                        Get<GameObject>("titleRoot")?.activeInHierarchy == true &&
                        persistent.StoryMode.Phase == LovePlusStoryModePhase.LoverHome)
                    {
                        Call("StartOrContinueStory", true, true);
                        return;
                    }
                }
                Require(root != null && root.activeInHierarchy, "Lover home is not visible.");
                var button = Get<Button>("loverSleepButton");
                bool IsSleepButtonReady() => button != null && button.IsActive() && button.IsInteractable() &&
                    button.GetComponentInChildren<Text>(true)?.text == "睡觉";
                if (stage == 4)
                {
                    Require(!IsSleepButtonReady(), "Resume did not retain completed Home.");
                    Capture("completed");
                    Finish();
                    return;
                }
                if (stage == 1)
                {
                    if (testRtmOuting) { stage = 150; return; }
                    if (testTownMap)
                    {
                        Capture("town-map-home-before");
                        if (!ClickHomeButton("城镇地图")) return;
                        stage = 130; return;
                    }
                    if (testPhotography) { BeginPhotographyProof(persistent); stage = 120; return; }
                    if (testSharedInventory)
                    {
                        if (!ClickHomeButton("我的数据")) return;
                        stage = 109; return;
                    }
                    if (testClockSynchronization)
                    {
                        if (!ClickHomeButton("日历")) return;
                        stage = 70; return;
                    }
                    if (testScheduleOnly) { stage = 33; return; }
                    Require(IsSleepButtonReady(), "Sleep button cannot be pressed.");
                    Capture("before");
                    if (!TryClick(button)) return;
                    stage = 2;
                    return;
                }
                Require(persistent.Progression.LoverMode.CurrentSleep?.IsComplete == true,
                    "The selected sleep flow did not complete.");
                Require(!IsSleepButtonReady(), "Completed night allows reroll.");
                var previous = JsonConvert.SerializeObject(persistent.ScenarioState.CaptureSnapshot());
                Call("StartLoverHomeSleep");
                Require(previous == JsonConvert.SerializeObject(persistent.ScenarioState.CaptureSnapshot()), "Second click changed RNG or flags.");
                Call("SaveFromUi");
                Require(persistent.TryLoad() && persistent.Progression.LoverMode.CurrentSleep.IsComplete,
                    "Completed night did not persist.");
                Call("ShowTitle");
                stage = 3;
            }
            catch (Exception error) { failure = error.ToString(); Finish(); }
        }

        private static void TickActivitiesEntry(LovePlusPersistentSession persistent, GameObject home)
        {
            if (stage == 1)
            {
                if (Get<bool>("titleLoading")) return;
                if (home?.activeInHierarchy != true)
                {
                    TickActivities(persistent, home);
                    return;
                }
                Call("SaveFromUi");
                var disk = new LovePlusPersistentSession(new LovePlusJsonSaveStore(Path.Combine(output, "saves")), persistent.SlotName);
                Require(disk.TryLoad() && disk.StoryMode.Phase == LovePlusStoryModePhase.LoverHome,
                    "Manual Save after confession did not save the Home resume phase.");
                Capture("activities-confession-home");
                Call("ShowTitle");
                Call("ShowSaveSelect");
                stage = 2;
                return;
            }
            if (stage == 2)
            {
                var slots = Get<GameObject>("saveSelectRoot");
                if (slots?.activeInHierarchy != true) return;
                if (TryClick(slots.GetComponentsInChildren<Button>().Single(button => button.name == "Confirm Selected Slot")))
                    stage = 3;
                return;
            }
            if (stage == 3)
            {
                if (home?.activeInHierarchy != true) { TickActivities(persistent, home); return; }
                if (ClickHomeButton("日历")) stage = 4;
                return;
            }
            var root = Get<GameObject>("loverCalendarRoot");
            var calendar = root?.GetComponentInChildren<LovePlusOriginalCalendarUi>();
            var diary = root?.GetComponentInChildren<LovePlusLoverDiaryView>();
            Require(calendar != null && diary != null && diary.transform.Find("Diary slot 0") != null,
                "Calendar did not show its embedded diary.");
            var snapshot = JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(persistent.Progression,
                persistent.ScenarioState, persistent.Revision, DateTimeOffset.UnixEpoch, persistent.StoryMode));
            if (stage == 4)
            {
                activityCalendarBaseline = snapshot;
                var nextMonth = calendar.SelectedDate.AddMonths(1);
                if (!ClickPanelButton(root, "Next month")) return;
                Require(calendar.SelectedDate.Year == nextMonth.Year && calendar.SelectedDate.Month == nextMonth.Month &&
                    !ReferenceEquals(diary, root.GetComponentInChildren<LovePlusLoverDiaryView>()),
                    "Next month did not refresh the embedded diary.");
                stage = 5;
                return;
            }
            Require(snapshot == activityCalendarBaseline, "Browsing the combined calendar changed saved progress.");
            if (stage == 5)
            {
                var selected = calendar.SelectedDate;
                var nextDay = new DateTime(selected.Year, selected.Month, selected.Day == 1 ? 2 : 1);
                if (!ClickPanelButton(root, "Date " + nextDay.ToString("yyyy-MM-dd"))) return;
                Require(calendar.SelectedDate == nextDay &&
                    !ReferenceEquals(diary, root.GetComponentInChildren<LovePlusLoverDiaryView>()),
                    "Selecting another day did not refresh the embedded diary.");
                Capture("activities-calendar-diary");
                stage = 6;
                return;
            }
            if (TryClick(root.GetComponentsInChildren<Button>().Single(button => button.name == "Back Button")))
                stage = 150;
        }

        private static void TickActivities(LovePlusPersistentSession persistent, GameObject home)
        {
            if (EditorApplication.timeSinceStartup < nextInput) return;
            nextInput = EditorApplication.timeSinceStartup + .12;
            if (stage == 33)
            {
                planningActive = persistent.Progression.PlayerActive.Current;
                if (!ClickHomeButton("日程")) return;
                stage = 34;
                return;
            }
            if (stage == 34)
            {
                var panel = Get<GameObject>("loverScheduleRoot");
                Require(panel != null && panel.activeInHierarchy,
                    "Schedule did not open: " + Get<Text>("loverHomeStatus").text);
                Capture("schedule-preview");
                Require(persistent.StoryMode.LoverCurrentDay.IsEmpty &&
                    persistent.Progression.PlayerActive.Current == planningActive, "Schedule preview changed live owners.");
                if (!ClickPanelButton(panel, "取消")) return;
                stage = 35;
                return;
            }
            if (stage == 35)
            {
                Require(persistent.StoryMode.LoverCurrentDay.IsEmpty &&
                    persistent.Progression.PlayerActive.Current == planningActive, "Cancelled schedule charged Active.");
                if (!ClickHomeButton("日程")) return;
                stage = 36;
                return;
            }
            if (stage == 36)
            {
                var planner = Get<LovePlusLoverSchedulePlanningSession>("loverPlanningSession");
                planningCost = Enumerable.Range(0, 4).Sum(slot =>
                    LovePlusLoverSchedulePlanState.OrdinaryCost(planner.Selection(slot).Category));
                if (!ClickPanelButton(Get<GameObject>("loverScheduleRoot"), "确认日程")) return;
                stage = 37;
                return;
            }
            if (stage == 37)
            {
                Require(!persistent.StoryMode.LoverCurrentDay.IsEmpty &&
                    persistent.Progression.PlayerActive.Current == planningActive - planningCost, "Confirmed plan did not publish atomically.");
                // Confirm can immediately enter the current action's original VM.
                // Inspect a separate disk session without replacing its live owners.
                var restored = new LovePlusPersistentSession(new LovePlusJsonSaveStore(Path.Combine(output, "saves")), persistent.SlotName);
                Require(restored.TryLoad() &&
                    JsonConvert.SerializeObject(restored.StoryMode.LoverCurrentDay.Plan.CaptureSnapshot()) ==
                    JsonConvert.SerializeObject(persistent.StoryMode.LoverCurrentDay.Plan.CaptureSnapshot()) &&
                    restored.Progression.PlayerActive.Current == planningActive - planningCost,
                    "Plan did not survive disk reload.");
                stage = 38;
            }
            if (stage == 38 && home.activeInHierarchy)
            {
                // The loading overlay can retain Home for a frame while the
                // selected VM is being prepared. Wait for its real return.
                if (persistent.StoryMode.Phase == LovePlusStoryModePhase.ExecutingScenario) return;
                Require(persistent.StoryMode.Phase == LovePlusStoryModePhase.LoverHome,
                    "Action returned before completing its story boundary.");
                Call("SaveFromUi");
                Require(persistent.TryLoad(), "Completed plan/action failed to reload.");
                Call("RecreateStoryModeSession");
                if (testScheduleOnly) { Capture("schedule-confirmed"); Finish(); return; }
                stage = 1;
                return;
            }
            var driver = Get<ScenarioRuntimeDriver>("scenarioDriver");
            var runtime = driver?.Runtime;
            if (runtime == null) return;
            Require(runtime.Status != ScenarioRuntimeStatus.Faulted, "Activity VM fault: " + runtime.Error);
            if (runtime.Status == ScenarioRuntimeStatus.Completed)
            {
                Call("OnScenarioAdvance");
                return;
            }
            var ticket = runtime.PendingTicket;
            if (ticket?.Kind == ScenarioTicketKind.Dialogue) Call("OnScenarioAdvance");
            else if (ticket?.Kind == ScenarioTicketKind.Choice)
            {
                var choice = ticket.Label == "quizShow"
                    ? LovePlusLoverQuizRuntime.Session(runtime).CorrectChoiceIndex + 1 : 1;
                var button = Get<Canvas>("canvas").GetComponentsInChildren<Button>().FirstOrDefault(candidate =>
                    candidate.name == "Scenario Choice " + choice && candidate.IsActive() && candidate.IsInteractable());
                if (button != null)
                {
                    if (ticket.Label == "quizShow")
                    {
                        var question = Get<GameObject>("loverQuizQuestionRoot");
                        Require(question != null && question.activeInHierarchy, "Quiz answers hid their question.");
                        var text = question.GetComponentInChildren<Text>();
                        Require(!string.IsNullOrWhiteSpace(text.text) && text.preferredHeight <= text.rectTransform.rect.height + 1,
                            "Quiz question is empty or clipped.");
                        Capture("quiz");
                    }
                    TryClick(button);
                }
                else if (++blockedClicks >= 50)
                {
                    Capture("blocked-choice");
                    throw new InvalidOperationException("No active choice button: " + string.Join(",", Get<Canvas>("canvas").GetComponentsInChildren<Button>(true)
                        .Where(candidate => candidate.name.StartsWith("Scenario Choice"))
                        .Select(candidate => candidate.name + ":" + candidate.IsActive() + ":" + candidate.IsInteractable())));
                }
            }
        }

        private static bool ClickPanelButton(GameObject root, string label)
        {
            Require(root != null && root.activeInHierarchy, label + " panel is not active.");
            return TryClick(root.GetComponentsInChildren<Button>().Single(button => button.transform.parent.name == label));
        }

        private static bool ClickHomeButton(string label)
        {
            var originalControl = label == "日程" ? "Room Bar main_btn00" :
                label == "邮件" ? "Room Bar main_btn01" :
                label == "电话" ? "Room Bar main_btn02" :
                label == "日历" ? "Room Icon btn04" :
                label == "城镇地图" ? "Room Icon btn06" :
                label == "我的数据" ? "Room Icon btn07" :
                label == "设置" ? "Room Icon btn09" :
                label == "相册" ? "Room Icon btn10" :
                label == "小游戏" ? "Room Icon btn11" : null;
            if (originalControl != null)
                return LovePlusMyroomUiInput.TryClick(Get<Canvas>("canvas"), originalControl);
            var button = Get<GameObject>("loverHomeRoot").GetComponentsInChildren<Button>().Single(candidate =>
                candidate.transform.parent.name == label || candidate is LovePlusIconMenuItem shared && shared.Label.text == label);
            Require(button.IsInteractable(), label + " is not interactive.");
            return TryClick(button);
        }

        private static bool TryClick(Button button, Action<Action> deferRelease = null)
        {
            if (button is LovePlusFileSelectSlotButton slot && slot.Ready?.Invoke() != true) return false;
            Canvas.ForceUpdateCanvases();
            Call("UpdateTitleFullscreenLayout");
            Canvas.ForceUpdateCanvases();
            var rect = (RectTransform)button.transform;
            var canvas = button.GetComponentInParent<Canvas>().rootCanvas;
            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            if (camera != null) camera.Render();
            var pointer = new PointerEventData(EventSystem.current)
            {
                position = RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(rect.rect.center)),
                button = PointerEventData.InputButton.Left
            };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, hits);
            // Allow newly registered graphics/loading overlays to settle. The
            // stage deadline still fails if the actual control stays blocked.
            if (hits.Count == 0 || hits[0].gameObject.GetComponentInParent<Button>() != button)
            {
                if (++blockedClicks >= 50)
                {
                    Capture("blocked-pointer");
                    throw new InvalidOperationException("Pointer blocked for " + button.name + " at " + pointer.position + ": " +
                        string.Join(",", hits.Select(hit => hit.gameObject.name)));
                }
                return false;
            }
            blockedClicks = 0;
            pointer.pointerCurrentRaycast = hits[0];
            ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerDownHandler);
            void Release()
            {
                ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerUpHandler);
                ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerClickHandler);
            }
            if (deferRelease == null) Release();
            else deferRelease(Release);
            return true;
        }

        private static void Capture(string name) => Capture(name, null);

        private static void Capture(string name, Action verify)
        {
            if (testRetrospect || (ShopLifetimeEnabled && name.Contains("shop")))
            {
                var previous = LovePlusHighDefinitionUi.Enabled;
                var selected = Get<bool>("selectedSaveRetrospect");
                var revision = Get<LovePlusPersistentSession>("persistentSession").Revision;
                try
                {
                    foreach (var hd in new[] { false, true })
                    {
                        LovePlusHighDefinitionUi.SetEnabled(hd);
                        foreach (var height in new[] { 1280, 1592 })
                            LovePlusScenarioCapture.Capture(host, output,
                                name + (hd ? "-hd-" : "-original-") + height, 720, height);
                    }
                    Require(Get<bool>("selectedSaveRetrospect") == selected &&
                        Get<LovePlusPersistentSession>("persistentSession").Revision == revision,
                        "HD refresh changed FileSelect mode or saved gameplay state.");
                }
                finally { LovePlusHighDefinitionUi.SetEnabled(previous); }
                return;
            }
            if (testStoryPhotography || testActivities || testDeferred || testArchiveReplay || testQuizOnly || testHomeRtc || testPrimaryInventory || testSkip || testRetrospect || testAllowance)
            {
                foreach (var height in new[] { 1280, 1592 })
                    LovePlusScenarioCapture.Capture(host, output, name + "-" + height, 720, height, verify: verify);
                return;
            }
            if (testTownMap)
            {
                foreach (var height in new[] { 1280, 1592 })
                    LovePlusScenarioCapture.Capture(host, output, name + "-" + height, 720, height, verify: () =>
                    {
                        var panel = Get<GameObject>("loverTownMapRoot");
                        if (panel != null && panel.GetComponentInChildren<LovePlusTownMapPresentation>() != null)
                            VerifyTownMapRender(panel);
                    });
                return;
            }
            if (testPhotography) { CapturePhotographyView(name); return; }
            // Reuse the established portrait render path at 720x1280 and 720x1592.
            typeof(LovePlusHomeUiSmokeTest).GetMethod("Capture", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { host, output, name, (Action)(() =>
                {
                    var status = Get<Text>("loverHomeStatus");
                    Require(status.preferredHeight <= status.rectTransform.rect.height + 1, "Home status text clips.");
                    var home = Get<GameObject>("loverHomeRoot");
                    if (home != null && home.activeInHierarchy)
                    {
                        var camera = Get<Canvas>("canvas").worldCamera;
                        var corners = new Vector3[4];
                        foreach (var button in home.GetComponentsInChildren<Button>())
                        {
                            if (button.transform.parent?.name == "Original Top Bar") continue;
                            ((RectTransform)button.transform).GetWorldCorners(corners);
                            foreach (var corner in corners)
                            {
                                var point = camera.WorldToViewportPoint(corner);
                                Require(point.x >= 0 && point.x <= 1 && point.y >= 0 && point.y <= 1,
                                    "Home button clips at the portrait viewport: " + button.name);
                            }
                        }
                    }
                }) });
        }
        private static T Get<T>(string name) => (T)typeof(LovePlusDemoBootstrap).GetField(name, Private).GetValue(host);
        private static LovePlusSaveDocument InMemoryCheckpoint(LovePlusPersistentSession session) =>
            (LovePlusSaveDocument)typeof(LovePlusPersistentSession).GetField("scheduledEventCheckpoint", Private).GetValue(session);

        private static object Call(string name, params object[] arguments) => typeof(LovePlusDemoBootstrap).GetMethod(name, Private).Invoke(host, arguments);
        private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
        private static void Finish()
        {
            if (stopping) return;
            StopTitleSpecialDayObservers();
            FlushHomeMapQa();
            FlushFoodOwnerQa();
            LovePlusRecipeBankUiProbe.Flush(output);
            if (photographyPortraitBound && host != null)
            {
                var world = Get<Camera>("worldCamera");
                if (world != null) { world.targetTexture = photographyPreviousTarget; world.aspect = photographyPreviousAspect; }
                photographyPortraitBound = false;
            }
            if (portraitCameraHost != null)
            {
                portraitCameraHost.GetComponent<Camera>().targetTexture = null;
                UnityEngine.Object.DestroyImmediate(portraitCameraHost);
                portraitCameraHost = null;
            }
            if (portraitTarget != null)
            {
                portraitTarget.Release();
                UnityEngine.Object.DestroyImmediate(portraitTarget);
                portraitTarget = null;
            }
            stopping = true; EditorApplication.update -= Tick; EditorApplication.isPlaying = false;
        }
    }
}
