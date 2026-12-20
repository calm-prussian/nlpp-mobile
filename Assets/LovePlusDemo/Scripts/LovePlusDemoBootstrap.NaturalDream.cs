using System;
using System.Collections;
using System.Linq;
using System.Threading.Tasks;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusNaturalDreamTransaction naturalDreamTransaction;

        private void ShowLoverSleepBoundary() => ShowLoverHome();

        private bool TryCreateLoverSleepResolver(DateTime date,
            out Func<byte, LovePlusLoverSleepEventResolver.Selection> resolve, out string reason)
        {
            resolve = null;
            reason = null;
            try
            {
                var progression = persistentSession.Progression;
                var state = persistentSession.ScenarioState;
                var calendar = new LovePlusLoverCalendar(persistentSession.StoryMode.Profile,
                    progression.ProfileConfessionDate, progression.LoverMode.GirlId);
                var weatherAvailable = LovePlusLoverWeatherResolver.TryApply(state, date, calendar.ForcedSunny(date));
                var input = new LovePlusLoverDreamProgressionInput(progression, date,
                    bitFlagsAvailable: true, byteFlagsAvailable: true, spotCountsAvailable: true,
                    scenarioState: state, playerProfile: persistentSession.StoryMode.Profile,
                    weatherAvailable: weatherAvailable, currentDay: storyModeSession.LoverCurrentDay,
                    calendarEnabled: true) { IsFriendContext = false, IgnoreFixedStudySessionCapacity = true };
                var conditions = new LovePlusLoverDreamConditionContext(state, input);
                var picker = LovePlusLoverSleepEventResolver.LoadFromResources();
                // 4b9c60/4c53f0 supply a null recent-token owner to the original picker.
                resolve = subtype => picker.Resolve(conditions.Evaluate, null,
                    count => checked((int)state.NextRandom((uint)count)), subtype, state.ReadBitFlag);
                return true;
            }
            catch (Exception exception)
            {
                reason = exception.Message;
                return false;
            }
        }

        private bool TryStartNaturalDream(LovePlusEventState eventState)
        {
            if (eventState?.IsEvent != true || eventState.Type != 2 || eventState.Subtype != 3 ||
                persistentSession.StoryMode.CurrentDaySchedule != null) return false;
            EnsureEventGalleryProgress();
            var entry = dreamGalleryCatalog.AllEntries.SingleOrDefault(value => value.Token == eventState.Token);
            if (entry == null) return false;
            activePlayMode = DemoPlayMode.ScheduledEvent;
            if (synchronousLoading)
            {
                try
                {
                    if (!EnsureScriptBankCatalogLoaded()) throw new InvalidOperationException("Dream content is unavailable.");
                    var loaded = LovePlusScenarioPlayerLoader.LoadRoute(scriptBankScan, scriptBankCatalog, entry.Token);
                    LovePlusScenarioPlayerLoader.PrepareStaticDependencies(loaded, scriptBankScan, scriptBankCatalog, entry.EntrySelector);
                    StartPreparedNaturalDream(eventState, entry, loaded);
                }
                catch (Exception exception) { FailNaturalDream(exception.ToString()); }
            }
            else StartCoroutine(RunLoadingTransition(PrepareNaturalDream(eventState, entry)));
            return true;
        }

        private IEnumerator PrepareNaturalDream(LovePlusEventState eventState, LovePlusDreamGalleryEntry entry)
        {
            BeginScriptBankPreparation();
            while (!scriptBankPreparation.IsCompleted) yield return null;
            if (!EnsureScriptBankCatalogLoaded())
            {
                FailNaturalDream("Dream script catalog is unavailable.");
                yield break;
            }
            var preparation = Task.Run(() =>
            {
                var loaded = LovePlusScenarioPlayerLoader.LoadRoute(scriptBankScan, scriptBankCatalog, entry.Token);
                LovePlusScenarioPlayerLoader.PrepareStaticDependencies(loaded, scriptBankScan, scriptBankCatalog, entry.EntrySelector);
                return loaded;
            });
            while (!preparation.IsCompleted) yield return null;
            try { StartPreparedNaturalDream(eventState, entry, preparation.GetAwaiter().GetResult()); }
            catch (Exception exception) { FailNaturalDream(exception.ToString()); }
        }

        private void StartPreparedNaturalDream(LovePlusEventState eventState,
            LovePlusDreamGalleryEntry entry, LovePlusLoadedScenario loaded)
        {
            // Preserve the scheduler's pending root when disposing the prior presentation.
            StopOriginalScenario(preserveScheduledExecution: true);
            var loverSleep = storyModeSession.IsExecutingLoverSleepEvent;
            if (loverSleep && storyModeSession.LoverCurrentDay?.HasClockOwner != true)
                throw new NotSupportedException("This Lover save has no recorded RTC owner for dream time flags.");
            var sleepTimeDay = loverSleep
                ? checked((int)storyModeSession.LoverCurrentDay.ElapsedDays)
                : LovePlusNaturalDreamTransaction.ResolveFriendSleepTimeDay(
                    persistentSession.ScenarioState, persistentSession.Progression);
            naturalDreamTransaction = new LovePlusNaturalDreamTransaction(
                persistentSession.ScenarioState, entry,
                sleepTimeDay,
                loverSleep ? persistentSession.Progression.LoverMode.CurrentSleep.Date.Hour : 23,
                loverSleep ? (byte)0 : (byte)1);
            SetPrimaryPanelsInactive();
            characterRoot.SetActive(false);
            fullBleedBackdrop.SetActive(false);
            backgroundPresentation.SetBackgroundVisible(false);
            var root = CreateRectObject("Natural Dream Playback", canvas.transform);
            Stretch((RectTransform)root.transform);
            dreamGalleryPlayback = root.AddComponent<LovePlusDreamGalleryPlayback>();
            dreamGalleryPlayback.BindMicrophoneService(EnsureMicrophoneService());
            dreamGalleryPlayback.Play(entry, loaded, uiFont, audioPresentation.Document,
                scenarioPresentation.VoiceResolver, gameSettings,
                () => persistentSession.BeginEvent(eventState.StableEventId),
                ReturnFromNaturalDream, state: naturalDreamTransaction.State, naturalSleep: true,
                dialogueTextResolver: dialogueTextResolver,
                callingProfile: LovePlusPlayerProfile.FromSnapshot(persistentSession.StoryMode.Profile.CaptureSnapshot()),
                callingProfileGirl: persistentSession.Progression.ProfileGirl, forceCallingKind: !loverSleep);
            Debug.Log("LOVEPLUS_NATURAL_DREAM_STARTED: token=" + entry.Token.ToString("x16") +
                ", sleepDay=" + persistentSession.Progression.Calendar.Day);
        }

        private void ReturnFromNaturalDream(string failure)
        {
            var completed = dreamGalleryPlayback != null && dreamGalleryPlayback.CompletedNormally;
            if (!completed)
            {
                FailNaturalDream(string.IsNullOrEmpty(failure) ? "Dream playback was cancelled." : failure);
                return;
            }
            try
            {
                naturalDreamTransaction.Commit();
                naturalDreamTransaction = null;
                StopDreamGalleryPlayback();
                persistentSession.CompleteEvent(recordCompletion: true);
                storyModeSession.CompleteScheduledEvent();
                if (persistentSession.StoryMode.Phase == LovePlusStoryModePhase.Planning)
                    LovePlusFriendModeOrdinaryMailResolver.TryGenerateForCurrentDay(
                        persistentSession.ScenarioState, persistentSession.Progression);
                persistentSession.CommitScheduledEventCheckpoint();
                RefreshPersistentUi();
                if (persistentSession.StoryMode.Phase == LovePlusStoryModePhase.Planning) ShowRoom();
                else StartOrContinueStory(preserveScheduledExecution: true);
            }
            catch (Exception exception) { FailNaturalDream(exception.ToString()); }
        }

        private void FailNaturalDream(string detail)
        {
            naturalDreamTransaction?.Dispose();
            naturalDreamTransaction = null;
            StopDreamGalleryPlayback();
            AbortScheduledScriptAtBoundary(detail);
            ShowStoryModeFailure("梦境未完成，进度已保留。再次睡觉会从梦境开始播放。");
            Debug.LogError("LOVEPLUS_NATURAL_DREAM_RETRY: " + detail);
        }
    }
}
