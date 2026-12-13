using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Content;
using LovePlus.Scenario;
using LovePlus.Scenario.Editor;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    /// <summary>Explicit native-condition fixture through the real Bootstrap, VM and disk save.</summary>
    public static class NaturalDreamHostSmokeTest
    {
        private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
        private static string oldSaveRoot, output, failure, baseline;
        private static bool oldStartup, oldOptionsEnabled, stopping, completed, faultInjected, restarted;
        private static bool loverSleep;
        private static EnterPlayModeOptions oldOptions;
        private static LovePlusDemoBootstrap host;
        private static LovePlusDreamGalleryPlayback playback;
        private static LovePlusDreamGalleryEntry entry;
        private static DreamPlaybackInputFixture input;
        private static int stage, caseIndex, lines;
        private static double deadline, nextInput;
        private static readonly string[] Cases = { "complete", "cancel", "fault", "restart-pending" };
        private static readonly List<object> Results = new List<object>();

        // Unity -executeMethod LovePlus.Demo.Editor.NaturalDreamHostSmokeTest.RunFromCommandLine (no -quit).
        public static void RunFromCommandLine()
        {
            Run(false);
        }

        public static void RunLoverFromCommandLine()
        {
            Run(true);
        }

        private static void Run(bool lover)
        {
            loverSleep = lover;
            if (!File.Exists(Path.Combine(LovePlusExternalContentRoot.DefaultPath, "catalog.json")))
                throw new InvalidOperationException("Complete staged content is required.");
            output = Path.GetFullPath((loverSleep ? "build/lover-dream-host/" : "build/natural-dream-host/") + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(output);
            oldSaveRoot = Environment.GetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT");
            Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", Path.Combine(output, "saves"));
            oldStartup = LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests;
            //Production preparation needs frame callbacks; synchronous Awake cannot drain it.
            LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests = false;
            oldOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            oldOptions = EditorSettings.enterPlayModeOptions;
            EditorSceneManager.OpenScene("Assets/LovePlusDemo/Scenes/LovePlusDemo.unity");
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            Results.Clear(); host = null; playback = null; stage = caseIndex = 0; failure = null; stopping = false;
            EditorApplication.playModeStateChanged += StateChanged;
            EditorApplication.isPlaying = true;
        }

        private static void StateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode)
            { deadline = EditorApplication.timeSinceStartup + 300; EditorApplication.update += Tick; }
            else if (state == PlayModeStateChange.EnteredEditMode && stopping)
            {
                EditorApplication.playModeStateChanged -= StateChanged;
                Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", oldSaveRoot);
                LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests = oldStartup;
                EditorSettings.enterPlayModeOptionsEnabled = oldOptionsEnabled;
                EditorSettings.enterPlayModeOptions = oldOptions;
                File.WriteAllText(Path.Combine(output, "report.json"), JsonConvert.SerializeObject(
                    new { passed = failure == null, failure, loverSleep, fixture = "explicit original-condition component state, not a naturally played save", cases = Results }, Formatting.Indented));
                if (failure == null) Debug.Log("LOVEPLUS_NATURAL_DREAM_HOST_OK: " + output);
                else Debug.LogError("LOVEPLUS_NATURAL_DREAM_HOST_FAILED: " + failure);
                EditorApplication.Exit(failure == null ? 0 : 1);
            }
        }

        private static void Tick()
        {
            try
            {
                Require(EditorApplication.timeSinceStartup < deadline, "Timeout " + Cases[caseIndex] + " stage " + stage);
                if (host == null) host = UnityEngine.Object.FindObjectOfType<LovePlusDemoBootstrap>();
                if (host == null || !Get<bool>(host, "demoInitialized")) return;
                if (stage == 0) { BeginCase(); stage = 1; return; }
                var persistent = Get<LovePlusPersistentSession>(host, "persistentSession");
                if (stage == 1)
                {
                    playback = Get<LovePlusDreamGalleryPlayback>(host, "dreamGalleryPlayback");
                    if (playback == null) return;
                    Require(playback.IsPlaying && playback.IsNaturalSleep, "Bootstrap selected NaturalSleep policy");
                    Require(playback.transform.Find("Dream Frame/Dream Subtitles") != null,
                        "Natural sleep dream must share the landscape subtitle UI with Dream Gallery");
                    Require((bool)typeof(LovePlusDreamPresentation).GetField("landscape", Private).GetValue(playback.Presentation),
                        "Natural sleep dream must use landscape presentation");
                    Require(!ReferenceEquals(playback.Runtime.GameState, persistent.ScenarioState), "VM uses transaction state");
                    baseline = JsonConvert.SerializeObject(persistent.ScenarioState.CaptureSnapshot());
                    completed = false;
                    playback.Runtime.ExecutionCompleted += (_, __) => completed = true;
                    input = new DreamPlaybackInputFixture(driveText: false);
                    playback.Runtime.NativeCommandStarted += context =>
                    {
                        if (Cases[caseIndex] == "fault" && !faultInjected)
                        { faultInjected = true; throw new InvalidOperationException("Injected natural dream VM failure"); }
                        input.OnNativeCommandStarting(context, playback.Session);
                    };
                    playback.Runtime.NativeCommandExecuted += input.OnNativeCommandExecuted;
                    stage = 2; return;
                }
                if (stage == 3) { VerifyOutcome(); return; }
                if (Get<LovePlusDreamGalleryPlayback>(host, "dreamGalleryPlayback") == null)
                { stage = 3; return; }
                Require(persistent.Progression.Calendar.Day == 0, "Playing dream cannot advance calendar");
                Require(JsonConvert.SerializeObject(persistent.ScenarioState.CaptureSnapshot()) == baseline,
                    "Playing dream cannot mutate live scenario state");
                Require(!(bool)Call("TrySavePersistentSession", "natural-host-smoke"), "Autosave is blocked during dream");
                if (Cases[caseIndex] == "cancel" && playback.Runtime.PendingTicket?.Kind == ScenarioTicketKind.Dialogue)
                { playback.Cancel(); return; }
                if (Cases[caseIndex] == "restart-pending" && !restarted && playback.Runtime.PendingTicket?.Kind == ScenarioTicketKind.Dialogue)
                {
                    // Dispose a partially played VM then load the disk boundary, like a process restart.
                    Call("StopOriginalScenario", true);
                    Require(persistent.TryLoad(), "Persisted pending boundary reloads");
                    Require(persistent.Progression.Calendar.Day == 0 && persistent.ScenarioState.ReadBitFlag(entry.UnlockHistoryId) == 0,
                        "Restart discards private VM history and keeps sleep day");
                    Require(LovePlusNaturalDreamTransaction.HasDeferredDayAdvance(persistent.ScenarioState) != loverSleep, "Restart retains the correct sleep owner");
                    if (loverSleep) Require(persistent.Progression.LoverMode.CurrentSleep.Pending.Token == entry.Token,
                        "Restart retains Lover pending token");
                    restarted = true; playback = null; Call("StartOrContinueStory", true, false); stage = 1; return;
                }
                if (EditorApplication.timeSinceStartup < nextInput) return;
                nextInput = EditorApplication.timeSinceStartup + .06;
                if (playback.Runtime.PendingTicket?.Kind == ScenarioTicketKind.Dialogue && Get<Button>(playback, "advance").IsInteractable())
                { lines++; playback.AdvanceDialogue(); }
                if (playback.IsWaitingForText)
                {
                    var prompt = LovePlusDreamTextInput.GetPrompt(playback.Session);
                    var reply = input.GetPreferredReplyIndex(playback.Session, prompt);
                    playback.GetComponentsInChildren<Button>(true).Single(b => b.name == "Scenario Choice " + (reply + 1)).onClick.Invoke();
                }
                input.Tick(playback.Session, Time.frameCount);
            }
            catch (Exception exception) { failure = exception.ToString(); Finish(); }
        }

        private static void BeginCase()
        {
            Call("StopOriginalScenario", true);
            var persistent = Get<LovePlusPersistentSession>(host, "persistentSession");
            persistent.StartNewGame();
            persistent.StoryMode.BeginOpening(); persistent.StoryMode.CompleteOpening();
            if (loverSleep)
            {
                //This fixture starts after the tutorial. Otherwise returning
                //Home correctly starts p091 before the isolated dream outcome
                //can be inspected; that is a second activity, not a held dream.
                persistent.Progression.OpeningProfile.SetRoomStyle(1);
                persistent.ScenarioState.WriteBitFlag(LovePlusLoverHomeInterruptResolver.TutorialStartedFlag, 1); LovePlusLoverHomeInterruptResolver.MarkInitialFirstDateSeen(persistent.ScenarioState);
                // Original resolver with explicit predicate fixtures. Natural
                // eligibility remains unclaimed while activity owners are missing.
                var selected = LovePlusLoverSleepEventResolver.LoadFromResources().Resolve(_ => true, null, _ => 0);
                Require(selected?.IsDream == true, "Original Lover fixture must select a dream");
                entry = LovePlusDreamGalleryCatalog.LoadResource().AllEntries.Single(value => value.Token == selected.Token);
                persistent.Progression.FriendMode.Complete(entry.Girl);
                persistent.Progression.LoverMode.CompleteConfession(entry.Girl,
                    persistent.Progression.Relationship((uint)entry.Girl), persistent.Progression.Calendar.OriginalDate);
                persistent.StoryMode.CompleteFriendMode();
                var scheduler = new LovePlusStoryModeSession(persistent.Progression, persistent.ScenarioState,
                    persistent.StoryMode, LovePlusStoryModeDemoContent.Create());
                var date = persistent.Progression.Calendar.OriginalDate;
                scheduler.InitializeLoverHome(observedTime: new DateTime(date.Year, date.Month, date.Day, 22, 0, 0));
                scheduler.BeginLoverSleep(new DateTime(date.Year, date.Month, date.Day, 22, 0, 0),
                    request => request == 0x23 ? null : selected);
            }
            else
            {
                FriendOriginalComponentFixture.Introduce(persistent.ScenarioState, 0);
                persistent.Progression.Relationship(0).SetNativeCandidateScores(250, 0);
                var resolver = new LovePlusFriendScheduleEventResolver(LovePlusFriendConditionDatabase.LoadFromResources());
                var selected = resolver.ResolveSleepDream(persistent.Progression, persistent.ScenarioState,
                    new LovePlusPlayerAbilityState(persistent.ScenarioState), 1);
                entry = LovePlusDreamGalleryCatalog.LoadResource().RequireEntry("dream:0:0");
                Require(selected?.Token == entry.Token, "Real native query selects fixture dream");
                LovePlusNaturalDreamTransaction.DeferDayAdvance(persistent.ScenarioState, 0);
                persistent.StoryMode.BeginDayBoundaryEvent(selected);
            }
            persistent.Save();
            lines = 0; faultInjected = restarted = completed = false; playback = null;
            deadline = EditorApplication.timeSinceStartup + 300; nextInput = 0;
            Call("StartOrContinueStory", true, false);
        }

        private static void VerifyOutcome()
        {
            var persistent = Get<LovePlusPersistentSession>(host, "persistentSession");
            var success = Cases[caseIndex] == "complete" || Cases[caseIndex] == "restart-pending";
            var store = new LovePlusJsonSaveStore(Path.Combine(output, "saves"));
            var unsaved = LovePlusSaveCodec.Restore(store.Load(persistent.SlotName));
            Require(unsaved.StoryMode.Phase == LovePlusStoryModePhase.ExecutingScenario,
                "Dream changed the on-disk entry before a manual save.");
            Require(persistent.Progression.IsAtEventBoundary, "Host releases active event");
            var expectedDay = !loverSleep && success ? 1 : 0;
            Require(persistent.Progression.Calendar.Day == expectedDay, "Only Friend completion advances the simulated day");
            Require(persistent.ScenarioState.ReadBitFlag(entry.UnlockHistoryId) == (success ? 1u : 0u), "History is transactional");
            Require(persistent.StoryMode.Phase == (success ? (loverSleep ? LovePlusStoryModePhase.LoverHome : LovePlusStoryModePhase.Planning) : LovePlusStoryModePhase.Faulted), "Host settles scheduler outcome");
            if (loverSleep) Require(persistent.Progression.LoverMode.CurrentSleep.IsComplete == success &&
                persistent.StoryMode.CurrentDaySchedule == null, "Lover sleep keeps its own completion and never creates Friend schedule");
            if (success) Require(completed && lines > 0, "Original VM completed after displaying dialogue");
            else Require(JsonConvert.SerializeObject(persistent.ScenarioState.CaptureSnapshot()) == baseline, "Failure preserved live state");
            if (success) Call("SaveFromUi");
            var galleryProgress = Get<LovePlusDreamGalleryProgress>(host, "dreamGalleryProgress");
            if (success) Require(galleryProgress.IsUnlocked(entry), "Successful host save synchronizes dream gallery");
            if (caseIndex == 0) Require(galleryProgress.IsNew(entry), "First natural completion appears as NEW");
            if (Cases[caseIndex] == "fault") Require(faultInjected, "Failure came from a real VM command");
            if (Cases[caseIndex] == "restart-pending") Require(restarted, "Pending disk boundary was reloaded");
            Require(persistent.TryLoad(), "Host actually persisted outcome");
            Require(persistent.Progression.Calendar.Day == expectedDay &&
                persistent.ScenarioState.ReadBitFlag(entry.UnlockHistoryId) == (success ? 1u : 0u), "Disk outcome matches live outcome");
            Require(LovePlusNaturalDreamTransaction.HasDeferredDayAdvance(persistent.ScenarioState) == (!loverSleep && !success), "Disk keeps or consumes the correct sleep owner");
            Results.Add(new { mode = Cases[caseIndex], lines, completed, faultInjected, restarted,
                day = persistent.Progression.Calendar.Day, revision = persistent.Revision });
            if (++caseIndex == Cases.Length) { Finish(); return; }
            stage = 0;
        }

        private static T Get<T>(object target, string name) => (T)target.GetType().GetField(name, Private).GetValue(target);
        private static object Call(string name, params object[] args) => typeof(LovePlusDemoBootstrap).GetMethod(name, Private).Invoke(host, args);
        private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
        private static void Finish()
        {
            if (stopping) return;
            stopping = true; EditorApplication.update -= Tick; EditorApplication.isPlaying = false;
        }
    }
}
