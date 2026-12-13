using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private GameObject loverScheduleRoot;
        private LovePlusFirstTutorialDialog loverScheduleTutorial;
        private LovePlusLoverSchedulePlanningSession loverPlanningSession;
        private Text loverScheduleStatus;
        private CancellationTokenSource loverSchedulePreparation;

        private void StopLoverScheduleUi()
        {
            loverScheduleTutorial?.Dispose();
            loverScheduleTutorial = null;
            loverSchedulePreparation?.Cancel();
            loverSchedulePreparation?.Dispose();
            loverSchedulePreparation = null;
            StopLoverOutingMap();
            StopLoverOutingUi();
            if (loverScheduleRoot != null) { loverScheduleRoot.SetActive(false); Destroy(loverScheduleRoot); }
            loverScheduleRoot = null;
            loverPlanningSession = null;
        }

        private IEnumerable<IReadOnlyList<LovePlusLoverScheduleCandidate>> BuildLoverScheduleIncremental(
            LovePlusProgressionState progression, LovePlusLoverDayState day, LovePlusLoverCalendar calendar,
            LovePlusLoverScheduleEventResolver resolver, ScenarioGameState state, LovePlusLoverSchedulePlanState plan)
        {
            // Weather queries only touch native weather fields on the query state and
            // are queried for at most 4 unique slot timestamps; reuse a single scratch
            // clone and cache condition contexts by timestamp instead of deep-cloning
            // the entire ScenarioGameState 50+ times.
            var scratchState = ScenarioGameState.FromSnapshot(state.CaptureSnapshot());
            var baseWeather = scratchState.CaptureNativeWeather();
            DateTime? cachedTime = null;
            LovePlusLoverDreamConditionContext cachedContext = null;
            Func<DateTime, (LovePlusLoverDreamConditionContext Context, ScenarioGameState State)> conditions = time =>
            {
                if (cachedTime != time || cachedContext == null)
                {
                    scratchState.RestoreNativeWeather(baseWeather);
                    var weather = LovePlusLoverWeatherResolver.TryApply(scratchState, time, calendar.ForcedSunny(time));
                    var input = new LovePlusLoverDreamProgressionInput(progression, time,
                        bitFlagsAvailable: true, byteFlagsAvailable: true, spotCountsAvailable: true,
                        scenarioState: scratchState, playerProfile: persistentSession.StoryMode.Profile,
                        weatherAvailable: weather, currentDay: day, calendarEnabled: true)
                    {
                        // RTM Home4b39f0 task3b ->4b9c60 writes+b5=1,
                        // then4b3f88 copies that context to Input+124.
                        NativeClockTime = day.ObservedAt,
                        IsFriendContext = false, IgnoreFixedStudySessionCapacity = true
                    };
                    cachedContext = new LovePlusLoverDreamConditionContext(scratchState, input);
                    cachedTime = time;
                }
                return (cachedContext, scratchState);
            };
            if (!calendar.TryIsDay(day.Date, 141, out var sportsDay))
                throw new NotSupportedException("The original schedule calendar is unavailable.");
            return LovePlusLoverScheduleDirectory.BuildIncremental(day.Date, calendar.ScheduleDayKind(day.Date),
                progression.LoverMode.Appointments, plan.IsSelectionLocked,
                slot => new LovePlusLoverScheduleCandidate(plan.Record(slot).Category, plan.Record(slot).Event),
                (slot, time) =>
                {
                    var query = conditions(time);
                    return resolver.ResolveForced(time, query.Context.Evaluate, null,
                        count => (int)state.NextRandom((uint)count), query.State.ReadBitFlag);
                },
                (slot, time, subtype) =>
                {
                    var query = conditions(time);
                    return resolver.ResolveOptional(time, subtype, query.Context.Evaluate, null,
                        count => (int)state.NextRandom((uint)count), query.State.ReadBitFlag);
                }, sportsDay, calendar.SchoolCalendarClass(day.Date));
        }

        private LovePlusLoverSchedulePlanningSession PrepareLoverSchedulePlanningSessionSync()
        {
            ObserveLoverHomeClock();
            loverScheduleOpenedAt = LoverLocalNow;
            var progression = persistentSession.Progression;
            var day = storyModeSession.LoverCurrentDay;
            var calendar = new LovePlusLoverCalendar(persistentSession.StoryMode.Profile,
                progression.ProfileConfessionDate, progression.LoverMode.GirlId);
            var resolver = new LovePlusLoverScheduleEventResolver(LovePlusLoverSleepEventResolver.LoadFromResources());
            StopLoverScheduleUi();
            HideLoverHome();
            return new LovePlusLoverSchedulePlanningSession(progression, persistentSession.ScenarioState, day,
                (state, plan) => BuildLoverScheduleIncremental(progression, day, calendar, resolver, state, plan).ToArray());
        }

        private async void ShowLoverSchedule()
        {
            if (IsSkipHome) { ShowSkipSchedule(); return; }
            GameObject loadingPage = null;
            CancellationToken token = default;
            try
            {
                ObserveLoverHomeClock();
                loverScheduleOpenedAt = LoverLocalNow;
                var progression = persistentSession.Progression;
                var day = storyModeSession.LoverCurrentDay;
                var calendar = new LovePlusLoverCalendar(persistentSession.StoryMode.Profile,
                    progression.ProfileConfessionDate, progression.LoverMode.GirlId);
                var resolver = new LovePlusLoverScheduleEventResolver(LovePlusLoverSleepEventResolver.LoadFromResources());
                StopLoverScheduleUi();
                HideLoverHome();
                scenarioFashionSession?.Deactivate();
                loadingPage = loverScheduleRoot = CreateLoverRoomPage("Lover Schedule Loading", "日程");
                CreateScheduleFooterButton(loadingPage.transform, "Cancel", false,
                    () =>
                    {
                        if (!ReferenceEquals(loverScheduleRoot, loadingPage)) return;
                        StopLoverScheduleUi(); ReturnToLoverHome();
                    }, playPressSound: false);
                loverSchedulePreparation = new CancellationTokenSource();
                token = loverSchedulePreparation.Token;
                // Paint the page before taking the private planning snapshot.
                await Task.Yield();
                token.ThrowIfCancellationRequested();
                var prepared = await LovePlusLoverSchedulePlanningSession.CreateIncrementallyAsync(progression,
                    persistentSession.ScenarioState, day,
                    (state, plan) => BuildLoverScheduleIncremental(progression, day, calendar, resolver, state, plan),
                    token);
                if (token.IsCancellationRequested || !ReferenceEquals(loverScheduleRoot, loadingPage) || loadingPage == null)
                    return;
                loverPlanningSession = prepared;
                RenderLoverSchedule();
                loverScheduleTutorial = LovePlusFirstTutorialDialog.ShowEventRecords(
                    loverScheduleRoot.transform, uiFont, persistentSession, PlayUiSoundEffect);
            }
            catch (OperationCanceledException) { }
            catch (Exception exception)
            {
                if (token.IsCancellationRequested) return;
                StopLoverScheduleUi();
                ShowLoverHome();
                loverHomeStatus.text = "日程暂时无法打开：" + exception.Message;
                Debug.LogWarning("LOVEPLUS_LOVER_PLAN_UNAVAILABLE: " + exception);
            }
        }

        private void RenderLoverSchedule() => RenderLoverOriginalSchedule();

        private void SelectNextLoverAction(int slot) => ChangeLoverScheduleCandidate(slot, 1);

        private DateTime? loverScheduleOpenedAt;

        private void ConfirmLoverSchedule()
        {
            try
            {
                var now = LoverLocalNow;
                var currentDay = storyModeSession?.LoverCurrentDay;
                if (currentDay == null || now.Date != currentDay.Date)
                {
                    SetLoverScheduleStatus("日程已跨天，请返回后重新打开。");
                    return;
                }
                if (loverScheduleOpenedAt.HasValue &&
                    (loverScheduleOpenedAt.Value.Date != now.Date ||
                     LovePlusLoverScheduleDirectory.SlotAt(loverScheduleOpenedAt.Value) != LovePlusLoverScheduleDirectory.SlotAt(now)))
                {
                    SetLoverScheduleStatus("日程时段已变化，请返回后重新打开。");
                    return;
                }
                if (!loverPlanningSession.TryCommit(Enumerable.Range(0, 4).Select(slot =>
                    LovePlusLoverOutingMap.Cost(loverPlanningSession.Selection(slot))).ToArray(),
                    Enumerable.Range(0, 4).Select(slot => LovePlusLoverOutingMap.Cost(
                        storyModeSession.LoverCurrentDay.Plan.Record(slot).Action)).ToArray(), out var result))
                {
                    SetLoverScheduleStatus(result.Status == LovePlusLoverSchedulePlanApplyStatus.InsufficientActive
                        ? ResolveLoverScheduleMessage(0x121) : "日程无法确认，请重新选择。");
                    return;
                }
                StopLoverScheduleUi();
                ShowLoverHome();
            }
            catch (Exception exception)
            {
                SetLoverScheduleStatus("日程已变化，请返回后重新打开。");
                Debug.LogWarning("LOVEPLUS_LOVER_PLAN_RETRY: " + exception);
            }
        }
    }
}
