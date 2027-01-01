using System;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusLoverDeferredEventSession loverDeferred;
        private DateTime loverDeferredViewedDate;
        private bool loverDeferredStopping;
        private bool IsDeferredScene => activePlayMode == DemoPlayMode.LoverDeferredEvent && loverDeferred != null;
        private bool IsSkipActionScene => activePlayMode == DemoPlayMode.Skip && skipSession != null && !skipMailLimitNotice;
        private bool IsScheduledLoverScene => activePlayMode == DemoPlayMode.ScheduledEvent || IsDeferredScene || IsSkipActionScene;
        private LovePlusProgressionState ScheduledLoverProgression => IsSkipActionScene ? skipSession.Progression :
            IsDeferredScene ? loverDeferred.Progression : persistentSession.Progression;
        private LovePlusStoryModeState ScheduledLoverStory => IsSkipActionScene ? skipSession.Story :
            IsDeferredScene ? loverDeferred.Story : persistentSession.StoryMode;

        private Action DeferredAdvanceCallback()
        {
            var owner = loverDeferred;
            var runtime = scenarioDriver.Runtime;
            var line = scenarioDialoguePresentationGeneration;
            return () =>
            {
                if (IsDeferredScene && !loverDeferredStopping &&
                    ReferenceEquals(loverDeferred, owner) && ReferenceEquals(scenarioDriver?.Runtime, runtime) &&
                    line == scenarioDialoguePresentationGeneration)
                    OnScenarioAdvance();
            };
        }

        private void StartLoverDeferred(DateTime date, ushort index, LovePlusLoverDiaryDaySnapshot selected)
        {
            if (loverDeferred != null || HasLoverArchiveReplay) return;
            try
            {
                if (!persistentSession.CanSave || persistentSession.HasScheduledEventCheckpoint)
                    throw new InvalidOperationException("请先完成当前活动。");
                if (!EnsureScriptBankCatalogLoaded()) throw new InvalidOperationException("剧情资源尚未就绪。");
                var clock = LoverLocalNow;
                ObserveLoverHomeActionContext(clock);
                var baseline = LovePlusSaveCodec.Capture(persistentSession.Progression, persistentSession.ScenarioState,
                    persistentSession.Revision, storyMode: persistentSession.StoryMode);
                loverDeferred = new LovePlusLoverDeferredEventSession(baseline, selected, index, clock,
                    loverHomeActionCategory, loverHomeActionGrade.Value, loverHomeActionMap.Value);
                loverDeferredViewedDate = date;
                var route = LovePlusScenarioPlayerLoader.LoadRoute(scriptBankScan, scriptBankCatalog, loverDeferred.RootToken);
                var scene = new LovePlusDemoSceneDefinition("lover-deferred-event", "lover-deferred-event", route.Entry.sceneId,
                    route.ScenarioObject.index, route.Entry.script + ".scenario.json.gz", "补完日记事件", "日记",
                    presentsChoice: true, startsWithCharacter: false, includedInStoryRoute: false,
                    visibleInSceneSelect: false, openingCharacter: -1);
                SetPrimaryPanelsInactive();
                StartScene(scene, DemoPlayMode.LoverDeferredEvent, (int)(loverDeferred.RootToken & ushort.MaxValue), "lover-deferred-event", route);
            }
            catch (Exception error)
            {
                StopOriginalScenario(); ShowLoverDiary(date);
                ShowLoverDiaryNotice("这项记录暂时无法执行，原进度已保留。");
                Debug.LogWarning("LOVEPLUS_DEFERRED_START_FAILED: " + error);
            }
        }

        private void ConfigureLoverDeferredRuntime(NativeCommandRegistry commands)
        {
            var owner = loverDeferred ?? throw new InvalidOperationException("Deferred activity is unavailable.");
            scheduledActionGrade = owner.ActionGrade; scheduledActionMap = owner.ActionMap;
            ConfigureLoverItemRuntime(commands);
            ConfigurePlayerActiveRuntime(commands);
            ConfigureLoverSkinshipRuntime(commands);
            ConfigureLoverScriptHistory(commands);
            LovePlusLoverDateMailRequests.ConfigureForGameState(commands, scenarioDriver.Runtime);
            owner.ConfigureLiveCommands(commands, scenarioDriver.Runtime);
            ConfigureLoverOutingRuntime(commands);
            ConfigureScheduledLoverQuizRuntime(commands, scheduledInteraction);
            var calendar = new LovePlusLoverCalendar(owner.Profile, owner.Progression.ProfileConfessionDate, owner.Progression.LoverMode.GirlId);
            scheduledEventQueries = LovePlusLoverOrdinaryEventSession.CreateDeferred(scenarioDriver.Runtime, commands,
                owner.Progression, owner.Profile, owner.Story.LoverCurrentDay, owner.Clock,
                owner.ActionCategory, owner.ActionGrade, owner.ActionMap,
                (background, time) => LovePlusRenewalEnvironment.ResolveWithoutReputation(background, time,
                    query => calendar.TryIsDay(time, query, out var value) ? value :
                        throw new NotSupportedException("Deferred event calendar is unavailable: " + query),
                    LovePlusOriginalSchoolHolidayResolver.IsSchoolHoliday(time)).SpecialSpot);
            ConfigureScheduledFoodRuntime(commands);
            ConfigureScheduledPhotographyRuntime(commands);
            ConfigureLoverObentoRuntime(commands);
            ConfigureScenarioItemSprite(commands, 0);
            scheduledInteraction.Process.ConfigureHomeActionMapQuery(commands);
            scheduledInteraction.GuardSceneCommands(commands, 921, 324, 83, 84, 85, 86, 87, 88, 89, 90, 91, 92,
                96, 101, 129, 130, 141, 144, 145, 203, 204, 205, 206, 207, 208, 304, 315, 316, 355);
            owner.BindCapture(commands, scenarioDriver.Runtime, fashionPresentation.CaptureVisibleCoordinateAppearance,
                () => unchecked((uint)backgroundPresentation.NativeLightingEnvironment));
            commands.CompatibilityFallbackApplied += (_, fallback) => throw new NotSupportedException(
                "Deferred event requires original command owner: " + fallback.FunctionId);
        }

        private void CancelLoverDeferred(LovePlusLoverDeferredEventSession owner)
        {
            if (!IsDeferredScene || loverDeferredStopping || !ReferenceEquals(loverDeferred, owner)) return;
            var date = loverDeferredViewedDate;
            StopOriginalScenario(); ShowLoverDiary(date);
        }

        private bool TryCompleteLoverDeferred()
        {
            if (!IsDeferredScene) return false;
            if (loverDeferredStopping) return true;
            var owner = loverDeferred;
            try
            {
                CommitPlayerActiveRuntime(); CommitLoverItemRuntime();
                owner.Complete(scenarioDriver.Runtime);
                persistentSession.PublishCompletedDeferredEvent(owner);
                scenarioRuntimeCompleted = scenarioRunSucceeded = true;
            }
            catch (Exception error) { return AbortLoverDeferred(error.ToString()); }

            var date = loverDeferredViewedDate;
            Debug.Log("LOVEPLUS_DEFERRED_COMMITTED");
            try
            {
                loverHomeActionCategory = owner.ActionCategory;
                loverHomeActionGrade.RestoreObservation(owner.ActionGrade);
                loverHomeActionMap.RestoreObservation(owner.ActionMap);
                RecreateStoryModeSession();
                StopOriginalScenario(); ShowLoverDiary(date);
            }
            catch (Exception error)
            {
                Debug.LogWarning("LOVEPLUS_DEFERRED_RETURN_FAILED: " + error);
                StopOriginalScenario(); ShowLoverHome();
                loverHomeStatus.text = "事件已完成，请重新打开日记。";
            }
            return true;
        }

        private bool AbortLoverDeferred(string detail)
        {
            if (loverDeferredStopping) return true;
            if (!IsDeferredScene) return false;
            var date = loverDeferredViewedDate;
            StopOriginalScenario(); ShowLoverDiary(date);
            ShowLoverDiaryNotice("本次未完成，原进度已保留。");
            Debug.LogError("LOVEPLUS_DEFERRED_FAILED: " + detail);
            return true;
        }

        private void StopLoverDeferred()
        {
            if (persistentSession?.Progression.ActiveEventId == "lover-deferred-event") persistentSession.AbortEvent();
            loverDeferred?.Dispose(); loverDeferred = null; loverDeferredStopping = false;
        }
    }
}
