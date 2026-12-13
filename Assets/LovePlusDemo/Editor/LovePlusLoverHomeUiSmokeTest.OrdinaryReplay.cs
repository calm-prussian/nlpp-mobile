using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using LovePlus.Scenario.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static LovePlusLoverEventReplaySession ordinaryReplayPlaying, ordinaryReplayCancelledSession;
        private static ScenarioRuntime ordinaryReplayCancelledRuntime;
        private static ScenarioAsyncTicket ordinaryReplayCancelledTicket;
        private static bool ordinaryReplayCancelRequired;
        private static int ordinaryReplayCompletions, ordinaryReplayStarts, ordinaryReplayLateRejections;
        private static byte ordinaryReplaySubtype;
        private static ulong ordinaryReplayExpectedToken;
        private static DateTime ordinaryReplayExpectedClock;
        private static uint? ordinaryReplayElectronicsChoice;
        private static ScenarioRuntime ordinaryReplayElectronicsRuntime;
        private static int ordinaryReplayElectronicsReads;
        private static int ordinaryReplayElectronicsDispatches;
        private static readonly List<string> ordinaryReplayRoots = new List<string>();
        private static readonly HashSet<long> ordinaryReplayChoices = new HashSet<long>();

        private static string OrdinaryArchiveReplayScope =>
            "Actual completed ordinary RTM or Home RTC archive copied unchanged from its independently saved journey; " +
            (archiveReplayHomeEntry ? "normal FileSelect/Home/calendar/empty-day/Diary badge pointer navigation; " : "direct loaded Diary badge pointer navigation; ") +
            "the actual summary launches its separate ExecEventReplay owner, without Date stages or replacement scripts. " +
            "Covered Outing, Study and birthday/annual Home RTC replays are cancelled at their real Dialogue wait, then re-entered through the badge and completed. " +
            "Replay supplies its own stored choices and query values; QA acknowledges only actual Dialogue. " +
            "Current progress/non-RNG State/wallet/inventory, independent save and source bytes are compared; the original process RNG is shared and retains replay draws on exit. Full original/HD captures at720x1280/1592. " +
            "Input qualifications remain the prior explicit journey fixture, not from-zero natural cultivation, Android or player-save acceptance.";

        private static object OrdinaryArchiveReplayReport => new
        {
            enabled = ordinaryArchiveReplay, ordinaryReplaySubtype,
            root = ordinaryReplayExpectedToken.ToString("x16"), ordinaryReplayExpectedClock,
            ordinaryReplayStarts, ordinaryReplayCompletions, ordinaryReplayLateRejections,
            ordinaryReplayCancelRequired, seasonalCancelOptIn = ordinaryReplaySubtype == 6 && ordinaryReplayCancelRequired, actualDialogueLines = archiveReplayLines,
            actualSceneDataWaits = ordinaryReplayChoices.Count, roots = ordinaryReplayRoots,
            ordinaryReplayElectronicsChoice, ordinaryReplayElectronicsReads, ordinaryReplayElectronicsDispatches
        };

        private static void PrepareOrdinaryArchiveReplay(LovePlusLoverDiaryDay day, ushort index)
        {
            Require(day.TryGetArchiveOwners(out var summaries, out var archive, out var indices) && indices.Contains(index),
                "Actual ordinary summary owner is missing.");
            var entry = summaries.Get(index);
            Require(entry.subtype.HasValue && entry.subtype != 1 && entry.root.HasValue && entry.clock.HasValue,
                "Ordinary QA requires its actual non-Date summary and recorded context.");
            var records = archive.ReadEvents(entry.root.Value);
            var root = archive.CaptureSnapshot().events[entry.root.Value];
            Require(records.Count > 0 && root.token != 0, "Actual ordinary root was not recorded.");
            ordinaryReplaySubtype = entry.subtype.Value;
            ordinaryReplayExpectedToken = root.token;
            ordinaryReplayExpectedClock = new DateTime(2000, 1, 1).AddTicks(checked((long)entry.clock.Value * TimeSpan.TicksPerMillisecond));
            ordinaryReplayCancelRequired = ordinaryReplaySubtype == 8 || ordinaryReplaySubtype == 11 || ordinaryReplaySubtype == 17 ||
                (ordinaryReplaySubtype == 6 && Environment.GetEnvironmentVariable("LOVEPLUS_ORDINARY_REPLAY_UI_SEASONAL_CANCEL") == "1") ||
                Environment.GetEnvironmentVariable("LOVEPLUS_ORDINARY_REPLAY_UI_CANCEL") == "1";
            ordinaryReplayStarts = ordinaryReplayCompletions = ordinaryReplayLateRejections = 0;
            ordinaryReplayPlaying = ordinaryReplayCancelledSession = null;
            ordinaryReplayCancelledRuntime = null; ordinaryReplayCancelledTicket = null;
            ordinaryReplayRoots.Clear(); ordinaryReplayChoices.Clear();
            ordinaryReplayElectronicsChoice = uint.TryParse(Environment.GetEnvironmentVariable(
                "LOVEPLUS_ORDINARY_REPLAY_ELECTRONICS_CHOICE"), out var choice) ? choice : (uint?)null;
            Require(!ordinaryReplayElectronicsChoice.HasValue ||
                (choice >= 1 && choice <= LovePlusElectronicsOutingMenu.OptionCount), "Invalid replay electronics choice.");
            ordinaryReplayElectronicsRuntime = null;
            ordinaryReplayElectronicsReads = ordinaryReplayElectronicsDispatches = 0;
        }

        //TryClick executes the actual pointer event synchronously. Capture the
        //new production owner before its asynchronous resource loader runs; a
        //valid no-dialogue root may finish before the next QA sampling frame.
        private static void CaptureOrdinaryArchiveReplayEntry(LovePlusPersistentSession live)
        {
            var owner = Get<LovePlusLoverEventReplaySession>("loverArchiveEvent");
            Require(owner != null && Get<LovePlusLoverDateReplaySession>("loverArchiveDate") == null,
                "Ordinary summary did not create its independent replay owner.");
            Require(owner.RootToken == ordinaryReplayExpectedToken && owner.Clock == ordinaryReplayExpectedClock,
                "Ordinary replay substituted another root or the current Home clock.");
            Require(!ReferenceEquals(owner.State, live.ScenarioState) && !ReferenceEquals(owner.Progression, live.Progression),
                "Ordinary replay reused live mutable game owners.");
            Require(!ReferenceEquals(owner, ordinaryReplayPlaying) && !ReferenceEquals(owner, ordinaryReplayCancelledSession),
                "Ordinary re-entry reused a retired session.");
            ordinaryReplayPlaying = owner; ordinaryReplayStarts++;
            ordinaryReplayRoots.Add(owner.RootToken.ToString("x16"));
        }

        private static void TickOrdinaryArchiveReplay(LovePlusPersistentSession live)
        {
            ObserveVisibleItemSpriteOutput("readonly-replay");
            var current = Get<LovePlusLoverEventReplaySession>("loverArchiveEvent");
            if (archiveReplayPhase == 2 && ordinaryReplayCancelRequired)
            {
                Require(current != null && ReferenceEquals(current, ordinaryReplayPlaying),
                    "Ordinary replay ended before its actual cancellation wait.");
                var vm = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
                Require(vm?.Status != ScenarioRuntimeStatus.Faulted, "Ordinary cancel VM failed: " + vm?.Error);
                if (vm?.PendingTicket?.Kind != ScenarioTicketKind.Dialogue) return;
                VerifyOrdinaryArchiveReplayRuntime(current, vm);
                CaptureArchiveReplayScene(ordinaryReplaySubtype == 8 ? "ordinary-home-event-before-cancel-original" :
                    ordinaryReplaySubtype == 6 ? "ordinary-seasonal-event-before-cancel-original" : "ordinary-study-before-cancel-original");
                var exit = Get<GameObject>("loverArchiveExit");
                Require(exit != null && exit.activeInHierarchy, "Ordinary replay exit is absent.");
                ordinaryReplayCancelledRuntime = vm; ordinaryReplayCancelledTicket = vm.PendingTicket;
                if (!TryCancelArchiveReplay(exit)) return;
                ordinaryReplayCancelledSession = current; archiveReplayCancelled = true;
                archiveReplayPhase = 3; archiveReplayReadyAt = EditorApplication.timeSinceStartup + .5;
                return;
            }
            if (archiveReplayPhase == 2 || archiveReplayPhase == 6)
            {
                if (current == null)
                {
                    Require(ordinaryReplayPlaying != null && ordinaryReplayPlaying.IsComplete,
                        "Ordinary replay left without its actual root END.");
                    Require(Get<LovePlusLoverDateReplaySession>("loverArchiveDate") == null,
                        "Ordinary replay created a hidden Date stage.");
                    Require(Get<UnityScenarioPresentationSink>("scenarioPresentation").SpecialVoiceResolver == null &&
                        Get<LovePlusLoverPlayerNameSession>("loverArchiveVoiceNames") == null,
                        "Ordinary return retained its name/voice owner.");
                    ordinaryReplayCompletions++;
                    AssertArchiveReplaySource(live);
                    Capture(archiveReplayPhase == 2 ? "ordinary-first-return-original" : "ordinary-final-return-hd");
                    if (archiveReplayPhase == 2)
                    {
                        archiveReplayPhase = 3;
                        archiveReplayReadyAt = EditorApplication.timeSinceStartup + .5;
                        return;
                    }
                    Require(ordinaryReplayCompletions == (ordinaryReplayCancelRequired ? 1 : 2),
                        "Ordinary replay did not complete the required independent runs.");
                    if (ordinaryReplayElectronicsChoice.HasValue)
                        Require(ordinaryReplayElectronicsReads == ordinaryReplayCompletions &&
                            ordinaryReplayElectronicsDispatches == ordinaryReplayCompletions,
                            "Electronics replay did not read and dispatch its stored choice exactly once per run.");
                    if (ordinaryReplayCancelRequired)
                        Require(archiveReplayCancelled && ordinaryReplayLateRejections == 2 && archiveReplayLines > 0 &&
                            archiveReplayNameChecks > 0 && archiveReplayFrames.Count > 0 &&
                            archiveReplayStaleExitChecked && archiveReplayStaleAdvanceChecked,
                            "Ordinary replay missed actual cancellation, cleanup, names or dialogue.");
                    archiveReplayFinished = true; archiveReplayPhase = 7;
                    archiveReplayReadyAt = EditorApplication.timeSinceStartup + .5;
                    return;
                }
                Require(ReferenceEquals(current, ordinaryReplayPlaying), "Ordinary replay changed owner during execution.");
                var vm = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
                if (vm == null || !ReferenceEquals(vm.GameState, current.State)) return;
                ObserveElectronicsReplay(vm);
                if (archiveReplayPhase == 6)
                    VerifyRetiredArchiveExitIgnored();
                VerifyOrdinaryArchiveReplayRuntime(current, vm);
                Require(vm.Status != ScenarioRuntimeStatus.Faulted, "Ordinary replay failed: " + vm.Error);
                if (vm.PendingTicket?.Kind == ScenarioTicketKind.Choice &&
                    vm.PendingTicket.ChoiceListKind == ScenarioChoiceListKind.SceneData)
                    ordinaryReplayChoices.Add(vm.PendingTicket.Id);
                if (EditorApplication.timeSinceStartup < archiveReplayNextInput) return;
                if (vm.PendingTicket?.Kind == ScenarioTicketKind.Dialogue)
                {
                    if (archiveReplayLines < 3 || archiveReplayLines % 12 == 0)
                    {
                        var frame = "ordinary-dialogue-" + archiveReplayLines + "-" + (LovePlusHighDefinitionUi.Enabled ? "hd" : "original");
                        if (!archiveReplayFrames.Contains(frame)) CaptureArchiveReplayScene(frame);
                    }
                    AdvanceArchiveReplayDialogue(vm); archiveReplayLines++;
                    archiveReplayNextInput = EditorApplication.timeSinceStartup + .12;
                }
                else if (vm.Status == ScenarioRuntimeStatus.Completed) Call("OnScenarioAdvance");
                else if (vm.PendingTicket?.Kind == ScenarioTicketKind.Touch)
                    throw new NotSupportedException("Ordinary replay requested unrecorded live touch input: " + vm.PendingTicket);
                //Never select, synthesize or force completion of actual native
                //menus, SceneData lists, Platform resources or interactions.
                return;
            }
            if (archiveReplayPhase == 3)
            {
                Require(current == null, "Ordinary return/cancel retained the old session.");
                AssertArchiveReplaySource(live);
                if (ordinaryReplayCancelRequired)
                {
                    ExpectOrdinaryRetiredCallback(() => ordinaryReplayCancelledSession.Complete(ordinaryReplayCancelledRuntime));
                    ExpectOrdinaryRetiredCallback(() => ordinaryReplayCancelledSession.TryReadChoice(ordinaryReplayCancelledTicket, out _));
                }
                SetArchiveReplayHd(true);
                archiveReplayPhase = 4; archiveReplayReadyAt = EditorApplication.timeSinceStartup + 1;
                return;
            }
            if (archiveReplayPhase == 7)
            {
                AssertArchiveReplaySource(live);
                ArchiveReplayDayDiary(archiveReplayDate);
                Require(Get<GameObject>("loverArchiveExit") == null, "Ordinary return did not retire replay controls.");
                Require(live.TryLoad(), "Independent ordinary save failed to reload after replay.");
                AssertArchiveReplaySource(live); archiveReplayReloaded = true;
                Require(archiveReplaySourceMessages >= 2,
                    "Production replay cancel/end did not report unchanged source owners.");
                if (archiveReplayHomeEntry)
                {
                    Call("RecreateStoryModeSession"); AssertArchiveReplaySource(live);
                    archiveReplayPhase = -2; archiveReplayNavigationPhase = 10;
                }
                else Finish();
            }
        }

        private static readonly int[] ElectronicsDestinationDialogue = { 4, 5, 6, 11, 12, 13, 14 };

        private static void ObserveElectronicsReplay(ScenarioRuntime vm)
        {
            if (!ordinaryReplayElectronicsChoice.HasValue || ReferenceEquals(ordinaryReplayElectronicsRuntime, vm)) return;
            ordinaryReplayElectronicsRuntime = vm;
            var awaitingDispatch = false;
            vm.NativeCommandExecuted += (context, result) =>
            {
                var id = context.Operation.function_id;
                Require(id != 929, "Read-only electronics replay reopened its live menu.");
                if (id != 1054) return;
                Require(result.ReturnValue == ordinaryReplayElectronicsChoice.Value && !awaitingDispatch,
                    "Electronics replay read the wrong archived choice.");
                awaitingDispatch = true;
                ordinaryReplayElectronicsReads++;
            };
            vm.OperationExecuted += operation =>
            {
                if (!awaitingDispatch || vm.CurrentScenarioObject.index != 94 || operation.op != "dispatch_id") return;
                Require(operation.dispatch_id == ElectronicsDestinationDialogue[ordinaryReplayElectronicsChoice.Value - 1],
                    "Electronics replay dispatched dialogue for the wrong destination.");
                awaitingDispatch = false;
                ordinaryReplayElectronicsDispatches++;
            };
        }

        private static void VerifyOrdinaryArchiveReplayRuntime(LovePlusLoverEventReplaySession owner, ScenarioRuntime vm)
        {
            Require(vm.LoverDateStageContext == null && owner.Process != null && owner.Process.Replay == 1 &&
                ReferenceEquals(vm.LoverScriptProcess, owner.Process), "Ordinary replay borrowed a Date or live process.");
            NativeNameVoiceSmokeTest.VerifyBoundSceneNameOwner(Get<UnityScenarioPresentationSink>("scenarioPresentation"),
                owner.State, owner.Progression.LoverMode, owner.Profile);
            archiveReplayNameChecks++;
        }

        private static void ExpectOrdinaryRetiredCallback(Action callback)
        {
            var rejected = false;
            try { callback(); }
            catch (ObjectDisposedException) { rejected = true; }
            catch (InvalidOperationException) { rejected = true; }
            Require(rejected, "Retired ordinary replay accepted a late completion/input.");
            ordinaryReplayLateRejections++;
        }
    }
}
