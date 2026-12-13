using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Android;
using UnityEngine.InputSystem.Android.LowLevel;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusEventGalleryReplaySmokeTest
    {
        private const int CapsuleStartWaitStage = 10;
        private static bool capsuleSuite, capsuleFixtureLoaded, capsuleEmptyAssociation, capsulePartialProgress;
        private static bool capsuleLegacyControls;
        private static bool capsuleUnusedHistory, capsuleOtherProfile;
        private static bool capsuleNightStreetChecked;
        private static int capsuleGirl, capsuleVisibleLines, capsuleLastLine, capsuleChecks, capsulePngs;
        private static int capsuleStaffModes;
        private static int capsuleCase, capsuleBandWrites;
        private static string capsuleSource, capsuleFilesBefore;
        private static LovePlusCapsuleGalleryCatalog.Entry capsuleEntry;
        private static LovePlusCapsulePlaybackSession capsuleObserved;
        private static TaskCompletionSource<bool> capsuleGate;
        private static string capsulePartialExpected;
        private static bool capsuleUseGamepadStart;
        private static AndroidGamepadWithDpadButtons capsuleGamepad;
        private static double capsuleStartDeadline;

        public static void RunCapsuleComponentsFromCommandLine()
        {
            LovePlus.Scenario.Editor.CapsulePlaybackSessionSmokeTest.RunFromCommandLine();
            LovePlus.Scenario.Editor.CapsulePartialGallerySmokeTest.RunFromCommandLine();
            LovePlus.Scenario.Editor.LoverOrdinaryAppearanceSmokeTest.RunFromCommandLine();
            LovePlusCapsuleFallbackSmokeTest.RunFromCommandLine();
            LovePlusCapsuleGalleryUiSmokeTest.RunFromCommandLine();
            LovePlusDramaHairSmokeTest.RunFromCommandLine();
            LovePlusStaffRollSmokeTest.RunFromCommandLine();
        }

        public static void RunCapsulePlaybackFromCommandLine()
        {
            capsuleSuite = true; capsuleFixtureLoaded = false;
            capsuleCase = capsuleChecks = capsulePngs = 0;
            capsuleObserved = null; capsuleGate = null;
            capsuleGirl = int.Parse(Environment.GetEnvironmentVariable("LOVEPLUS_CAPSULE_PLAYBACK_GIRL") ?? "0");
            capsuleEmptyAssociation = Environment.GetEnvironmentVariable("LOVEPLUS_CAPSULE_EMPTY_ASSOCIATION") == "1";
            capsulePartialProgress = Environment.GetEnvironmentVariable("LOVEPLUS_CAPSULE_PARTIAL_PROGRESS") == "1";
            capsuleUnusedHistory = Environment.GetEnvironmentVariable("LOVEPLUS_CAPSULE_UNUSED_HISTORY") == "1";
            capsuleOtherProfile = Environment.GetEnvironmentVariable("LOVEPLUS_CAPSULE_OTHER_PROFILE") == "1";
            capsuleUseGamepadStart = Environment.GetEnvironmentVariable("LOVEPLUS_CAPSULE_GAMEPAD_START") == "1";
            capsuleSource = Environment.GetEnvironmentVariable("LOVEPLUS_CAPSULE_PLAYBACK_SOURCE");
            ConfigureCapsuleDirectoryMatrix();
            ConfigureCapsuleStaffProbe();
            if (capsuleGirl < 0 || capsuleGirl > 2 || !File.Exists(Path.Combine(capsuleSource ?? "", "common-capsule-history.json")))
                throw new InvalidOperationException("Provide a real completed Home Youth source save for the selected girl.");
            RunFromCommandLine();
        }

        public static void RunCapsuleLegacyControlsFromCommandLine()
        {
            capsuleLegacyControls = true;
            RunCapsulePlaybackFromCommandLine();
        }

        private static void TickCapsulePlayback()
        {
            NeedCapsule(EditorApplication.timeSinceStartup < deadline, "timeout at case " + capsuleCase + ", stage " + stage);
            if (!capsuleFixtureLoaded)
            {
                var root = Path.Combine(output, "saves"); Directory.CreateDirectory(root);
                var imported = new Dictionary<string, string>();
                foreach (var file in Directory.GetFiles(capsuleSource).Where(p => p.EndsWith(".json") || p.EndsWith(".bak")))
                {
                    var name = Path.GetFileName(file);
                    if (capsuleEmptyAssociation && name.StartsWith("save01.", StringComparison.Ordinal)) name = "save02" + name.Substring(6);
                    File.Copy(file, Path.Combine(root, name), true);
                    imported[Path.GetFileName(file)] = Convert.ToBase64String(System.Security.Cryptography.SHA256.Create().ComputeHash(File.ReadAllBytes(file)));
                }
                File.WriteAllText(Path.Combine(output, "source-files.json"), JsonConvert.SerializeObject(imported, Formatting.Indented));
                if (capsuleUnusedHistory)
                {
                    //Explicit missing-history component fixture, preserving
                    //the real Home unlock and associated save. Not a claim
                    //that this complete Home route naturally loses history.
                    var store = new LovePlusJsonSaveStore(root);
                    var snapshot = store.LoadCapsuleHistory().Capture();
                    snapshot.records[capsuleGirl * 42].used = 0;
                    store.SaveCapsuleHistory(LovePlusCapsuleHistory.Restore(snapshot));
                    if (capsuleOtherProfile)
                    {
                        var document = store.Load("save01");
                        document.progression.profile_girl = (uint)((capsuleGirl + 1) % 3);
                        store.Save("save01", document);
                    }
                }
                if (capsulePartialProgress)
                {
                    var catalog = LovePlusCapsuleGalleryCatalog.LoadResource();
                    var store = new LovePlusJsonSaveStore(root);
                    var source = store.LoadCapsuleProgress(catalog);
                    var original = catalog.RequireEntry($"capsule:{capsuleGirl}:0");
                    NeedCapsule(source.TryReadUnlocked(original, out var unlocked) && unlocked, "source Home route really unlocked the original entry");
                    var snapshot = new LovePlusCapsuleGalleryProgress(catalog).Capture();
                    var position = capsuleGirl * 128 + original.Index;
                    snapshot.unlocked[position] = true;
                    snapshot.new_markers[position] = source.TryReadNew(original, out var fresh) ? fresh : (bool?)null;
                    snapshot.unlocked[capsuleGirl * 128 + catalog.VisibleMetadata(capsuleGirl)[1].Index] = false;
                    snapshot.unlocked[383] = true; //Explicit known padding must survive compatibility saves.
                    store.SaveCapsuleProgress(catalog, snapshot);
                    snapshot.new_markers[position] = false;
                    capsulePartialExpected = JsonConvert.SerializeObject(snapshot);
                }
                capsuleFixtureLoaded = true;
                var live = Get<LovePlusPersistentSession>(host, "persistentSession");
                var saved = LovePlusSaveCodec.Capture(live.Progression, live.ScenarioState, live.Revision, storyMode: live.StoryMode);
                beforeScenario = JsonConvert.SerializeObject(saved.scenario_state);
                beforeProgression = JsonConvert.SerializeObject(saved.progression); beforeStory = JsonConvert.SerializeObject(saved.story_mode);
                beforeRevision = live.Revision;
                capsuleFilesBefore = PlayerFiles();
            }
            CheckSaveUnchanged();
            NeedCapsule(PlayerFiles() == capsuleFilesBefore, "actual associated player files stay unchanged");
            if (stage == 0) { BeginCapsuleCase(); return; }
            if (stage == 6) { ContinueCapsuleDirectorySelection(); return; }
            var ui = Get<LovePlusEventGalleryUi>(host, "eventGalleryUi");
            if (stage == GalleryOpenStage)
            {
                NeedCapsule(ui != null && ui.IsVisible && ui.CurrentPage == LovePlusEventGalleryUi.Page.Home,
                    "Title dispatch opens the real Gallery home after its white-strip entrance");
                stage = CategoryStage;
                return;
            }
            if (stage == CategoryStage)
            {
                ContinueCategoryRoute(ui, "迷你剧画廊", LovePlusEventGalleryUi.Page.CapsuleGirls, capsuleGirl);
                return;
            }
            if (stage == GirlExitStage)
            {
                if (ui.CurrentPage == LovePlusEventGalleryUi.Page.CapsuleGirls || ui.EntryListTransitionActive) return;
                NeedCapsule(ui.CurrentPage == LovePlusEventGalleryUi.Page.CapsuleEntries && ui.CapsuleGirl == capsuleGirl,
                    "the actual Update loop opens the selected Capsule list");
                BeginCapsuleListSelection(ui);
                return;
            }
            if (stage == ListConfirmStage)
            {
                if (ui.IsVisible || ui.EntryListTransitionActive) return;
                VerifyGalleryOpeningCover(opaque: true);
                VerifyCapsulePlaybackStarted(ui);
                return;
            }
            if (stage == GallerySkipStage) { ObserveGallerySkip(ui); return; }
            var owner = Get<LovePlusCapsulePlaybackSession>(host, "capsulePlayback");
            if (stage == CapsuleStartWaitStage)
            {
                if (owner != null && EditorApplication.timeSinceStartup < capsuleStartDeadline) return;
                InputSystem.RemoveDevice(capsuleGamepad);
                capsuleGamepad = null;
                NeedCapsule(owner == null, "the real Update loop handles Android gamepad START and returns to the list");
                stage = 2;
                return;
            }
            if (stage == 4)
            {
                NeedCapsule(owner == capsuleObserved && owner.IsStopped && owner.HasPendingCommonSave &&
                    Get<ScenarioRuntimeDriver>(host, "scenarioDriver") == null && !ui.IsVisible,
                    "failed common save retains exactly the stopped private child, no fresh VM or gallery");
                CaptureCapsule("band-save-pending");
                Call("ShowTitle");
                NeedCapsule(Get<LovePlusCapsulePlaybackSession>(host, "capsulePlayback") == owner,
                    "another scene cannot bypass a pending common save");
                var bandPath = Path.Combine(output, "saves/common-band-settings.json");
                Directory.Delete(bandPath); File.Move(bandPath + ".fixture-hold", bandPath);
                StopCapsuleForSmokeTest(); return;
            }
            if (stage == 2)
            {
                if (ui.EntryListTransitionActive || GalleryOpeningCoverActive) return;
                if (capsuleLegacyControls)
                {
                    NeedCapsule(owner == null && ui.IsVisible && ui.CurrentPage == LovePlusEventGalleryUi.Page.CapsuleEntries &&
                        ui.SelectedCapsuleEntry == null && !completed, "legacy Capsule skips to an unselected directory");
                    var sourceHistory = File.ReadAllBytes(Path.Combine(capsuleSource, "common-capsule-history.json"));
                    NeedCapsule(sourceHistory.SequenceEqual(File.ReadAllBytes(Path.Combine(output, "saves/common-capsule-history.json"))),
                        "constructed viewing inputs never overwrite legacy history");
                    Results.Add(new { capsuleEntry.Id, legacyHistoryUnchanged = true, skipped = true });
                    if (++capsuleCase == 2) Finish(); else stage = 0;
                    return;
                }
                NeedCapsule(owner == null && ui.IsVisible && ui.CurrentPage == LovePlusEventGalleryUi.Page.CapsuleEntries &&
                    (capsuleCase == 3 && !capsuleDirectoryMatrix ? ui.SelectedCapsuleEntry?.Id == capsuleEntry.Id :
                        ui.SelectedCapsuleEntry == null), "return restores the actual Capsule list with its expected selection");
                NeedCapsule(Get<ScenarioRuntimeDriver>(host, "scenarioDriver") == null && capsuleObserved.PresentationStopped,
                    "return releases the driver and actual presentation");
                NeedCapsule(!Get<bool>(host, "eventGalleryReplay"), "Capsule never borrows Memory replay initialization");
                if (capsuleGate != null)
                {
                    capsuleGate.TrySetResult(true); capsuleGate = null;
                    typeof(LovePlusDemoBootstrap).GetField("capsuleEditorPreparation", Private).SetValue(host, null);
                    stage = 3; nextAdvance = EditorApplication.timeSinceStartup + .3; return;
                }
                CompleteCapsuleCase(); return;
            }
            if (stage == 3)
            {
                if (EditorApplication.timeSinceStartup < nextAdvance) return;
                NeedCapsule(Get<LovePlusCapsulePlaybackSession>(host, "capsulePlayback") == null && ui.IsVisible &&
                    Get<ScenarioRuntimeDriver>(host, "scenarioDriver") == null, "late preparation completion cannot revive the old owner");
                CompleteCapsuleCase(); return;
            }
            if (stage == 5)
            {
                if (owner == null && ui.IsVisible) stage = 2;
                return;
            }
            if (owner == null)
                throw new InvalidOperationException("Capsule failed before its representative route completed: " + Get<string>(host, "capsuleFailure"));
            if (capsuleLegacyControls && capsuleGate != null)
            {
                VerifyGalleryOpeningCover(opaque: true);
                if (owner.Context == null) return;
                NeedCapsule(owner.Runtime == null &&
                    Get<LovePlusStartupSequenceController>(host, "startupSequence").Phase == LovePlusStartupPhase.Hidden,
                    "slow preparation stays behind one opaque white cover without the delayed loading page");
                if (nextAdvance == 0)
                {
                    nextAdvance = EditorApplication.timeSinceStartup + .65;
                    return;
                }
                if (EditorApplication.timeSinceStartup < nextAdvance) return;
                LovePlusScenarioCapture.Capture(host, output, "capsule-opening-white", 608, 1344);
                capsuleGate.SetResult(true);
                capsuleGate = null;
                typeof(LovePlusDemoBootstrap).GetField("capsuleEditorPreparation", Private).SetValue(host, null);
                return;
            }
            if (!capsuleDirectoryMatrix && (capsuleCase == 2 || capsuleCase == 3 || capsuleCase == 6))
            {
                if (capsuleGate == null || owner.Context == null) return;
                NeedCapsule(owner.Runtime == null, "preparation gate holds before any runtime starts");
                if (!ReferenceEquals(capsuleObserved, owner))
                { capsuleObserved = owner; nextAdvance = EditorApplication.timeSinceStartup + 1; return; }
                if (EditorApplication.timeSinceStartup < nextAdvance) return;
                CaptureCapsule("loading-held");
                if (capsuleCase == 2) StopCapsuleForSmokeTest();
                else { capsuleGate.TrySetException(new IOException("explicit Capsule preparation failure")); stage = 5; }
                return;
            }
            if (GalleryOpeningCoverActive) return;
            var concertChoice = Get<RectTransform>(host, "capsuleConcertChoiceRoot");
            if (concertChoice != null)
            {
                if (!concertChoice.gameObject.activeSelf) return;
                var buttons = concertChoice.GetComponentsInChildren<Button>()
                    .Where(button => button.name.StartsWith("Concert Band ", StringComparison.Ordinal)).ToArray();
                NeedCapsule(capsuleEntry.Id == "capsule:1:39" && buttons.Length == 5 &&
                    buttons.All(button => button.IsInteractable()) && owner.Runtime == null,
                    "unknown concert Band offers four names and a return before starting the script");
                CaptureCapsule("concert-band-choice");
                buttons.Single(button => button.name == "Concert Band 0").onClick.Invoke();
                return;
            }
            var driver = Get<ScenarioRuntimeDriver>(host, "scenarioDriver");
            if (driver?.Runtime == null) return;
            var runtime = driver.Runtime;
            NeedCapsule(runtime.Status != ScenarioRuntimeStatus.Faulted, "actual VM fault: " + runtime.Error);
            if (capsuleLegacyControls)
            {
                var button = Get<Button>(host, "eventGallerySkipButton");
                NeedCapsule(Get<Button>(host, "capsuleExitButton") == null, "playback has no separate exit button");
                var screen = Get<UnityScenarioScreenSink>(host, "screenPresentation");
                if (button.IsActive() && !screen.IsFading && screen.OverlayAlpha == 0f &&
                    !Get<LovePlusStartupSequenceController>(host, "startupSequence").IsLoading)
                {
                    var name = new LovePlusJsonSaveStore(Path.Combine(output, "saves")).LoadCapsuleAssociatedSlot(1).Profile;
                    var textProfile = Get<LovePlusDialogueTextResolver>(host, "dialogueTextResolver");
                    NeedCapsule(name != null && textProfile.Resolve("○○○○○○○○").Text == name.FamilyName,
                        "Capsule uses the remembered slot name for recorded and preview entries");
                    PressGallerySkip(true);
                }
                return;
            }
            if (capsuleObserved == null)
            {
                capsuleObserved = owner;
                NeedCapsule(runtime == owner.Runtime && runtime.LoverScriptProcess == owner.Process && owner.Process.Replay == 2 &&
                    owner.Process.ContextClockMode == 0 && owner.Process.LaunchResourceSelector == 2,
                    "driver borrows actual replay2/raw-clock0/selector2 Process");
                var camera = LovePlusCameraPresentationCommands.Read(runtime);
                NeedCapsule(camera?.ProcessPresent == true && ReferenceEquals(camera.ProcessOwner, owner.Process),
                    "camera commands are bound to the active private Capsule Process");
                NeedCapsule(runtime.CurrentScenarioObject.index == capsuleEntry.ObjectIndex,
                    "actual VM executes the original catalog object rather than the visible list position");
                Call("ShowEventGallery");
                NeedCapsule(Get<LovePlusCapsulePlaybackSession>(host, "capsulePlayback") == owner && !ui.IsVisible &&
                    ReferenceEquals(Get<ScenarioRuntimeDriver>(host, "scenarioDriver"), driver),
                    "reentrant old Gallery request cannot replace the live child or its directory");
                NeedCapsule(runtime.GameState == owner.Context.State &&
                    runtime.GameState != Get<LovePlusPersistentSession>(host, "persistentSession").ScenarioState,
                    "real rendering commands use the private root");
                var associated = Get<LovePlusCapsuleAssociatedSave>(host, "capsuleAssociated");
                var profileText = Get<LovePlusDialogueTextResolver>(host, "dialogueTextResolver");
                var text = LovePlusFriendMailTextCatalog.LoadFromResources();
                var family = associated.HasSave ? associated.Profile.FamilyName : text.Resolve(0x718a, 2);
                var given = associated.HasSave ? associated.Profile.GivenName : text.Resolve(0x718a, 3);
                NeedCapsule(profileText.PlayerDisplayName == (family == given ? given : family + " " + given) &&
                    associated.HasSave != capsuleEmptyAssociation, "presentation uses the actual associated/known-empty Profile, not the live player's names");
                NeedCapsule(runtime.ScriptInputClock.HasValue && runtime.ScriptInputClock.Value.Hour == 12,
                    "actual private process has the captured noon clock");
                runtime.ExecutionCompleted += (_, __) =>
                {
                    completed = true;
                    stage = !capsuleDirectoryMatrix && capsuleCase == 4 ? 4 : 2;
                };
                runtime.NativeCommandExecuted += (command, result) => { if (command.Operation.function_id == 764) capsuleBandWrites++; };
                var history = new LovePlusJsonSaveStore(Path.Combine(output, "saves")).LoadCapsuleHistory();
                if (capsuleUnusedHistory)
                {
                    var inputs = Get<LovePlusCapsulePlaybackInputs.Result>(host, "capsuleInputs");
                    NeedCapsule(!history.TryReadClock(capsuleGirl, 0, out _) && !inputs.UsesHistoryClock,
                        "known-unused history uses RTC, never the retained historical raw value");
                    var fallback = capsuleEmptyAssociation || capsuleOtherProfile;
                    NeedCapsule(inputs.Source == (fallback ? LovePlusCapsulePlaybackInputs.AppearanceSource.ConstructedDefault :
                        LovePlusCapsulePlaybackInputs.AppearanceSource.AssociatedFashion), "formal host selects the actual associated/default fallback");
                    if (fallback)
                    {
                        var expected = LovePlusCapsuleHistory.CreateNativeDefaultAppearance(capsuleGirl);
                        Array.Fill(expected.Items, -1);
                        NeedCapsule(inputs.CaptureAppearance().ToNativeDescriptor().SequenceEqual(expected.ToNativeDescriptor()),
                            "default fallback retains the original descriptor rather than borrowing live Fashion");
                    }
                    NeedCapsule(runtime.ScriptInputClock.Value.Date == inputs.Clock.Date && inputs.Clock.Hour == 12,
                        "formal unused route binds the frozen RTC noon clock");
                }
                else
                {
                    NeedCapsule(history.TryReadClock(capsuleEntry.Girl, capsuleEntry.Index, out var historical), "real entry has recorded clock");
                    var originalClock = LovePlusCapsuleHistory.DecodeClock(historical);
                    NeedCapsule(runtime.ScriptInputClock.Value.Date == originalClock.Date &&
                        runtime.ScriptInputClock.Value.Minute == originalClock.Minute && runtime.ScriptInputClock.Value.Second == originalClock.Second,
                        "actual VM uses historical date and sub-hour fields, independent of current RTC");
                }
                if (!capsuleDirectoryMatrix && capsuleCase == 4)
                {
                    var bandPath = Path.Combine(output, "saves/common-band-settings.json");
                    File.Move(bandPath, bandPath + ".fixture-hold"); Directory.CreateDirectory(bandPath);
                }
            }
            var staffRoll = Get<LovePlusCapsuleStaffRoll>(host, "capsuleStaffRoll");
            var staffMode = staffRoll == null ? -1 : staffRoll.VisibleModeForCapture();
            if (staffMode >= 0 && (capsuleStaffModes & (1 << staffMode)) == 0)
            {
                capsuleStaffModes |= 1 << staffMode;
                CaptureCapsule("staff-mode-" + staffMode);
            }
            if (ObserveCapsuleStaffProbe(staffMode)) return;
            ObserveCapsuleNightStreet();
            SampleNameVoiceProbe();
            var lineGeneration = Get<int>(host, "scenarioDialoguePresentationGeneration");
            var line = Get<Text>(host, "dialogueLineText");
            if (lineGeneration != capsuleLastLine && line.gameObject.activeInHierarchy && !string.IsNullOrWhiteSpace(line.text))
            {
                capsuleLastLine = lineGeneration; capsuleVisibleLines++;
                if (capsuleVisibleLines == 1) CaptureCapsule("actual-dialogue");
                if (!capsuleDirectoryMatrix && (capsuleCase == 1 || capsuleCase == 5) && capsuleVisibleLines >= 2)
                {
                    var oldTicket = runtime.PendingTicket;
                    StopCapsuleForSmokeTest();
                    if (!capsuleUseGamepadStart && oldTicket != null && runtime.Status == ScenarioRuntimeStatus.Suspended) runtime.Resume(oldTicket);
                    return;
                }
            }
            if (EditorApplication.timeSinceStartup < nextAdvance) return;
            nextAdvance = EditorApplication.timeSinceStartup + .10;
            if (runtime.PendingTicket?.Kind == ScenarioTicketKind.Dialogue) Call("OnScenarioAdvance");
            else if (runtime.PendingTicket?.Kind == ScenarioTicketKind.Choice)
            {
                if (capsuleDirectoryMatrix) ChooseCapsuleDirectoryBranch();
                else
                {
                    var choice = Get<Canvas>(host, "canvas").GetComponentsInChildren<Button>().Single(button => button.name == "Scenario Choice 1" &&
                        button.IsActive() && button.IsInteractable());
                    choice.onClick.Invoke();
                }
            }
        }

        private static void StopCapsuleForSmokeTest()
        {
            if (!capsuleUseGamepadStart)
            {
                var retry = Get<Button>(host, "capsuleExitButton");
                if (retry != null) retry.onClick.Invoke();
                else Call("FinishCapsulePlayback", LovePlusCapsulePlaybackSession.ExitKind.StartStop, null, true);
                stage = 2;
                return;
            }

            capsuleGamepad = InputSystem.AddDevice<AndroidGamepadWithDpadButtons>();
            InputSystem.QueueStateEvent(capsuleGamepad, new AndroidGameControllerState().WithButton(AndroidKeyCode.ButtonStart));
            capsuleStartDeadline = EditorApplication.timeSinceStartup + 5;
            stage = CapsuleStartWaitStage;
        }

        private static void BeginCapsuleCase()
        {
            var store = new LovePlusJsonSaveStore(Path.Combine(output, "saves"));
            var catalog = LovePlusCapsuleGalleryCatalog.LoadResource();
            capsuleEntry = capsuleDirectoryMatrix ? PrepareCapsuleDirectoryEntry(catalog, store) :
                catalog.RequireEntry($"capsule:{capsuleGirl}:{(capsuleLegacyControls && capsuleCase == 0 ? 2 : capsuleCase >= 4 ? 11 : 0)}");
            gallerySkipCovered = gallerySkipBackdropRevealed = gallerySkipListSliding = false;
            if (capsuleLegacyControls)
            {
                Get<LovePlusGameSettingsState>(host, "gameSettings").DebugUnlockAllGallery = true;
                var progress = store.LoadCapsuleProgress(catalog);
                NeedCapsule((progress.TryReadUnlocked(capsuleEntry, out var unlocked) && unlocked) == (capsuleCase == 0),
                    "legacy backup covers a recorded unlock and a preview-only row");
            }
            if (!capsuleDirectoryMatrix && capsuleCase >= 4)
            {
                var history = store.LoadCapsuleHistory();
                NeedCapsule(history.TryReadAppearance(1, 0, out var look) && history.TryReadClock(1, 0, out _), "source Home history exists");
                history.TryReadClock(1, 0, out var clock); history.TryWriteAppearance(1, 11, look);
                history.TryWriteClock(1, 11, clock); store.SaveCapsuleHistory(history);
                var progress = store.LoadCapsuleProgress(catalog); progress.ObserveHistoryWrite(capsuleEntry.UnlockHistoryId);
                store.SaveCapsuleProgress(catalog, progress.Capture());
                store.SaveCapsuleBandSettings(new LovePlusSharedBandSettingsSnapshot { band = 3 });
            }
            capsuleObserved = null; completed = false; capsuleVisibleLines = capsuleBandWrites = capsuleStaffModes = 0;
            capsuleNightStreetChecked = false;
            BeginNameVoiceProbe();
            capsuleLastLine = Get<int>(host, "scenarioDialoguePresentationGeneration"); nextAdvance = 0;
            if (capsuleLegacyControls && capsuleCase == 0)
            {
                var gate = capsuleGate = new TaskCompletionSource<bool>();
                typeof(LovePlusDemoBootstrap).GetField("capsuleEditorPreparation", Private).SetValue(host,
                    (Func<Task, Task>)(motions => Task.WhenAll(motions, gate.Task)));
            }
            if (!capsuleDirectoryMatrix && (capsuleCase == 2 || capsuleCase == 3 || capsuleCase == 6))
            {
                capsuleGate = new TaskCompletionSource<bool>();
                typeof(LovePlusDemoBootstrap).GetField("capsuleEditorPreparation", Private).SetValue(host,
                    (Func<Task, Task>)(_ => capsuleGate.Task));
            }
            Call("DispatchTitleSelection", new LovePlusTitleDispatch(2, 0x16, false));
            stage = GalleryOpenStage;
        }

        private static void BeginCapsuleListSelection(LovePlusEventGalleryUi ui)
        {
            var index = Array.FindIndex(ui.DisplayedCapsuleEntries.ToArray(), row => row.Id == capsuleEntry.Id);
            NeedCapsule(index >= 0, "actual Title entry displays the captured unlocked original index");
            if (capsulePartialProgress)
                NeedCapsule(ui.CapsuleDirectoryAvailable && !ui.CapsuleDirectoryComplete && ui.DisplayedCapsuleEntries.Count == 24,
                    "test access displays the playable rows without marking the partial history complete");
            if (capsuleDirectoryMatrix) { BeginCapsuleDirectorySelection(ui, index); return; }
            ConfirmCapsuleCaseSelection(ui, index);
        }

        private static void ConfirmCapsuleCaseSelection(LovePlusEventGalleryUi ui, int index)
        {
            Click(ui, "Gallery Entry " + index);
            CaptureCapsule("selected");
            Click(ui, "Gallery OK");
            NeedCapsule(ui.IsVisible &&
                Get<LovePlusCapsulePlaybackSession>(host, "capsulePlayback") == null,
                "Capsule confirms before creating the playback owner");
            VerifyGalleryOpeningCover(opaque: false);
            stage = ListConfirmStage;
        }

        private static void VerifyCapsulePlaybackStarted(LovePlusEventGalleryUi ui)
        {
            var store = new LovePlusJsonSaveStore(Path.Combine(output, "saves"));
            var catalog = LovePlusCapsuleGalleryCatalog.LoadResource();
            NeedCapsule(Get<LovePlusCapsulePlaybackSession>(host, "capsulePlayback") != null && !ui.IsVisible,
                "actual confirmation hands off to the formal private child");
            if (!capsuleLegacyControls || capsuleCase == 0)
                NeedCapsule(store.LoadCapsuleProgress(catalog).TryReadNew(catalog.RequireEntry(capsuleEntry.Id), out var fresh) && !fresh,
                    "actual on-disk confirmation occurs before loading");
            stage = 1;
            // This entry waits through both original Staff Roll clocks.
            deadline = EditorApplication.timeSinceStartup + (capsuleEntry.Index == (capsuleGirl == 0 ? 35 : 39) ? 600 : 240);
        }

        private static void CompleteCapsuleCase()
        {
            if (capsuleEntry.Id == "capsule:2:30")
                NeedCapsule(capsuleNightStreetChecked, "the night street reaches the verified camera 167 shot");
            if (capsuleStaffProbeMode >= 0) NeedCapsule(!completed && capsuleStaffProbeStopped && capsuleStaffProbeVisible, "actual staff pointer stop and visible pixels");
            else if (capsuleDirectoryMatrix || capsuleCase == 0 || capsuleCase == 4) NeedCapsule(completed && capsuleVisibleLines > 0, "representative original root reaches real END with visible dialogue");
            if (capsuleStaffProbeMode < 0 && capsuleEntry.Index == (capsuleGirl == 0 ? 35 : 39))
                NeedCapsule(capsuleStaffModes == 3, "both original staff roll modes reached visible text");
            if (capsuleDirectoryMatrix ? capsuleObserved.RequiresBandExit : capsuleCase >= 4)
            {
                var band = new LovePlusJsonSaveStore(Path.Combine(output, "saves")).LoadSharedBandSettings();
                NeedCapsule(band.band == capsuleObserved.Context.State.SharedBandSettings.Capture().band,
                    "retried common disk contains the actual completed private Band");
                //The actual first k116:11 option calls764(2), not0. Use a
                //distinct initial3 to verify the real script write and retry.
                if (!capsuleDirectoryMatrix && capsuleCase == 4) NeedCapsule(capsuleBandWrites > 0 && band.band == 2,
                    "real original764 selection changes the restored Band before the frozen exit save");
            }
            CaptureCapsule("returned"); CheckSaveUnchanged();
            VerifyNameVoiceRetired();
            if (capsulePartialProgress)
            {
                var store = new LovePlusJsonSaveStore(Path.Combine(output, "saves"));
                NeedCapsule(JsonConvert.SerializeObject(store.LoadCapsuleProgress(LovePlusCapsuleGalleryCatalog.LoadResource()).Capture()) == capsulePartialExpected,
                    "real partial route writes only the confirmed NEW bit and preserves every other missing/padding field");
            }
            Results.Add(new { girl = capsuleGirl, capsuleCase, capsuleEntry.Id, completed, capsuleVisibleLines, capsuleStaffModes, capsuleStaffProbeMode, capsuleBandWrites, capsuleEmptyAssociation, capsulePartialProgress, capsuleUnusedHistory, capsuleOtherProfile, capsuleUseGamepadStart, capsuleDirectoryMatrix, directoryChoices = capsuleDirectoryChoices?.ToArray(), directoryBranch = capsuleDirectoryBranch, directoryPath = capsuleDirectoryPath?.ToArray(),
                playerFilesUnchanged = PlayerFiles() == capsuleFilesBefore, capsuleChecks, capsulePngs, names = NameVoiceReceipt() });
            if (capsuleDirectoryMatrix)
            {
                WriteCapsuleDirectoryProgress();
                if (NextCapsuleDirectoryBranch()) { stage = 0; return; }
            }
            if (++capsuleCase == (capsuleDirectoryMatrix ? capsuleDirectoryEnd : capsuleGirl == 1 && !capsulePartialProgress && !capsuleUnusedHistory ? 7 : 4)) { Finish(); return; }
            stage = 0;
        }

        private static void ObserveCapsuleNightStreet()
        {
            if (capsuleNightStreetChecked || capsuleEntry.Id != "capsule:2:30") return;
            var background = Get<LovePlusDynamicBackgroundPresentationController>(host, "dynamicBackgroundPresentation");
            var camera = Get<LovePlusCameraPresentationController>(host, "cameraPresentation");
            var screen = Get<UnityScenarioScreenSink>(host, "screenPresentation");
            if (!background.IsReady || background.CurrentScene.BackgroundId != LovePlusDynamicBackgroundResolver.MovingStreetBackgroundId ||
                background.CurrentScene.ContextMask != 0x48u ||
                camera.CurrentSelector != 167 || Get<Coroutine>(camera, "transition") != null ||
                screen.IsFading || screen.OverlayAlpha != 0f)
                return;

            const string before = "night-street-original-camera";
            const string after = "night-street-portable-camera";
            var framing = Get<Func<bool>>(camera, "streetFramingRequired");
            var subject = Get<Func<Vector3?>>(camera, "streetFramingSubject");
            NeedCapsule(framing?.Invoke() == true, "night street framing is active in the production scene");
            var head = subject?.Invoke();
            NeedCapsule(head.HasValue, "the rendered character has a head position");
            var originalHeadX = 0f;
            var reframedHeadX = 0f;
            try
            {
                camera.ConfigureStreetFraming(null, null);
                LovePlusScenarioCapture.Capture(host, output, before, 608, 1344,
                    world => originalHeadX = world.WorldToViewportPoint(head.Value).x);
            }
            finally { camera.ConfigureStreetFraming(framing, subject); }
            LovePlusScenarioCapture.Capture(host, output, after, 608, 1344,
                world => reframedHeadX = world.WorldToViewportPoint(head.Value).x);
            NeedCapsule(Mathf.Abs(originalHeadX - reframedHeadX) < .015f,
                $"the reframe keeps the character in place ({originalHeadX} -> {reframedHeadX})");
            var image = new Texture2D(2, 2);
            try
            {
                int VisibleSky(string name)
                {
                    NeedCapsule(image.LoadImage(File.ReadAllBytes(Path.Combine(output, name + ".png"))), "night street capture loads");
                    return image.GetPixels(400, 1080, 150, 100).Count(pixel => Mathf.Max(pixel.r, pixel.g, pixel.b) > .045f);
                }
                var originalPixels = VisibleSky(before);
                var coveredPixels = VisibleSky(after);
                NeedCapsule(originalPixels < 1500 && coveredPixels > 13500,
                    $"camera framing restores the missing night sky ({originalPixels} -> {coveredPixels} visible pixels)");
                Debug.Log($"LOVEPLUS_CAPSULE_NIGHT_STREET_OK: {originalPixels} -> {coveredPixels} visible pixels");
            }
            finally { UnityEngine.Object.DestroyImmediate(image); }
            capsuleNightStreetChecked = true;
        }

        private static string PlayerFiles() => string.Join("\n", Directory.GetFiles(Path.Combine(output, "saves"), "save*")
            .Where(p => Path.GetFileName(p) != "save-select-cache.json")
            .OrderBy(p => p).Select(p => Path.GetFileName(p) + ":" + Convert.ToBase64String(File.ReadAllBytes(p))));

        private static void CaptureCapsule(string name)
        {
            LovePlusScenarioCapture.Capture(host, output, $"capsule-{capsuleGirl}-{capsuleCase}" + (capsuleDirectoryMatrix ? $"-b{capsuleDirectoryBranch}" : "") + $"-{name}", 720, 1280, verify: () =>
            {
                var button = Get<Button>(host, "capsuleExitButton");
                if (button == null) return;
                NeedCapsule(button.IsActive() && button.IsInteractable(), "formal stop/retry control is active");
                var rect = (RectTransform)button.transform;
                var points = new Vector3[4]; rect.GetWorldCorners(points);
                var canvas = Get<Canvas>(host, "canvas");
                var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
                NeedCapsule(points.All(p => { var pixel = RectTransformUtility.WorldToScreenPoint(camera, p);
                    return pixel.x >= 0 && pixel.x <= 720 && pixel.y >= 0 && pixel.y <= 1280; }),
                    "formal stop/retry control fits the capture viewport");
                var pointer = new PointerEventData(EventSystem.current)
                { position = RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(rect.rect.center)) };
                var hits = new List<RaycastResult>(); EventSystem.current.RaycastAll(pointer, hits);
                NeedCapsule(hits.Count > 0 && hits[0].gameObject.GetComponentInParent<Button>() == button,
                    "formal stop/retry control receives the pointer above the real loading blocker");
            });
            capsulePngs++;
        }

        private static void NeedCapsule(bool value, string message)
        { capsuleChecks++; if (!value) throw new InvalidOperationException("Capsule playback: " + message); }
    }
}
