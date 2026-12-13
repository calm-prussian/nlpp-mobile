using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverTelephoneManagerSession
    {
        private bool incomingTimerStarted, incomingTimerSeeded;
        private double incomingLastMonotonic, incomingPollSeconds, incomingRingSeconds;
        public bool IsRinging => manager.state_44 == 2 || manager.state_44 == 3;
        public byte IncomingKind => IsRinging ? manager.incoming_47 : (byte)0;
        public double IncomingRingSeconds => IsRinging ? incomingRingSeconds : 0;

        //5d83b0's busy branch refreshes +48 (last tick) without consuming
        //the ring at +58. This is transient process time, not saved history.
        public void ObserveBusyIncomingClock(double monotonicSeconds)
        {
            if (IsRinging && incomingTimerStarted) incomingLastMonotonic = monotonicSeconds;
        }

        /// <summary>Compatibility entry point for the independently verified
        /// date-result selector. Production Home supplies its Action/calendar
        /// owners through PollIncoming to enable the following appointment chain.</summary>
        public bool PollDateFollowup(ScenarioGameState state, LovePlusLoverModeState lover,
            DateTime now, double monotonicSeconds, bool calendarBusy)
            => PollIncomingCore(state, lover, now, monotonicSeconds, calendarBusy, null, null);

        public bool PollIncoming(ScenarioGameState state, LovePlusLoverModeState lover,
            LovePlusLoverDayState day, LovePlusLoverCalendar calendar,
            DateTime now, double monotonicSeconds, bool calendarBusy)
            => PollIncomingOwners(state, lover, day, calendar, now, monotonicSeconds, calendarBusy, null);

        public bool PollAllInformationalIncoming(ScenarioGameState state, LovePlusProgressionState progression,
            LovePlusPlayerProfile profile, LovePlusLoverDayState day, LovePlusLoverCalendar calendar,
            DateTime now, double monotonicSeconds, bool calendarBusy, bool includeInvitations = false, bool includeMeetings = false)
        {
            if (progression == null) throw new ArgumentNullException(nameof(progression));
            var lover = progression.LoverMode;
            byte RemainingCandidate()
            {
                var record = new LovePlusLoverDateParentReturn(state);
                var missed = LovePlusLoverIncomingTelephoneState.Read(record, 9) ||
                    LovePlusLoverIncomingTelephoneState.Read(record, 10);
                var suppressBiorhythm = false;
                if (missed)
                    for (var slot = 0; slot < 4; slot++)
                        if (lover.Appointments.Record(slot).Status > 3) suppressBiorhythm = true;
                if (!suppressBiorhythm)
                {
                    var candidate = LovePlusLoverIncomingBiorhythmRules.Select(state, lover, profile,
                        progression.ProfileConfessionDate, now, () =>
                        {
                            if (!new LovePlusLoverIncomingTelephoneState(state).TryReadPreviousMorningProcessed(out var value))
                                throw new LovePlusLoverIncomingTelephoneState.UnavailableRecordException("Original previous morning event owner is unavailable.");
                            return value;
                        });
                    if (candidate != 0) return candidate;
                }
                var quarrel = LovePlusLoverIncomingQuarrelRules.Select(state, lover.GirlId);
                if (quarrel != 0) return quarrel;
                var band = LovePlusLoverTelephoneRules.TimeBandForHour(now.Hour);
                if (!includeInvitations || band < 2 || band >= 6) return 0;
                var route = LovePlusLoverIncomingInvitationRules.SelectInvitationRoute(now, true,
                    () => includeMeetings && LovePlusLoverIncomingInvitationRules.CanInviteMeeting(state, lover, now),
                    () => LovePlusLoverIncomingInvitationRules.CanInviteDate(state, lover, now,
                        LovePlusOriginalSchoolHolidayResolver.IsSchoolHoliday, (date, query) =>
                        {
                            if (!calendar.TryIsDay(date, query, out var answer))
                                throw new NotSupportedException("Original invitation calendar owner is unavailable.");
                            return answer;
                        }));
                if (route == 1 || route == 2) return route;
                if (route == 3)
                {
                    bool Holiday()
                    {
                        if (now.DayOfWeek == DayOfWeek.Sunday) return true;
                        foreach (var query in new[] {115,121,127,111})
                        {
                            if (!calendar.TryIsDay(now, query, out var answer))
                                throw new NotSupportedException("Meeting mail holiday owner is unavailable.");
                            if (answer) return true;
                        }
                        return false;
                    }
                    new LovePlusLoverResultMailDelivery(state, progression).AttemptMeeting(now, Holiday(), calendarBusy);
                }
                return 0;
            }
            return PollIncomingOwners(state, lover, day, calendar, now, monotonicSeconds, calendarBusy, RemainingCandidate);
        }

        private bool PollIncomingOwners(ScenarioGameState state, LovePlusLoverModeState lover,
            LovePlusLoverDayState day, LovePlusLoverCalendar calendar,
            DateTime now, double monotonicSeconds, bool calendarBusy, Func<byte> remainingCandidate)
        {
            if (day == null || calendar == null) throw new ArgumentNullException();
            int Patience(LovePlusLoverAppointmentRecord appointment)
            {
                if (!lover.CharacterType.HasValue || !lover.Feeling.HasValue)
                    throw new NotSupportedException("Original telephone relationship owner is unavailable.");
                return LovePlusLoverDateEnvironment.PatienceMinutes(lover.GirlId, lover.CharacterType.Value,
                    LovePlusLoverTelephoneRules.FeelingCategory(lover.CharacterType.Value, lover.Feeling.Value),
                    appointment.Spot, appointment.Date.Value.Month, appointment.Date.Value.Hour, calendar);
            }
            uint Forecast()
            {
                var scheduled = lover.Appointments.MainDate?.Date ?? new DateTime(2000, 1, 1);
                return LovePlusLoverWeatherResolver.Forecast(scheduled, calendar.ForcedSunny(scheduled));
            }
            byte AppointmentCandidate()
            {
                var record = new LovePlusLoverDateParentReturn(state);
                if (!record.TryReadTimeBand(out var previousBand))
                    throw new LovePlusLoverIncomingTelephoneState.UnavailableRecordException("Original telephone last call band is unavailable.");
                if (previousBand == LovePlusLoverTelephoneRules.TimeBandForHour(now.Hour) ||
                    LovePlusLoverIncomingAppointmentRules.IsSuppressed(lover.Appointments, day, now)) return 0;
                var candidate = LovePlusLoverIncomingAppointmentRules.Select(state, lover, now, Patience, Forecast);
                if (candidate != 0 && LovePlusLoverTelephoneRules.IsIncomingTimeAllowed(candidate,
                    LovePlusLoverTelephoneRules.TimeBandForHour(now.Hour))) return candidate;
                return remainingCandidate == null ? (byte)0 : remainingCandidate();
            }
            return PollIncomingCore(state, lover, now, monotonicSeconds, calendarBusy, AppointmentCandidate,
                () => LovePlusLoverIncomingAppointmentRules.SelectLate(state, lover, now, Patience), calendar);
        }

        private bool PollIncomingCore(ScenarioGameState state, LovePlusLoverModeState lover,
            DateTime now, double monotonicSeconds, bool calendarBusy, Func<byte> nextCandidate, Func<byte> urgentCandidate,
            LovePlusLoverCalendar calendar = null)
        {
            if (manager.state_44 == 4 || lover?.IsActive != true)
                return PollIncomingUnchecked(state, lover, now, monotonicSeconds, calendarBusy, nextCandidate, urgentCandidate, calendar);
            var elapsed = incomingTimerStarted ? Math.Max(0, monotonicSeconds - incomingLastMonotonic) : 0;
            // Only a candidate boundary or ring timeout can reach the lazy
            // historical readers after mutation. Avoid cloning each idle tick.
            var guarded = IsRinging ? manager.state_44 == 3 && incomingRingSeconds <= elapsed :
                calendar != null && new LovePlusLoverIncomingTelephoneState(state).TryRead(out var previous, out _) &&
                    previous.Date < now.Date ||
                incomingTimerStarted && (incomingPollSeconds <= elapsed || urgentCandidate != null &&
                    (int)(incomingPollSeconds / 60) != (int)((incomingPollSeconds - elapsed) / 60));
            if (!guarded) return PollIncomingUnchecked(state, lover, now, monotonicSeconds, calendarBusy, nextCandidate, urgentCandidate, calendar);
            if (state == null) throw new ArgumentNullException(nameof(state));
            var snapshot = state.CaptureSnapshot(); var previousManager = manager.Copy(); var previousRevision = revision;
            var timerStarted = incomingTimerStarted; var timerSeeded = incomingTimerSeeded;
            var lastMonotonic = incomingLastMonotonic; var pollSeconds = incomingPollSeconds; var ringSeconds = incomingRingSeconds;
            try { return PollIncomingUnchecked(state, lover, now, monotonicSeconds, calendarBusy, nextCandidate, urgentCandidate, calendar); }
            catch (Exception exception) when (exception is LovePlusLoverIncomingTelephoneState.UnavailableRecordException ||
                exception is LovePlusLoverIncomingTelephoneState.InvalidRecordException)
            {
                // These readers precede invitation mail delivery; no external
                // progression owner has been published at this failure boundary.
                state.RestoreSnapshot(snapshot); manager = previousManager; revision = previousRevision;
                incomingTimerStarted = timerStarted; incomingTimerSeeded = timerSeeded;
                incomingLastMonotonic = lastMonotonic; incomingPollSeconds = pollSeconds; incomingRingSeconds = ringSeconds;
                throw;
            }
        }

        private bool PollIncomingUnchecked(ScenarioGameState state, LovePlusLoverModeState lover,
            DateTime now, double monotonicSeconds, bool calendarBusy, Func<byte> nextCandidate, Func<byte> urgentCandidate,
            LovePlusLoverCalendar calendar)
        {
            if (state == null || lover == null) throw new ArgumentNullException();
            if (!lover.IsActive || lover.Appointments == null) return false;
            if (double.IsNaN(monotonicSeconds) || double.IsInfinity(monotonicSeconds))
                throw new ArgumentOutOfRangeException(nameof(monotonicSeconds));
            if (manager.state_44 == 4) return false;
            var persistent = new LovePlusLoverIncomingTelephoneState(state);
            if (!persistent.TryRead(out var previous, out var last))
                throw new LovePlusLoverIncomingTelephoneState.UnavailableRecordException("Original incoming telephone clock is unavailable in this save.");
            var record = new LovePlusLoverDateParentReturn(state);
            var dirty = false;
            var elapsed = incomingTimerStarted ? Math.Max(0, monotonicSeconds - incomingLastMonotonic) : 0;
            incomingLastMonotonic = monotonicSeconds;
            if (!incomingTimerSeeded)
            {
                incomingPollSeconds = 30 + state.NextRandom(570);
                incomingTimerSeeded = true; dirty = true;
            }
            incomingTimerStarted = true;
            var band = LovePlusLoverTelephoneRules.TimeBandForHour(now.Hour);
            if (IsRinging)
            {
                if (!LovePlusLoverTelephoneRules.IsIncomingTimeAllowed(manager.incoming_47, band))
                {
                    //5d83b0 invalid-band branch clears directly, without the
                    //recent-call/priority effects of timeout or dismissal.
                    manager.state_44 = manager.condition_45 = manager.incoming_47 = 0;
                    incomingRingSeconds = 0; revision++;
                }
                else if (manager.state_44 == 2) { manager.state_44 = 3; revision++; }
                else
                {
                    incomingRingSeconds -= elapsed;
                    if (incomingRingSeconds <= 0)
                    {
                        if (manager.incoming_47 == 1 || manager.incoming_47 == 2)
                            persistent.RecordInvitationAttempt(manager.incoming_47, false); //5d88b0..5d88d8.
                        DismissDateFollowup(state, now); dirty = true;
                    }
                }
                return dirty;
            }
            if (previous.Date != now.Date || LovePlusLoverTelephoneRules.TimeBandForHour(previous.Hour) != band)
            {
                record.SetFlag(39, 0); record.SetFlag(41, 0); dirty = true;
                if (incomingPollSeconds < 30) incomingPollSeconds = 30 + state.NextRandom(570);
                elapsed = 0;
            }
            //5d83b0 observes the RTC record only in idle state0.
            persistent.ObserveClock(now);
            if (calendar != null && previous.Date < now.Date &&
                ObserveSpecialDay(record, lover, calendar, previous, now)) return true;

            var previousMinutes = (int)(incomingPollSeconds / 60);
            incomingPollSeconds -= elapsed;
            if (incomingPollSeconds > 0)
            {
                //5d7134 urgent late-arrival calls are checked whenever the
                //countdown crosses a minute, before the regular candidate poll.
                if (urgentCandidate != null && (int)(incomingPollSeconds / 60) != previousMinutes)
                {
                    var urgent = urgentCandidate();
                    if (urgent != 0) { BeginRinging(urgent, now, record); dirty = true; }
                }
                return dirty;
            }
            byte candidate = 0;
            if (manager.condition_45 == 0 && !calendarBusy && !LovePlusLoverIncomingTelephoneState.Read(record, 42))
            {
                candidate = persistent.SelectDateFollowup(lover.Appointments, last);
                if (candidate != 0 && !LovePlusLoverTelephoneRules.IsIncomingTimeAllowed(candidate, band)) candidate = 0;
                if (candidate != 0)
                { record.SetFlag(40, 1); persistent.ObserveLastFollowup(candidate); }
                else if (nextCandidate != null) candidate = nextCandidate();
            }
            if (candidate != 0 && LovePlusLoverTelephoneRules.IsIncomingTimeAllowed(candidate, band))
                BeginRinging(candidate, now, record);
            incomingPollSeconds = (state.NextRandom(5) + 5) * 60;
            return true;
        }

        //5d83b0 checks special dates on a positive calendar-day change before
        //regular candidates, even if the random poll has not yet expired.
        private bool ObserveSpecialDay(LovePlusLoverDateParentReturn record, LovePlusLoverModeState lover,
            LovePlusLoverCalendar calendar, DateTime previous, DateTime now)
        {
            bool Matches(DateTime date, int query)
            {
                if (calendar.TryIsDay(date, query, out var match)) return match;
                throw new LovePlusLoverIncomingTelephoneState.UnavailableRecordException(
                    "Original special telephone date is unavailable: " + query);
            }

            var trip = lover.Appointments.Record(3);
            if (trip.IsActive && unchecked((uint)(now.Date - trip.Date.Value.Date).Days) < 2)
                record.SetFlag(42, 1);
            //5d5f58. A travel flag with an appointment allows this check only
            //on its departure date. 7332d8 reads the actual hour, not the band.
            if (now.Hour == 0 && (!LovePlusLoverIncomingTelephoneState.Read(record, 42) ||
                trip.IsActive && trip.Date.Value.Date == now.Date))
            {
                var heroineBirthday = Matches(now, lover.GirlId);
                var playerBirthday = Matches(now, 74);
                var anniversary = !heroineBirthday && !playerBirthday && Matches(now, 75);
                if (heroineBirthday || playerBirthday) manager.condition_45 = 1;
                else if (anniversary) manager.condition_45 = 2;
                var needsFeeling = heroineBirthday && playerBirthday || anniversary;
                if (needsFeeling && (!lover.CharacterType.HasValue || !lover.Feeling.HasValue))
                    throw new LovePlusLoverIncomingTelephoneState.UnavailableRecordException("Original special telephone relationship is unavailable.");
                if (playerBirthday && !heroineBirthday || needsFeeling &&
                    LovePlusLoverTelephoneRules.FeelingCategory(lover.CharacterType.Value, lover.Feeling.Value) == 4)
                {
                    BeginRinging(4, now, record);
                    return true;
                }
            }
            if (manager.condition_45 != 0)
            {
                record.SetFlag(37, 1);
                return false;
            }
            if (previous.Year <= 2000) return false; //5d659c ignores the initial clock.

            //5d659c scans back from today, skipping today in hour zero. A
            //birthday ends the search; an anniversary supersedes New Year.
            byte priority = 0;
            DateTime messageDate = default;
            var days = Math.Min(14, (now.Date - previous.Date).Days);
            for (var offset = now.Hour == 0 ? 1 : 0; offset < days; offset++)
            {
                var day = now.Date.AddDays(-offset);
                if (Matches(day, 74)) { priority = 1; messageDate = day; break; }
                if (Matches(day, 75)) { priority = 2; messageDate = day; }
                else if (priority == 0 && Matches(day, 3)) { priority = 3; messageDate = day; }
            }
            if (priority != 0)
            {
                record.ObserveRecentCall(priority, NativeClock(messageDate));
                record.SetFlag(0, 1);
            }
            return false;
        }

        private void BeginRinging(byte candidate, DateTime now, LovePlusLoverDateParentReturn record)
        {
            manager = record.CloseIncoming(Capture(now));
            manager.outgoing_46 = 0; manager.incoming_47 = candidate; manager.state_44 = 2;
            incomingRingSeconds = 20; record.ObserveTimeBand((uint)LovePlusLoverTelephoneRules.TimeBandForHour(now.Hour));
            revision++;
        }

        //4d0a9c→5d7d74. Prepare on the cloned RTC state so flags/RNG and the
        //transient timer can be published only after all daily owners succeed.
        public ClockReset PrepareClockReset(ScenarioGameState stagedState, bool clearFlag39)
            => PrepareClockReset(stagedState, clearFlag39, incomingPollSeconds);

        private ClockReset PrepareClockReset(ScenarioGameState stagedState, bool clearFlag39, double remainingSeconds)
        {
            if (stagedState == null) throw new ArgumentNullException(nameof(stagedState));
            var record = new LovePlusLoverDateParentReturn(stagedState);
            if (clearFlag39) record.SetFlag(39, 0);
            record.SetFlag(41, 0);
            var seconds = remainingSeconds;
            if (seconds < 30) seconds = 30 + stagedState.NextRandom(570);
            return new ClockReset(this, revision, seconds);
        }

        public sealed class ClockReset
        {
            private readonly LovePlusLoverTelephoneManagerSession owner;
            private readonly uint expectedRevision;
            private readonly double seconds;
            private bool published;
            internal ClockReset(LovePlusLoverTelephoneManagerSession owner, uint revision, double seconds)
            { this.owner = owner; expectedRevision = revision; this.seconds = seconds; }
            public void Validate()
            {
                if (published) throw new InvalidOperationException("Telephone clock reset was already published.");
                owner.ValidateRevision(expectedRevision);
            }
            public void Publish()
            {
                Validate(); owner.incomingPollSeconds = seconds; owner.incomingTimerSeeded = true;
                owner.revision++; published = true;
            }
            public ClockReset Continue(ScenarioGameState stagedState, bool clearFlag39)
            {
                Validate();
                var next = owner.PrepareClockReset(stagedState, clearFlag39, seconds);
                published = true; //Only the final preparation may publish.
                return next;
            }
        }

        public void DismissDateFollowup(ScenarioGameState state, DateTime now)
        {
            if (!IsRinging) return;
            if (manager.incoming_47 != 1 && manager.incoming_47 != 2 && !LovePlusLoverIncomingTelephoneTransaction.IsSupportedInformationalIncoming(manager.incoming_47))
                throw new NotSupportedException("This incoming call needs a different lifecycle.");
            ApplyReturnedManager(new LovePlusLoverDateParentReturn(state).CloseIncoming(Capture(now)));
            incomingRingSeconds = 0;
        }

        public OutgoingCall BeginIncomingInvitation(ScenarioGameState transaction, DateTime now, ulong token, byte kind)
        {
            if (transaction == null) throw new ArgumentNullException(nameof(transaction));
            if ((kind != 1 && kind != 2) || !IsRinging || IncomingKind != kind || token == 0)
                throw new InvalidOperationException("No original date invitation is ringing.");
            if (!LovePlusLoverTelephoneRules.IsIncomingTimeAllowed(kind,
                LovePlusLoverTelephoneRules.TimeBandForHour(now.Hour)))
                throw new InvalidOperationException("Incoming telephone time band has ended.");
            var local = Capture(now); local.state_44 = 4;
            return new OutgoingCall(this, revision, local);
        }

        public OutgoingCall BeginDateFollowup(ScenarioGameState transaction, DateTime now, ulong token)
        {
            if (!IsRinging || !LovePlusLoverIncomingTelephoneTransaction.IsSupportedInformationalIncoming(IncomingKind) || token == 0)
                throw new InvalidOperationException("No original informational call is ringing.");
            if (!LovePlusLoverTelephoneRules.IsIncomingTimeAllowed(IncomingKind,
                LovePlusLoverTelephoneRules.TimeBandForHour(now.Hour)))
                throw new InvalidOperationException("Incoming telephone time band has ended.");
            var local = Capture(now); local.state_44 = 4;
            return new OutgoingCall(this, revision, local);
        }
    }
}
