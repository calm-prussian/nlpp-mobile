using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusStoryModeSession
    {
        public LovePlusLoverDayState LoverCurrentDay => StoryMode.LoverCurrentDay;

        // Invoke once at the fresh native relationship/Home transition, never
        // as an automatic migration for a legacy save missing this owner.
        public void InitializeLoverHome(bool enterHome = true, DateTime? observedTime = null)
        {
            RequireLoverHomeBoundary();
            if (StoryMode.LoverCurrentDay != null)
                throw new InvalidOperationException("Lover current-day owner already exists.");
            var date = observedTime ?? DateTime.Now;
            StoryMode.InitializeLoverDay(date);
            //4a3d34 resets the actual statistics progress scalar at new Lover entry.
            new LovePlusProgressDayCounterState(scenarioState).ResetForMode();
            new LovePlusLoverStatisticsState(scenarioState).TryObserveLogin(date, out _);
            new LovePlusLoverReceivedGiftState(scenarioState).BindSharedLoverOwner(progression.LoverMode);
            progression.PlayerActive?.BindRelationship((uint)progression.LoverMode.Friendship.Value);
            LovePlusFriendTimeFlags.SetClock(scenarioState, 0, date.Hour, 0);
            if (enterHome) StoryMode.EnterLoverHome();
        }

        public void EnterLoverHome()
        {
            RequireLoverHomeBoundary();
            StoryMode.EnterLoverHome();
            if (progression.LoverMode.CurrentSleep == null || progression.LoverMode.CurrentSleep.IsComplete)
                LovePlusFriendTimeFlags.SetClockFrozen(scenarioState, false);
        }

        public LovePlusEventState BeginOrContinueLoverSleep(DateTime date,
            Func<byte, LovePlusLoverSleepEventResolver.Selection> resolve)
        {
            if (resolve == null) throw new ArgumentNullException(nameof(resolve));
            var sleep = progression.LoverMode.CurrentSleep;
            if (sleep != null && !sleep.IsComplete) return ContinueLoverSleep(resolve);
            if (new LovePlusLoverClockRecoveryState(scenarioState).PlayerHasSlept) return null;
            return BeginLoverSleep(date, resolve);
        }

        public LovePlusFriendSpotVisitContext CreateLoverSpotVisitContext(bool? nativeDateContextPresent)
        {
            if (!progression.LoverMode.IsActive)
                throw new InvalidOperationException("Lover visit context requires the live relationship owner.");
            if (LoverCurrentDay?.HasClockOwner != true)
                throw new NotSupportedException("Lover visit context requires its saved RTC owner.");
            return new LovePlusFriendSpotVisitContext(new LovePlusOriginalCalendarDate(LoverCurrentDay.Date.Year, LoverCurrentDay.Date.Month,
                    LoverCurrentDay.Date.Day, LovePlusOriginalCalendarDateSeed.Id),
                lover: progression.LoverMode, nativeDateContextPresent: nativeDateContextPresent);
        }

        public void ObserveLoverClock(DateTime observedTime,
            Func<LovePlusProgressionState, ScenarioGameState, LovePlusLoverDayState, int, DateTime, IReadOnlyList<ulong>, LovePlusLoverScheduleEvent> resolveOffline = null,
            LovePlusLoverHomeFashionState homeFashion = null, LovePlusApplicationClockState applicationClock = null,
            TimeSpan? clockOffset = null)
        {
            RequireLoverHomeBoundary();
            var day = LoverCurrentDay;
            if (day?.HasClockOwner != true)
                throw new NotSupportedException("The saved Lover RTC owner is unavailable.");
            if (progression.LoverMode.CurrentSleep != null && !progression.LoverMode.CurrentSleep.IsComplete)
            {
                if (clockOffset.HasValue) throw new InvalidOperationException("Finish the current night before changing the clock.");
                return; // Resume the saved night before consuming another clock boundary.
            }
            var stagedProgression = LovePlusProgressionState.FromSnapshot(progression.CaptureSnapshot());
            var stagedState = ScenarioGameState.FromSnapshot(scenarioState.CaptureSnapshot());
            var stagedDay = LovePlusLoverDayState.Restore(day.CaptureSnapshot());
            var stagedDiary = StoryMode.LoverDiary?.Copy();
            var stagedFashion = homeFashion?.Copy();
            var stagedApplication = applicationClock?.Copy();
            var applicationDays = (observedTime.Date - day.ObservedAt.Value.Date).Days;
            stagedApplication?.ApplyPrelude(stagedState, applicationDays);
            LovePlusLoverTelephoneManagerSession.ClockReset telephoneReset = null;
            ObserveLoverClockCore(stagedProgression, stagedState, stagedDay, stagedDiary, observedTime, () =>
            {
                if (!stagedDay.IsEmpty)
                    SettleOfflineScheduledActions(stagedProgression, stagedState, stagedDay, stagedDiary, StoryMode.Profile, resolveOffline);
            }, () => telephoneReset = telephoneReset == null
                ? LovePlusLoverTelephoneManagerSession.For(scenarioState).PrepareClockReset(stagedState, true)
                : telephoneReset.Continue(stagedState, true), stagedFashion, StoryMode.Profile);
            RecoverLoverActive(stagedProgression, day.ObservedAt.Value, observedTime);
            if (clockOffset.HasValue) new LovePlusLoverClockSynchronizationState(stagedState).SetOffset(clockOffset.Value);
            telephoneReset?.Validate();
            // Missing late date/appearance/statistic owners must not leak an
            // earlier feeling tick or expired time flag into the live save.
            progression.CommitLoverClockState(stagedProgression.LoverMode, stagedProgression.FriendMode);
            if (stagedProgression.PlayerActive != null) progression.CommitPlayerActive(stagedProgression.PlayerActive);
            StoryMode.CommitLoverDay(stagedDay);
            if (stagedDiary != null) StoryMode.CommitLoverDiary(stagedDiary);
            scenarioState.RestoreSnapshot(stagedState.CaptureSnapshot());
            telephoneReset?.Publish();
            if (homeFashion != null) homeFashion.Publish(stagedFashion);
            if (stagedApplication != null)
            {
                stagedApplication.ObserveDailyUpdate(applicationDays);
                applicationClock.Publish(stagedApplication);
            }
        }

        private static void ObserveLoverClockCore(LovePlusProgressionState progression,
            ScenarioGameState scenarioState, LovePlusLoverDayState day, LovePlusLoverDiaryArchive diary,
            DateTime observedTime, Action settleOffline, Action prepareTelephoneReset,
            LovePlusLoverHomeFashionState homeFashion, LovePlusPlayerProfile profile)
        {
            var previous = day.ObservedAt.Value;
            observedTime = DateTime.SpecifyKind(observedTime, DateTimeKind.Unspecified);
            // Recover the saved night before applying the requested clock jump.
            RestoreLegacyLoverSleepLighting(progression.LoverMode.CurrentSleep, scenarioState, previous);
            var clockRecovery = new LovePlusLoverClockRecoveryState(scenarioState);
            // 4d0f98 also clears the marker on entry during the 05:00–21:00 window.
            if (!LovePlusLoverClockRecoveryState.IsNightForRoomLighting(observedTime) &&
                clockRecovery.TryReadPlayerClockMarker(out var marker) && marker != 0)
                clockRecovery.ClearPlayerClockMarker();
            var rawDays = (observedTime.Date - previous.Date).Days;
            var days = LovePlusLoverClockDayAdvance.Resolve(previous, observedTime, diary?.Current);
            if (observedTime < previous)
            {
                clockRecovery.ApplyRollback(previous, observedTime, days);
                prepareTelephoneReset();
                if (days <= 0)
                {
                    new LovePlusLoverStatisticsState(scenarioState).TryObserveLogin(observedTime, out _);
                    if (days < 0)
                    {
                        if (diary == null) throw new NotSupportedException("Original Diary owner is unavailable.");
                        diary.RequireCurrent(day.Date);
                        diary.BeginCurrentDay(observedTime);
                        new LovePlusLoverIncomingTelephoneState(scenarioState).ObservePreviousMorningProcessed(0);
                    }
                    CompleteLoverCalendarFeeling(progression.LoverMode, scenarioState, day, observedTime, day.ElapsedDays, prepareTelephoneReset);
                    if (days < 0) day.ObserveClockRollback(observedTime);
                    else day.CompleteClockObservation(observedTime, 0);
                    LovePlusFriendTimeFlags.SetClock(scenarioState, checked((int)day.ElapsedDays), observedTime.Hour, 0);
                    return;
                }
            }
            if (observedTime == previous && days == 0) return;
            if (observedTime >= previous && previous.AddHours(-5).Date != observedTime.AddHours(-5).Date)
            {
                clockRecovery.ClearPlayerClockMarker();
                LovePlusLoverClockSynchronizationFlags.ApplyDaily(scenarioState);
                clockRecovery.ObserveQuestTimeBits(0);
            }
            var statistics = new LovePlusLoverStatisticsState(scenarioState);
            if (!statistics.TryReadClockFeelingOwners(out var a4, out var e0, out var f4,
                out var contactDays, out var contactKind))
                throw new NotSupportedException("The saved Lover clock statistics are unavailable.");
            var lover = progression.LoverMode;
            if (!lover.Feeling.HasValue || !lover.Friendship.HasValue)
                throw new NotSupportedException("The saved Lover feeling owner is unavailable.");
            //4d0a9c reads Mail+18 (last successful outgoing send to the
            //current Lover), and7312cc tests active appointment slots0/1.
            //Receiving/opening mail does not change the original send clock.
            var mailClock = new LovePlusLoverMailFeelingClock(scenarioState);
            if (!mailClock.TryDaysSinceSend(observedTime, out var daysSinceMail))
                throw new NotSupportedException("The saved Lover outgoing-mail clock is unavailable.");
            var input = new LovePlusLoverFeelingTickInput(a4, e0, f4,
                daysSinceMail, lover.Appointments?.HasDate == true, contactDays, contactKind,
                (flag, hour) => LovePlusFriendTimeFlags.TestAndExpireWithProgressDay(scenarioState, flag,
                    new LovePlusProgressDayCounterState(scenarioState).ReadNullable(), hour, 0));
            var feeling = lover.Feeling.Value;
            var lastUnit = rawDays < 0 ? -1 : rawDays > 0 ? 6 : LoverClockUnit(observedTime.Hour);
            RecordLoverClockWork(progression, day, previous, observedTime);
            for (var unit = LoverClockUnit(previous.Hour) + 1; unit <= lastUnit; unit++)
                feeling = LovePlusLoverFeelingTick.Evaluate(feeling, (uint)lover.Friendship.Value, lover.GirlId, unit, input);
            // 4d0e50 calls 4d0a9c before 4d10b8; daily counters must not affect
            // the clock ticks being caught up. No Friend day is advanced here.
            if (LoverClockUnit(previous.Hour) + 1 <= lastUnit) lover.ApplyClockFeeling(feeling);
            if (observedTime >= previous)
            {
                //4d0a9c finishes its actual raw-clock prelude before4d10b8.
                prepareTelephoneReset();
                if (rawDays == 0 && scenarioState.ReadBitFlag(0x04000641) == 0)
                { scenarioState.WriteBitFlag(0x0400063f, 0); scenarioState.WriteBitFlag(0x04000640, 0); }
                else if (rawDays != 0 && (scenarioState.ReadBitFlag(0x0400063f) != 0 || scenarioState.ReadBitFlag(0x04000640) != 0))
                { scenarioState.WriteBitFlag(0x0400063f, 1); scenarioState.WriteBitFlag(0x04000640, 1); scenarioState.WriteBitFlag(0x04000641, 1); }
            }
            statistics.TryObserveLogin(observedTime, out _);
            if (days > 0)
            {
                statistics.TryAdvanceClockCounters((uint)days);
                statistics.TryAdvanceContactDay((uint)days);
                LovePlusLoverClockForwardFlags.ApplyObserved(scenarioState, previous, observedTime,
                    profile?.BirthMonth, progression.ProfileConfessionDate?.Month, lover.GirlId, days);
                lover.AdvanceRtcDays(previous, observedTime, homeFashion == null, days);
                homeFashion?.AdvanceTransaction(scenarioState, lover, previous, observedTime,
                    Math.Min(0x3fffffffu, unchecked(day.ElapsedDays + (uint)days)), effectiveDays: days);
                //5d4f20 clears completed accepted records before5d9158 reads slot3.
                lover.Appointments.ClearFinished();
                new LovePlusLoverIncomingTelephoneState(scenarioState).AdvanceRealTimeDay(
                    (uint)days, lover.Appointments, observedTime);
                if (lover.Appearance != null)
                    scenarioState.WriteSavedAppearance((uint)lover.GirlId, lover.Appearance.ToSavedAppearance());
                var seasonChanged = LoverSeason(previous.Month) != LoverSeason(observedTime.Month);
                LovePlusFriendSpotCounts.AdvanceKnownNativeOwner(scenarioState, days, seasonChanged || days > 180, true);
                //4d10b8→48e1dc expires the same inventory effect counters
                //used by4d2324; category3 receipts populate this actual owner.
                LovePlusOriginalAbilityEffectResolver.AdvanceModifierCounters(scenarioState, days);
                //4cf018 recomputes its raw calendar delta. Negative days
                //clear attendance and return before personality callbacks.
                if (rawDays >= 0) progression.FriendMode.MailCallbacks.TryAdvancePersonality();
                statistics.AdvanceRtcAttendance(rawDays);
                //4d10b8:4d1fa4 advances the actual attendance owner, then
                //4d1fc0 calls3df514 with that owner's updated+4c streak.
                //This also runs for an effective day advance with rawDays0;
                //do not replace an unknown legacy streak with zero.
                if (progression.PlayerActive == null || !statistics.TryReadAttendance(8, out var activeStreak))
                    throw new NotSupportedException("Original daily Active recovery needs its saved attendance owner.");
                progression.PlayerActive.BeginNativeDay(activeStreak);
                if (rawDays > 0)
                {
                    //4d10b8 ends in4cf018: unlike Skip's4d28bc, the relationship
                    //daily helper observes Clock+a4 AFTER its day increment and
                    //runs after Fashion/appointment/telephone maintenance.
                    if (lover.FashionRelationship == null || !lover.CharacterType.HasValue ||
                        !statistics.TryReadClockFeelingOwners(out a4, out e0, out f4, out contactDays, out contactKind))
                        throw new NotSupportedException("Original Lover daily relationship owners are unavailable.");
                    //Older saves did not retain+42c/+438. Their known feeling
                    //can advance without fabricating those independent counters.
                    feeling = lover.DailyRelationship != null
                        ? lover.DailyRelationship.AdvanceDays(rawDays, lover.Feeling.Value,
                            (uint)lover.Friendship.Value, lover.CharacterType.Value, a4)
                        : LovePlusLoverRelationshipDaily.EvaluateFeeling(rawDays, lover.Feeling.Value, (uint)lover.Friendship.Value, a4);
                    lover.ApplyClockFeeling(feeling);
                    lover.FashionRelationship.AdvanceDays(rawDays, true);
                    var ability = new LovePlusPlayerAbilityState(scenarioState);
                    var mean = (ability.Get(0) + ability.Get(1) + ability.Get(2) + ability.Get(3)) >> 2;
                    var personalityKnown = lover.TryAdvancePersonality(scenarioState, progression.FriendMode.MailCallbacks,
                        LovePlusAbilityDisplay.GetHeartCount(mean), rawDays, true, (oldType, newType) =>
                        {
                            var calendar = new LovePlusLoverCalendar(profile, progression.ProfileConfessionDate, lover.GirlId);
                            bool Query(int id)
                            {
                                if (!calendar.TryIsDay(observedTime, id, out var result))
                                    throw new NotSupportedException("Original personality mail calendar is unavailable.");
                                return result;
                            }
                            var holiday = observedTime.DayOfWeek == DayOfWeek.Sunday || calendar.IsSchoolHoliday(observedTime);
                            var trip = scenarioState.ReadBitFlag(0x01000012u) != 0 || scenarioState.ReadBitFlag(0x02000012u) != 0 ||
                                scenarioState.ReadBitFlag(0x03000012u) != 0;
                            var busy = LovePlusLoverTelephoneRules.IsCalendarBusy(
                                LovePlusLoverTelephoneRules.TimeBandForHour(observedTime.Hour), Query, true, trip);
                            new LovePlusLoverResultMailDelivery(scenarioState, progression).DeliverPersonalityChange(
                                oldType, newType, observedTime, holiday, busy);
                        });
                    //A legacy unknown axis cannot determine a requested type
                    //change. Keep that request/its dependent naming state intact.
                    if (personalityKnown || scenarioState.ReadBitFlag(0x04000019u) == 0)
                    {
                        var level = LovePlusGirlFeelingRules.Level(lover.CharacterType.Value, lover.Feeling.Value);
                        LovePlusLoverPlayerNameSession.TryAdvanceNameDays(scenarioState, level, rawDays);
                        if (lover.DailyRelationship != null)
                            LovePlusLoverPlayerNameSession.TryUpdateDailyNameRequests(scenarioState, level,
                                (uint)lover.Friendship.Value, lover.DailyRelationship.steady_42c, lover.DailyRelationship.high_438);
                    }
                    LovePlusKissSessionCounters.TryConsumeCafeThreshold(scenarioState, out _);
                    feeling = lover.Feeling.Value; //280190 may have changed this scalar.

                }

                // 4d0e50/4d10b8 precede4ce32c. The picker and Diary
                // snapshot must see advanced feeling/counters on this staged owner.
                settleOffline();
                if (diary == null) throw new NotSupportedException("Original Diary owner is unavailable.");
                diary.RequireCurrent(day.Date);
                diary.ArchiveCurrentDay();
                diary.BeginCurrentDay(observedTime);
                if (rawDays == 1 && day.Plan != null)
                    new LovePlusLoverIncomingTelephoneState(scenarioState)
                        .ObservePreviousMorningProcessed(day.Plan.Record(0).EventProcessed);
                CompleteLoverCalendarFeeling(lover, scenarioState, day, observedTime,
                    Math.Min(0x3fffffffu, unchecked(day.ElapsedDays + (uint)days)), prepareTelephoneReset);
            }
            day.CompleteClockObservation(observedTime, days);
            LovePlusFriendTimeFlags.SetClock(scenarioState, checked((int)day.ElapsedDays), observedTime.Hour, 0);
        }

        //4cf2e0 runs after the actual4ce32c completion, including its
        //state11 zero/negative routes. Profile+28 is independent of+38 and
        //the retained Action date. Explicit sync has already adopted target.
        private static void CompleteLoverCalendarFeeling(LovePlusLoverModeState lover, ScenarioGameState state,
            LovePlusLoverDayState day, DateTime target, uint elapsedDays, Action prepareTelephoneReset)
        {
            if (!day.CalendarObservedAt.HasValue)
                throw new NotSupportedException("The saved calendar observation is unavailable.");
            if (day.CalendarObservedAt.Value.Date == target.Date) return;
            if (target.Hour >= 5)
            {
                var recovery = new LovePlusLoverClockRecoveryState(state);
                recovery.ClearPlayerClockMarker();
                LovePlusLoverClockSynchronizationFlags.ApplyDaily(state);
                recovery.ObserveQuestTimeBits(0);
            }
            ApplySynchronizationFeeling(lover, state, elapsedDays, target.Date, target);
            //Second raw same-day prelude; Continue retains the first prepared
            //timer and RNG result instead of preparing again from live state.
            prepareTelephoneReset();
            if (state.ReadBitFlag(0x04000641) == 0)
            { state.WriteBitFlag(0x0400063f, 0); state.WriteBitFlag(0x04000640, 0); }
        }

        private static int LoverClockUnit(int hour)
        {
            var result = 0;
            foreach (var threshold in new[] { 5, 8, 12, 15, 18, 21 })
                if (hour >= threshold) result++;
            return result;
        }

        private static void RecoverLoverActive(LovePlusProgressionState progression, DateTime previous, DateTime now)
        {
            var active = progression.PlayerActive;
            if (active == null) return; // No original Active owner in a legacy save.
            var lover = progression.LoverMode;
            // The whole-day branch does not read the bound relationship.
            uint? friendship = LovePlusPlayerActiveState.NextRecoveryTime(previous).Date == now.Date
                ? unchecked((uint)(lover.Friendship ?? throw new NotSupportedException("Original Active relationship is unavailable.")))
                : (uint?)null;
            int? feeling = lover.CharacterType.HasValue && lover.Feeling.HasValue
                ? LovePlusGirlFeelingRules.Level(lover.CharacterType.Value, lover.Feeling.Value) : (int?)null;
            active.RecoverRealtime(previous, now, friendship, feeling);
        }

        private static void RecordLoverClockWork(LovePlusProgressionState progression, LovePlusLoverDayState day,
            DateTime previous, DateTime target)
        {
            //4d0a9c only calls359524 when the raw calendar delta is nonzero.
            //On forward entry it visits the remaining old-day units through6;
            //54b884 maps units2..5 to Action slots0..3 (all others ->4).
            //Do not multiply by absent days or consult the processed marker.
            if (target.Date <= previous.Date) return;
            var wallet = progression.LoverMode.Wallet;
            if (wallet == null) return;
            for (var unit = LoverClockUnit(previous.Hour) + 1; unit <= 6; ++unit)
                if (unit >= 2 && unit <= 5) wallet.RecordWork(checked((byte)day.Category(unit - 2)), true);
        }

        private static int LoverSeason(int month) => month >= 3 && month <= 5 ? 0 :
            month >= 6 && month <= 8 ? 1 : month >= 9 && month <= 11 ? 2 : 3;

        private void RequireLoverHomeBoundary()
        {
            if (!progression.LoverMode.IsActive)
                throw new InvalidOperationException("Lover home requires an active relationship.");
            if (StoryMode.Phase != LovePlusStoryModePhase.FriendModeCompleted &&
                StoryMode.Phase != LovePlusStoryModePhase.LoverHome)
                throw new InvalidOperationException("Finish the pending story before entering Lover home.");
        }
    }
}
