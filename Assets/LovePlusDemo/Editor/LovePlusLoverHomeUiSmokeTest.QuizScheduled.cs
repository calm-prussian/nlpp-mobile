using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static bool quizScheduled;
        private static int quizParent;
        private static LovePlusEventState quizSelected;
        private static LovePlusSaveDocument quizCheckpoint;
        private static string quizReadyState, quizReadyProgression;
        private static LovePlusRenewalUiInputDriver quizInteractionDriver;
        private static ScenarioRuntime quizObservedRuntime;
        private static bool quizKissRequested;
        private static readonly List<object> quizRewardGates = new List<object>();
        private const string ExpectedQuizFault = "EXPECTED_STUDY_ACTIVITY_FAULT";
        private static bool quizFaultCase, quizFaultInjected, quizFaultObserved;
        private static double quizFaultVerifyAt;
        private static LovePlusLoverQuizActivity quizFaultActivity;
        private static Exception quizExpectedHostError;

        public static void RunScheduledQuizFromCommandLine()
        {
            RunQuizFromCommandLine();
            quizScheduled = true;
            quizObservedRuntime = null; quizKissRequested = false; quizRewardGates.Clear();
            quizFaultCase = Environment.GetEnvironmentVariable("LOVEPLUS_QUIZ_UI_EXPECT_FAULT") == "1";
            quizFaultInjected = quizFaultObserved = false; quizFaultVerifyAt = 0; quizFaultActivity = null;
            quizExpectedHostError = null;
            quizParent = int.TryParse(Environment.GetEnvironmentVariable("LOVEPLUS_QUIZ_UI_PARENT"), out var value) ? value : 0;
            Require(quizParent == 0 || quizParent == 2 || quizParent == 3, "Invalid original study parent.");
        }

        private static bool TickExpectedQuizFault(LovePlusPersistentSession live, ScenarioRuntime runtime)
        {
            if (!quizFaultCase) return false;
            if (!quizFaultInjected)
            {
                var activity = Get<LovePlusLoverQuizActivity>("loverQuizActivity");
                if (stage != 203 || activity?.Costume.IsActive != true ||
                    !IsRegisteredCostumeWait(runtime)) return false;
                quizFaultActivity = activity; quizFaultInjected = true; stage = 205;
                quizExpectedHostError = new FormatException(ExpectedQuizFault);
                var commands = (NativeCommandRegistry)typeof(ScenarioRuntime).GetField("commands", Private).GetValue(runtime);
                //A deliberate error in this isolated VM exercises the real driver
                //fault path while an actual costume timer and resource owner live.
                commands.Register(370, _ =>
                {
                    // Fail outside Runtime's exception catch, as a renderer or
                    // input callback would. Its returned result must not revive
                    // the disposed scene or consume its next instruction.
                    Call("OnScenarioFaulted", quizExpectedHostError);
                    return ScenarioCommandResult.Completed();
                }, replace: true);
                return true;
            }
            if (stage != 205) return false;
            if (runtime.Status != ScenarioRuntimeStatus.Faulted) return true;
            Require(ReferenceEquals(runtime.Error, quizExpectedHostError), "The host lost the original fault identity/type.");
            Require(!live.HasScheduledEventCheckpoint && Get<LovePlusLoverQuizActivity>("loverQuizActivity") == null &&
                Get<LovePlusLoverScheduledSkinshipSession>("scheduledInteraction") == null,
                "Faulted study retained its timer, activity or scheduled owner.");
            Require(JsonConvert.SerializeObject(live.ScenarioState.CaptureSnapshot()) == quizReadyState &&
                JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(live.Progression,
                    live.ScenarioState, 1, DateTimeOffset.UnixEpoch).progression) == quizReadyProgression,
                "A failed study or late timer callback changed its rolled-back state.");
            if (quizFaultVerifyAt == 0)
            {
                var disposed = false;
                try { quizFaultActivity.Costume.Start(); } catch (ObjectDisposedException) { disposed = true; }
                Require(disposed && !quizFaultActivity.Costume.Advance(), "Faulted costume clock remained executable.");
                quizFaultVerifyAt = UnityEditor.EditorApplication.timeSinceStartup + .4;
            }
            if (UnityEditor.EditorApplication.timeSinceStartup < quizFaultVerifyAt) return true;
            Require(live.TryLoad() && JsonConvert.SerializeObject(live.ScenarioState.CaptureSnapshot()) == quizReadyState,
                "The last selected disk checkpoint was changed by a failed study.");
            Require(JsonConvert.SerializeObject(live.StoryMode.LoverDiary.CaptureCurrentSnapshot()) ==
                JsonConvert.SerializeObject(quizCheckpoint.story_mode.lover_current_diary),
                "A failed study published a partial daily archive to disk.");
            quizFaultObserved = true; Capture("expected-study-fault-preserved-boundary"); Finish(); return true;
        }

        private static void ObserveScheduledQuizReward()
        {
            var runtime = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
            if (runtime == null || ReferenceEquals(runtime, quizObservedRuntime)) return;
            quizObservedRuntime = runtime;
            runtime.NativeCommandExecuted += (context, result) =>
            {
                var id = context.Operation.function_id;
                if (id == 88 || id == 263 || id == 279 || id == 371 || id == 372)
                    quizRewardGates.Add(new { id, arguments = context.Arguments, result = result.ReturnValue });
                if (id == 279 && context.Arguments.Count > 0 && context.RequireLastArgument() == 4)
                    quizKissRequested = true;
            };
        }

        private static void StartQuizUnderTest(LovePlusPersistentSession live)
        {
            if (!quizScheduled) { Call("StartLoverQuiz"); return; }
            if (!quizCancelled)
            {
                var scheduler = Get<LovePlusStoryModeSession>("storyModeSession");
                var variant = LovePlusFriendModeNativeRules.ScriptNumberForCharacterType((uint)quizGirl,
                    live.Progression.LoverMode.CharacterType.Value);
                var high = new[] { 0x1403a900u, 0x0b03a900u, 0x0103a900u }[quizGirl];
                var token = ((ulong)high << 32) | ((ulong)quizParent << 24) | ((ulong)variant << 16);
                //Explicit selected descriptor, not a fabricated earned time grant.
                var planning = new LovePlusLoverSchedulePlanningSession(live.Progression, live.ScenarioState,
                    scheduler.LoverCurrentDay, (state, plan) =>
                    {
                        var rows = new IReadOnlyList<LovePlusLoverScheduleCandidate>[4];
                        var category = quizParent == 2 ? (byte)2 : quizParent == 0 ? (byte)12 : (byte)15;
                        for (var slot = 0; slot < 4; slot++) rows[slot] = new[] { new LovePlusLoverScheduleCandidate(slot == 0 ? category : (byte)0) };
                        return rows;
                    });
                int?[] costs = null;
                if (quizParent == 2)
                {
                    var spot = LovePlusLoverOutingMap.Catalogue.First(row => row.Spot == 1);
                    planning.Select(0, 0, spot.Variant, spot.Extra);
                    costs = new int?[] { spot.Cost, null, null, null };
                }
                Require(planning.TryCommit(costs, null, out _), "Study schedule fixture could not commit its real plan.");
                Require(scheduler.TryBeginDueLoverAction(quizClock, (state, day, slot, time) =>
                    new LovePlusLoverScheduleEvent(3, 17, token, time), out quizSelected, out _) && scheduler.IsExecutingLoverAction,
                    "Study parent failed to acquire the actual due-action boundary.");
                quizReadyState = JsonConvert.SerializeObject(live.ScenarioState.CaptureSnapshot());
                quizReadyProgression = JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(live.Progression,
                    live.ScenarioState, 1, DateTimeOffset.UnixEpoch).progression);
            }
            Call("StartScheduledStoryEvent", quizSelected);
            quizInteractionDriver = new LovePlusRenewalUiInputDriver(host, Capture);
            Require(live.HasScheduledEventCheckpoint, "Study parent entered without its full checkpoint.");
            quizCheckpoint = InMemoryCheckpoint(live);
            // Write a recovery fixture explicitly to exercise the old saved-boundary reader.
            new LovePlusJsonSaveStore(Path.Combine(output, "saves")).Save(live.SlotName, quizCheckpoint);
            File.WriteAllText(Path.Combine(output, "study-selected-checkpoint.json"),
                JsonConvert.SerializeObject(quizCheckpoint, Formatting.Indented));
        }

        private static void CancelScheduledQuizUnderTest(LovePlusPersistentSession live)
        {
            var owner = Get<LovePlusLoverScheduledSkinshipSession>("scheduledInteraction");
            var activity = Get<LovePlusLoverQuizActivity>("loverQuizActivity");
            var runtime = Get<ScenarioRuntimeDriver>("scenarioDriver").Runtime;
            Require(owner != null && activity != null && ReferenceEquals(runtime.LoverScriptProcess, owner.Process) &&
                ReferenceEquals(runtime.LoverSkinshipHost, owner.Host) && runtime.LoverDateStageContext == null,
                "Study activity replaced its actual scheduled interaction or borrowed DatePlay.");
            Call("StopOriginalScenario", false);
            Require(!live.HasScheduledEventCheckpoint && Get<LovePlusLoverQuizActivity>("loverQuizActivity") == null &&
                Get<LovePlusLoverScheduledSkinshipSession>("scheduledInteraction") == null,
                "Cancelled study retained an activity/interaction/checkpoint.");
            Require(JsonConvert.SerializeObject(live.ScenarioState.CaptureSnapshot()) == quizReadyState &&
                JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(live.Progression,
                    live.ScenarioState, 1, DateTimeOffset.UnixEpoch).progression) == quizReadyProgression,
                "Study parent cancellation leaked relationship, appearance, count or RNG writes.");
            //Retry the real persisted selected boundary, in this isolated save root.
            new LovePlusJsonSaveStore(Path.Combine(output, "saves")).Save(live.SlotName, quizCheckpoint);
            Require(live.TryLoad(), "Study checkpoint did not reload.");
            Call("RecreateStoryModeSession");
        }
    }
}
