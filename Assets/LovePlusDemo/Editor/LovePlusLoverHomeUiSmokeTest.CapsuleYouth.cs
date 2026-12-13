using System;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static bool testCapsuleYouth, capsuleStopOnly, capsuleSkipOnly;
        private static int capsuleGirl, capsuleStage, capsuleIndex, capsuleDialogues, capsuleHistoryWrites;
        private static long capsuleClock;
        private static ScenarioRuntime capsuleRuntime;
        private static LovePlusCapsuleHomeGallery capsuleRoot;
        private static string capsuleCapturedHistory;
        private static readonly DateTime CapsuleAt = new DateTime(2026, 10, 1, 18, 15, 0);

        public static void RunCapsuleYouthFromCommandLine()
        {
            RunFromCommandLine(); testCapsuleYouth = true;
            capsuleGirl = int.Parse(Environment.GetEnvironmentVariable("LOVEPLUS_CAPSULE_YOUTH_GIRL") ?? "0");
            Require(capsuleGirl >= 0 && capsuleGirl < 3, "Invalid Capsule Youth test girl.");
            capsuleStopOnly = Environment.GetEnvironmentVariable("LOVEPLUS_CAPSULE_YOUTH_STOP") == "1";
            capsuleSkipOnly = Environment.GetEnvironmentVariable("LOVEPLUS_CAPSULE_YOUTH_SKIP") == "1";
            Require(!(capsuleStopOnly && capsuleSkipOnly), "Select one lifetime test variant.");
            capsuleStage = capsuleDialogues = capsuleHistoryWrites = 0; capsuleRuntime = null; capsuleRoot = null;
        }

        private static void InitializeCapsuleYouth(LovePlusPersistentSession live)
        {
            var root = Directory.GetCurrentDirectory();
            var store = new LovePlusJsonSaveStore(Path.Combine(output, "saves"));
            var fixture = LovePlus.Scenario.Editor.CapsuleAssociationSmokeTest.BuildNormalSource(root, store, live.SlotName, capsuleGirl, CapsuleAt);
            //Explicit accepted-coda/Profile fixture; no Youth token, eligibility,
            //seen bit, history descriptor, clock or native76 result is injected.
            fixture.Progression.OpeningProfile.SetRoomStyle(1);
            LovePlusLoverActivityStatistics.InitializeNewRelationship(fixture.ScenarioState);
            LovePlusRenewalRomanticStatistics.InitializeNewRelationship(fixture.ScenarioState, capsuleGirl);
            fixture.ScenarioState.WriteBitFlag(LovePlusLoverHomeInterruptResolver.TutorialStartedFlag, 1); LovePlusLoverHomeInterruptResolver.MarkInitialFirstDateSeen(fixture.ScenarioState);
            if (testSchedulePhoneGuides)
                new LovePlusLoverSharedStock(fixture.ScenarioState, fixture.Progression.LoverMode.Inventory).Acquire(2, guideTicket, CapsuleAt);
            var document = fixture.Save();
            document.progression.profile_girl = (uint)capsuleGirl;
            document.progression.profile_confession_date = CapsuleAt.ToString("O");
            store.Save(live.SlotName, document); Require(live.TryLoad(), "Capsule fixture did not load.");
            typeof(LovePlusDemoBootstrap).GetField("loverEditorClock", Private).SetValue(host, (Func<DateTime>)(() => CapsuleAt));
            Call("RecreateStoryModeSession"); Call("StartOrContinueStory", true, true);
        }

        private static void TickCapsuleYouth(LovePlusPersistentSession live, GameObject home)
        {
            if (UnityEditor.EditorApplication.timeSinceStartup < nextInput) return;
            nextInput = UnityEditor.EditorApplication.timeSinceStartup + .12;
            var currentRuntime = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
            Require(currentRuntime?.Status != ScenarioRuntimeStatus.Faulted, "Formal Capsule Youth route faulted at stage " + capsuleStage);
            var store = new LovePlusJsonSaveStore(Path.Combine(output, "saves"));
            var dialog = Get<LovePlusMyroomSaveDialog>("loverSaveDialog");
            if (capsuleStage == 0)
            {
                if (home == null || !home.activeInHierarchy || Get<LovePlusHomeSdPresenter>("loverHomeSd")?.IsReady != true) return;
                var entry = Get<Button>("loverSleepButton");
                Require(entry != null && entry.GetComponentInChildren<Text>().text == "青春之夜", "Natural Home Youth entry is unavailable.");
                Capture("capsule-youth-home");
                if (!ClickYouthThroughGuides(home, entry)) return;
                capsuleRoot = Get<LovePlusCapsuleHomeGallery>("loverCapsuleGallery");
                Require(capsuleRoot != null, "Actual Home button did not create its common owner before task preparation.");
                var pending = live.StoryMode.PendingFollowupEvent;
                capsuleIndex = capsuleRoot.Catalog.FindIndex(capsuleGirl, pending.Token);
                Require(capsuleIndex >= 0 && pending.NativeClock.HasValue, "Actual refine did not supply a mapped Youth descriptor/clock.");
                capsuleClock = pending.NativeClock.Value;
                var history = LovePlusCapsuleHistory.Restore(capsuleRoot.CaptureHistory());
                Require(history.TryReadClock(capsuleGirl, capsuleIndex, out var raw) && raw == capsuleClock &&
                    capsuleRoot.CaptureHistory().records[capsuleGirl * 42 + capsuleIndex].used == 1, "Formal prelaunch failed to capture actual appearance and Event clock.");
                Require(store.LoadCapsuleHistory() == null, "Prelaunch published public history to disk.");
                capsuleCapturedHistory = JsonConvert.SerializeObject(capsuleRoot.CaptureHistory());
                capsuleStage = 1; return;
            }
            if (capsuleStage == 1)
            {
                var runtime = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
                if (runtime != null && !ReferenceEquals(capsuleRuntime, runtime))
                {
                    capsuleRuntime = runtime;
                    runtime.NativeCommandExecuted += (command, result) =>
                    { if (command.Operation.function_id == 76) capsuleHistoryWrites++; };
                }
                if (capsuleStopOnly && runtime?.PendingTicket?.Kind == ScenarioTicketKind.Dialogue)
                {
                    var privateGame = live.ScenarioState;
                    Require(live.HasScheduledEventCheckpoint, "Running Youth has no real checkpoint to cancel.");
                    Capture("capsule-before-managed-stop");
                    Call("StopOriginalScenario", false);
                    Require(!ReferenceEquals(privateGame, live.ScenarioState) && !live.HasScheduledEventCheckpoint,
                        "Actual stop did not restore and consume its player checkpoint.");
                    Require(!capsuleRoot.IsDisposed && ReferenceEquals(capsuleRoot, Get<LovePlusCapsuleHomeGallery>("loverCapsuleGallery")) &&
                        JsonConvert.SerializeObject(capsuleRoot.CaptureHistory()) == capsuleCapturedHistory && capsuleRoot.HasUnsavedChanges,
                        "Player checkpoint cancellation rolled back or retired the public working owner.");
                    Require(store.LoadCapsuleHistory() == null &&
                        Get<LovePlusFashionPresentationController>("fashionPresentation").ReadActivityAppearanceMode((uint)capsuleGirl) == 0,
                        "Actual stopped-task return published disk history or retained its own activity mode.");
                    Call("ShowTitle"); capsuleStage = 10; return;
                }
                if (runtime?.Status == ScenarioRuntimeStatus.Suspended)
                {
                    if (runtime.PendingTicket?.Kind == ScenarioTicketKind.Dialogue) { capsuleDialogues++; Call("OnScenarioAdvance"); }
                    else if (runtime.PendingTicket?.Kind == ScenarioTicketKind.Choice)
                    {
                        var choice = UnityEngine.Object.FindObjectsOfType<Button>().FirstOrDefault(b => b.name == "Scenario Choice 0" && b.IsInteractable());
                        if (choice != null) TryClick(choice);
                    }
                }
                if (home == null || !home.activeInHierarchy || live.HasScheduledEventCheckpoint || Get<LovePlusHomeSdPresenter>("loverHomeSd")?.IsReady != true) return;
                Require(capsuleRuntime?.Status == ScenarioRuntimeStatus.Completed && capsuleHistoryWrites > 0, "Youth did not reach actual original END/history writes.");
                Require(ReferenceEquals(capsuleRoot, Get<LovePlusCapsuleHomeGallery>("loverCapsuleGallery")) &&
                    JsonConvert.SerializeObject(capsuleRoot.CaptureHistory()) == capsuleCapturedHistory, "Return replaced or rolled back the public working history.");
                Require(Get<LovePlusFashionPresentationController>("fashionPresentation").ReadActivityAppearanceMode((uint)capsuleGirl) == 0,
                    "Actual ready-return failed to clear the Youth activity mode.");
                var progress = LovePlusCapsuleGalleryProgress.Restore(capsuleRoot.Catalog, capsuleRoot.CaptureProgress());
                var selected = capsuleRoot.Catalog.RequireEntry($"capsule:{capsuleGirl}:{capsuleIndex}");
                Require(progress.TryReadUnlocked(selected, out var unlocked) && unlocked && progress.TryReadNew(selected, out var fresh) && fresh,
                    "Original76 did not produce Capsule unlock/NEW on the same common root.");
                Require(store.LoadCapsuleHistory() == null && capsuleRoot.HasUnsavedChanges, "Ordinary END implicitly published unsaved public history.");
                Capture("capsule-youth-return"); capsuleStage = 2;
            }
            if (capsuleSkipOnly && capsuleStage >= 2) { TickCapsuleSkip(live, home, store); return; }
            if (capsuleStage == 2 || capsuleStage == 4 || capsuleStage == 7)
            {
                if (dialog.IsVisible) return;
                if (LovePlusMyroomUiInput.TryClick(Get<Canvas>("canvas"), "Room Icon btn08")) capsuleStage++;
                return;
            }
            if (capsuleStage == 3)
            {
                if (dialog.Stage != LovePlusMyroomSaveDialogStage.SaveConfirmation) return;
                Capture("capsule-save-cancel");
                if (!ClickCapsuleDialog("Myroom Save No Button")) return;
                Require(store.LoadCapsuleHistory() == null && capsuleRoot.HasUnsavedChanges, "First confirmation No published public history.");
                capsuleStage = 4; return;
            }
            if (capsuleStage == 5 || capsuleStage == 8)
            {
                if (dialog.Stage != LovePlusMyroomSaveDialogStage.SaveConfirmation) return;
                if (ClickCapsuleDialog("Myroom Save Yes Button")) capsuleStage++;
                return;
            }
            if (capsuleStage == 6)
            {
                if (dialog.Stage == LovePlusMyroomSaveDialogStage.ReturnConfirmation)
                { Capture("capsule-save-return-no"); ClickCapsuleDialog("Myroom Save No Button"); return; }
                if (dialog.Stage != LovePlusMyroomSaveDialogStage.Hidden) return;
                Require(!capsuleRoot.HasUnsavedChanges && store.LoadCapsuleHistory().TryReadClock(capsuleGirl, capsuleIndex, out var raw) && raw == capsuleClock,
                    "Real dialog Yes/return-No did not save current player and common history.");
                Require(live.TryLoad(), "Saved player failed readback.");
                Call("RecreateStoryModeSession"); Capture("capsule-common-saved");
                if (testHomeGuides)
                {
                    Require(new[] { 170, 171, 172 }.All(live.Guide.HasSeenTutorial) &&
                        new[] { 22, 24, 25, 38 }.All(live.Guide.HasSeenHelp),
                        "Real room save did not restore both tutorial and Help histories.");
                    Finish();
                    return;
                }
                capsuleStage = 7; return;
            }
            if (capsuleStage == 10)
            {
                if (!capsuleRoot.IsDisposed || Get<LovePlusTitlePresentationController>("titlePresentation")?.Phase != LovePlusTitlePhase.TouchStart) return;
                Require(store.LoadCapsuleHistory() == null && Get<LovePlusCapsuleHomeGallery>("loverCapsuleGallery") == null,
                    "Unsaved stopped Home was persisted or resurrected by Title retirement.");
                File.WriteAllText(Path.Combine(output, "capsule-stop.json"), JsonConvert.SerializeObject(new {
                    passed = true, girl = capsuleGirl, capsuleIndex, capsuleClock,
                    scope = "Same actual Home Youth/refine/prelaunch; real Bootstrap StopOriginalScenario at Dialogue restores player checkpoint, retains public RAM, clears only its activity lease, then actual Title retires unsaved common without disk save. This is portable host cancellation, not original native START/HID or OS interruption."
                }, Formatting.Indented));
                Capture("capsule-unsaved-home-retired"); Finish(); return;
            }
            if (capsuleStage == 9)
            {
                if (dialog.Stage == LovePlusMyroomSaveDialogStage.ReturnConfirmation)
                { Capture("capsule-save-return-yes"); ClickCapsuleDialog("Myroom Save Yes Button"); return; }
                if (!capsuleRoot.IsDisposed || Get<LovePlusTitlePresentationController>("titlePresentation")?.Phase != LovePlusTitlePhase.TouchStart) return;
                Require(Get<LovePlusCapsuleHomeGallery>("loverCapsuleGallery") == null &&
                    store.LoadCapsuleHistory().TryReadClock(capsuleGirl, capsuleIndex, out var raw) && raw == capsuleClock,
                    "Saved Title return retained old Home working owner or lost its disk source.");
                File.WriteAllText(Path.Combine(output, "capsule-youth.json"), JsonConvert.SerializeObject(new {
                    passed = true, girl = capsuleGirl, capsuleIndex, capsuleClock, capsuleHistoryWrites, capsuleDialogues,
                    scope = "Explicit post-coda Profile/relationship fixture, natural Home Youth refine/button, actual context2 Fashion capture before preparation, full original VM/76/END, same Home RAM, real Save dialog No/Yes/return-No/return-Yes, player/public readback and Home retirement. No native START, full OS interruption, Capsule playback UI or phone claim."
                }, Formatting.Indented));
                Capture("capsule-title-retired"); Finish();
            }
        }
        private static void TickCapsuleSkip(LovePlusPersistentSession live, GameObject home, LovePlusJsonSaveStore store)
        {
            var dialog = Get<LovePlusMyroomSaveDialog>("loverSaveDialog");
            if (capsuleStage == 2) capsuleStage = 20;
            if (capsuleStage == 20 || capsuleStage == 23)
            {
                if (LovePlusMyroomUiInput.TryClick(Get<Canvas>("canvas"), "Room Icon btn09")) capsuleStage++;
                return;
            }
            if (capsuleStage == 21 || capsuleStage == 24)
            {
                if (Get<LovePlusGameSettingsOverlay>("settingsOverlay")?.IsVisible != true) return;
                var button = Get<Canvas>("canvas").GetComponentsInChildren<Button>().Single(b => b.name == "Myroom Skip Mode");
                if (TryClick(button)) capsuleStage++;
                return;
            }
            if (capsuleStage == 22 || capsuleStage == 25)
            {
                if (dialog.Stage != LovePlusMyroomSaveDialogStage.Confirmation) return;
                Capture(capsuleStage == 22 ? "capsule-skip-cancel" : "capsule-skip-confirm");
                if (!ClickCapsuleDialog(capsuleStage == 22 ? "Myroom Save No Button" : "Myroom Save Yes Button")) return;
                if (capsuleStage == 22)
                {
                    Require(!capsuleRoot.IsDisposed && capsuleRoot.HasUnsavedChanges && store.LoadCapsuleHistory() == null &&
                        Get<LovePlusSkipSession>("skipSession") == null, "Cancelling Skip published or retired the unsaved RTM common root.");
                    capsuleStage = 23;
                }
                else capsuleStage = 26;
                return;
            }
            if (capsuleStage == 26)
            {
                var skip = Get<GameObject>("skipRoot");
                Require(skip?.activeInHierarchy == true && capsuleRoot.IsDisposed && Get<LovePlusCapsuleHomeGallery>("loverCapsuleGallery") == null,
                    "Actual Skip entry did not save then retire its RTM common root.");
                Require(store.LoadCapsuleHistory().TryReadClock(capsuleGirl, capsuleIndex, out var raw) && raw == capsuleClock,
                    "Automatic Save70/return52 lost the unsaved Youth history.");
                Capture("capsule-skip-common-published");
                if (ClickPanelButton(skip, "保存并返回恋人生活")) capsuleStage = 27;
                return;
            }
            if (capsuleStage == 27)
            {
                if (home?.activeInHierarchy != true || Get<LovePlusSkipSession>("skipSession") != null) return;
                var restored = (LovePlusCapsuleHomeGallery)Call("EnsureLoverCapsuleHomeGallery");
                Require(!ReferenceEquals(restored, capsuleRoot) && !restored.IsDisposed &&
                    LovePlusCapsuleHistory.Restore(restored.CaptureHistory()).TryReadClock(capsuleGirl, capsuleIndex, out var raw) && raw == capsuleClock,
                    "Returned RTM Home reused retired RAM rather than loading actual public files.");
                var progress = LovePlusCapsuleGalleryProgress.Restore(restored.Catalog, restored.CaptureProgress());
                Require(progress.TryReadNew(restored.Catalog.RequireEntry($"capsule:{capsuleGirl}:{capsuleIndex}"), out var fresh) && fresh,
                    "Skip entry/return incorrectly consumed Capsule NEW.");
                File.WriteAllText(Path.Combine(output, "capsule-skip.json"), JsonConvert.SerializeObject(new {
                    passed = true, girl = capsuleGirl, capsuleIndex, capsuleClock,
                    scope = "Complete original Youth, actual Home/settings/Skip confirmation cancel/reopen/Yes, automatic current-player/common Save70 analogue, retirement, actual no-action Skip return and new RTM common readback/NEW. No full four-action Skip-day, native START, OS interruption or phone claim."
                }, Formatting.Indented));
                Capture("capsule-skip-return-readback"); Finish();
            }
        }
        private static bool ClickCapsuleDialog(string name)
        {
            var button = UnityEngine.Object.FindObjectsOfType<Button>().SingleOrDefault(b => b.name == name && b.IsInteractable());
            return button != null && TryClick(button);
        }
    }
}
