using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusStoryModeSession
    {
        public bool IsExecutingLoverSleepEvent
        {
            get
            {
                var pending = progression.LoverMode.CurrentSleep?.Pending;
                var current = StoryMode.PendingFollowupEvent;
                return pending?.NeedsScript == true && current != null &&
                    current.Type == 2 && current.Subtype == pending.EventSubtype && current.Token == pending.Token;
            }
        }

        // The caller supplies real native condition owners and the actual
        // sleep timestamp. No Friend date advance or day-limit policy is used.
        public LovePlusEventState BeginLoverSleep(DateTime date,
            Func<byte, LovePlusLoverSleepEventResolver.Selection> resolve)
        {
            if (!progression.LoverMode.IsActive)
                throw new InvalidOperationException("Lover sleep requires an initialized relationship.");
            if (StoryMode.Phase != LovePlusStoryModePhase.FriendModeCompleted &&
                StoryMode.Phase != LovePlusStoryModePhase.LoverHome)
                throw new InvalidOperationException("Cannot begin Lover sleep while another event is active.");
            var calendar = progression.Calendar.OriginalDate;
            var expectedDate = LoverCurrentDay?.Date ?? new DateTime(calendar.Year, calendar.Month, calendar.Day);
            if (date.Date != expectedDate)
                throw new InvalidOperationException("Lover date updates must finish before starting sleep.");
            var sleep = progression.LoverMode.BeginSleep(date);
            // SleepHome 4cd33c sets Player+14 before starting the pre-sleep event.
            new LovePlusLoverClockRecoveryState(scenarioState).TurnOffRoomLights();
            sleep.RoomLightingInitialized = true;
            // 4b39f0 process6e -> 70cac8 freezes the exact sleep context.
            LovePlusFriendTimeFlags.SetClockFrozen(scenarioState, true);
            StoryMode.EnterLoverHome();
            return ContinueLoverSleep(resolve);
        }

        public LovePlusEventState ContinueLoverSleep(Func<byte, LovePlusLoverSleepEventResolver.Selection> resolve)
        {
            var sleep = progression.LoverMode.CurrentSleep ??
                throw new InvalidOperationException("No saved Lover sleep exists.");
            if (IsExecutingLoverSleepEvent) return StoryMode.PendingFollowupEvent.Copy();
            if (StoryMode.Phase != LovePlusStoryModePhase.LoverHome)
                throw new InvalidOperationException("Lover sleep can only continue from its home boundary.");
            if (!sleep.IsComplete) RestoreLegacyLoverSleepLighting(sleep, scenarioState, sleep.Date);
            var pending = sleep.Advance(resolve);
            if (pending == null)
            {
                if (sleep.IsComplete) LovePlusFriendTimeFlags.SetClockFrozen(scenarioState, false);
                return null;
            }
            if (!pending.NeedsScript)
            {
                // 4cd298 hands off process39 even when there is no script.
                sleep.CompletePending(pending.RequestId);
                LovePlusFriendTimeFlags.SetClockFrozen(scenarioState, false);
                return null;
            }
            var selected = new LovePlusEventState(2, pending.EventSubtype, pending.Token, sleep.GirlId);
            StoryMode.BeginLoverScriptEvent(selected);
            return selected;
        }

        private static void RestoreLegacyLoverSleepLighting(LovePlusLoverSleepSession sleep,
            ScenarioGameState state, DateTime clock)
        {
            if (sleep == null || sleep.RoomLightingInitialized) return;
            sleep.RoomLightingInitialized = true;
            if (clock >= sleep.Date && LovePlusLoverClockRecoveryState.IsNightForRoomLighting(clock) &&
                sleep.Date.AddHours(-5).Date == clock.AddHours(-5).Date)
                new LovePlusLoverClockRecoveryState(state).TurnOffRoomLights();
        }

        private bool TryCompleteLoverSleepEvent()
        {
            if (!IsExecutingLoverSleepEvent) return false;
            var sleep = progression.LoverMode.CurrentSleep;
            LovePlusFriendScheduleEventResolver.RecordSuccessfulCompletion(StoryMode.PendingFollowupEvent, scenarioState);
            sleep.CompletePending(sleep.Pending.RequestId);
            StoryMode.CompleteLoverScriptEvent();
            return true;
        }
    }
}
