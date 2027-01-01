using System;
using System.Collections.Generic;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusLoverQuizTransaction loverQuizTransaction;
        private LovePlusLoverQuizActivity loverQuizActivity;
        private LovePlusLoverDateTextScope loverQuizText;
        private LovePlusLoverPlayerNameSession loverQuizVoiceNames;
        private GameObject loverQuizCostumeSkip;
        private GameObject loverQuizExit;
        private bool loverQuizBackgroundBound;
        private GameObject loverQuizQuestionRoot;

        private void StartLoverQuiz()
        {
            try
            {
                ObserveLoverHomeClock();
                var lover = persistentSession.Progression.LoverMode;
                if (!lover.IsActive || !lover.CharacterType.HasValue)
                    throw new InvalidOperationException("此存档缺少恋人性格记录。");
                if (!EnsureScriptBankCatalogLoaded()) throw new InvalidOperationException("问答剧情资源尚未就绪。");
                var variant = LovePlusFriendModeNativeRules.ScriptNumberForCharacterType((uint)lover.GirlId,
                    lover.CharacterType.Value);
                if (variant < 1 || variant > 3) throw new InvalidOperationException("恋人性格无法匹配原版问答剧情。");
                var high = new[] { 0x1403a900u, 0x0b03a900u, 0x0103a900u }[lover.GirlId];
                var token = ((ulong)high << 32) | 0x07000000u | ((ulong)variant << 16);
                var loaded = LovePlusScenarioPlayerLoader.LoadRoute(scriptBankScan, scriptBankCatalog, token);
                // Load before switching screens so missing extracted text leaves the home usable.
                LovePlusLoverQuizCatalog.Load();
                loverQuizTransaction = new LovePlusLoverQuizTransaction(persistentSession.ScenarioState, lover);
                var scene = new LovePlusDemoSceneDefinition("lover-quiz", "lover-quiz", loaded.Entry.sceneId,
                    loaded.ScenarioObject.index, loaded.Entry.script + ".scenario.json.gz", "问答", "一起答题",
                    presentsChoice: true, startsWithCharacter: true, includedInStoryRoute: false,
                    visibleInSceneSelect: false, openingCharacter: lover.GirlId);
                StartScene(scene, DemoPlayMode.LoverQuiz, 0, "lover-quiz", loaded);
            }
            catch (Exception exception)
            {
                loverQuizTransaction = null;
                ShowLoverHome();
                loverHomeStatus.text = "问答暂时无法打开：" + exception.Message;
                Debug.LogWarning("LOVEPLUS_LOVER_QUIZ_START_FAILED: " + exception);
            }
        }

        private ScenarioGameState CreateLoverQuizScenarioState() => loverQuizTransaction?.State ??
            throw new InvalidOperationException("Missing Lover quiz transaction.");

        private void ConfigureLoverQuizRuntime(NativeCommandRegistry commands)
        {
            if (activePlayMode != DemoPlayMode.LoverQuiz || loverQuizTransaction == null) return;
            var runtime = scenarioDriver.Runtime;
            if (!ReferenceEquals(runtime.GameState, loverQuizTransaction.State))
                throw new InvalidOperationException("Quiz runtime must use its transaction clone.");
            var backgroundStates = new int[3];
            for (var girl = 0; girl < 3; girl++)
            {
                var type = girl == loverQuizTransaction.Lover.GirlId
                    ? loverQuizTransaction.Lover.CharacterType.Value
                    : persistentSession.Progression.Relationship((uint)girl).CharacterType;
                backgroundStates[girl] = LovePlusLoverQuizContext.BackgroundVariant(girl, type);
            }
            backgroundPresentation.ConfigureStateBytes(backgroundStates[0], backgroundStates[1], backgroundStates[2]);
            loverQuizBackgroundBound = true;
            var date = storyModeSession.CreateLoverSpotVisitContext(false).Date;
            LovePlusLoverQuizContext.ConfigureStandalone(commands, runtime, loverQuizTransaction.Lover,
                new LovePlusFriendSpotVisitContext(date, lover: loverQuizTransaction.Lover,
                    nativeDateContextPresent: false), persistentSession.Progression.ProfileConfessionDate);
            loverQuizText?.Dispose();
            loverQuizText = new LovePlusLoverDateTextScope(dialogueTextResolver, LovePlusFriendMailTextCatalog.LoadFromResources());
            BindLoverCallingNameText(loverQuizText, runtime.GameState, loverQuizTransaction.Lover, persistentSession.StoryMode.Profile);
            loverQuizText.SetStageClock(LovePlusLoverDateStageRules.Clock.FromDateTime(
                CurrentLoverScriptTime ?? throw new InvalidOperationException("Quiz script clock is absent.")));
            BindSceneCallingNameVoice(ref loverQuizVoiceNames, loverQuizText,
                runtime.GameState, loverQuizTransaction.Lover, persistentSession.StoryMode.Profile);
            LovePlusQuizCommands.BindText(runtime, loverQuizText, LovePlusFriendMailTextCatalog.LoadFromResources());
            ConfigureLoverQuizActivity(commands, loverQuizTransaction.Lover, loverQuizText.SetNativeSlot);
            var activity = loverQuizActivity;
            loverQuizExit = CreateRectObject("Quiz Exit", safeAreaRoot);
            SetRect((RectTransform)loverQuizExit.transform, Vector2.zero, Vector2.zero);
            LovePlusUiOverlayLayer.Apply(loverQuizExit, canvas);
            CreateSizedTextButton(loverQuizExit.transform, "退出问答", new Vector2(84, 192), new Vector2(76, 30), 11, () =>
            {
                if (!ReferenceEquals(loverQuizActivity, activity)) return;
                loverQuizTransaction = null;
                StopOriginalScenario(); ShowLoverHome();
                loverHomeStatus.text = "已取消本次问答，原有进度已保留。";
            });
        }

        private void ConfigureLoverQuizActivity(NativeCommandRegistry commands, LovePlusLoverModeState lover,
            Action<int, string> setTextSlot)
        {
            //The portable Quiz's original parent/Draw sharing is not proved.
            ForgetLoverHomeRecipeMenu();
            //Embedded Quiz still uses its scheduled scene's text owner. The
            //independent Quiz scene already retired Home observations on entry.
            var runtime = scenarioDriver.Runtime;
            loverQuizActivity?.Dispose();
            loverQuizActivity = new LovePlusLoverQuizActivity(commands, runtime, lover,
                IsDeferredScene ? loverDeferred.Story.LoverCurrentDay : storyModeSession.LoverCurrentDay,
                value => PresentLoverDateFood(value, true),
                value => PresentLoverDateFood(value, false),
                () => unchecked((ulong)(System.Diagnostics.Stopwatch.GetTimestamp() *
                    (1000000000.0 / System.Diagnostics.Stopwatch.Frequency))),
                selector => audioPresentation?.PlayFrameSynchronizedEffect(selector), setTextSlot);
            loverQuizActivity.FoodManager.BindRegisteredLoadWait(CreateRegisteredFoodLoadWait);
            loverQuizActivity.BindRegisteredFoodKvsWait(CreateRegisteredFoodKvsWait);
            loverQuizActivity.Costume.BindRegisteredWait(CreateRegisteredCostumeWait);
            loverQuizActivity.Costume.BindSkipIcon(screenPresentation);
            loverQuizActivity.FoodInput.BindReadinessPhase(loverFoodReadinessPhase);
            loverQuizActivity.FoodInput.BindRegisteredWait(CreateRegisteredFoodInputWait);
            var photographyActivity = loverQuizActivity;
            loverQuizActivity.Photography.Configure(commands, cameraPresentation.SetPhotographyCamera,
                PrepareLoverPhotography, WaitForLoverPhotography, StopLoverPhotography, WaitForLoverPhotographyReady,
                backgroundPresentation.ResetPhotographyPositions, ApplyLoverPhotographyStudio, c =>
                {
                    if (photographyActivity.IsDisposed || !ReferenceEquals(photographyActivity, loverQuizActivity) ||
                        !ReferenceEquals(c.Runtime, runtime) || !ReferenceEquals(runtime, scenarioDriver?.Runtime) ||
                        !ReferenceEquals(c.GameState, runtime.GameState))
                        throw new InvalidOperationException("Photography command belongs to a retired Quiz activity.");
                });
            LovePlusQuizCommands.ConfigureSession(runtime, lover, null,
                text => dialogueTextResolver.Resolve(text, false).Text,
                () =>
                {
                    if (photographyActivity.IsDisposed || !ReferenceEquals(photographyActivity, loverQuizActivity) ||
                        !ReferenceEquals(scenarioDriver?.Runtime, runtime))
                        throw new InvalidOperationException("Quiz command belongs to a retired activity.");
                });
            runtime.RejectGenericPortableCommands = true;
        }

        private void ConfigureScheduledLoverQuizRuntime(NativeCommandRegistry commands,
            LovePlusLoverScheduledSkinshipSession interaction)
        {
            if (IsSkipActionScene) return;
            if (IsDeferredScene)
            {
                if (loverDeferred.Subtype != 0x11) return;
            }
            else
            {
                if (storyModeSession?.IsExecutingLoverAction != true) return;
                var selected = storyModeSession.CurrentExecutingEvent;
                if (selected?.Type != 3 || selected.Subtype != 0x11) return;
            }
            var runtime = scenarioDriver.Runtime;
            var lover = ScheduledLoverProgression.LoverMode;
            var clock = CurrentLoverScriptTime.Value;
            runtime.BindScriptClock(clock);
            LovePlusLoverQuizCatalog.Load();
            var date = new LovePlusOriginalCalendarDate(clock.Year, clock.Month, clock.Day, LovePlusOriginalCalendarDateSeed.Id);
            LovePlusLoverQuizContext.ConfigureScheduled(commands, runtime, lover,
                new LovePlusFriendSpotVisitContext(date, lover: lover, nativeDateContextPresent: false),
                ScheduledLoverProgression.ProfileConfessionDate);
            ConfigureLoverQuizActivity(commands, lover, scheduledItemText.SetNativeSlot);
            interaction.GuardSceneCommands(commands, 83, 84, 85, 86, 87, 88, 89, 90, 91, 92, 141, 355, 372);
        }

        private bool TryCompleteLoverQuiz(uint returnValue)
        {
            if (activePlayMode != DemoPlayMode.LoverQuiz || loverQuizTransaction == null) return false;
            scenarioRuntimeCompleted = true;
            scenarioRunSucceeded = true;
            var parameterRuntime = scenarioDriver.Runtime;
            var parameterOwner = CurrentRelationshipParameterOwner();
            ValidateRelationshipParameterCommit(parameterRuntime, parameterOwner);
            loverQuizTransaction.Commit(scenarioDriver.Runtime);
            CommitRelationshipParameters(parameterRuntime, parameterOwner);
            persistentSession.CompleteEvent();
            loverQuizTransaction = null;
            StopOriginalScenario();
            ShowLoverHome();
            return true;
        }

        // Quiz emits the question immediately before its answer choices. Keep it
        // separate from the dialogue window which the choice presenter hides.
        private bool ShowLoverQuizQuestion(SceneDialogueLine line)
        {
            HideLoverQuizQuestion();
            if (line?.RecordId == null || !line.RecordId.StartsWith("quiz:", StringComparison.Ordinal))
                return false;
            loverQuizQuestionRoot = CreateRectObject("Quiz Question", safeAreaRoot);
            var questionOverlay = loverQuizQuestionRoot.AddComponent<Canvas>();
            questionOverlay.overrideSorting = true;
            questionOverlay.sortingOrder = (canvas != null ? canvas.sortingOrder : 10) + 1;
            var frame = (RectTransform)loverQuizQuestionRoot.transform;
            frame.anchorMin = new Vector2(0, 1);
            frame.anchorMax = Vector2.one;
            frame.pivot = new Vector2(.5f, 1);
            // The season disc extends nine units below the header.
            frame.anchoredPosition = new Vector2(0, -ScenarioTopBarHeight - 19);
            frame.sizeDelta = new Vector2(-24, 30);
            var panel = loverQuizQuestionRoot.AddComponent<LovePlusRoundedRectGraphic>();
            panel.ConfigureBorder(9, 1.2f, new Color32(243, 247, 249, 238), .45f);
            panel.color = new Color32(27, 32, 39, 218);
            panel.raycastTarget = false;
            var label = AddText("Question", frame, line.Text, 12, Color.white,
                Vector2.zero, Vector2.zero, TextAnchor.MiddleLeft);
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = new Vector2(12, 7);
            label.rectTransform.offsetMax = new Vector2(-12, -7);
            label.raycastTarget = false;
            label.supportRichText = false;
            EndScenarioLoadingPresentation();
            return true;
        }

        private void HideLoverQuizQuestion()
        {
            if (loverQuizQuestionRoot == null) return;
            loverQuizQuestionRoot.SetActive(false);
            Destroy(loverQuizQuestionRoot);
            loverQuizQuestionRoot = null;
        }

        private bool ShowLoverQuizChoices(IReadOnlyList<SceneChoiceCandidate> choices)
        {
            // Answer rows retain the question; unrelated choices clear it.
            if (choices == null || choices.Count == 0 ||
                choices[0].RecordId == null || !choices[0].RecordId.StartsWith("quiz:", StringComparison.Ordinal))
                HideLoverQuizQuestion();
            else if (loverQuizQuestionRoot != null)
            {
                dialoguePresenter.ShowScenarioChoices(choices, OnScenarioChoiceSelected);
                dialoguePresenter.LayoutQuizQuestion((RectTransform)loverQuizQuestionRoot.transform);
                return true;
            }
            if (!LovePlusLoverQuizMenu.IsRelationshipSubjectMenu(choices)) return false;
            if (LovePlusLoverRelationshipQuiz.IsAvailable(loverQuizTransaction?.State ?? activeScenarioState,
                loverQuizTransaction?.Lover ?? (loverQuizActivity == null ? null : persistentSession.Progression.LoverMode),
                persistentSession.Progression.ProfileConfessionDate))
                dialoguePresenter.ShowScenarioChoices(choices, OnScenarioChoiceSelected);
            else dialoguePresenter.ShowScenarioChoices(choices, OnScenarioChoiceSelected, 5, "（缺少历史记录）");
            return true;
        }

        private ScenarioAsyncTicket CreateRegisteredCostumeWait(LovePlusCosplayTimerSession timer) =>
            CreateRegisteredPresentationWait(null, null, taskNative: 369, taskPending: () => timer.IsActive && timer.Waiting);

        private void UpdateLoverQuizCostume()
        {
            var activity = loverQuizActivity;
            var kvsTicket = activity?.PendingKvsTicket;
            if (activity?.AdvanceKvs() == true && ReferenceEquals(scenarioDriver?.Runtime.PendingTicket, kvsTicket))
                scenarioDriver.ResumePending(activity.KvsResumeValue);
            var timer = activity?.Costume;
            var visible = timer?.IsActive == true && timer.SkipIconEnabled && screenPresentation.ShowsCostumeSkip;
            if (visible && loverQuizCostumeSkip == null)
            {
                loverQuizCostumeSkip = CreateTextButton(safeAreaRoot, "结束展示", new Vector2(0, -200),
                    () =>
                    {
                        var current = loverQuizActivity?.Costume;
                        if (current != null && screenPresentation.ShowsCostumeSkip) current.RequestSkip();
                    }).transform.parent.gameObject;
                LovePlusUiOverlayLayer.Apply(loverQuizCostumeSkip, canvas);
            }
            if (loverQuizCostumeSkip != null) loverQuizCostumeSkip.SetActive(visible);
            var ticket = timer?.PendingTicket;
            if (timer?.Advance() == true && ReferenceEquals(scenarioDriver?.Runtime.PendingTicket, ticket))
                scenarioDriver.ResumePending(timer.ResumeValue);
        }

        private void StopLoverQuizUi()
        {
            ReleaseSceneCallingNameVoice(ref loverQuizVoiceNames);
            HideLoverQuizQuestion();
            if (loverQuizExit != null) { Destroy(loverQuizExit); loverQuizExit = null; }
            if (loverQuizCostumeSkip != null) { Destroy(loverQuizCostumeSkip); loverQuizCostumeSkip = null; }
            if (loverQuizActivity != null)
            {
                if (ReferenceEquals(loverPhotography, loverQuizActivity.Photography)) StopLoverPhotography();
                loverQuizActivity.Dispose(); loverQuizActivity = null;
                loverDateFoodPresenter?.Dispose(); loverDateFoodPresenter = null;
                subscribedFoodManager = null;
                if (loverFoodPointer != null) { Destroy(loverFoodPointer.gameObject); loverFoodPointer = null; }
            }
            loverQuizText?.Dispose(); loverQuizText = null;
            if (loverQuizBackgroundBound)
            {
                backgroundPresentation.ConfigureStateBytes(-1, -1, -1);
                loverQuizBackgroundBound = false;
            }
        }
    }
}
