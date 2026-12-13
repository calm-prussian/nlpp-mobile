using System;
using System.Linq;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusPersistentSession
    {
        public void BeginRetrospect(DateTime observedClock)
        {
            if (!CanSave || HasScheduledEventCheckpoint || Progression.IsRetrospectActive ||
                StoryMode.Phase != LovePlusStoryModePhase.LoverHome || !Progression.LoverMode.IsActive ||
                StoryMode.LoverCurrentDay?.HasClockOwner != true ||
                StoryMode.LoverCurrentDay.ObservedAt != DateTime.SpecifyKind(observedClock, DateTimeKind.Unspecified))
                throw new InvalidOperationException("Retrospect requires the current idle Lover Home clock boundary.");
            BeginRetrospectCore(observedClock);
        }

        //160f20 publishes the FileSelect UI byte;1610ac selects task60 only
        //for a saved partner. This choice does not run an RTM Home update first.
        public void SelectSavedPlayMode(bool retrospect, DateTime hardwareClock)
        {
            if (!HasLoadedSave)
                throw new InvalidOperationException("FileSelect mode requires a loaded save.");
            if (!Progression.LoverMode.HasNativeRecord ||
                (Progression.LoverMode.NativeMode != 2 && Progression.LoverMode.NativeMode != 3))
                return; //Original Friend task59 ignores this UI byte.
            if (retrospect == Progression.IsRetrospectActive) return;
            if (!CanSave)
                throw new InvalidOperationException("Continue the saved scenario in its current mode before switching banks.");
            var progress = new LovePlusRetrospectProgress(ScenarioState);
            if (!progress.TryRead(out var active, out _))
                throw new NotSupportedException("The saved Retrospect lifecycle is unavailable.");
            var hadCheckpoint = scheduledEventCheckpoint != null;
            if (hadCheckpoint)
            {
                // Discard any uncommitted in-memory drift before freezing the outgoing bank.
                var cleanBoundary = LovePlusSaveCodec.Restore(scheduledEventCheckpoint);
                Progression = cleanBoundary.Progression;
                ScenarioState = cleanBoundary.ScenarioState;
                ScenarioState.RestoreSharedBandSettings(store.LoadSharedBandSettings());
                StoryMode = cleanBoundary.StoryMode;
                scheduledEventCheckpoint = null;
            }
            if (retrospect && active == 0)
            {
                BeginRetrospectCore(DateTime.SpecifyKind(hardwareClock, DateTimeKind.Unspecified), hadCheckpoint);
                return;
            }
            if (active == 0)
                throw new InvalidOperationException("An unfinished Retrospect owner is required for mode switching.");
            var resumeCheckpoint = Progression.Retrospect?.inactive?.has_scheduled_event_checkpoint == true;
            var selected = LovePlusRetrospectState.SelectBank(new LovePlusLoadedSave(
                Revision, SavedAtUtc, Progression, ScenarioState, StoryMode, Guide), retrospect, hadCheckpoint);
            //An ordinary switch neither completes the attempt nor transfers its
            //points/personality.4a3d34 skips reset/count while save+10 is nonzero.
            PublishRetrospect(selected.Progression, selected.ScenarioState, selected.StoryMode, resumeCheckpoint);
        }

        private void BeginRetrospectCore(DateTime observedClock, bool hadCheckpoint = false)
        {
            var state = ScenarioGameState.FromSnapshot(ScenarioState.CaptureSnapshot());
            var progress = new LovePlusRetrospectProgress(state);
            if (!progress.TryRead(out var active, out _) || active != 0)
                throw new NotSupportedException("The saved Retrospect lifecycle has no matching independent owner.");
            new LovePlusPlayerEventCounterState(state).RequireSharedFlags();
            var original = LovePlusRetrospectState.CaptureWithCheckpoint(Progression, state, StoryMode, hadCheckpoint);
            var source = LovePlusRetrospectState.Copy(Progression.Retrospect)?.inactive ??
                LovePlusRetrospectState.Create(observedClock, StoryMode.Profile);
            var p = Progression.CaptureSnapshot();
            LovePlusRetrospectState.Apply(source, p, state);
            //3e3ce0 copies the current normal profile every new attempt. The
            //calendar ordinal comes from499d44; the timestamp comes from the
            //already observed shared hardware clock, not the old2012 fallback.
            p.calendar = new LovePlusCalendarState(1, 0, 4,
                LovePlusOriginalCalendarDateSeed.ForDeviceLocalDate(observedClock.AddDays(-1), 1),
                friendDayKind: 1).CaptureSnapshot();
            p.opening_profile = original.opening_profile;
            p.profile_confession_date = original.profile_confession_date;
            p.profile_native_date = original.profile_native_date;
            p.profile_girl = original.profile_girl;
            p.friend_schedule_history = LovePlusFriendScheduleHistoryState.CreateNew().CaptureSnapshot();
            var mail = p.friend_mode;
            p.friend_mode = new LovePlusFriendModeSnapshot
            {
                retrospect_mail_bank = true,
                contact_mail_flags = mail.contact_mail_flags,
                contact_mail_receipt_history = mail.contact_mail_receipt_history,
                generated_mail_history = (byte[])mail.generated_mail_history.Clone(),
                //Player+38 virtual+18 is empty; its callback scalars survive.
                mail_callback_value_10 = mail.mail_callback_value_10,
                mail_callback_value_1c = mail.mail_callback_value_1c,
                mail_callback_previous_10 = mail.mail_callback_previous_10,
                mail_callback_previous_1c = mail.mail_callback_previous_1c
            };
            state.WriteNativeValue(LovePlusFriendModeMailReplyResolver.RetrospectSentInOwnerSlotKey, 0);
            p.relationships = Enumerable.Range(0, 3)
                .Select(girl => new LovePlusRelationshipState((uint)girl).CaptureSnapshot()).ToArray();
            new LovePlusPlayerAbilityState(state).InitializeNewGame();
            new LovePlusPlayerEventCounterState(state).ResetForRetrospect();
            new LovePlusLoverScriptDateHistory(state).InitializeNewSave(); //3e5b94.
            var native = state.CaptureSnapshot();
            native.encounter_log = Enumerable.Repeat(-1, 8).ToArray(); //3e13dc.
            state.RestoreSnapshot(native);
            var staged = LovePlusProgressionState.FromSnapshot(p);
            staged.LoverMode.SuspendForFriendReplay();
            LovePlusLoverHerNameSession.ResetFriendNamesForRetrospect(state);
            LovePlusRetrospectReset.ApplySharedFlags(state);
            progress.BeginAfterReset();
            LovePlusFriendTimeFlags.SetClock(state, 1, LovePlusFriendTimeFlags.HourForOwnerSlot(0));
            var story = new LovePlusStoryModeState(StoryMode.Profile);
            story.BeginOpening(); story.CompleteOpening();
            staged.Retrospect = new LovePlusRetrospectSnapshot { active = true, inactive = original };
            PublishRetrospect(staged, state, story, restoreCheckpoint: false);
        }

        // Called only after native301's script reaches END and its Friend
        // ending boundary commits.3e94bc copies personality only when the
        //ending girl equals the preserved normal Profile+34 girl (or4bb5c8 accepted coda).
        public void CompleteRetrospectAfterEnding()
        {
            if (!Progression.IsRetrospectActive || !Progression.FriendMode.IsCompleted ||
                StoryMode.Phase != LovePlusStoryModePhase.FriendModeCompleted)
                throw new InvalidOperationException("Retrospect has not reached its completed ending script boundary.");
            var raw = Progression.FriendMode.RawGameOverValue;
            var acceptedCoda = LovePlusFriendModeDayEndMailResolver.Resolve(ScenarioState).HasPendingMail;
            var declarationMarker = LovePlusRetrospectReset.HasRetrospectDeclarationFlag(ScenarioState);
            var copyShared = acceptedCoda || (raw < LovePlusProgressionState.GirlCount && Progression.ProfileGirl == raw);
            CompleteRetrospect(copyShared, acceptedCoda, declarationMarker);
        }

        private void CompleteRetrospect(bool copyShared, bool acceptedCoda = false, bool declarationMarker = false)
        {
            if (!CanSave || HasScheduledEventCheckpoint || !Progression.IsRetrospectActive ||
                Progression.LoverMode.NativeMode != 3)
                throw new InvalidOperationException("Retrospect is not at a publishable ending boundary.");
            var state = ScenarioGameState.FromSnapshot(ScenarioState.CaptureSnapshot());
            var p = Progression.CaptureSnapshot();
            var savedNormal = LovePlusRetrospectState.Copy(p.retrospect).inactive;
            var replay = LovePlusRetrospectState.Capture(Progression, state, StoryMode);
            //4bb170 clears both Action owners through virtual+20(mode4).
            replay.actions = LovePlusFriendScheduleHistoryState.CreateNew().CaptureSnapshot();
            replay.lover_current_sleep = null;
            replay.has_scheduled_event_checkpoint = false;
            replay.checkpoint_random_state = null;
            replay.checkpoint_random_state_words = null;
            var progressDay = new LovePlusProgressDayCounterState(state).ReadNullable()
                ?? checked((uint)Progression.Calendar.Day);
            var lover = LovePlusLoverModeState.FromSnapshot(p.lover_mode);
            var girl = lover.GirlId;
            var changed = lover.ResumeFromFriend(LovePlusLoverTransitionSource.FromFriend(Progression.Relationship((uint)girl)), copyShared);
            LovePlusRetrospectReset.ApplyCompletionEffects(state, progressDay, acceptedCoda, declarationMarker, changed);
            p.lover_mode = lover.CaptureSnapshot();
            LovePlusRetrospectState.Apply(savedNormal, p, state);
            new LovePlusPlayerEventCounterState(state).ApplyPendingRetrospectPoints();
            p.retrospect = new LovePlusRetrospectSnapshot { active = false, inactive = replay };
            new LovePlusRetrospectProgress(state).CompleteSaveBoundary(true, false);
            var story = LovePlusStoryModeState.FromSnapshot(savedNormal.story);
            var restored = LovePlusProgressionState.FromSnapshot(p);
            PublishRetrospect(restored, state, story, savedNormal.has_scheduled_event_checkpoint);
        }

        private void PublishRetrospect(LovePlusProgressionState progression, ScenarioGameState state,
            LovePlusStoryModeState story, bool restoreCheckpoint = false)
        {
            Progression = progression;
            StoryMode = story;
            ScenarioState.RestoreSnapshot(state.CaptureSnapshot());
            if (restoreCheckpoint)
            {
                BindProcessRandom(restoreSnapshotState: true);
                scheduledEventCheckpoint = LovePlusSaveCodec.Capture(Progression, ScenarioState, Revision, storyMode: StoryMode);
            }
            else
            {
                scheduledEventCheckpoint = null;
            }
        }
    }
}
