using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusStoryModeSession
    {
        /// <summary>Accepted49fd74 message7: preserve the old game time, adopt
        /// hardware time and execute the Profile+62 branch as one transaction.</summary>
        public bool SynchronizeLoverClock(DateTime hardwareTime, LovePlusLoverHomeFashionState homeFashion,
            Func<LovePlusProgressionState, ScenarioGameState, LovePlusLoverDayState, int, DateTime, System.Collections.Generic.IReadOnlyList<ulong>, LovePlusLoverScheduleEvent> resolveOffline = null)
        {
            RequireLoverHomeBoundary();
            if (LoverCurrentDay?.HasClockOwner != true || homeFashion == null)
                throw new NotSupportedException("Original clock and Home Fashion owners are required.");
            if (progression.LoverMode.CurrentSleep != null && !progression.LoverMode.CurrentSleep.IsComplete)
                throw new InvalidOperationException("Finish the current night before synchronizing the clock.");
            hardwareTime = DateTime.SpecifyKind(hardwareTime, DateTimeKind.Unspecified);
            if (LoverCurrentDay.ObservedAt == hardwareTime && new LovePlusLoverClockSynchronizationState(scenarioState).IsCompleteAt(hardwareTime)) return false;
            var previous = LoverCurrentDay.ObservedAt.Value;
            var rawDays = (hardwareTime.Date - previous.Date).Days;
            var days = LovePlusLoverClockDayAdvance.Resolve(previous, hardwareTime, StoryMode.LoverDiary?.Current);
            var stagedProgression = LovePlusProgressionState.FromSnapshot(progression.CaptureSnapshot());
            var state = ScenarioGameState.FromSnapshot(scenarioState.CaptureSnapshot());
            var day = LovePlusLoverDayState.Restore(LoverCurrentDay.CaptureSnapshot());
            var diary = StoryMode.LoverDiary?.Copy();
            var fashion = homeFashion.Copy();
            var lover = stagedProgression.LoverMode;
            var sync = new LovePlusLoverClockSynchronizationState(state);
            sync.Begin(previous, hardwareTime);
            var statistics = new LovePlusLoverStatisticsState(state);
            statistics.RecordExplicitClockSynchronization();
            var recovery = new LovePlusLoverClockRecoveryState(state);
            if (days > 0 && rawDays <= 0)
            {
                if (hardwareTime.Hour >= 5 && hardwareTime.Hour < 21) recovery.ClearPlayerClockMarker();
                day.ObserveTravelClock(hardwareTime);
                LovePlusLoverTelephoneManagerSession.ClockReset pendingTelephone = null;
                ObserveLoverClockCore(stagedProgression, state, day, diary, hardwareTime, () =>
                {
                    if (!day.IsEmpty)
                        SettleOfflineScheduledActions(stagedProgression, state, day, diary, StoryMode.Profile, resolveOffline);
                }, () => pendingTelephone = pendingTelephone == null
                    ? LovePlusLoverTelephoneManagerSession.For(scenarioState).PrepareClockReset(state, true)
                    : pendingTelephone.Continue(state, true),
                    fashion, StoryMode.Profile);
                if (pendingTelephone == null)
                    pendingTelephone = LovePlusLoverTelephoneManagerSession.For(scenarioState).PrepareClockReset(state, true);
                LovePlusLoverClockPostRepair.Apply(state, lover);
                RecoverLoverActive(stagedProgression, previous, hardwareTime);
                state.WriteSavedAppearance((uint)lover.GirlId, lover.Appearance.ToSavedAppearance());
                sync.Complete(); pendingTelephone.Validate();
                progression.CommitLoverClockState(lover, stagedProgression.FriendMode);
                if (stagedProgression.PlayerActive != null) progression.CommitPlayerActive(stagedProgression.PlayerActive);
                StoryMode.CommitLoverDay(day);
                if (diary != null) StoryMode.CommitLoverDiary(diary);
                scenarioState.RestoreSnapshot(state.CaptureSnapshot());
                pendingTelephone.Publish(); homeFashion.Publish(fashion);
                return true;
            }
            if (hardwareTime.Hour >= 5 && hardwareTime.Hour < 21) recovery.ClearPlayerClockMarker();
            if (hardwareTime < previous) recovery.ApplyRollback(previous, hardwareTime, days);
            else
            {
                //Same-calendar-day forward4d0a9c, before its telephone reset.
                if (previous.AddHours(-5).Date != hardwareTime.AddHours(-5).Date)
                {
                    recovery.ClearPlayerClockMarker();
                    LovePlusLoverClockSynchronizationFlags.ApplyDaily(state);
                    recovery.ObserveQuestTimeBits(0);
                }
                if (rawDays == 0) ApplySynchronizationFeeling(lover, state, day.ElapsedDays, previous, hardwareTime);
                RecordLoverClockWork(stagedProgression, day, previous, hardwareTime);
                if (rawDays == 0 && state.ReadBitFlag(0x04000641) == 0)
                { state.WriteBitFlag(0x0400063f, 0); state.WriteBitFlag(0x04000640, 0); }
                else if (rawDays != 0 && (state.ReadBitFlag(0x0400063f) != 0 || state.ReadBitFlag(0x04000640) != 0))
                { state.WriteBitFlag(0x0400063f, 1); state.WriteBitFlag(0x04000640, 1); state.WriteBitFlag(0x04000641, 1); }
            }
            var telephone = LovePlusLoverTelephoneManagerSession.For(scenarioState).PrepareClockReset(state, true);
            statistics.TryObserveLogin(hardwareTime, out _);
            if (days < 0)
            {
                if (diary == null) throw new NotSupportedException("Original monthly Diary owner is unavailable.");
                diary.RequireCurrent(day.Date);
                recovery.ClearPlayerClockMarker();
                LovePlusLoverClockSynchronizationFlags.ApplyDaily(state);
                fashion.SynchronizeBackwardTransaction(state, lover, hardwareTime, day.ElapsedDays);
                LovePlusFriendSpotCounts.AdvanceKnownNativeOwner(state, 0, false, true);
                recovery.ObserveQuestTimeBits(0);
                for (var slot = 0; slot < 4; ++slot) lover.Appointments.Clear(slot);
                new LovePlusLoverIncomingTelephoneState(state).AdvanceRealTimeDay(0, lover.Appointments, hardwareTime);
                statistics.AdvanceRtcAttendance(days, true);
                day.ObserveClockRollback(hardwareTime);
                new LovePlusLoverIncomingTelephoneState(state).ObservePreviousMorningProcessed(0);
                diary.BeginCurrentDay(hardwareTime);
                LovePlusLoverClockSynchronizationFlags.Apply(state, hardwareTime);
                LovePlusFriendQuestState.ClearActiveForClockSynchronization(state);
                //The scratch Diary starts at Profile+38, then4d0284 moves to
                //the last day of the preceding month after each file write.
                var cursor = previous.Date;
                while (cursor >= hardwareTime.Date)
                {
                    diary.ResetMonthForExplicitSynchronization(cursor, hardwareTime);
                    if (cursor.Year == hardwareTime.Year && cursor.Month == hardwareTime.Month) break;
                    cursor = new DateTime(cursor.Year, cursor.Month, 1).AddDays(-1);
                }
            }
            else if (days > 0)
            {
                if (diary == null || stagedProgression.PlayerActive == null || StoryMode.Profile == null ||
                    !stagedProgression.ProfileConfessionDate.HasValue)
                    throw new NotSupportedException("Original forward synchronization Profile/Diary/Active owners are unavailable.");
                diary.RequireCurrent(day.Date);
                statistics.TryAdvanceClockCounters((uint)days);
                LovePlusLoverClockForwardFlags.ApplyObserved(state, previous, hardwareTime, StoryMode.Profile.BirthMonth,
                    stagedProgression.ProfileConfessionDate.Value.Month, lover.GirlId, days);
                if (CrossedSeasonBoundary(previous, hardwareTime)) statistics.ResetSeasonalDateCounters();
                var elapsed = Math.Min(0x3fffffffu, unchecked(day.ElapsedDays + (uint)days));
                fashion.SynchronizeForwardTransaction(state, lover, previous, hardwareTime, elapsed, days);
                lover.Appointments.ClearFinished();
                statistics.AdvanceRtcAttendance(days, true);
                stagedProgression.PlayerActive.BeginNativeDay(0); //4cf018 just overwrote actual+4c.
                for (var slot = 0; slot < 4; ++slot) lover.Appointments.Clear(slot);
                LovePlusFriendQuestState.ClearActiveForClockSynchronization(state);
                diary.ArchiveCurrentDay();
                diary.BeginCurrentDay(hardwareTime);
                if (rawDays == 1) new LovePlusLoverIncomingTelephoneState(state).ObservePreviousMorningProcessed(day.Plan.Record(0).EventProcessed);
                day.SynchronizeClockForward(hardwareTime, days);
                //Profile+28 already equals target, so4cf2e0 does not replay
                //midnight feeling ticks after this explicit synchronization.
            }
            else day.CompleteClockObservation(hardwareTime, 0);
            LovePlusLoverClockPostRepair.Apply(state, lover);
            RecoverLoverActive(stagedProgression, previous, hardwareTime);
            state.WriteSavedAppearance((uint)lover.GirlId, lover.Appearance.ToSavedAppearance());
            LovePlusFriendTimeFlags.SetClock(state, checked((int)day.ElapsedDays), hardwareTime.Hour, 0);
            sync.Complete();
            telephone.Validate();
            progression.CommitLoverClockState(lover);
            if (stagedProgression.PlayerActive != null) progression.CommitPlayerActive(stagedProgression.PlayerActive);
            StoryMode.CommitLoverDay(day);
            if (diary != null) StoryMode.CommitLoverDiary(diary);
            scenarioState.RestoreSnapshot(state.CaptureSnapshot());
            telephone.Publish();
            homeFashion.Publish(fashion);
            return true;
        }

        private static bool CrossedSeasonBoundary(DateTime previous, DateTime target)
        {
            foreach (var month in new[] { 3, 6, 9, 12 })
            {
                var date = new DateTime(target.Year, month, 1);
                if (date > target) date = date.AddYears(-1);
                if (date > previous) return true;
            }
            return false;
        }

        private static void ApplySynchronizationFeeling(LovePlusLoverModeState lover, ScenarioGameState state,
            uint elapsedDays, DateTime previous, DateTime target)
        {
            var firstUnit = LoverClockUnit(previous.Hour) + 1;
            var lastUnit = LoverClockUnit(target.Hour);
            if (firstUnit > lastUnit) return; //No26a514 means no feeling/previous write.
            var statistics = new LovePlusLoverStatisticsState(state);
            if (!statistics.TryReadClockFeelingOwners(out var a4, out var e0, out var f4, out var contactDays, out var contactKind) ||
                !lover.Feeling.HasValue || !lover.Friendship.HasValue ||
                !new LovePlusLoverMailFeelingClock(state).TryDaysSinceSend(target, out var daysSinceMail))
                throw new NotSupportedException("Original clock feeling owners are unavailable.");
            var input = new LovePlusLoverFeelingTickInput(a4, e0, f4, daysSinceMail, lover.Appointments.HasDate,
                contactDays, contactKind, (flag, hour) => LovePlusFriendTimeFlags.TestAndExpireWithProgressDay(state, flag,
                    new LovePlusProgressDayCounterState(state).ReadNullable(), hour, 0));
            var feeling = lover.Feeling.Value;
            for (var unit = firstUnit; unit <= lastUnit; ++unit)
                feeling = LovePlusLoverFeelingTick.Evaluate(feeling, (uint)lover.Friendship.Value, lover.GirlId, unit, input);
            lover.ApplyClockFeeling(feeling);
        }
    }
}
