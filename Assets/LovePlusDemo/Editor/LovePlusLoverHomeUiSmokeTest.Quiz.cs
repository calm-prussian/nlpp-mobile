using System;
using System.Collections.Generic;
using System.Linq;
using LovePlus.Scenario;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static bool testQuizOnly, quizCorrect, quizCancelled, quizCostume, quizCostumeSkipped, quizMeal, quizPhoto, quizMealDiagnostic;
        private static int quizGirl, quizAnswers, quizFeeling, quizPointerWaits;
        private static readonly DateTime quizClock = new DateTime(2026, 10, 30, 9, 0, 0);
        private static uint[] quizInitialRandom;
        private static string quizInitialLover;
        private static double quizNextStatus, quizMealCaptureAt;
        private static ScenarioRuntime quizNameRuntime;
        private static UnityScenarioPresentationSink quizChoiceSink;
        private static bool quizRepeatPrompt;
        private static bool quizCostumeWaitObserved;
        private static int quizNameBindings;
        private static LovePlus.Scenario.Editor.NativeNameVoiceSmokeTest.SceneNameBindingProbe quizNames;
        private static object QuizReport => new { testQuizOnly, quizGirl, quizCorrect, quizCancelled, quizAnswers,
            quizCostume, quizCostumeSkipped, quizCostumeWaitObserved, quizMeal, quizPhoto, quizMealDiagnostic, quizScheduled, quizParent, quizFeeling,
            quizKissRequested, quizRewardGates, quizPointerWaits, quizFaultCase, quizFaultInjected, quizFaultObserved, quizNameBindings,
            interaction = quizScheduled ? quizInteractionDriver : null };
        public static void RunQuizFromCommandLine()
        {
            Run(false);
            testQuizOnly = true;
            quizGirl = int.TryParse(Environment.GetEnvironmentVariable("LOVEPLUS_QUIZ_UI_GIRL"), out var girl) ? girl : 0;
            Require(quizGirl >= 0 && quizGirl < 3, "Invalid quiz girl.");
            quizFeeling = int.TryParse(Environment.GetEnvironmentVariable("LOVEPLUS_QUIZ_UI_FEELING"), out var feeling) ? feeling : 192;
            Require(quizFeeling == 128 || quizFeeling == 192 || quizFeeling == 255, "Invalid explicit Quiz feeling fixture.");
            quizCorrect = Environment.GetEnvironmentVariable("LOVEPLUS_QUIZ_UI_WRONG") != "1";
            quizCancelled = quizCostume = quizCostumeSkipped = quizMeal = quizPhoto = false;
            quizCostumeWaitObserved = false;
            quizAnswers = quizPointerWaits = 0; quizNextStatus = 0; quizMealCaptureAt = 0;
            quizNameRuntime = null; quizNameBindings = 0; quizNames = null;
            StopQuizChoiceObserver(); quizRepeatPrompt = false;
            quizMealDiagnostic = Environment.GetEnvironmentVariable("LOVEPLUS_QUIZ_UI_FOOD_ONLY") == "1";
        }
        private static void ObserveQuizChoices(IReadOnlyList<SceneChoiceCandidate> choices)
        {
            //Original t015 repeat prompt: p900 records21/22 are repeat/finish.
            quizRepeatPrompt = choices.Count == 2 &&
                choices[0].RecordId == "lp2:script:p900:object:0000:record:021" &&
                choices[1].RecordId == "lp2:script:p900:object:0000:record:022";
        }

        private static void StopQuizChoiceObserver()
        {
            if (quizChoiceSink != null) quizChoiceSink.ChoicesRequested -= ObserveQuizChoices;
            quizChoiceSink = null;
        }

        private static void TickQuizOnly(LovePlusPersistentSession live, GameObject home)
        {
            if (quizScheduled) { ObserveScheduledQuizReward(); quizInteractionDriver?.Tick(); }
            if (EditorApplication.timeSinceStartup >= quizNextStatus)
            {
                quizNextStatus = EditorApplication.timeSinceStartup + 20;
                Debug.Log("LOVEPLUS_QUIZ_UI_PROGRESS stage=" + stage + " answers=" + quizAnswers + " wait=" + Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime?.PendingTicket?.Label);
            }
            if (EditorApplication.timeSinceStartup < nextInput) return;
            nextInput = EditorApplication.timeSinceStartup + .12;
            if (Get<LovePlusStoryModeSession>("storyModeSession")?.IsExecutingLoverHomeInterrupt == true)
            {
                var homeVm = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
                Require(homeVm?.Status != ScenarioRuntimeStatus.Faulted, "Home event around Quiz failed: " + homeVm?.Error);
                if (homeVm?.PendingTicket?.Kind == ScenarioTicketKind.Dialogue) Call("OnScenarioAdvance");
                else if (homeVm?.PendingTicket?.Kind == ScenarioTicketKind.Choice)
                {
                    var button = UnityEngine.Object.FindObjectsOfType<Button>().FirstOrDefault(value => value.name == "Scenario Choice 1");
                    if (button != null) TryClick(button);
                }
                return;
            }
            if (stage == 1 || stage == 202)
            {
                if ((!quizScheduled || stage == 1) && (home == null || !home.activeInHierarchy)) return;
                if (stage == 1 && (!live.CanSave || live.StoryMode.Phase != LovePlusStoryModePhase.LoverHome ||
                    Get<bool>("scenarioSessionActive"))) return;
                quizInitialRandom = live.ScenarioState.CaptureRandomState();
                quizInitialLover = Newtonsoft.Json.JsonConvert.SerializeObject(live.Progression.LoverMode.CaptureSnapshot());
                StartQuizUnderTest(live); stage = stage == 1 ? 201 : 203; return;
            }
            var transaction = Get<LovePlusLoverQuizTransaction>("loverQuizTransaction");
            if (stage == 203 && home != null && home.activeInHierarchy && transaction == null &&
                (!quizScheduled || !live.HasScheduledEventCheckpoint))
            {
                var stats = new LovePlusLoverStatisticsState(live.ScenarioState);
                Require(quizCancelled && quizAnswers >= 3 && stats.TryRead(203, 0, out var count) && count == 1,
                    "Quiz entry/count/cancellation did not complete.");
                Require(stats.TryReadQuizPreviousCount(out var previous) && previous == 0 && stats.TryReadLastQuizClock(out var clock) &&
                    clock.year == 2026 && clock.month == 10 && clock.day == 30 && clock.hour == 9,
                    "Quiz did not use its actual captured script clock/previous count.");
                Require(!quizCorrect || quizScheduled || quizCostume && quizCostumeSkipped && quizCostumeWaitObserved && quizPhoto,
                    "Correct-answer route did not render costume reactions and a captured photograph.");
                Require(!quizScheduled || !quizKissRequested || quizInteractionDriver?.SuccessfulKissStages > 0,
                    "Scheduled Quiz requested a kiss reward but completed no actual successful input.");
                Require(!quizScheduled || Environment.GetEnvironmentVariable("LOVEPLUS_QUIZ_UI_REQUIRE_KISS") != "1" ||
                    quizKissRequested && quizInteractionDriver?.SuccessfulKissStages > 0,
                    "Explicit mature fixture did not reach and complete its actual kiss reward.");
                // Completed activities stay in memory until the player saves at Home.
                Require((bool)Call("TrySavePersistentSession", "quiz-qa-manual-save"), "Could not save the completed quiz.");
                Require(live.TryLoad() && new LovePlusLoverStatisticsState(live.ScenarioState).TryRead(203, 0, out count) && count == 1,
                    "Quiz result failed complete-return disk reload.");
                quizNames.VerifyReleased(Get<UnityScenarioPresentationSink>("scenarioPresentation"));
                Require(quizNameBindings >= 2, "Quiz cancel/re-entry did not create separate name owners.");
                Capture("quiz-returned-and-reloaded"); Finish(); return;
            }
            var vm = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
            if (vm == null) return;
            //The async scheduled load can still expose the completed Home VM.
            //Wait for this activity's real owner before checking its bindings.
            if (quizScheduled && (stage == 201 || stage == 203) &&
                Get<LovePlusLoverQuizActivity>("loverQuizActivity") == null) return;
            if (!ReferenceEquals(quizNameRuntime, vm))
            {
                var lover = transaction?.Lover ?? live.Progression.LoverMode;
                quizNames = new LovePlus.Scenario.Editor.NativeNameVoiceSmokeTest.SceneNameBindingProbe(
                    Get<UnityScenarioPresentationSink>("scenarioPresentation"), Get<LovePlusDialogueTextResolver>("dialogueTextResolver"),
                    vm.GameState, lover, live.StoryMode.Profile, vm.ScriptInputClock.Value);
                if (quizChoiceSink == null)
                {
                    quizChoiceSink = Get<UnityScenarioPresentationSink>("scenarioPresentation");
                    quizChoiceSink.ChoicesRequested += ObserveQuizChoices;
                }
                quizNameRuntime = vm; quizNameBindings++;
            }
            if (quizScheduled && TickExpectedQuizFault(live, vm)) return;
            Require(vm.Status != ScenarioRuntimeStatus.Faulted, "Quiz VM failed: " + vm.Error);
            var ticket = vm.PendingTicket;
            if (stage == 201 && ticket?.Label == "quizShow")
            {
                Capture("quiz-before-cancel", VerifyQuestionAboveAnswers);
                if (quizScheduled) { CancelScheduledQuizUnderTest(live); quizCancelled = true; stage = 202; return; }
                Require(quizInitialRandom.SequenceEqual(live.ScenarioState.CaptureRandomState()),
                    "Uncommitted Quiz changed live RNG before returning to Home.");
                Require(quizInitialLover == Newtonsoft.Json.JsonConvert.SerializeObject(live.Progression.LoverMode.CaptureSnapshot()),
                    "Uncommitted Quiz appearance/relationship changed the actual live Lover.");
                var exit = Get<GameObject>("loverQuizExit");
                if (!TryClick(exit.GetComponentInChildren<Button>())) return;
                Require(new LovePlusLoverStatisticsState(live.ScenarioState).TryRead(203, 0, out var count) && count == 0,
                    "Cancelled Quiz published its live count.");
                //The actual Home re-entry selects its SD/menu and legitimately consumes its own RNG.
                //The isolated transaction stream is checked before that normal return callback.
                quizNames.VerifyReleased(Get<UnityScenarioPresentationSink>("scenarioPresentation"));
                quizCancelled = true; stage = 202; return;
            }
            //212 now uses its real registered native1/AllPresentation wait.
            //Feed the same body pointer while that actual touch request is0;
            //do not complete the wrapper ticket or bypass another input mask.
            var registeredTouch = ticket?.Kind == ScenarioTicketKind.AllPresentation &&
                vm.RegisteredAsyncCommands.Contains(212u) &&
                Get<UnityScenarioTouchSink>("touchPresentation").GetLastTouchStatus(vm) == 0;
            if ((ticket?.Kind == ScenarioTicketKind.Touch || registeredTouch) && !ReferenceEquals(ticket,
                Get<LovePlusLoverScheduledSkinshipSession>("scheduledInteraction")?.Host.ResultTicket))
            {
                if (ScenarioTouchUiDriver.TryPressBody(Get<UnityScenarioTouchSink>("touchPresentation"))) quizPointerWaits++;
                return;
            }
            var activity = Get<LovePlusLoverQuizActivity>("loverQuizActivity");
            if (activity?.Costume.IsActive == true && vm.RegisteredAsyncCommands.Contains(369u) && ticket != null)
            {
                Require(IsRegisteredCostumeWait(vm), "Quiz costume used an independent wait ticket.");
                quizCostumeWaitObserved = true;
            }
            if (activity?.Costume.IsActive == true && activity.Costume.Reaction >= 1 && ticket?.Kind == ScenarioTicketKind.Dialogue && !quizCostume)
            {
                quizCostume = true; Capture("quiz-costume-reaction");
            }
            if (activity?.Costume.IsActive == true && activity.Costume.SkipIconEnabled && quizCostume && !quizCostumeSkipped)
            {
                var skip = Get<GameObject>("loverQuizCostumeSkip");
                if (skip != null && skip.activeInHierarchy && TryClick(skip.GetComponentInChildren<Button>())) quizCostumeSkipped = true;
            }
            if (!quizMeal && activity?.FoodManager.FoodsetPresentationReady == true && ticket?.Kind == ScenarioTicketKind.Dialogue)
            {
                if (quizMealCaptureAt == 0)
                {
                    Capture("quiz-home-cooking-first-frame");
                    quizMealCaptureAt = EditorApplication.timeSinceStartup + 1;
                    return;
                }
                if (EditorApplication.timeSinceStartup < quizMealCaptureAt) return;
                Require(Get<LovePlusLoverFoodPresenter>("loverDateFoodPresenter")?.PresentedPartCount > 0, "Quiz meal published without actual models.");
                quizMeal = true; Capture("quiz-home-cooking");
                if (quizMealDiagnostic)
                {
                    LovePlusScenarioCapture.Capture(host, output, "quiz-food-diagnostic", 720, 1280, ProbeQuizFoodOcclusion);
                    var models = Get<LovePlusExternalModelCommandSession>("scenarioFashionSession");
                    try { LovePlusCharacterClipSmokeTest.VerifyPublication(Get<Transform>("originalCharacterCoordinateRoot").gameObject, models); }
                    finally { models.BindCharacterCamera(Get<Camera>("worldCamera")); }
                    Finish(); return;
                }
            }
            if (ticket?.Label == "lover-photography")
            {
                var photo = Get<LovePlusPhotographySession>("loverPhotography");
                if (photo == null || !photo.IsReady) return;
                if (!quizPhoto)
                {
                    Capture("quiz-photography-ready");
                    var shutter = Get<Canvas>("canvas").GetComponentsInChildren<Button>().Single(button => button.name == "Photography Shutter");
                    if (!CaptureQuizPhotograph(shutter)) return;
                    Require(photo.CompletedPhotographs == 1, "Quiz shutter did not save its actual PNG.");
                    quizPhoto = true; return;
                }
                var finish = Get<Canvas>("canvas").GetComponentsInChildren<Button>().Single(button => button.name == "Photography Finish");
                TryClick(finish); return;
            }
            if (ticket?.Kind == ScenarioTicketKind.Dialogue || vm.Status == ScenarioRuntimeStatus.Completed) Call("OnScenarioAdvance");
            else if (ticket?.Kind == ScenarioTicketKind.Choice)
            {
                //Exercise the existing costume/photo reward requirements before
                //taking the original finish option; never manufacture a reward.
                var rewardsCovered = !quizCorrect || quizScheduled || quizCostume && quizCostumeSkipped && quizPhoto;
                var choice = quizRepeatPrompt && rewardsCovered ? 2 : 1;
                if (ticket.Label == "quizShow")
                {
                    var question = Get<GameObject>("loverQuizQuestionRoot");
                    var label = question != null ? question.GetComponentInChildren<Text>() : null;
                    Require(label != null && !string.IsNullOrWhiteSpace(label.text) && label.preferredHeight <= label.rectTransform.rect.height + 1,
                        "Quiz question is absent or clipped above its answers.");
                    var correct = LovePlusLoverQuizRuntime.Session(vm).CorrectChoiceIndex;
                    choice = quizCorrect ? correct + 1 : (correct + 1) % (int)ticket.Payload + 1;
                }
                var button = Get<Canvas>("canvas").GetComponentsInChildren<Button>().FirstOrDefault(value =>
                    value.name == "Scenario Choice " + choice && value.IsActive() && value.IsInteractable());
                if (button != null && TryClick(button) && ticket.Label == "quizShow") quizAnswers++;
            }
        }

        private static void VerifyQuestionAboveAnswers()
        {
            var question = (RectTransform)Get<GameObject>("loverQuizQuestionRoot").transform;
            var canvas = Get<Canvas>("canvas");
            var badge = (RectTransform)Get<GameObject>("dialogueRoot").transform.Find("Original Top Bar/Season Badge");
            var badgeBottom = canvas.transform.InverseTransformPoint(badge.TransformPoint(0, badge.rect.yMin, 0)).y;
            var questionTop = canvas.transform.InverseTransformPoint(question.TransformPoint(0, question.rect.yMax, 0)).y;
            var badgeGap = badgeBottom - questionTop;
            var text = question.GetComponentInChildren<Text>();
            Require(badgeGap >= 8 && text.preferredHeight <= text.rectTransform.rect.height + 1 &&
                question.rect.height - text.preferredHeight <= 23,
                "Quiz question must clear the season badge and fit its wrapped text.");
            var bottom = canvas.transform.InverseTransformPoint(question.TransformPoint(0, question.rect.yMin, 0)).y;
            var buttons = canvas.GetComponentsInChildren<Button>().Where(b => b.name.StartsWith("Scenario Choice ")).ToArray();
            Require(buttons.Length >= 2, "Missing quiz answers during portrait capture.");
            foreach (var button in buttons)
            {
                var row = (RectTransform)button.transform;
                var top = canvas.transform.InverseTransformPoint(row.TransformPoint(0, row.rect.yMax, 0)).y;
                Require(bottom - top >= 9, "Quiz answers are too close to the question at this viewport size.");
            }
            Debug.Log($"LOVEPLUS_QUIZ_FRAME: size={question.rect.size}, badgeGap={badgeGap:F1}, textHeight={text.preferredHeight:F1}");
        }

        private static bool IsRegisteredCostumeWait(ScenarioRuntime runtime) =>
            runtime.RegisteredAsyncCommands.Contains(369u) &&
            Get<ScenarioAllPresentationBarrier>("allPresentationBarrier").OwnsScopedWait(runtime, runtime.PendingTicket);
    }
}
