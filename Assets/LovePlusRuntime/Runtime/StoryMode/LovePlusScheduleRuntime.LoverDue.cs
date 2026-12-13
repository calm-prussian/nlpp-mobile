using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusStoryModeSession
    {
        public bool IsExecutingLoverAction => progression.LoverMode.IsActive &&
            IsLoverActionBoundary(StoryMode);

        public static bool IsLoverActionBoundary(LovePlusStoryModeState story)
        {
            var plan = story?.LoverCurrentDay?.Plan;
            var pending = story?.PendingFollowupEvent;
            if (plan == null || plan.ActiveSlot >= 4 || pending == null || pending.Type != 3) return false;
            var row = plan.Record(plan.ActiveSlot);
            return row.EventProcessed != 0 && row.Grade < 5 && row.Event?.Token != 0 &&
                row.Event?.Type == pending.Type && row.Event?.Subtype == pending.Subtype && row.Event?.Token == pending.Token;
        }

        public DateTime? LoverActionTime => IsExecutingLoverAction
            ? LoverCurrentDay.Plan.Record(LoverCurrentDay.Plan.ActiveSlot).Event.Date : (DateTime?)null;

        // Stage all potentially failing queries before publishing the action.
        // Native order is 54a880 (begun + grade), main event picker, then
        // 4d2324 (abilities), before the visible stage3 VM is entered.
        public bool TryBeginDueLoverAction(DateTime now,
            Func<ScenarioGameState, LovePlusLoverDayState, int, DateTime, LovePlusLoverScheduleEvent> resolve,
            out LovePlusEventState selected, out LovePlusLoverActionResult result)
        {
            selected = null;
            result = null;
            RequireLoverHomeBoundary();
            if (resolve == null) throw new ArgumentNullException(nameof(resolve));
            if (progression.LoverMode.CurrentSleep?.IsComplete == false ||
                LovePlusFriendTimeFlags.IsClockFrozen(scenarioState)) return false;
            var day = LoverCurrentDay ?? throw new NotSupportedException("Lover day owner is unavailable.");
            var stagedDay = LovePlusLoverDayState.Restore(day.CaptureSnapshot());
            var plan = stagedDay.Plan ?? throw new NotSupportedException("Lover plan owner is unavailable.");
            if (!plan.TrySelectDue(day.Date, now, out var slot)) return false;
            var action = plan.Record(slot).Action;
            if (!LovePlusLoverActionResolver.Supports(action))
                throw new NotSupportedException("This Lover action needs its original special owner: " + action.Category);
            var state = ScenarioGameState.FromSnapshot(scenarioState.CaptureSnapshot());
            var diary = StoryMode.LoverDiary?.Copy() ??
                throw new NotSupportedException("The saved original Diary owner is unavailable.");
            if (!plan.TryBeginDue(state, out slot, out var grade))
                throw new InvalidOperationException("The selected Lover action could not begin.");
            var date = slot == LovePlusLoverScheduleDirectory.SlotAt(now)
                ? now : LovePlusLoverScheduleDirectory.SlotTime(day.Date, slot);
            var descriptor = plan.Record(slot).Event;
            if (descriptor == null || descriptor.Token == 0)
                descriptor = resolve(state, stagedDay, slot, date) ??
                    throw new InvalidOperationException("The original main picker must return a descriptor, even for an empty token.");
            if (descriptor.Type != 3) throw new InvalidOperationException("Invalid Lover action event type.");
            plan.SetNativeEventDescriptor(slot, descriptor);
            LovePlusFriendTimeFlags.SetClock(state, checked((int)day.ElapsedDays), descriptor.Date.Hour, 0);
            var diaryDay = diary.RequireCurrent(day.Date);
            diaryDay.RecordOutcome(slot, action.Category, checked((byte)grade));
            var visible = slot == LovePlusLoverScheduleDirectory.SlotAt(now);
            if (!visible && descriptor.Token != 0 && LovePlusLoverDiaryDay.DiaryGroup(descriptor.Subtype) != 0)
            {
                diaryDay.RecordEvent(date, descriptor.Subtype, descriptor.Token,
                    LovePlusLoverDiaryContextSnapshot.Capture(StoryMode.Profile, progression, state), plan.CaptureSnapshot());
                //4cf754 -> FUN_0025c33c sets bit 0x04000695 even when 3aa24c declines recording.
                state.WriteBitFlag(0x04000695, 1);
            }
            result = LovePlusLoverActionResolver.ApplyAbilities(action, grade, state);
            //4cdcd0/4d26cc settle the begun action through359524(...,0),
            //independently of whether the main picker produced a visible VM.
            var wallet = progression.LoverMode.Wallet?.Copy();
            wallet?.RecordWork(action.Category, false);
            wallet?.Validate();
            // No live grade, marker, RNG or ability changes escape failed queries.
            day.CommitPlan(plan);
            StoryMode.CommitLoverDiary(diary);
            scenarioState.RestoreSnapshot(state.CaptureSnapshot());
            if (wallet != null) progression.LoverMode.CommitWallet(wallet);
            StoryMode.EnterLoverHome();
            if (visible && descriptor.Token != 0)
            {
                selected = new LovePlusEventState(descriptor.Type, descriptor.Subtype, descriptor.Token,
                    progression.LoverMode.GirlId);
                // RTM task 0x77 returns to Estimate 0x3d. Keep the already
                // applied effects with the script checkpoint for that display.
                var estimate = LovePlusNormalActionResult.HasLoverEstimate(action.Category, grade)
                    ? LovePlusNormalActionResult.ForLover(action.Category, result) : null;
                StoryMode.BeginLoverScriptEvent(selected, estimate);
            }
            return true;
        }

        private bool TryCompleteLoverAction()
        {
            if (!IsExecutingLoverAction) return false;
            LovePlusFriendScheduleEventResolver.RecordSuccessfulCompletion(StoryMode.PendingFollowupEvent, scenarioState);
            StoryMode.CompleteLoverScriptEvent();
            return true;
        }
    }
}
