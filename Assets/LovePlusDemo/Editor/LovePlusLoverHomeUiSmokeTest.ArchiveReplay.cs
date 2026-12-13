using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using LovePlus.Scenario;
using LovePlus.Scenario.Editor;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static bool testArchiveReplay, archiveReplayEnvironmentActive;
        private static bool ordinaryArchiveReplay;
        private static bool archiveExpectMissingMap, archiveMissingMapObserved;
        private static string archiveReplaySource, archiveReplaySourceSha, archiveReplayCopy, archiveReplayCopySha, archiveReplayBaseline;
        private static string archiveReplayCompany, archiveReplayProduct, archiveReplayQaProduct;
        private static string archiveReplaySettingsSha, archiveReplaySettingsRestoredSha;
        private static byte[] archiveReplaySettingsBytes;
        private static bool archiveReplayPreviousUiHd, archiveReplayCancelled, archiveReplayFinished, archiveReplayReloaded;
        private static int archiveReplayGirl, archiveReplayPhase, archiveReplayLines, archiveReplayRecorded, archiveReplaySourceChecks;
        private static int archiveReplaySourceMessages, archiveReplayNameChecks;
        private static int archiveReplayPaginationChecks;
        private static int archiveReplayBoundaryCount, archiveReplayDifferenceCount;
        private static string archiveReplayFirstChangedBoundary;
        private static ushort archiveReplaySummaryId;
        private static DateTime archiveReplayDate;
        private static double archiveReplayReadyAt, archiveReplayNextInput;
        private static LovePlusLoverDateReplaySession archiveReplayCancelledSession, archiveReplayPlaying;
        private static Button.ButtonClickedEvent archiveReplayRetiredExit;
        private static Action archiveReplayRetiredAdvance;
        private static ScenarioRuntime archiveReplayRetiredRuntime;
        private static bool archiveReplayStaleExitChecked, archiveReplayStaleAdvanceChecked;
        private static string archiveReplayExpectedGiftName;
        private static bool archiveReplayGiftNameShown;
        private static readonly List<uint> archiveReplayStages = new List<uint>();
        private static readonly HashSet<string> archiveReplayFrames = new HashSet<string>();
        private static string ArchiveReplayScope => ordinaryArchiveReplay ? OrdinaryArchiveReplayScope : archiveReplayHomeEntry ?
            "Actual Daily Date capture made after an explicit post-guide Home fixture, then independently loaded through normal Home/calendar/day/Diary badge pointer navigation; empty day, back navigation, Date cancel/re-entry/natural return and disk reload. Original/HD at720x1280/1592. Normal Home initialization/save is recorded separately before the read-only replay baseline. No from-zero relationship/guide claim, fabricated summary/result, player save or Android use." :
            "Unchanged actual Daily Date journey save copied into an isolated QA slot; direct loaded Diary page, real badge/summary/cancel/reopen/return pointer clicks and original Dialogue tickets until natural replay completion. Three girls are selected by caller; original/HD master setting and720x1280/1592 captures. No InitializeLoverHome, summary/result injection, natural Profile/Home entry or Android claim.";
        private static object ArchiveReplayReport => new
        {
            enabled = testArchiveReplay, ordinary = OrdinaryArchiveReplayReport, advancedObento = AdvancedArchiveReplayReport, itemSpriteOutput = ItemSpriteOutputReport, archiveReplaySource, archiveReplaySourceSha, archiveReplayGirl,
            archiveReplaySummaryId, archiveReplayDate, archiveReplayCancelled, archiveReplayFinished,
            archiveExpectMissingMap, archiveMissingMapObserved,
            archiveReplayReloaded, archiveReplayLines, archiveReplayRecorded, archiveReplayStages, archiveReplayStaleExitChecked, archiveReplayStaleAdvanceChecked,
            archiveReplayFrames,
            archiveReplaySourceChecks, archiveReplaySourceMessages, archiveReplayNameChecks, archiveReplaySettingsSha,
            archiveReplayBoundaryCount, archiveReplayDifferenceCount, archiveReplayFirstChangedBoundary,
            archiveReplayPaginationChecks,
            archiveReplayExpectedGiftName, archiveReplayGiftNameShown,
            archiveReplaySettingsRestoredSha, qaCompany = "LovePlusQA", qaProduct = archiveReplayQaProduct,
            archiveReplayHomeEntry, archiveReplayNavigationPhase, archiveReplayNavigationComplete,
            sourceUnchanged = testArchiveReplay && File.Exists(archiveReplaySource) &&
                ArchiveReplayHash(File.ReadAllBytes(archiveReplaySource)) == archiveReplaySourceSha,
            projectSettingsRestored = archiveReplaySettingsSha == archiveReplaySettingsRestoredSha,
            scope = ArchiveReplayScope
        };

        //Graphics run: omit -quit/-nographics. Root owns the background-only
        //Unity launch. Source must come from RunDailyFromCommandLine's actual
        //Date return/publication, never from a manufactured summary fixture.
        public static void RunArchiveReplayFromCommandLine() => RunArchiveReplay(false);
        public static void RunArchiveReplayHomeFromCommandLine() => RunArchiveReplay(true);
        public static void RunOrdinaryArchiveReplayFromCommandLine() => RunArchiveReplay(false, true);
        public static void RunOrdinaryArchiveReplayHomeFromCommandLine() => RunArchiveReplay(true, true);

        private static void RunArchiveReplay(bool homeEntry, bool ordinary = false)
        {
            ordinaryArchiveReplay = ordinary;
            archiveExpectMissingMap = Environment.GetEnvironmentVariable("LOVEPLUS_ARCHIVE_REPLAY_EXPECT_MISSING_MAP") == "1";
            archiveMissingMapObserved = false;
            ResetItemSpriteOutputChecks();
            archiveReplayHomeEntry = homeEntry;
            archiveReplayNavigationPhase = 0;
            archiveReplayNavigationComplete = false;
            archiveReplayGirl = int.TryParse(Environment.GetEnvironmentVariable("LOVEPLUS_ARCHIVE_REPLAY_UI_GIRL"), out var girl) ? girl : 0;
            Require(archiveReplayGirl >= 0 && archiveReplayGirl < 3, "Invalid archive replay girl.");
            archiveReplaySource = Environment.GetEnvironmentVariable("LOVEPLUS_ARCHIVE_REPLAY_UI_SOURCE_SAVE");
            if (string.IsNullOrEmpty(archiveReplaySource)) archiveReplaySource = ordinary
                ? "build/lover-home-ui/" + new[] { "20261031-112726", "20261031-112759", "20261031-112833" }[archiveReplayGirl] + "/saves/save01.json"
                : "build/lvr04-replay-host-20261030/daily-" + archiveReplayGirl + "/daily-replay.json";
            archiveReplaySource = Path.GetFullPath(archiveReplaySource);
            Require(File.Exists(archiveReplaySource), "The actual Daily replay save is not ready: " + archiveReplaySource);
            var bytes = File.ReadAllBytes(archiveReplaySource);
            var source = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(System.Text.Encoding.UTF8.GetString(bytes)));
            Require(source.Progression.LoverMode.IsActive && source.Progression.LoverMode.GirlId == archiveReplayGirl,
                "Actual Daily source does not match the selected girl.");
            Require(!source.Progression.FriendMode.IsActive,
                "Regenerate the actual Daily source with its complete post-confession fixture; Friend mode is still active.");
            if (homeEntry) Require(source.StoryMode.Phase == LovePlusStoryModePhase.LoverHome &&
                source.StoryMode.LoverCurrentDay?.HasClockOwner == true,
                "Home navigation requires the actual Date source generated with LOVEPLUS_DATE_REPLAY_HOME_SOURCE=1.");
            var day = source.StoryMode.LoverDiary?.Current;
            Require(day != null && day.TryGetArchiveOwners(out _, out _, out _), "Actual Daily source has no complete day archive.");
            Require(day.TryGetArchiveOwners(out var summaries, out _, out var indices), "Actual Daily summary owner is unavailable.");
            var playable = indices.Where(index => (ordinary ? summaries.Get(index).subtype != 1 : summaries.Get(index).subtype == 1) &&
                summaries.Get(index).flags.HasValue && (summaries.Get(index).flags.Value & 0x02000001u) == 0x02000000u).ToArray();
            Require(ordinary ? playable.Length > 0 : playable.Length == 1, "Expected an actual completed event from its production journey.");
            archiveReplayDate = day.Date; archiveReplaySummaryId = playable[0];
            if (ordinary && ushort.TryParse(Environment.GetEnvironmentVariable("LOVEPLUS_ORDINARY_REPLAY_UI_SUMMARY"), out var summary))
            {
                Require(playable.Contains(summary), "Requested ordinary summary is not completed in the actual source.");
                archiveReplaySummaryId = summary;
            }
            if (ordinary) PrepareOrdinaryArchiveReplay(day, archiveReplaySummaryId);
            ResetAdvancedArchiveReplay(source.ScenarioState);
            archiveReplaySourceSha = ArchiveReplayHash(bytes);
            archiveReplayCopySha = archiveReplaySourceSha;
            archiveReplayBaseline = archiveReplayCopy = null;
            archiveReplayCancelled = archiveReplayFinished = archiveReplayReloaded = false;
            archiveReplayRetiredExit = null;
            archiveReplayRetiredAdvance = null;
            archiveReplayRetiredRuntime = null;
            archiveReplayStaleExitChecked = archiveReplayStaleAdvanceChecked = false;
            archiveReplayGiftNameShown = false;
            archiveReplayExpectedGiftName = int.TryParse(
                Environment.GetEnvironmentVariable("LOVEPLUS_ARCHIVE_REPLAY_EXPECTED_GIFT_ID"), out var giftId)
                ? LovePlusFriendMailTextCatalog.LoadFromResources().Resolve(0x0404, giftId) : null;
            archiveReplayPhase = archiveReplayLines = archiveReplayRecorded = archiveReplaySourceChecks = archiveReplaySourceMessages = 0;
            archiveReplayReadyAt = archiveReplayNextInput = 0;
            archiveReplayNameChecks = 0;
            archiveReplayPaginationChecks = 0;
            archiveReplayBoundaryCount = archiveReplayDifferenceCount = 0; archiveReplayFirstChangedBoundary = null;
            archiveReplayStages.Clear(); archiveReplayPlaying = archiveReplayCancelledSession = null;
            archiveReplayFrames.Clear();
            archiveReplaySettingsRestoredSha = null;
            archiveReplaySettingsBytes = File.ReadAllBytes("ProjectSettings/ProjectSettings.asset");
            archiveReplaySettingsSha = ArchiveReplayHash(archiveReplaySettingsBytes);
            archiveReplayCompany = PlayerSettings.companyName; archiveReplayProduct = PlayerSettings.productName;
            archiveReplayPreviousUiHd = LovePlusHighDefinitionUi.Enabled;
            archiveReplayQaProduct = "ArchiveReplay-" + archiveReplayGirl + "-" + Guid.NewGuid().ToString("N");
            archiveReplayEnvironmentActive = true;
            try
            {
                PlayerSettings.companyName = "LovePlusQA";
                PlayerSettings.productName = archiveReplayQaProduct;
                Application.logMessageReceived += OnArchiveReplayLog;
                Run(false, archiveReplay: true);
            }
            catch
            {
                RestoreArchiveReplayEnvironment();
                throw;
            }
        }

        private static void InitializeArchiveReplaySource(LovePlusPersistentSession live)
        {
            var bytes = File.ReadAllBytes(archiveReplaySource);
            Require(ArchiveReplayHash(bytes) == archiveReplaySourceSha, "Actual Daily source changed before loading.");
            var saveRoot = Path.Combine(output, "saves"); Directory.CreateDirectory(saveRoot);
            archiveReplayCopy = Path.Combine(saveRoot, live.SlotName + ".json");
            Require(Path.GetFullPath(archiveReplayCopy) != archiveReplaySource, "QA save root overlaps its read-only source.");
            File.WriteAllBytes(archiveReplayCopy, bytes);
            Require(live.TryLoad(), "Actual Daily source did not load from its independent copy.");
            Require(live.StoryMode.LoverDiary.Current.Date == archiveReplayDate, "Loading replaced the actual Daily owner.");
            if (Environment.GetEnvironmentVariable("LOVEPLUS_ARCHIVE_REPLAY_RETAIN_NORMAL_BANK") == "1")
            {
                var owners = ArchiveReplayDayOwners(live);
                var clock = live.StoryMode.LoverCurrentDay.ObservedAt.Value;
                live.SelectSavedPlayMode(true, clock);
                live.SelectSavedPlayMode(false, clock);
                Require(live.Progression.LoverMode.NativeMode == 2 && live.Progression.LoverMode.IsActive &&
                    !live.Progression.IsRetrospectActive && ArchiveReplayDayOwners(live) == owners,
                    "Formal bank selection changed the actual recorded archive or failed to restore normal mode2.");
            }
            archiveReplayBaseline = ArchiveReplaySnapshot(live);
            File.WriteAllText(Path.Combine(output, "source-baseline-after-load.json"), archiveReplayBaseline);
            Call("RecreateStoryModeSession");
            CaptureArchiveReplayBoundary(live, "after-recreate-story");
            if (archiveReplayHomeEntry)
            {
                InitializeArchiveReplayHome(live);
                return;
            }
            //This actual Date fixture does not claim a complete Home Clock.
            //Opening Diary directly must not initialize or overwrite its day.
            Call("SetPrimaryPanelsInactive", false);
            CaptureArchiveReplayBoundary(live, "after-hide-panels");
            Call("ShowLoverDiary", archiveReplayDate);
            CaptureArchiveReplayBoundary(live, "after-show-diary");
            SetArchiveReplayHd(false);
            CaptureArchiveReplayBoundary(live, "after-hd-original");
            archiveReplayReadyAt = EditorApplication.timeSinceStartup + 1;
        }

        private static void TickArchiveReplay(LovePlusPersistentSession live)
        {
            ObserveAdvancedArchiveReplay(live);
            if (EditorApplication.timeSinceStartup < archiveReplayReadyAt) return;
            Require(ArchiveReplayHash(File.ReadAllBytes(archiveReplaySource)) == archiveReplaySourceSha,
                "Read-only Daily source was changed by graphics QA.");
            if (archiveReplayHomeEntry && archiveReplayPhase < 0)
            {
                TickArchiveReplayNavigation(live);
                return;
            }
            if (archiveExpectMissingMap && archiveMissingMapObserved)
            {
                AssertArchiveReplaySource(live);
                var page = ArchiveReplayCalendarPage("Lover Calendar");
                Require(Get<LovePlusLoverCalendarMonth>("loverCalendarMonth").SelectedDate == archiveReplayDate &&
                    Get<LovePlusLoverEventReplaySession>("loverArchiveEvent") == null,
                    "Incomplete historical source did not retire playback and restore the selected date.");
                var notice = page.GetComponent<LovePlusMyroomSaveDialog>();
                Require(notice != null && notice.IsVisible, "Unavailable old record has no common acknowledgement.");
                var label = Get<Canvas>("canvas").GetComponentsInChildren<Text>().Single(text => text.name == "Myroom Save Message");
                Require(label.text == "这段回放未能完成，原进度已保留。" && label.fontSize == 14 && !label.text.Contains("section3"),
                    "Internal exception leaked into the player dialog or changed its shared font.");
                Capture("legacy-missing-source-return");
                var confirm = Get<Canvas>("canvas").GetComponentsInChildren<Button>().Single(button => button.name == "Myroom Save Yes Button");
                if (!TryClick(confirm)) return;
                Require(!notice.IsVisible && live.CanSave && live.TryLoad(), "Unavailable playback trapped input or prevented reload.");
                AssertArchiveReplaySource(live);
                archiveReplayReloaded = true;
                Finish();
                return;
            }
            if (archiveReplayPhase == 0 || archiveReplayPhase == 4)
            {
                AssertArchiveReplaySource(live);
                var diary = ArchiveReplayDayDiary(archiveReplayDate);
                Require(Get<GameObject>("dialogueRoot")?.activeInHierarchy != true, "Completed/cancelled replay dialogue overlaps the Diary.");
                Capture(archiveReplayPhase == 0 ? "archive-diary-original" : "archive-diary-hd",
                    () => VerifyDiaryReplayButtonFits(archiveReplayDate));
                var badge = diary.GetComponentsInChildren<Button>().SingleOrDefault(value => value.name == "Recorded event " + archiveReplaySummaryId);
                Require(badge != null && badge.IsInteractable(), "The actual recorded summary has no clickable calendar badge.");
                if (!TryClick(badge)) return;
                if (ordinaryArchiveReplay) CaptureOrdinaryArchiveReplayEntry(live);
                archiveReplayPhase += 2; archiveReplayReadyAt = EditorApplication.timeSinceStartup + .5; return;
            }
            if (ordinaryArchiveReplay) { TickOrdinaryArchiveReplay(live); return; }
            var current = Get<LovePlusLoverDateReplaySession>("loverArchiveDate");
            if (archiveReplayPhase == 2)
            {
                Require(current != null, "Archive entry did not create its real replay session: " + Get<Text>("loverDiaryStatus")?.text);
                var vm = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
                Require(vm?.Status != ScenarioRuntimeStatus.Faulted, "Archive cancellation VM failed: " + vm?.Error);
                if (vm?.PendingTicket?.Kind != ScenarioTicketKind.Dialogue) return;
                Require(Get<GameObject>("loverCalendarRoot")?.activeInHierarchy != true,
                    "Diary replay list remains visible over the actual replay dialogue.");
                CaptureArchiveReplayScene("archive-before-cancel-original");
                var exit = Get<GameObject>("loverArchiveExit");
                Require(exit != null && exit.activeInHierarchy, "Actual archive exit is absent.");
                if (!TryCancelArchiveReplay(exit)) return;
                archiveReplayCancelledSession = current; archiveReplayCancelled = true;
                archiveReplayPhase = 3; archiveReplayReadyAt = EditorApplication.timeSinceStartup + .5; return;
            }
            if (archiveReplayPhase == 3)
            {
                Require(current == null && archiveReplayCancelled, "Cancel retained the old replay session.");
                AssertArchiveReplaySource(live);
                SetArchiveReplayHd(true);
                archiveReplayPhase = 4; archiveReplayReadyAt = EditorApplication.timeSinceStartup + 1; return;
            }
            if (archiveReplayPhase == 6)
            {
                if (archiveReplayPlaying == null)
                {
                    Require(current != null && !ReferenceEquals(current, archiveReplayCancelledSession), "Re-entry reused the cancelled session.");
                    archiveReplayPlaying = current;
                    current.RecordPrepared += record => archiveReplayRecorded++;
                }
                if (current == null)
                {
                    Require(archiveReplayPlaying.AtReturnBoundary && archiveReplayPlaying.CompletedStages >= 2,
                        "Replay left its scene before the original natural return.");
                    Require(archiveReplayStaleExitChecked && archiveReplayStaleAdvanceChecked,
                        "Date replay missed the retired exit or dialogue callback check on re-entry.");
                    Require(archiveReplayLines > 0 && archiveReplayRecorded > 0 && archiveReplayNameChecks > 0, "Natural replay did not consume actual dialogue and archived events.");
                    Require(archiveReplayExpectedGiftName == null || archiveReplayGiftNameShown,
                        "Date replay did not present the archived gift name in dialogue.");
                    Require(Get<UnityScenarioPresentationSink>("scenarioPresentation").SpecialVoiceResolver == null &&
                        Get<LovePlusLoverPlayerNameSession>("loverArchiveVoiceNames") == null, "Replay return retained its name owner.");
                    archiveReplayFinished = true; archiveReplayPhase = 7;
                    archiveReplayReadyAt = EditorApplication.timeSinceStartup + .5; return;
                }
                if (!archiveReplayStages.Contains(current.Date.Stage))
                {
                    archiveReplayStages.Add(current.Date.Stage);
                }
                var vm = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
                if (vm == null) return;
                VerifyRetiredArchiveExitIgnored();
                if (current.CurrentStage != null && ReferenceEquals(vm.GameState, current.State))
                {
                    NativeNameVoiceSmokeTest.VerifyBoundSceneNameOwner(Get<UnityScenarioPresentationSink>("scenarioPresentation"),
                        current.State, current.Progression.LoverMode, current.Data.ArchivedContext.ReplayProfile);
                    archiveReplayNameChecks++;
                }
                Require(vm.Status != ScenarioRuntimeStatus.Faulted, "Archive replay failed: " + vm.Error);
                if (EditorApplication.timeSinceStartup < archiveReplayNextInput) return;
                if (vm.PendingTicket?.Kind == ScenarioTicketKind.Dialogue)
                {
                    if (!archiveReplayGiftNameShown && archiveReplayExpectedGiftName != null &&
                        typeof(LovePlusDialoguePresenter).GetField("scenarioLineText",
                            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                            ?.GetValue(Get<LovePlusDialoguePresenter>("dialoguePresenter")) is string line &&
                        line.Contains(archiveReplayExpectedGiftName))
                    {
                        //Let the normal typewriter reach the resolved name before capturing it.
                        if (Get<Text>("dialogueLineText")?.text.Contains(archiveReplayExpectedGiftName) != true) return;
                        archiveReplayGiftNameShown = true;
                        CaptureArchiveReplayScene("archive-gift-name");
                    }
                    var frame = "archive-stage-" + current.Date.Stage + "-record-" + archiveReplayRecorded + "-hd";
                    if (!archiveReplayFrames.Contains(frame)) CaptureArchiveReplayScene(frame);
                    AdvanceArchiveReplayDialogue(vm); archiveReplayLines++;
                    archiveReplayNextInput = EditorApplication.timeSinceStartup + .12;
                }
                else if (vm.Status == ScenarioRuntimeStatus.Completed) Call("OnScenarioAdvance");
                else if (vm.PendingTicket?.Kind == ScenarioTicketKind.Touch || vm.PendingTicket?.Kind == ScenarioTicketKind.Platform)
                    throw new NotSupportedException("Archive QA reached an unhandled real input: " + vm.PendingTicket);
                //Choice and SceneData replay belong to the production recorded
                //owner; QA never supplies synthetic selections or outcomes.
                return;
            }
            if (archiveReplayPhase == 7)
            {
                AssertArchiveReplaySource(live);
                ArchiveReplayDayDiary(archiveReplayDate);
                Require(Get<GameObject>("loverArchiveExit") == null, "Replay exit survived its completed session.");
                Capture("archive-natural-return-diary-hd");
                Require(live.TryLoad(), "Independent actual Daily save did not reload after replay.");
                AssertArchiveReplaySource(live); archiveReplayReloaded = true;
                Require(archiveReplaySourceMessages >= 2, "Production cancel/end omitted its source-unchanged confirmation.");
                Require(archiveReplayFrames.Count >= 3, "Replay did not render its actual dialogue/recorded scenes.");
                if (archiveReplayHomeEntry)
                {
                    Call("RecreateStoryModeSession");
                    AssertArchiveReplaySource(live);
                    archiveReplayPhase = -2;
                    archiveReplayNavigationPhase = 10;
                }
                else Finish();
            }
        }

        private static Button FindArchiveNavigation(GameObject page, string label) =>
            page.GetComponentsInChildren<Button>().SingleOrDefault(button => button.transform.parent.name == label);

        private static GameObject CheckRetiredArchiveNavigation(GameObject first)
        {
            var oldNext = FindArchiveNavigation(first, "下一页").onClick;
            var oldBack = FindArchiveNavigation(first, "返回日记").onClick;
            oldNext.Invoke();
            var second = ArchiveReplayCalendarPage("Lover Diary Archives");
            Require(!ReferenceEquals(first, second) && FindArchiveNavigation(second, "上一页") != null,
                "The active next-page button did not open the second archive page.");
            CheckRetired(oldNext, second, "next");
            CheckRetired(oldBack, second, "return from first page");

            var oldPrevious = FindArchiveNavigation(second, "上一页").onClick;
            var oldSecondBack = FindArchiveNavigation(second, "返回日记").onClick;
            oldPrevious.Invoke();
            var reopenedFirst = ArchiveReplayCalendarPage("Lover Diary Archives");
            Require(!ReferenceEquals(second, reopenedFirst) && FindArchiveNavigation(reopenedFirst, "下一页") != null,
                "The active previous-page button did not reopen the first archive page.");
            CheckRetired(oldPrevious, reopenedFirst, "previous");
            CheckRetired(oldSecondBack, reopenedFirst, "return from second page");
            return reopenedFirst;

            void CheckRetired(Button.ButtonClickedEvent callback, GameObject owner, string label)
            {
                callback.Invoke();
                Require(ReferenceEquals(Get<GameObject>("loverCalendarRoot"), owner) && owner.activeInHierarchy,
                    "The retired archive " + label + " callback changed the current page.");
                archiveReplayPaginationChecks++;
            }
        }

        private static bool TryCancelArchiveReplay(GameObject exit)
        {
            var button = exit.GetComponentsInChildren<Button>().Single();
            Require(button is LovePlusGallerySkipButton && button.name == "Archive Skip" &&
                ((RectTransform)button.transform).anchorMax == Vector2.one,
                "Calendar replay must offer one gallery-style skip at the right edge.");
            archiveReplayRetiredExit = button.onClick;
            archiveReplayRetiredRuntime = Get<ScenarioRuntimeDriver>("scenarioDriver").Runtime;
            archiveReplayRetiredAdvance = ReadArchiveReplayAdvance();
            return TryClick(button);
        }

        private static Action ReadArchiveReplayAdvance()
        {
            var presenter = Get<LovePlusDialoguePresenter>("dialoguePresenter");
            var advance = (Action)typeof(LovePlusDialoguePresenter).GetField("scenarioLineAdvance", Private).GetValue(presenter);
            Require(advance != null, "Expected a real replay dialogue callback.");
            return advance;
        }

        private static void AdvanceArchiveReplayDialogue(ScenarioRuntime runtime)
        {
            if (archiveReplayRetiredAdvance == null)
            {
                Call("OnScenarioAdvance");
                return;
            }

            var ticket = runtime.PendingTicket;
            var advance = ReadArchiveReplayAdvance();
            VerifyRetiredArchiveAdvanceIgnored(runtime);
            advance();
            Require(!ReferenceEquals(ticket, runtime.PendingTicket),
                "The replacement replay's own dialogue callback did not advance.");
        }

        private static void VerifyRetiredArchiveAdvanceIgnored(ScenarioRuntime runtime)
        {
            if (archiveReplayRetiredAdvance == null) return;
            Require(!ReferenceEquals(runtime, archiveReplayRetiredRuntime),
                "Replay re-entry did not create a new dialogue runtime.");
            var ticket = runtime.PendingTicket;
            var dialogue = Get<GameObject>("dialogueRoot");
            Require(dialogue.activeInHierarchy, "Replacement replay dialogue is not visible.");
            archiveReplayRetiredAdvance();
            Require(runtime.Status == ScenarioRuntimeStatus.Suspended &&
                ReferenceEquals(ticket, runtime.PendingTicket) && dialogue.activeInHierarchy,
                "The previous replay's dialogue callback advanced its replacement.");
            archiveReplayRetiredAdvance = null;
            archiveReplayRetiredRuntime = null;
            archiveReplayStaleAdvanceChecked = true;
        }

        private static void VerifyRetiredArchiveExitIgnored()
        {
            if (archiveReplayRetiredExit == null) return;
            var replacement = Get<GameObject>("loverArchiveExit");
            if (replacement == null || !replacement.activeInHierarchy) return;
            archiveReplayRetiredExit.Invoke();
            Require(ReferenceEquals(replacement, Get<GameObject>("loverArchiveExit")) && replacement.activeInHierarchy,
                "The previous replay's exit callback closed its replacement.");
            archiveReplayRetiredExit = null;
            archiveReplayStaleExitChecked = true;
        }

        private static void CaptureArchiveReplayScene(string name)
        {
            Require(Get<GameObject>("loverCalendarRoot")?.activeInHierarchy != true,
                "Diary replay list overlaps the actual scenario.");
            Require(Get<GameObject>("dialogueRoot")?.activeInHierarchy == true,
                "Replay scene was captured before actual dialogue presentation.");
            if (name.Contains("stage-38") && archiveReplayRecorded > 0)
            {
                var model = Get<LovePlusExternalModelCommandSession>("scenarioFashionSession");
                var actor = model?.PublishedDrawOwners.FirstOrDefault(owner => owner.Parent < 0);
                Require(actor != null && actor.Renderers.Any(renderer =>
                    renderer.enabled && renderer.gameObject.activeInHierarchy),
                    "The recorded Date actor has no active published renderer.");
            }
            Capture(name);
            foreach (var height in new[] { 1280, 1592 })
            {
                var pixels = new Texture2D(2, 2);
                try
                {
                    Require(pixels.LoadImage(File.ReadAllBytes(Path.Combine(output, name + "-" + height + ".png"))),
                        "Replay PNG did not decode.");
                    Require(pixels.GetPixels32().Select(value => (value.r << 16) | (value.g << 8) | value.b)
                        .Distinct().Take(64).Count() == 64, "Replay capture is blank or still loading: " + name);
                }
                finally { UnityEngine.Object.DestroyImmediate(pixels); }
            }
            archiveReplayFrames.Add(name);
        }

        private static void SetArchiveReplayHd(bool enabled)
        {
            Require(Application.companyName == "LovePlusQA" && Application.productName == archiveReplayQaProduct &&
                PlayerSettings.companyName == "LovePlusQA" && PlayerSettings.productName == archiveReplayQaProduct,
                "The unique QA PlayerPrefs namespace is not active; refusing to save settings.");
            var settings = Get<LovePlusGameSettingsState>("gameSettings");
            settings.UseHighDefinitionBackgrounds = settings.UseHighDefinitionCg = enabled;
            var ui = LovePlusHighDefinitionUi.Enabled;
            Call("OnGameSettingsChanged", settings);
            Require(LovePlusHighDefinitionUi.Enabled == ui, "Picture quality changed UI artwork.");
        }

        private static string ArchiveReplaySnapshot(LovePlusPersistentSession live)
        {
            var document = LovePlusSaveCodec.Capture(live.Progression, live.ScenarioState,
                live.Revision, DateTimeOffset.UnixEpoch, live.StoryMode);
            if (ordinaryArchiveReplay)
            {
                //Controller6 borrows the process RNG. Its real dispatcher
                //draws remain consumed on cancel/END; save owners stay private.
                document.scenario_state.random_state = 0;
                document.scenario_state.random_state_words = Array.Empty<uint>();
            }
            return JsonConvert.SerializeObject(new
            { document.revision, document.progression, document.scenario_state, document.story_mode });
        }

        private static void AssertArchiveReplaySource(LovePlusPersistentSession live)
        {
            AssertAdvancedArchiveReplayRecords(live);
            var actual = ArchiveReplaySnapshot(live);
            if (actual != archiveReplayBaseline)
            {
                WriteArchiveReplayDifference(actual, "assert-phase-" + archiveReplayPhase);
                throw new InvalidOperationException("Actual live Daily source owners changed at phase " + archiveReplayPhase +
                    "; first changed boundary=" + archiveReplayFirstChangedBoundary +
                    "; see source-baseline-after-load.json and source-*-differences.json.");
            }
            Require(ArchiveReplayHash(File.ReadAllBytes(archiveReplayCopy)) == archiveReplayCopySha,
                "Replay changed its independent save copy.");
            archiveReplaySourceChecks++;
        }

        private static void CaptureArchiveReplayBoundary(LovePlusPersistentSession live, string boundary)
        {
            var actual = ArchiveReplaySnapshot(live);
            var label = (++archiveReplayBoundaryCount).ToString("00") + "-" + boundary;
            File.WriteAllText(Path.Combine(output, "source-" + label + ".json"), actual);
            if (actual != archiveReplayBaseline) WriteArchiveReplayDifference(actual, label);
        }

        private static void WriteArchiveReplayDifference(string actual, string boundary)
        {
            if (archiveReplayFirstChangedBoundary == null) archiveReplayFirstChangedBoundary = boundary;
            var differences = new List<object>();
            CollectArchiveReplayDifferences(ParseArchiveReplaySnapshot(archiveReplayBaseline),
                ParseArchiveReplaySnapshot(actual), "$", true, true, differences);
            archiveReplayDifferenceCount = differences.Count;
            File.WriteAllText(Path.Combine(output, "source-" + boundary + "-actual.json"), actual);
            File.WriteAllText(Path.Combine(output, "source-" + boundary + "-differences.json"),
                JsonConvert.SerializeObject(new { boundary, phase = archiveReplayPhase, differences }, Formatting.Indented));
            Debug.Log("LOVEPLUS_ARCHIVE_SOURCE_DIFFERENCE boundary=" + boundary + " phase=" + archiveReplayPhase +
                " count=" + differences.Count + " first=" + JsonConvert.SerializeObject(differences.Take(12)));
        }

        private static JToken ParseArchiveReplaySnapshot(string json)
        {
            using (var input = new StringReader(json))
            using (var reader = new JsonTextReader(input) { DateParseHandling = DateParseHandling.None })
                return JToken.Load(reader);
        }

        private static void CollectArchiveReplayDifferences(JToken expected, JToken actual, string path,
            bool expectedExists, bool actualExists, List<object> differences)
        {
            if (expectedExists == actualExists && JToken.DeepEquals(expected, actual)) return;
            if (expected is JObject expectedObject && actual is JObject actualObject)
            {
                foreach (var key in expectedObject.Properties().Select(property => property.Name)
                    .Union(actualObject.Properties().Select(property => property.Name)).OrderBy(key => key, StringComparer.Ordinal))
                    CollectArchiveReplayDifferences(expectedObject[key], actualObject[key], path + "." + key,
                        expectedObject.Property(key) != null, actualObject.Property(key) != null, differences);
                return;
            }
            if (expected is JArray expectedArray && actual is JArray actualArray)
            {
                //A single inserted native key must not appear as hundreds of
                //shifted array entries. Preserve real ID/value and missingness.
                if (path.EndsWith(".native_values", StringComparison.Ordinal) || path.EndsWith(".bit_flags", StringComparison.Ordinal) ||
                    path.EndsWith(".u8_flags", StringComparison.Ordinal))
                {
                    var left = expectedArray.ToDictionary(item => (uint)item["id"]);
                    var right = actualArray.ToDictionary(item => (uint)item["id"]);
                    foreach (var key in left.Keys.Union(right.Keys).OrderBy(key => key))
                    {
                        var hasLeft = left.TryGetValue(key, out var leftValue); var hasRight = right.TryGetValue(key, out var rightValue);
                        CollectArchiveReplayDifferences(leftValue, rightValue, path + "[id=0x" + key.ToString("X8") + "]",
                            hasLeft, hasRight, differences);
                    }
                    return;
                }
                for (var index = 0; index < Math.Max(expectedArray.Count, actualArray.Count); index++)
                    CollectArchiveReplayDifferences(index < expectedArray.Count ? expectedArray[index] : null,
                        index < actualArray.Count ? actualArray[index] : null, path + "[" + index + "]",
                        index < expectedArray.Count, index < actualArray.Count, differences);
                return;
            }
            differences.Add(new { path, expected_exists = expectedExists, actual_exists = actualExists, expected, actual });
        }

        private static void OnArchiveReplayLog(string message, string stack, LogType type)
        {
            if (message.Contains("LOVEPLUS_DIARY_REPLAY_SOURCE_UNCHANGED")) archiveReplaySourceMessages++;
            if (archiveExpectMissingMap && message.StartsWith("LOVEPLUS_DIARY_REPLAY_FAILED:", StringComparison.Ordinal) &&
                message.Contains("The installed audio Map has no complete observed section3 source."))
            {
                archiveMissingMapObserved = true;
                return;
            }
            if (message.Contains("LOVEPLUS_DIARY_REPLAY_SOURCE_CHANGED") || message.Contains("LOVEPLUS_DIARY_REPLAY_FAILED:") ||
                message.Contains("LOVEPLUS_DIARY_REPLAY_START_FAILED:")) failure = message + "\n" + stack;
        }

        private static string ArchiveReplayHash(byte[] bytes)
        {
            using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }

        private static void RestoreArchiveReplayEnvironment()
        {
            if (!archiveReplayEnvironmentActive) return;
            archiveReplayEnvironmentActive = false;
            Application.logMessageReceived -= OnArchiveReplayLog;
            //Restore only the in-memory renderer while still in QA's names.
            //Never erase preferences or save settings in the player's names.
            LovePlusHighDefinitionUi.SetEnabled(archiveReplayPreviousUiHd);
            PlayerSettings.companyName = archiveReplayCompany; PlayerSettings.productName = archiveReplayProduct;
            AssetDatabase.SaveAssets();
            File.WriteAllBytes("ProjectSettings/ProjectSettings.asset", archiveReplaySettingsBytes);
            archiveReplaySettingsRestoredSha = ArchiveReplayHash(File.ReadAllBytes("ProjectSettings/ProjectSettings.asset"));
            if (archiveReplaySettingsRestoredSha != archiveReplaySettingsSha)
                failure = "Archive replay QA did not restore ProjectSettings bytes.";
        }
    }
}
