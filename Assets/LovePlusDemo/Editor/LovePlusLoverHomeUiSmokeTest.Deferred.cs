using System;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static bool testDeferred, deferredEnvironment, deferredHd;
        private static string deferredSource, deferredSourceSha, deferredCopy, deferredBaseline, deferredCopySha;
        private static string deferredCompany, deferredProduct, deferredSettingsSha;
        private static byte[] deferredSettings;
        private static DateTime deferredDate, deferredClock;
        private static ushort deferredIndex;
        private static int deferredPhase, deferredGirl, deferredLines, deferredChoices;
        private static double deferredReady;
        private static bool deferredCancelled, deferredReloaded, deferredReplayed;
        private const string DeferredFaultMessage = "Deferred playback presentation fault fixture";
        private static bool deferredTestFault, deferredFaultRecovered;
        private static Action deferredOldAdvance, deferredOldCancel;
        private static LovePlusLoverDeferredEventSession deferredRetired;
        private static Button.ButtonClickedEvent deferredOldEntry;
        private static int deferredStaleControlChecks;
        private static long deferredRevisionBeforeSave;
        private static object DeferredReport => new { enabled = testDeferred, deferredSource, deferredSourceSha,
            outing = DeferredOutingReport,
            photography = DeferredPhotographyReport,
            background = DeferredBackgroundReport,
            seaside = DeferredSeasideReport,
            interaction = DeferredInteractionReport,
            obento = DeferredObentoReport,
            deferredGirl, deferredIndex, deferredPhase, deferredLines, deferredChoices, deferredCancelled,
            deferredReloaded, deferredReplayed, deferredFaultRecovered, deferredStaleControlChecks, deferredSettingsSha, sourceUnchanged = testDeferred && File.Exists(deferredSource) &&
                ArchiveReplayHash(File.ReadAllBytes(deferredSource)) == deferredSourceSha,
            scope = "Explicit post-confession fixture; pending event from actual schedule/refine/offline settlement; formal FileSelect/Home/calendar/Diary selection, actual original live root and consumers, cancel via Back, normal save and reload. No from-zero unlock, Android or device claim." };

        public static void RunDeferredFromCommandLine()
        {
            deferredGirl = int.TryParse(Environment.GetEnvironmentVariable("LOVEPLUS_DEFERRED_UI_GIRL"), out var g) ? g : 0;
            deferredSource = Path.GetFullPath(Environment.GetEnvironmentVariable("LOVEPLUS_DEFERRED_UI_SOURCE_SAVE") ??
                "build/lover-deferred-live-20261101/sources/girl-" + deferredGirl + "/save01.json");
            var receipt = JObject.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(deferredSource), "receipt.json")));
            Require(receipt.Value<int>("girl") == deferredGirl, "Deferred source girl does not match its receipt.");
            var outingSpot = receipt.Value<int?>("outingSpot");
            ResetDeferredHobby(outingSpot == 302);
            ResetDeferredFleaMarket(outingSpot == 1);
            ResetDeferredElectronics(receipt.Value<bool?>("electronics") ?? false);
            ResetDeferredSeaside(outingSpot, receipt.Value<int?>("outingSlot"));
            ResetDeferredProgramme(outingSpot);
            ResetDeferredOuting((receipt.Value<bool?>("outing") ?? false) &&
                (!outingSpot.HasValue && !deferredElectronics || outingSpot == 9 || outingSpot == 10 || deferredFleaPurchase != 0),
                deferredFleaPurchase == 3 || (receipt.Value<bool?>("media") ?? false));
            ResetDeferredBackground();
            ResetDeferredInteraction();
            ResetDeferredObento(receipt.Value<uint?>("obentoMain"));
            deferredPhotographyRequired = receipt.Value<bool?>("newYear") ?? false;
            deferredPhotographs = 0; deferredPhotograph = null;
            deferredDate = receipt.Value<DateTime>("date").Date; deferredClock = receipt.Value<DateTime>("homeClock");
            deferredIndex = receipt.Value<ushort>("index"); deferredSourceSha = ArchiveReplayHash(File.ReadAllBytes(deferredSource));
            if (ushort.TryParse(Environment.GetEnvironmentVariable("LOVEPLUS_DEFERRED_UI_INDEX"), out var index)) deferredIndex = index;
            Require(deferredSourceSha == receipt.Value<string>("sourceSha256"), "Actual deferred source receipt changed.");
            deferredSettings = File.ReadAllBytes("ProjectSettings/ProjectSettings.asset");
            deferredSettingsSha = ArchiveReplayHash(deferredSettings);
            deferredCompany = PlayerSettings.companyName; deferredProduct = PlayerSettings.productName;
            deferredHd = LovePlusHighDefinitionUi.Enabled; deferredEnvironment = true;
            deferredPhase = deferredLines = deferredChoices = 0; deferredReady = 0;
            deferredCancelled = deferredReloaded = deferredReplayed = false; deferredRetired = null;
            deferredTestFault = Environment.GetEnvironmentVariable("LOVEPLUS_DEFERRED_UI_FAULT") == "1";
            deferredFaultRecovered = false;
            deferredOldAdvance = null;
            deferredOldEntry = null; deferredOldCancel = null;
            deferredStaleControlChecks = 0;
            try
            {
                PlayerSettings.companyName = "LovePlusQA";
                PlayerSettings.productName = "Deferred-" + Guid.NewGuid().ToString("N");
                Application.logMessageReceived += OnDeferredLog;
                Run(false, deferred: true);
            }
            catch { RestoreDeferredEnvironment(); throw; }
        }

        private static void OnDeferredLog(string message, string stack, LogType type)
        {
            if (deferredTestFault && !deferredFaultRecovered &&
                message.StartsWith("LOVEPLUS_DEFERRED_FAILED: System.IO.IOException: " + DeferredFaultMessage, StringComparison.Ordinal))
                return;
            if (message.StartsWith("LOVEPLUS_DEFERRED_FAILED:") || message.StartsWith("LOVEPLUS_DEFERRED_START_FAILED:"))
                failure = message + "\n" + stack;
        }

        private static void InitializeDeferredSource(LovePlusPersistentSession live)
        {
            var directory = Path.Combine(output, "saves"); Directory.CreateDirectory(directory);
            deferredCopy = Path.Combine(directory, live.SlotName + ".json");
            File.Copy(deferredSource, deferredCopy, true);
            var common = Path.Combine(Path.GetDirectoryName(deferredSource), "common-band-settings.json");
            if (File.Exists(common)) File.Copy(common, Path.Combine(directory, Path.GetFileName(common)), true);
            Require(live.TryLoad(), "Actual pending source failed to load.");
            typeof(LovePlusDemoBootstrap).GetField("loverEditorClock", Private).SetValue(host, (Func<DateTime>)(() => deferredClock));
            Call("RecreateStoryModeSession"); Call("ShowSaveSelect");
            deferredReady = EditorApplication.timeSinceStartup + .5;
        }

        private static string DeferredSnapshot(LovePlusPersistentSession live)
        {
            //The live event marker deliberately prevents ordinary saving.
            var marker = live.Progression.ActiveEventId;
            if (marker != null) live.CompleteEvent(false);
            try { return ArchiveReplaySnapshot(live); }
            finally { if (marker != null) live.BeginEvent(marker); }
        }

        private static void AssertDeferredSource(LovePlusPersistentSession live)
        {
            Require(ArchiveReplayHash(File.ReadAllBytes(deferredSource)) == deferredSourceSha, "Read-only pending source changed.");
            Require(ArchiveReplayHash(File.ReadAllBytes(deferredCopy)) == deferredCopySha && DeferredSnapshot(live) == deferredBaseline,
                "Unfinished/failed deferred event changed source live roots or disk save.");
        }

        private static void TickDeferred(LovePlusPersistentSession live)
        {
            ObserveDeferredBackground();
            ObserveDeferredSeaside();
            ObserveDeferredProgramme();
            DriveDeferredInteraction();
            ObserveDeferredObento();
            if (EditorApplication.timeSinceStartup < deferredReady) return;
            var vm = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
            ObserveDeferredHobby(vm);
            Require(vm?.Status != ScenarioRuntimeStatus.Faulted, "Deferred original VM failed: " + vm?.Error);
            var home = Get<GameObject>("loverHomeRoot");
            if (deferredPhase == 0)
            {
                var select = Get<GameObject>("saveSelectRoot");
                if (!TryClick(select.GetComponentsInChildren<Button>().Single(b => b.name == "Confirm Selected Slot"))) return;
                deferredPhase = 1;
            }
            else if (deferredPhase == 1 || deferredPhase == 12)
            {
                if (home?.activeInHierarchy != true)
                {
                    if (vm?.PendingTicket?.Kind == ScenarioTicketKind.Dialogue || vm?.Status == ScenarioRuntimeStatus.Completed)
                        Call("OnScenarioAdvance");
                    return;
                }
                var sd = Get<LovePlusHomeSdPresenter>("loverHomeSd");
                Require(sd?.LoadError == null, "Home SD failed: " + sd?.LoadError);
                if (sd?.IsReady != true) return;
                Require(live.CanSave && !live.HasScheduledEventCheckpoint, "Home retained an unfinished owner.");
                if (deferredPhase == 12) { Capture("deferred-home-return"); Finish(); return; }
                deferredBaseline = DeferredSnapshot(live); deferredCopySha = ArchiveReplayHash(File.ReadAllBytes(deferredCopy));
                File.WriteAllText(Path.Combine(output, "before.json"), deferredBaseline);
                File.Copy(deferredCopy, Path.Combine(output, "source-before.json"), true);
                Capture("deferred-home");
                if (!ClickVersion12Native(home.GetComponentsInChildren<LovePlusMyroomButtonAnimator>().Single(b => b.name == "Room Icon btn04"))) return;
                deferredPhase = 2;
            }
            else if (deferredPhase == 2)
            {
                AssertDeferredSource(live);
                if (!ClickArchiveReplayCalendarDate(ArchiveReplayCalendarPage("Lover Calendar"), deferredDate)) return;
                deferredPhase = 4;
            }
            else if (deferredPhase == 4)
            {
                Capture("deferred-diary", () => VerifyDiaryReplayButtonFits(deferredDate, deferredIndex));
                deferredPhase = 5;
            }
            else if (deferredPhase == 5 || deferredPhase == 7)
            {
                AssertDeferredSource(live);
                var list = ArchiveReplayDayDiary(deferredDate);
                var button = list.GetComponentsInChildren<Button>().Single(b => b.name == "Recorded event " + deferredIndex);
                Require(button.IsInteractable(), "The actual pending event is disabled."); Capture("deferred-list-" + deferredPhase);
                deferredOldEntry = button.onClick;
                if (!TryClick(button)) return;
                var owner = Get<LovePlusLoverDeferredEventSession>("loverDeferred");
                Require(owner != null && !ReferenceEquals(owner, deferredRetired), "Pending selection did not create its own live session.");
                deferredOutingRunPurchases = 0;
                if (deferredPhase == 7)
                {
                    deferredOldCancel.Invoke();
                    Require(ReferenceEquals(owner, Get<LovePlusLoverDeferredEventSession>("loverDeferred")),
                        "The previous activity's cancel callback retired its replacement.");
                    deferredStaleControlChecks++;
                    deferredRevisionBeforeSave = live.Revision;
                }
                deferredPhase++;
            }
            else if (deferredPhase == 6)
            {
                AssertDeferredSource(live);
                if (WaitForDeferredObentoCancellation(vm)) return;
                if (WaitForDeferredOutingCancellation(live, vm)) return;
                var electronicsCancel = deferredElectronics && ReachDeferredElectronicsMenu(vm, false);
                if (deferredElectronics ? !electronicsCancel : vm?.PendingTicket?.Kind != ScenarioTicketKind.Dialogue) return;
                if (deferredSeasideSelector.HasValue) RequireDeferredSeasidePresentation(6);
                if (deferredTestFault && !deferredFaultRecovered)
                {
                    deferredRetired = Get<LovePlusLoverDeferredEventSession>("loverDeferred");
                    var presenter = Get<LovePlusDialoguePresenter>("dialoguePresenter");
                    deferredOldAdvance = (Action)typeof(LovePlusDialoguePresenter).GetField("scenarioLineAdvance",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(presenter);
                    Require(deferredOldAdvance != null, "Expected a real deferred dialogue callback.");
                    Call("OnScenarioFaulted", new IOException(DeferredFaultMessage));
                    Require(vm.Status == ScenarioRuntimeStatus.Faulted && vm.PendingTicket == null &&
                        Get<LovePlusLoverDeferredEventSession>("loverDeferred") == null && live.CanSave,
                        "Presentation failure did not retire the failed activity.");
                    VerifyDeferredOutingPurchaseRollback(live);
                    AssertDeferredSource(live);
                    var list = ArchiveReplayDayDiary(deferredDate);
                    Require(list.GetComponentsInChildren<Button>().Single(b => b.name == "Recorded event " + deferredIndex).IsInteractable(),
                        "Failure did not return to the original pending diary entry.");
                    Capture("deferred-fault-recovery");
                    var notice = Get<GameObject>("loverCalendarRoot").GetComponent<LovePlusMyroomSaveDialog>();
                    notice.HideImmediately();
                    deferredFaultRecovered = true;
                    deferredPhase = 5;
                    return;
                }
                if (deferredOldAdvance != null)
                {
                    var pending = vm.PendingTicket;
                    deferredOldAdvance();
                    Require(ReferenceEquals(pending, vm.PendingTicket) && vm.Status == ScenarioRuntimeStatus.Suspended,
                        "The faulted activity's dialogue callback advanced its replacement.");
                    deferredOldAdvance = null;
                }
                Capture("deferred-before-cancel"); deferredRetired = Get<LovePlusLoverDeferredEventSession>("loverDeferred");
                var retired = deferredRetired;
                Require(!UnityEngine.Object.FindObjectsOfType<Text>().Any(t => t.text == "取消本次执行"),
                    "Deferred playback exposed an on-screen cancel button.");
                deferredOldCancel = () => Call("CancelLoverDeferred", retired);
                deferredOldCancel.Invoke();
                Require(Get<LovePlusLoverDeferredEventSession>("loverDeferred") == null, "Cancelled activity retained its owner.");
                if (deferredObentoFramedCancellation) LovePlusObentoCompositionProof.RequireReleased(host);
                try { deferredRetired.Complete(vm); throw new Exception("Retired activity accepted completion."); }
                catch (ObjectDisposedException) { }
                VerifyDeferredOutingPurchaseRollback(live);
                deferredOutingCancelledPurchase = deferredOuting;
                AssertDeferredSource(live); deferredCancelled = true; deferredPhase = 7;
            }
            else if (deferredPhase == 8)
            {
                if (Get<LovePlusLoverDeferredEventSession>("loverDeferred") == null)
                {
                    Require(live.Revision == deferredRevisionBeforeSave &&
                        ArchiveReplayHash(File.ReadAllBytes(deferredCopy)) == deferredCopySha,
                        "Deferred playback saved outside the player's save boundary.");
                    Require((bool)Call("TrySavePersistentSession", "deferred-smoke"),
                        "The normal save did not persist the completed event.");
                    deferredPhase = 9;
                    return;
                }
                AssertDeferredSource(live);
                if (WaitForDeferredObentoPresentation(vm)) return;
                if (deferredElectronics && LovePlusElectronicsOutingMenu.IsChoice(vm?.PendingTicket))
                {
                    ReachDeferredElectronicsMenu(vm, true);
                    return;
                }
                if (LeaveDeferredUnpurchasedShop(vm)) return;
                if (DriveDeferredOutingShop()) return;
                if (DriveDeferredPhotography(vm)) return;
                if (vm?.PendingTicket?.Kind == ScenarioTicketKind.Dialogue)
                { if (deferredLines++ < 3) Capture("deferred-original-line-" + deferredLines); Call("OnScenarioAdvance"); }
                else if (vm?.PendingTicket?.Kind == ScenarioTicketKind.Choice)
                {
                    var index = deferredFleaMarket ? DeferredFleaChoice(vm.PendingTicket) :
                        deferredHobbyExpected.HasValue ? 4u : (uint)Math.Max(1, deferredCinemaChoice);
                    var name = "Scenario Choice " + index;
                    var choice = UnityEngine.Object.FindObjectsOfType<Button>().FirstOrDefault(b => b.name == name && b.IsInteractable());
                    if (choice != null && TryClick(choice)) deferredChoices++;
                }
                else if (vm?.Status == ScenarioRuntimeStatus.Completed) Call("OnScenarioAdvance");
            }
            else if (deferredPhase == 9)
            {
                Require(live.CanSave && Get<LovePlusLoverDeferredEventSession>("loverDeferred") == null, "Successful storage did not release the activity.");
                var list = ArchiveReplayDayDiary(deferredDate);
                deferredOldEntry.Invoke();
                Require(Get<LovePlusLoverDeferredEventSession>("loverDeferred") == null &&
                    ReferenceEquals(list, ArchiveReplayDayDiary(deferredDate)),
                    "A retired diary row reopened the completed pending event.");
                deferredStaleControlChecks++;
                Require(live.Revision == deferredRevisionBeforeSave + 1 && deferredStaleControlChecks == 2,
                    "Deferred storage did not publish exactly one revision after all retired controls were checked.");
                var saved = live.StoryMode.LoverDiary.FindArchivedDay(deferredDate);
                var source = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(File.ReadAllText(Path.Combine(output, "source-before.json"))));
                VerifyCompletedDeferredOuting(live, source);
                VerifyDeferredHobbyAward(live, source);
                VerifyDeferredPhotography(live, source);
                VerifyDeferredInteraction();
                VerifyDeferredObento(live, source);
                var previous = source.StoryMode.LoverDiary.FindArchivedDay(deferredDate);
                var oldEntry = previous.archive_summaries.entries[deferredIndex]; var newEntry = saved.archive_summaries.entries[deferredIndex];
                Require(saved.archive_summary_indices.SequenceEqual(previous.archive_summary_indices) &&
                    JsonConvert.SerializeObject(saved.slots) == JsonConvert.SerializeObject(previous.slots) &&
                    newEntry.clock == oldEntry.clock && newEntry.observed_clock == oldEntry.observed_clock &&
                    newEntry.previous == oldEntry.previous && newEntry.next == oldEntry.next &&
                    JsonConvert.SerializeObject(newEntry.context) == JsonConvert.SerializeObject(oldEntry.context),
                    "Live completion changed the selected clocks/context/index/slot identity.");
                Require(saved.archive_summaries.entries[deferredIndex].flags == 0x02000000, "Completed original record retained pending bit or lost completion.");
                if (deferredElectronics)
                    Require(deferredElectronicsSelections == 1 && deferredElectronicsStaleChecks == 1 && deferredElectronicsDispatches == 1,
                        "Deferred electronics did not save exactly the replacement menu choice.");
                if (deferredFleaMarket)
                    Require(deferredChoices == (deferredFleaPurchase == 0 ? 1 : 2), "The flea-market visit missed its actual menu choices.");
                var current = live.StoryMode.LoverCurrentDay;
                Require(current.ObservedAt == deferredClock, "Historical scene replaced the current Home clock.");
                Require(live.Progression.OpeningProfile.RoomStyle == source.Progression.OpeningProfile.RoomStyle &&
                    JsonConvert.SerializeObject(current.CaptureSnapshot()) == JsonConvert.SerializeObject(source.StoryMode.LoverCurrentDay.CaptureSnapshot()),
                    "Historical scene replaced the current Home room or Action owner.");
                var before = DeferredSnapshot(live); File.WriteAllText(Path.Combine(output, "after.json"), before);
                Require(live.TryLoad() && DeferredSnapshot(live) == before, "Completed original event did not survive formal reload.");
                deferredReloaded = true; Capture("deferred-completed-list");
                deferredBaseline = before; deferredCopySha = ArchiveReplayHash(File.ReadAllBytes(deferredCopy));
                var replay = ArchiveReplayDayDiary(deferredDate).GetComponentsInChildren<Button>()
                    .Single(b => b.name == "Recorded event " + deferredIndex);
                if (!TryClick(replay)) return;
                Require(Get<LovePlusLoverEventReplaySession>("loverArchiveEvent") != null, "Completed pending event did not open its ordinary readonly replay.");
                deferredPhase = 13;
            }
            else if (deferredPhase == 13)
            {
                AssertDeferredSource(live);
                if (WaitForDeferredObentoPresentation(vm)) return;
                if (Get<LovePlusLoverEventReplaySession>("loverArchiveEvent") == null)
                {
                    if (deferredElectronics)
                        Require(ordinaryReplayElectronicsReads == 1 && ordinaryReplayElectronicsDispatches == 1,
                            "Deferred electronics replay did not reuse its stored choice.");
                    VerifyDeferredSeaside();
                    VerifyDeferredProgramme();
                    if (deferredHobbyExpected.HasValue)
                        Require(deferredHobbyLiveReads == 1 && deferredHobbyReplayReads == 1,
                            "The original shop route did not query its souvenir in both executions.");
                    deferredReplayed = true; Capture("deferred-recorded-replay-return"); deferredPhase = 10;
                }
                else if (vm?.PendingTicket?.Kind == ScenarioTicketKind.Dialogue || vm?.Status == ScenarioRuntimeStatus.Completed)
                {
                    if (deferredElectronics) ObserveElectronicsReplay(vm);
                    Call("OnScenarioAdvance");
                }
                else if (vm?.PendingTicket?.Kind == ScenarioTicketKind.Choice)
                {
                    Require(deferredCinemaChoice == 0 && !deferredFleaMarket && !deferredElectronics && !deferredHobbyExpected.HasValue,
                        "Outing replay must consume its recorded choice without new input.");
                    var choice = UnityEngine.Object.FindObjectsOfType<Button>().FirstOrDefault(b => b.name == "Scenario Choice 1" && b.IsInteractable());
                    if (choice != null) TryClick(choice);
                }
            }
            else if (deferredPhase == 10)
            {
                ArchiveReplayDayDiary(deferredDate);
                var page = ArchiveReplayCalendarPage("Lover Calendar");
                if (!TryClick(page.transform.Find("Back Button").GetComponent<Button>())) return;
                deferredPhase = 12;
            }
            deferredReady = EditorApplication.timeSinceStartup + .25;
        }

        private static void RestoreDeferredEnvironment()
        {
            if (!deferredEnvironment) return;
            deferredEnvironment = false;
            Application.logMessageReceived -= OnDeferredLog;
            LovePlusHighDefinitionUi.SetEnabled(deferredHd);
            PlayerSettings.companyName = deferredCompany; PlayerSettings.productName = deferredProduct;
            AssetDatabase.SaveAssets(); File.WriteAllBytes("ProjectSettings/ProjectSettings.asset", deferredSettings);
            Require(ArchiveReplayHash(File.ReadAllBytes("ProjectSettings/ProjectSettings.asset")) == deferredSettingsSha,
                "Deferred QA did not restore its ProjectSettings bytes.");
        }
    }
}
