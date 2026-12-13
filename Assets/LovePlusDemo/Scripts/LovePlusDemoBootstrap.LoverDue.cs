using System;
using System.Collections;
using System.Collections.Generic;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private bool loverActionDispatching;
        private Image loverScheduleCover;
        private bool LoverScheduleTransitionActive => !ReferenceEquals(loverScheduleCover, null);
        private Action loverScheduleResultContinue;
        private LovePlusLoverHomeActionGrade loverHomeActionGrade = new LovePlusLoverHomeActionGrade();
        private byte? scheduledActionGrade;
        private byte? loverHomeActionCategory = 0;
        private LovePlusLoverHomeActionMap loverHomeActionMap = new LovePlusLoverHomeActionMap();
        private short? scheduledActionMap;
        private readonly LovePlusApplicationClockState applicationClock = new LovePlusApplicationClockState();
        private LovePlusLoverHomeFashionState loverHomeFashion;
        private LovePlusStoryModeSession loverHomeFashionSession;
        private uint loverHomeFashionVisualRevision;

        private void ObserveLoverHomeClock()
        {
            if (skipSession != null) return;
            var now = LoverLocalNow;
            EnsureLoverHomeFashion();
            storyModeSession.ObserveLoverClock(now, CreateLoverActionPicker(now), loverHomeFashion, applicationClock);
            ObserveLoverHomeActionContext(now);
            PublishLoverHomeFashion();
        }

        private void ResetLoverHomeScriptContext(bool preserveScriptText = false)
        {
            RetireHomeProcessPersonEyes();
            RetireAudioHomeMap();
            RetireHomeScenePresentation();
            ForgetLoverHomeRecipeMenu();
            if (!preserveScriptText) ForgetLoverHomeScriptText();
            loverHomeActionGrade = new LovePlusLoverHomeActionGrade();
            loverHomeActionMap = new LovePlusLoverHomeActionMap();
            scheduledActionMap = null; loverHomeActionCategory = 0;
        }

        private byte? ObserveLoverHomeActionContext(DateTime clock)
        {
            var day = storyModeSession.LoverCurrentDay;
            var slot = LovePlusLoverScheduleDirectory.SlotAt(clock);
            if (slot < 4) loverHomeActionCategory = day?.Plan != null && day.Date == clock.Date ? (byte?)day.Plan.Record(slot).Category : null;
            loverHomeActionMap.Observe(clock, day);
            return loverHomeActionGrade.Observe(clock, storyModeSession.LoverCurrentDay);
        }

        private void EnsureLoverHomeFashion()
        {
            if (!ReferenceEquals(loverHomeFashionSession, storyModeSession) || loverHomeFashion == null ||
                loverHomeFashion.Girl != persistentSession.Progression.LoverMode.GirlId)
            {
                loverHomeFashionSession = storyModeSession;
                loverHomeFashion = new LovePlusLoverHomeFashionState((uint)persistentSession.Progression.LoverMode.GirlId);
                loverHomeFashionVisualRevision = 0;
            }
        }

        private void PublishLoverHomeFashion()
        {
            if (loverHomeFashion.Current != null && loverHomeFashionVisualRevision != loverHomeFashion.Revision)
            {
                fashionPresentation.ApplyHomeDailyOutfit(loverHomeFashion.Girl, loverHomeFashion.Current);
                loverHomeFashionVisualRevision = loverHomeFashion.Revision;
            }
        }

        private Func<LovePlusProgressionState, ScenarioGameState, LovePlusLoverDayState, int, DateTime, IReadOnlyList<ulong>, LovePlusLoverScheduleEvent> CreateLoverActionPicker(DateTime nativeClock)
        {
            var resolver = new LovePlusLoverScheduleEventResolver(LovePlusLoverSleepEventResolver.LoadFromResources());
            return (queryProgression, state, day, slot, time, recent) => resolver.ResolveAction(
                queryProgression, state, day, slot, time, nativeClock, persistentSession.StoryMode.Profile, recent);
        }

        private void DispatchLoverDueAction()
        {
            if (loverActionDispatching) return;
            loverActionDispatching = true;
            try
            {
                var now = LoverLocalNow;
                var resolve = CreateLoverActionPicker(now);
                // Native Home dispatches one due slot at a time. Empty-token
                // actions can settle here; visible events return through Home.
                for (var attempt = 0; attempt < 4; attempt++)
                {
                    var began = storyModeSession.TryBeginDueLoverAction(now,
                        (state, day, slot, time) => resolve(persistentSession.Progression, state, day, slot, time, null), out var selected, out var result);
                    if (!began) return;
                    if (selected != null)
                    {
                        StartScheduledStoryEvent(selected);
                        return;
                    }
                    loverHomeStatus.text = "当前时段的行动已完成。";
                }
            }
            catch (Exception exception)
            {
                Debug.LogWarning("LOVEPLUS_LOVER_ACTION_UNAVAILABLE: " + exception);
            }
            finally { loverActionDispatching = false; }
        }

        private LovePlusNormalActionResult CurrentRtmEstimate()
        {
            if (storyModeSession?.IsExecutingLoverAction != true) return null;
            var story = persistentSession.StoryMode;
            if (story.PendingLoverActionResult != null) return story.PendingLoverActionResult;

            // An older checkpoint has the action and grade but did not save
            // the already-applied deltas. Resume it without applying them again.
            var plan = story.LoverCurrentDay.Plan;
            var action = plan.Record(plan.ActiveSlot);
            if (!LovePlusNormalActionResult.HasLoverEstimate(action.Category, action.Grade)) return null;
            var abilities = new LovePlusPlayerAbilityState(persistentSession.ScenarioState).Snapshot();
            return LovePlusNormalActionResult.ForLover(action.Category,
                new LovePlusLoverActionResult(action.Grade, new int[abilities.Length], abilities));
        }

        private void StartLoverScheduleTransition(Action change, LovePlusScreenTransition.TransitionColor color) =>
            StartCoroutine(RunLoverScheduleTransition(persistentSession, change, color));

        private bool HasFullyCoveredLoverSchedule()
        {
            if (!LoverScheduleTransitionActive) return false;
            var transition = LovePlusScreenTransition.ForCanvas(canvas);
            return transition.IsCovered && ReferenceEquals(transition.Surface, loverScheduleCover);
        }

        private IEnumerator RunLoverScheduleTransition(LovePlusPersistentSession owner, Action change,
            LovePlusScreenTransition.TransitionColor color)
        {
            var transition = LovePlusScreenTransition.ForCanvas(canvas);
            while (ReferenceEquals(persistentSession, owner) && (transition.IsRunning || LoverScheduleTransitionActive))
                yield return null;
            if (!ReferenceEquals(persistentSession, owner)) yield break;
            transition.Cover(screenPresentation.OverlayAlpha >= 0.99f ? 0f : .18f, color);
            var cover = transition.Surface;
            loverScheduleCover = cover;
            var restoreDialogue = false;
            try
            {
                while (ReferenceEquals(transition.Surface, cover) && !transition.IsCovered) yield return null;
                if (!ReferenceEquals(transition.Surface, cover) || !ReferenceEquals(persistentSession, owner)) yield break;
                var previousBackground = backgroundPresentation.Current;
                restoreDialogue = !dialoguePresenter.IsScenarioPaused;
                if (restoreDialogue) dialoguePresenter.SetScenarioPaused(true);
                try { change(); }
                catch (Exception exception)
                {
                    Debug.LogException(exception);
                    HandleScheduleResultPreparationFailure("日程未能继续，请重试。");
                }

                var openingDeadline = Time.realtimeSinceStartupAsDouble + 2;
                while (ReferenceEquals(transition.Surface, cover) && ReferenceEquals(persistentSession, owner) &&
                    (startupSequence.IsLoading || backgroundPresentation.IsLoading ||
                     loverScheduleResultContinue != null && !normalResultPresenter.IsReadyToReveal ||
                     scenarioSessionActive && Time.realtimeSinceStartupAsDouble < openingDeadline &&
                     !IsScenarioOpeningReady(previousBackground)))
                    yield return null;
                if (!ReferenceEquals(transition.Surface, cover) || !ReferenceEquals(persistentSession, owner)) yield break;
                transition.Finish(.24f);
                // Unity's overloaded equality treats the destroyed Image as
                // null. Wait on its identity so the presenter is always resumed.
                while (ReferenceEquals(transition.Surface, cover)) yield return null;
            }
            finally
            {
                if (ReferenceEquals(transition.Surface, cover)) transition.Cancel();
                loverScheduleCover = null;
                if (restoreDialogue) dialoguePresenter.SetScenarioPaused(false);
            }
        }

        private void ShowLoverScheduleResult(LovePlusNormalActionResult result, DateTime clock, Action afterResult)
        {
            var transition = LovePlusScreenTransition.ForCanvas(canvas);
            void OpenResult()
            {
                transition.SetCoveredColor(LovePlusScreenTransition.TransitionColor.Black);
                OpenNormalActionScreen(result, clock);
                loverScheduleResultContinue = afterResult;
                normalResultPresenter.SetDebugValuesVisible(scenarioDebugPanelVisible);
                normalResultPresenter.Present(result, audioPresentation,
                    persistentSession.Progression.LoverMode.GirlId, clock.Month,
                    summaryRevealStarted: () => !LoverScheduleTransitionActive);
            }

            if (HasFullyCoveredLoverSchedule()) OpenResult();
            else StartLoverScheduleTransition(OpenResult, LovePlusScreenTransition.TransitionColor.Black);
        }

        private void HandleScheduleResultPreparationFailure(string message)
        {
            if (IsSkipHome && skipSession.IsAtHomeBoundary)
            {
                skipExecutingPlan = null;
                RenderSkipDay();
                skipStatus.text = message;
                return;
            }
            ShowStoryModeFailure(message);
        }
    }
}
