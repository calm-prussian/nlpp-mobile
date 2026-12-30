using System;
using System.Linq;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private DateTime? scheduledHomeScriptClock;
        private DateTime? scheduledRecordObservedClock;

        private DateTime? CurrentLoverScriptTime
        {
            get
            {
                if (eventGalleryReplay || persistentSession?.Progression.LoverMode.IsActive != true) return null;
                switch (activePlayMode)
                {
                    case DemoPlayMode.LoverDeferredEvent: return loverDeferred?.Clock;
                    case DemoPlayMode.LoverArchiveReplay:
                        if (loverArchiveEvent != null) return loverArchiveEvent.Clock;
                        if (loverArchiveDate == null) return null;
                        var archiveClock = loverArchiveDate.CurrentStage?.Clock;
                        return archiveClock.HasValue ? new DateTime((int)archiveClock.Value.year,
                            archiveClock.Value.month, archiveClock.Value.day, archiveClock.Value.hour,
                            archiveClock.Value.minute, archiveClock.Value.second, archiveClock.Value.millisecond)
                            : loverArchiveDate.Entry.ExecutedAt;
                    case DemoPlayMode.LplusHome: return lplusScriptClock ?? lplusHomeSession?.Current.Clock;
                    case DemoPlayMode.Skip: return skipSession?.ActionClock;
                    case DemoPlayMode.LoverTravel: return loverTravelSession == null ? (DateTime?)null : loverTravelScriptClock;
                    case DemoPlayMode.CallingDate: return callingDateSession?.ExecutionClock;
                    case DemoPlayMode.DokodemoDate: return dokodemoDateSession?.ExecutionClock;
                    case DemoPlayMode.LoverDate:
                        return loverDateSession == null ? (DateTime?)null : LovePlusRenewalDateContext.Clock(loverDateSession);
                    case DemoPlayMode.LoverTelephone: return loverTelephoneDate;
                    case DemoPlayMode.LoverShop: return loverShopDate;
                    case DemoPlayMode.LoverQuiz: return storyModeSession?.LoverCurrentDay?.ObservedAt;
                    case DemoPlayMode.ScheduledEvent:
                        if (storyModeSession?.IsExecutingLoverHomeInterrupt == true || storyModeSession?.IsExecutingLoverHomeSecondary == true)
                            return scheduledHomeScriptClock ?? throw new InvalidOperationException("Home script entry clock was not captured.");
                        return storyModeSession?.LoverActionTime ??
                            (storyModeSession?.IsExecutingLoverSleepEvent == true
                                ? persistentSession.Progression.LoverMode.CurrentSleep.Date
                                : storyModeSession?.LoverCurrentDay?.ObservedAt);
                    default: return null;
                }
            }
        }

        private DateTime? CurrentBackgroundClock()
        {
            if (capsuleInputs != null) return capsuleInputs.Clock;
            if (eventGalleryReplay && galleryReplayDate.Year > 0)
                return new DateTime(galleryReplayDate.Year, galleryReplayDate.Month, galleryReplayDate.Day, 12, 0, 0);
            if (CurrentLoverScriptTime is DateTime loverClock) return loverClock;
            if (persistentSession?.Progression.FriendMode.IsCompleted == false)
            {
                var date = persistentSession.Progression.Calendar.OriginalDate;
                if (date.Year > 0)
                {
                    var slot = (LovePlusFriendModeHomeSlot)persistentSession.Progression.Calendar.DayPart;
                    var hour = LovePlusFriendModeHomeRoomResolver.VirtualHourForSlot(slot);
                    return new DateTime(date.Year, date.Month, date.Day, hour, 0, 0);
                }
            }
            return null;
        }

        private LovePlusOriginalCalendarDate CurrentScenarioCalendarDate()
        {
            if (capsuleInputs != null) return new LovePlusOriginalCalendarDate(capsuleInputs.Clock.Year,
                capsuleInputs.Clock.Month, capsuleInputs.Clock.Day, LovePlusOriginalCalendarDateSeed.Id);
            if (eventGalleryReplay) return galleryReplayDate;
            var time = CurrentLoverScriptTime;
            return time.HasValue ? new LovePlusOriginalCalendarDate(time.Value.Year, time.Value.Month,
                time.Value.Day, LovePlusOriginalCalendarDateSeed.Id) : persistentSession.Progression.Calendar.OriginalDate;
        }

        private void ConfigureLoverScriptHistory(NativeCommandRegistry commands)
        {
            ConfigureScenarioUniqueRandomInputs();
            if (scenarioDriver?.Runtime != null)
            {
                scenarioDriver.Runtime.LoverHistoryGirl = null;
                scenarioDriver.Runtime.LoverHistoryDate = null;
            }
            if (!eventGalleryReplay && scenarioDriver?.Runtime != null)
            {
                var clock = CurrentScenarioCalendarDate();
                scenarioDriver.Runtime.QuestCompletionDate = new DateTime(clock.Year, clock.Month, clock.Day);
            }
            if (!CurrentLoverScriptTime.HasValue || eventGalleryReplay) return;
            var date = CurrentLoverScriptTime.Value;
            var profile = ScheduledLoverStory.Profile;
            scenarioDriver.Runtime.UniqueRandomSeed = () => new ScenarioUniqueRandom.Seed(date, profile.BirthMonth, profile.BirthDay);
            if (scenarioDriver?.Runtime != null)
            {
                scenarioDriver.Runtime.LoverHistoryGirl = ScheduledLoverProgression.LoverMode.GirlId;
                scenarioDriver.Runtime.LoverHistoryDate = date;
            }
            // The scheduled D5/D6 owner already binds270 to its checkpoint and
            // guards scene lifetime. Do not replace it with an unscoped callback.
            var scheduledLegacyBound = scheduledInteraction?.Legacy != null &&
                ReferenceEquals(scenarioDriver.Runtime.LoverScriptProcess, scheduledInteraction.Process);
            if (!scheduledLegacyBound)
                commands.Register(270, context =>
                {
                    new LovePlusLoverScriptDateHistory(context.GameState).Record(date);
                    return ScenarioCommandResult.Completed();
                }, replace: true);
            commands.Register(230, context =>
            {
                new LovePlusLoverGlobalEventHistory(context.GameState).Record(
                    context.RequireLastArgument() & 0xff, date);
                return ScenarioCommandResult.Completed();
            }, replace: true);
            commands.Register(227, context =>
            {
                if (context.Arguments.Count >= 2)
                    new LovePlusLoverEventDateHistory(context.GameState).Record(context.RequireLastArgument(),
                        context.RequireArgument(context.Arguments.Count - 2) & 0xff, date);
                return ScenarioCommandResult.Completed();
            }, replace: true);
        }

        private void ConfigureScenarioUniqueRandomInputs()
        {
            var runtime = scenarioDriver?.Runtime;
            if (runtime == null) return;
            var profile = eventGalleryReplay
                ? (eventGalleryContext ?? throw new InvalidOperationException("Gallery private Profile is unavailable.")).Profile
                : ScheduledLoverStory.Profile;
            if (eventGalleryReplay)
            {
                var clock = scriptBankReplayClock ??
                    throw new InvalidOperationException("Gallery replay clock was not captured.");
                LovePlusEventGalleryReplayContext.ConfigureScriptInputs(runtime, profile, clock);
            }
            else if (activePlayMode == DemoPlayMode.ScriptBankReplay)
            {
                //The manual script browser is a port debug surface: use its
                //captured entry clock, never the live Lover action's clock.
                var clock = scriptBankReplayClock ??
                    throw new InvalidOperationException("Standalone script clock was not captured.");
                runtime.BindScriptInputs(clock, profile);
            }
            else if (CurrentLoverScriptTime.HasValue)
                runtime.BindScriptInputs(CurrentLoverScriptTime.Value, profile);
            else if (!persistentSession.Progression.LoverMode.IsActive)
            {
                //Friend4b1d24 ->4b26f8 builds the actual action owner's clock,
                //not MailOwnerSlot (which may observe a different grade slot).
                //Opening uses the new game's initialized slot0. Sleep retains
                //the completed slot until its deferred day-advance returns.
                var story = persistentSession.StoryMode;
                var slot = story.Phase == LovePlusStoryModePhase.DayComplete ||
                    LovePlusNaturalDreamTransaction.HasDeferredDayAdvance(persistentSession.ScenarioState)
                    ? LovePlusFriendModeHomeSlot.Completed :
                    (LovePlusFriendModeHomeSlot)persistentSession.Progression.Calendar.DayPart;
                if (story.Phase == LovePlusStoryModePhase.PresentingNormalResult)
                    slot = (LovePlusFriendModeHomeSlot)story.CurrentDaySchedule.Slots
                        .Last(value => value.State == LovePlusScheduleSlotState.Completed).Slot;
                var date = persistentSession.Progression.Calendar.OriginalDate;
                runtime.BindScriptInputs(new DateTime(date.Year, date.Month, date.Day,
                    LovePlusFriendModeHomeRoomResolver.VirtualHourForSlot(slot), 0, 0), profile);
                //FriendModeHome's actual vtable+84 is4bc1bc (constant0).
                //4b26f8 writes that Context weather before3f46d8 captures it.
                if (!runtime.ScriptWeather.HasValue) runtime.ScriptWeather = 0;
            }
        }
    }
}
