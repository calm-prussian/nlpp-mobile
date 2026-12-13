using System;
using System.Linq;
using Newtonsoft.Json;

namespace LovePlus.Scenario
{
    /// <summary>Original outgoing meeting1 / ordinary date2 and incoming invitation transaction.
    /// Selectors mutate only drafts;119/127 retain their separate original timing.
    /// Telephone writes publish on script completion; shared MailHost pulses
    /// can publish their own journal while the Skip call is running.</summary>
    public sealed partial class LovePlusLoverInvitationTransaction
    {
        private readonly ScenarioGameState live;
        private ScenarioRuntime appointmentRuntime;
        private LovePlusLoverModeState scriptRelationship;
        private readonly LovePlusProgressionState progression;
        private readonly LovePlusLoverModeState lover;
        private readonly LovePlusSkipSession skip;
        private readonly LovePlusLoverAppointmentState liveAppointments;
        private readonly byte skipSlot, skipWeekday;
        private string stateBaseline;
        private readonly string appointmentBaseline, activeBaseline;
        private int callback10, callback1C;
        private int feelingBaseline;
        private readonly System.Collections.Generic.List<int> meetingFeelings = new System.Collections.Generic.List<int>();
        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<ScenarioGameState, object> acceptedMailPulses = new();
        private int? callbackPrevious10, callbackPrevious1C;
        private readonly Func<DateTime, int, bool> calendar;
        private readonly Func<DateTime, bool> eveningParkOpen;
        private readonly bool schoolGate;
        //5d4c98 captures this independently of later Relationship writers.
        private int feelingTier;
        private readonly LovePlusFriendMailCallbackState callbacks = new LovePlusFriendMailCallbackState();
        private readonly LovePlusLoverTelephoneManagerSession.OutgoingCall telephoneManager;
        public ScenarioGameState State { get; }
        public LovePlusLoverAppointmentState Appointments { get; }
        public LovePlusPlayerActiveState Active { get; }
        public DateTime Now { get; }
        public ulong Token { get; }
        public bool MeetingAccepted { get; private set; }
        public bool DateAccepted { get; private set; }
        public bool PlaceAccepted { get; private set; }
        public byte PermittedBands { get; private set; }
        public LovePlusFriendMailCallbackState ParameterPlayerAxes => callbacks;
        public LovePlusProgressionState ParameterProgression => progression;
        public bool IsCommitted { get; private set; }
        public bool IsSkip => skip != null;
        public bool IsMeeting => IncomingType == 1 || OutgoingType == 1;
        private bool UsesCurrentTimeForSelector => IsMeeting || (!IsSkip && Appointments.Draft.Date?.Date == Now.Date);
        public DateTime MinimumSelectableTime => timeWindow?.MinimumTime(Now) ?? (UsesCurrentTimeForSelector
            ? Now.Date.AddMinutes(Now.Hour * 60 + (Now.Minute / 10 + 1) * 10)
            : Now.Date.AddHours(8));
        public DateTime InitialSelectableTime => timeWindow?.InitialTime(Now) ??
            (UsesCurrentTimeForSelector ? MinimumSelectableTime : Now.Date.AddHours(12));
        public DateTime MaximumSelectableTime => Now.Date.AddMinutes(timeWindow?.MaximumMinutes ?? 1200);
        public byte OutgoingType { get; }
        public byte IncomingType { get; }
        public System.Collections.Generic.IReadOnlyList<LovePlusLoverMeetingMap.Entry> MeetingPlaces =>
            IsMeeting ? ReadMeetingPlaces(CreateMapPreview()) :
                throw new InvalidOperationException("This invitation does not own MapSelect7.");

        private System.Collections.Generic.IReadOnlyList<LovePlusLoverMeetingMap.Entry> ReadMeetingPlaces(ScenarioGameState map) =>
            LovePlusLoverMeetingMap.Build(map, Now, State.NativeWeather.weather,
                LovePlusOriginalSchoolHolidayResolver.IsSchoolHoliday(Now), query => calendar(Now, query));

        public ScenarioGameState CreateMapPreview() => LovePlusSharedMapState.CreateLegacyPreview(State);

        public LovePlusLoverInvitationTransaction(ScenarioGameState state, LovePlusProgressionState progression,
            DateTime now, Func<DateTime, int, bool> calendar, Func<DateTime, bool> eveningParkOpen, bool reschedule = false, byte incomingKind = 0, bool outgoingMeeting = false, bool extraDate = false, bool travelReschedule = false, LovePlusLoverCalendar travelCalendar = null)
            : this(state, progression, now, calendar, eveningParkOpen, reschedule, incomingKind,
                outgoingMeeting, extraDate, travelReschedule, travelCalendar, null, null) { }

        internal LovePlusLoverInvitationTransaction(LovePlusSkipSession skip, DateTime telephoneClock,
            Func<DateTime, int, bool> calendar, Func<DateTime, bool> eveningParkOpen)
            : this(skip.State, skip.Progression, skip.ActionClock, calendar, eveningParkOpen,
                false, 0, false, false, false, null, skip, telephoneClock) { }

        private LovePlusLoverInvitationTransaction(ScenarioGameState state, LovePlusProgressionState progression,
            DateTime now, Func<DateTime, int, bool> calendar, Func<DateTime, bool> eveningParkOpen,
            bool reschedule, byte incomingKind, bool outgoingMeeting, bool extraDate,
            bool travelReschedule, LovePlusLoverCalendar travelCalendar, LovePlusSkipSession skip,
            DateTime? skipTelephoneClock)
        {
            if (incomingKind != 0 && ((incomingKind != 1 && incomingKind != 2) || reschedule))
                throw new NotSupportedException("This transaction supports original incoming meeting1 and ordinary-date invitation2.");
            if (outgoingMeeting && (incomingKind != 0 || reschedule))
                throw new ArgumentException("Outgoing meeting requires its own call kind.");
            if (extraDate && (incomingKind != 0 || reschedule || outgoingMeeting))
                throw new ArgumentException("Extra-date invitation requires its own outgoing3 call kind.");
            if (travelReschedule && (incomingKind != 0 || reschedule || outgoingMeeting || extraDate || travelCalendar == null))
                throw new ArgumentException("Travel change requires its original Calendar owner and outgoing7 call kind.");
            this.travelCalendar = travelCalendar;
            this.skip = skip;
            if (skip != null) { skipSlot = skip.Plan.CurrentSlot; skipWeekday = skip.Plan.Weekday; }
            IncomingType = incomingKind;
            live = state ?? throw new ArgumentNullException(nameof(state));
            this.progression = progression ?? throw new ArgumentNullException(nameof(progression));
            lover = progression.LoverMode;
            liveAppointments = skip?.Appointments ?? lover?.Appointments;
            if (lover?.IsActive != true || !lover.CharacterType.HasValue || !lover.Feeling.HasValue ||
                !lover.Friendship.HasValue || liveAppointments == null || progression.PlayerActive == null)
                throw new InvalidOperationException("Invitation requires original relationship, appointment and player Active owners.");
            this.calendar = calendar ?? throw new ArgumentNullException(nameof(calendar));
            this.eveningParkOpen = eveningParkOpen ?? throw new ArgumentNullException(nameof(eveningParkOpen));
            Now = now; feelingBaseline = lover.Feeling.Value;
            stateBaseline = JsonConvert.SerializeObject(state.CaptureSnapshot());
            appointmentBaseline = JsonConvert.SerializeObject(liveAppointments.CaptureSnapshot());
            activeBaseline = JsonConvert.SerializeObject(progression.PlayerActive.CaptureSnapshot());
            State = ScenarioGameState.FromSnapshot(state.CaptureSnapshot());
            Appointments = liveAppointments.CopyForTransaction(usesSkipDraft: IsSkip);
            Active = progression.PlayerActive.Copy();
            Active.BindRelationship((uint)lover.Friendship.Value);
            callback10 = progression.FriendMode.MailCallbacks.Value10;
            callback1C = progression.FriendMode.MailCallbacks.Value1C;
            callbackPrevious10 = progression.FriendMode.MailCallbacks.Previous10;
            callbackPrevious1C = progression.FriendMode.MailCallbacks.Previous1C;
            callbacks.Restore(callback10, callback1C, callbackPrevious10, callbackPrevious1C);
            if (reschedule && !Appointments.HasDate)
                throw new InvalidOperationException("There is no active date to reschedule.");
            OutgoingType = travelReschedule ? (byte)7 : incomingKind != 0 ? (byte)0 : outgoingMeeting ? (byte)1 : extraDate ? (byte)3 : reschedule ? (byte)(Appointments.Record(1).IsActive ? 6 : 5) : (byte)2;
            if (incomingKind != 0)
            {
                callbacks.Add10(-10);
                new LovePlusLoverIncomingTelephoneState(State).RecordInvitationAttempt(incomingKind, true);
            }
            else if (outgoingMeeting)
            {
                callbacks.Add10(5);
                var category = LovePlusLoverTelephoneRules.FeelingCategory(lover.CharacterType.Value, feelingBaseline);
                if (category < 2) meetingFeelings.Add(category == 0 ? 8 : 16);
            }
            else if (!reschedule && !extraDate && !travelReschedule) callbacks.Add10(3); //Only original outgoing2 charges callback+3.
            if (travelReschedule) Appointments.BeginUnselectedTelephoneDraft(); //5d4c98(-1), no 5d3064 at outgoing7 startup.
            else { Appointments.ResetDraft(); Appointments.BeginDraft(reschedule ? 5 : IsMeeting ? 2 : extraDate ? 1 : 0, incomingKind != 0); }
            if (reschedule && Appointments.DraftKind == 1) RestoreExtraTicketFromDraft();
            feelingTier = LovePlusLoverTelephoneRules.FeelingTier(lover.CharacterType.Value,
                feelingBaseline + meetingFeelings.Sum());
            var abilities = new LovePlusPlayerAbilityState(State);
            MeetingAccepted = LovePlusLoverAppointmentRules.CheckMeeting(IsTravelChange ? 3 : Appointments.DraftKind,
                !IsTravelChange && Appointments.DraftKind < 2 && Enumerable.Range(0, 4).Any(axis => LovePlusLoverAppointmentCatalog.AbilityGrade(abilities.Get(axis)) != 0),
                LovePlusLoverTelephoneRules.FeelingCategory(lover.CharacterType.Value, feelingBaseline + meetingFeelings.Sum()),
                upper => (int)State.NextRandom((uint)upper));
            schoolGate = State.ReadBitFlag(0x01000012) != 0 || State.ReadBitFlag(0x02000012) != 0 || State.ReadBitFlag(0x03000012) != 0;
            if (IsMeeting) Appointments.SelectDate(now.Date); //5d4ad8: original current-date midnight, no kind2 permitted bands.
            //5d6d38 uses the telephone's observation from5d894c to initialize
            //the date before running the script on its own Skip plan clock.
            else if (skipTelephoneClock.HasValue) PrepareDate(skipTelephoneClock.Value.Date);
            var band = LovePlusLoverTelephoneRules.TimeBandForHour(now.Hour);
            Token = LovePlusLoverTelephoneRules.ResolveToken(new LovePlusLoverTelephoneInput
            {
                RelationMode = lover.NativeMode, Girl = lover.GirlId, CharacterType = lover.CharacterType.Value,
                OutgoingType = OutgoingType, IncomingType = IncomingType, Now = now, TimeBand = band, Appointments = Appointments,
                EffectivePlayerAbility = Active.Effective, IsSkipMode = IsSkip,
                CalendarBusy = !IsSkip && LovePlusLoverTelephoneRules.IsCalendarBusy(band, query => calendar(now, query), true, schoolGate)
            });
            if (Token == 0) throw new InvalidOperationException("Original invitation selector has no route.");
            telephoneManager = incomingKind == 0
                ? LovePlusLoverTelephoneManagerSession.For(state).BeginOutgoing(State, OutgoingType, now, Token,
                    IsSkip ? (byte?)skipWeekday : null, skipTelephoneClock)
                : LovePlusLoverTelephoneManagerSession.For(state).BeginIncomingInvitation(State, now, Token, incomingKind);
        }
        public byte BandsFor(DateTime day)
        {
            if (IsSkip) return 0x3c;
            var now = ReadRealtimeClock(); //5d351c's own5d47fc observation.
            if (IsTravelChange) return TravelBandsFor(day, now);
            if (IsExtraDate)
                return LovePlusLoverExtraDateRules.PermittedBands(now, day, ExtraTicketIndex ??
                    throw new InvalidOperationException("Select the original extra-date ticket before reading its date mask."),
                    band => LovePlusLoverTelephoneRules.IsCalendarBusy(band, query => calendar(day, query), false, schoolGate));
            return OrdinaryBandsFor(now, day);
        }

        private byte OrdinaryBandsFor(DateTime day) => IsSkip ? (byte)0x3c : OrdinaryBandsFor(ReadRealtimeClock(), day);

        private byte OrdinaryBandsFor(DateTime now, DateTime day) => LovePlusLoverAppointmentTime.PermittedBands(now, day,
                LovePlusOriginalSchoolHolidayResolver.IsSchoolHoliday(day), State.ReadBitFlag(0x0400063c) != 0,
                Appointments.Record(2), band => LovePlusLoverTelephoneRules.IsCalendarBusy(band,
                    query => calendar(day, query), false, schoolGate));

        public void SelectDate(DateTime date)
        {
            PrepareDate(date);
            State.WriteGlobal(1, 0);
        }

        private void PrepareDate(DateTime date)
        {
            Appointments.SelectDate(date.Date);
            PermittedBands = BandsFor(date);
            DateAccepted = LovePlusLoverAppointmentRules.CheckDate(Appointments.DraftKind, PermittedBands, date.Date,
                Appointments.Record(3), Appointments.Draft.Status, Appointments.ReadAutomaticProposalAccepted(),
                true, CurrentRelationship.GirlId, feelingTier, IsSkip,
                upper => (int)State.NextRandom((uint)upper));
            if (IsExtraDate) Appointments.SelectDate(date.Date.AddHours(18)); //5d4ad8, band5 start.
            else if (IsTravelChange) { Appointments.SelectDate(date.Date.AddHours(8)); PlaceAccepted = false; }
            else if (Appointments.Draft.Spot != -1) RefreshPlace();
        }
        // Native124 mode3 copies Draft+50, then 3e9fe8 and the map clock
        // virtual 4d8d70 both normalize the preview to noon.
        public DateTime MapPreviewTime => Appointments.DraftKind == 2 ? Now : ReadDraftDate().Date.AddHours(12);

        public bool MapPreviewHasSpecialMood(int spot)
        {
            var date = MapPreviewTime;
            return !IsMeeting && LovePlusLoverAppointmentCatalog.Find(spot).IsSpecialWithoutReputation(
                date, query => calendar(date, query), LovePlusOriginalSchoolHolidayResolver.IsSchoolHoliday(date));
        }

        public void SelectSpot(int spot)
        {
            if (!Appointments.Draft.Date.HasValue) throw new InvalidOperationException("Choose the appointment date first.");
            var map = CreateMapPreview();
            if (IsMeeting && !ReadMeetingPlaces(map).Any(row => row.Spot == spot))
                throw new InvalidOperationException("Calling-date destination is unavailable in the original MapSelect7 context.");
            if (LovePlusFriendSpotHistory.ReadLevel(map, spot) <= 0)
                throw new InvalidOperationException("Original map has not unlocked this date destination.");
            Appointments.SelectSpot(spot);
            RefreshPlace();
            State.WriteGlobal(1, 0);
        }
        private void RefreshPlace()
        {
            var draft = Appointments.Draft;
            if (Appointments.DraftKind != 0)
            {
                //5d43ec still captures this clock before its kind gate.
                if (!IsSkip) _ = ReadRealtimeClock();
                PlaceAccepted = false; return;
            }
            var date = ReadDraftDate();
            var legal = LovePlusLoverAppointmentTime.FirstLegalBand(ReadRealtimeClock, date, PermittedBands,
                draft.Spot, eveningParkOpen(date), skipMode: IsSkip) != 7;
            if (!legal) { PlaceAccepted = false; return; }
            if (Appointments.ReadAutomaticProposalAccepted())
            {
                PlaceAccepted = legal; //5d3f78's independent+94, not draft+5b.
                return;
            }
            var row = LovePlusLoverAppointmentCatalog.Find(draft.Spot);
            if (!legal || Appointments.Draft.Status != 0 || !IsSkip && Active.Effective < row.Cost)
            {
                PlaceAccepted = legal && Appointments.Draft.Status != 0;
                return;
            }
            var required = row.RequiredGradeWithoutReputation(date, query => calendar(date, query),
                LovePlusOriginalSchoolHolidayResolver.IsSchoolHoliday(date));
            var difference = required < 0 ? 0 : LovePlusLoverAppointmentCatalog.AbilityGrade(
                new LovePlusPlayerAbilityState(State).Get(row.AbilityAxisAt(date))) - required;
            var relationship = CurrentRelationship;
            PlaceAccepted = LovePlusLoverAppointmentRules.CheckPlace(true, false, 0, true, true,
                row.Preference(relationship.GirlId, relationship.CharacterType.Value), feelingTier, difference,
                upper => (int)State.NextRandom((uint)upper));
        }
        public void SelectTime(int hour, int minute)
        {
            if (hour < 8 || hour > 20 || minute < 0 || minute > 50 || minute % 10 != 0)
                throw new ArgumentOutOfRangeException("Original time selector uses08:00..20:00 in10-minute steps.");
            if (hour == 20 && minute != 0) throw new ArgumentOutOfRangeException(nameof(minute));
            if (timeWindow != null && !timeWindow.Contains(hour, minute))
                throw new ArgumentOutOfRangeException("The time is outside the actual native126 interval.");
            var selected = ReadDraftDate().Date.AddHours(hour).AddMinutes(minute);
            if (IsMeeting && selected < MinimumSelectableTime)
                throw new ArgumentOutOfRangeException("Calling-date time must be at least the next original ten-minute step.");
            Appointments.SelectDate(selected);
            State.WriteGlobal(1, 0);
        }
        public void CancelSelection() => State.WriteGlobal(1, 1);
        public int CheckTime() => Appointments.DraftKind switch
        {
            1 => LovePlusLoverExtraDateRules.CheckTime(ReadDraftDate().Hour),
            0 => LovePlusLoverAppointmentTime.CheckTime(ReadRealtimeClock, ReadDraftDate(),
                PermittedBands, Appointments.Draft.Spot, eveningParkOpen(ReadDraftDate()), skipMode: IsSkip),
            _ => -1
        };
        public int DateTelephoneType(Func<DateTime> appointmentClock = null)
        {
            var observation = telephoneManager.Capture();
            var clock = new DateTime(2000, 1, 1).AddMilliseconds(observation.clock);
            return unchecked((int)LovePlusTelephoneQueryCommands.ReadDateType(State, observation.outgoing_46,
                Appointments, clock, skipWeekday: IsSkip ? (byte?)skipWeekday : null,
                skipSlot: IsSkip ? (byte?)skipSlot : null, runtime: appointmentRuntime,
                appointmentClock: appointmentClock, calendarQuery: calendar));
        }
        public void Configure(NativeCommandRegistry commands, ScenarioRuntime runtime, LovePlusFriendSpotVisitContext visit,
            Func<uint, ScenarioCommandResult> selector, Func<ScenarioAsyncTicket> createRegisteredTimeWait = null)
        {
            if (runtime == null || !ReferenceEquals(runtime.GameState, State)) throw new InvalidOperationException("Invitation needs its cloned VM.");
            if (IsCommitted) throw new InvalidOperationException("A committed invitation cannot bind a script VM.");
            if (appointmentRuntime != null && !ReferenceEquals(appointmentRuntime, runtime))
                throw new InvalidOperationException("An invitation belongs to its original script VM.");
            appointmentRuntime = runtime;
            //The concrete Telephone Context observes this captured Process
            //clock. Preserve an already attached Process observation.
            if (!runtime.ScriptInputClock.HasValue) runtime.BindScriptClock(Now);
            BindRealtimeClock(() => (runtime.RealTimeClock ?? throw new NotSupportedException("The RTC source is unavailable."))());
            //The phone's real Context borrows this transaction's Appointments;
            //do not mutate the live slot before the existing root-END commit.
            LovePlusTravelAppointmentCommands.Configure(commands, runtime, Appointments, 0, context =>
            {
                if (IsCommitted || !ReferenceEquals(appointmentRuntime, runtime))
                    throw new InvalidOperationException("The invitation appointment owner has retired or rebound.");
            });
            if (scriptRelationship == null)
            {
                scriptRelationship = lover.CopyForTransaction();
                foreach (var delta in meetingFeelings) scriptRelationship.ApplyDateFeelingDelta(delta);
            }
            visit = new LovePlusFriendSpotVisitContext(visit.Date, visit.Grade, visit.Mode, visit.Extra,
                scriptRelationship, visit.NativeDateContextPresent);
            var originalContextClockMode = visit.Mode;
            timeSelectorContextMode ??= () => runtime.LoverScriptProcess?.ContextClockMode ??
                runtime.LoverDateStageContext?.Process.ContextClockMode ?? originalContextClockMode;
            LovePlusLoverQuizContext.Configure(commands, runtime, scriptRelationship, visit);
            LovePlusTelephoneSpecialDayCommands.ConfigureTransaction(commands, runtime, telephoneManager, () => !IsCommitted);
            if (IsSkip) commands.Register(4, _ => ScenarioCommandResult.Completed(1), replace: true);
            //3f94a8/3f94ec select a signed table delta for PlayerContext+38
            //callbacks. They are separate from127's actual appointment cost.
            commands.Register(100, c => { callbacks.ApplyScriptSelector(true, c.RequireLastArgument()); return ScenarioCommandResult.Completed(); }, replace: true);
            commands.Register(101, c => { callbacks.ApplyScriptSelector(false, c.RequireLastArgument()); return ScenarioCommandResult.Completed(); }, replace: true);
            commands.Register(129, c => ScenarioCommandResult.Completed((uint)LovePlusLoverTelephoneRules.TimeBandForHour(Now.Hour)), replace: true);
            commands.Register(85, c => c.RequireLastArgument() == (uint)lover.GirlId
                ? ScenarioCommandResult.Completed((uint)LovePlusGirlFeelingRules.Level(lover.CharacterType.Value, feelingBaseline + meetingFeelings.Sum()))
                : throw new InvalidOperationException("Invitation requested another relationship."), replace: true);
            //86 queries the current relationship. Appointment acceptance uses
            //its separately captured tier and must not be recomputed by mail.
            commands.Register(86, c => c.RequireLastArgument() == (uint)lover.GirlId ? ScenarioCommandResult.Completed(
                LovePlusTelephoneQueryCommands.ReadFeeling(CurrentRelationship)) :
                throw new InvalidOperationException("Invitation requested another relationship."), replace: true);
            commands.Register(119, c =>
            {
                LovePlusTelephoneAppointmentCommands.ValidateBound(c, runtime);
                var argc = (uint)c.Arguments.Count;
                if (NativeReplay(runtime) != 0) return ScenarioCommandResult.Completed(argc);
                if (Appointments.DraftKind == 2)
                {
                    var current = LovePlusTelephoneQueryCommands.CurrentRelationship(runtime, scriptRelationship) ??
                        throw new InvalidOperationException("The meeting appointment lost its actual Relationship.");
                    var category = LovePlusLoverTelephoneRules.FeelingCategory(current.CharacterType.Value,
                        current.Feeling ?? throw new NotSupportedException("The meeting Feeling is unavailable."));
                    if (category > 1)
                    {
                        var delta = category == 4 ? 32 : 16; //5d3324 table7e07a4.
                        current.ApplyDateFeelingDelta(delta);
                        meetingFeelings.Add(delta);
                    }
                }
                Appointments.CommitDraft(c.Arguments.Count > 0 && c.RequireLastArgument() != 0);
                return ScenarioCommandResult.Completed(argc);
            }, replace: true);
            commands.Register(120, c =>
            {
                LovePlusTelephoneAppointmentCommands.ValidateBound(c, runtime);
                if (NativeReplay(runtime) == 0) ProposeAlternative();
                return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
            }, replace: true);
            ScenarioCommandResult OpenSelector(NativeCommandContext context)
            {
                LovePlusTelephoneAppointmentCommands.ValidateBound(context, runtime);
                // Original opcode87 preserves arity. The selector publishes
                // its choice or cancellation separately through global 1.
                var id = checked((uint)context.Operation.function_id);
                var arity = (uint)context.Arguments.Count;
                if (id is not (122 or 898) && NativeReplay(runtime) != 0) return ScenarioCommandResult.Completed(arity);
                if (id == 126 && !HasOpenSelectorPresentation(id))
                    PrepareTimeSelector(context.Arguments.Count == 0 ? null : context.RequireLastArgument());
                var result = selector(id);
                if (id == 126 && createRegisteredTimeWait != null)
                {
                    // A full list still dispatches the original wait using
                    // its retained final entry. The new selector is unregistered.
                    context.CompleteAfterAsyncRegistration = () =>
                    {
                        var wait = createRegisteredTimeWait();
                        return wait == null
                            ? ScenarioCommandResult.CompletedNativeWait(arity)
                            : ScenarioCommandResult.Suspended(wait, arity, preserveNativeReturnValue: true);
                    };
                    return ScenarioCommandResult.Completed(arity);
                }
                return result.IsSuspended
                    ? ScenarioCommandResult.Suspended(result.Ticket, arity, preserveNativeReturnValue: true)
                    : ScenarioCommandResult.Completed(arity);
            }

            commands.Register(122, c =>
            {
                LovePlusTelephoneAppointmentCommands.ValidateBound(c, runtime);
                if (!HasOpenSelectorPresentation(122))
                {
                    CalendarSelector = c.Arguments.Count == 1 ? unchecked((sbyte)c.RequireLastArgument()) : -1;
                    if (IsTravelChange && CalendarSelector is 3 or 6) PrepareTravelDateSelector(CalendarSelector);
                }
                return OpenSelector(c);
            }, replace: true);
            foreach (var id in new uint[] {124, 125, 126})
                commands.Register(id, OpenSelector, replace: true);
            if (OutgoingType == 3)
                commands.Register(898, c =>
                {
                    LovePlusTelephoneAppointmentCommands.ValidateBound(c, runtime);
                    if (!HasOpenSelectorPresentation(898)) PrepareExtraTicketSelector(runtime);
                    return OpenSelector(c);
                }, replace: true);
            commands.Register(127, c =>
            {
                LovePlusTelephoneAppointmentCommands.ValidateBound(c, runtime);
                //5d34b8 exits before looking up cost when Skip's slot owner is present.
                if (NativeReplay(runtime) == 0 && !IsSkip)
                    Active.Add(-ReadDraftCost());
                return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
            }, replace: true);
            commands.Register(130, c => ScenarioCommandResult.Completed(Now.Hour < 5 || Now.Hour >= 18 ? 1u : 0u), replace: true);
            commands.Register(309, c => ScenarioCommandResult.Completed(0), replace: true);
            foreach (var id in new uint[] {113})
                commands.Register(id, c => throw new NotSupportedException("Invitation needs the distinct original owner for native"+c.Operation.function_id), replace: true);
            DateTime TelephoneClock() => new DateTime(2000, 1, 1).AddMilliseconds(telephoneManager.Capture().clock);
            LovePlusTelephoneQueryCommands.ConfigureTransaction(commands, runtime, telephoneManager, scriptRelationship,
                () => unchecked((uint)DateTelephoneType()),
                () => LovePlusTelephoneQueryCommands.ReadCancelTiming(Appointments, TelephoneClock(),
                    IsSkip ? (byte?)skipWeekday : null, IsSkip ? (byte?)skipSlot : null),
                () => !IsCommitted && ReferenceEquals(appointmentRuntime, runtime), answerphoneRecordPresent: !IsSkip);
            BindAppointmentQueries(commands, runtime, TelephoneClock);
        }
        /// <summary>Accept the MailHost's journal after it updated this call's
        /// working State and the shared relationship/mail owners. Telephone
        /// drafts and pending script callbacks remain private until Commit.</summary>
        public void AcceptMailPulse(ScenarioGameState prepared, int received) => AcceptMailPulse(prepared, received, null);

        public void AcceptMailPulse(ScenarioGameState prepared, int received,
            LovePlusRelationshipParameterTransaction parameterWork)
        {
            if (received < 0) throw new ArgumentOutOfRangeException(nameof(received));
            ValidateMailPulse(prepared);
            if (parameterWork != null && (!ReferenceEquals(parameterWork.Lover, scriptRelationship) ||
                !ReferenceEquals(parameterWork.PlayerAxes, callbacks)))
                throw new InvalidOperationException("Mail pulse parameter work belongs to another invitation.");
            live.ApplyMailPulse(prepared);
            if (parameterWork != null) parameterWork.AcceptMailPulse(prepared);
            else prepared.ApplyMailParameterWrites(scriptRelationship, callbacks);
            stateBaseline = JsonConvert.SerializeObject(live.CaptureSnapshot());
            var actual = progression.FriendMode.MailCallbacks;
            callback10 = actual.Value10; callback1C = actual.Value1C;
            callbackPrevious10 = actual.Previous10; callbackPrevious1C = actual.Previous1C;
            feelingBaseline = lover.Feeling ?? throw new NotSupportedException("Original Lover Feeling is unknown after mail.");
            acceptedMailPulses.Add(prepared, new object());
        }

        /// <summary>Validate before either shared or working MailHost owners
        /// publish. The pulse's input proof preserves the original strict gate.</summary>
        public void ValidateMailPulse(ScenarioGameState prepared)
        {
            if (!IsSkip || IsCommitted || skip.ReturnCompleted || !ReferenceEquals(skip.State, live) ||
                !ReferenceEquals(skip.Progression, progression) || !ReferenceEquals(skip.Appointments, liveAppointments) ||
                skip.Plan.CurrentSlot != skipSlot || skip.Plan.Weekday != skipWeekday)
                throw new InvalidOperationException("Only the active uncommitted Skip invitation may accept its MailHost pulse.");
            if (prepared == null) throw new ArgumentNullException(nameof(prepared));
            if (acceptedMailPulses.TryGetValue(prepared, out _)) throw new InvalidOperationException("The invitation already accepted this MailHost pulse.");
            var before = prepared.MailPulseProgressionBefore;
            if (before?.friend_mode == null || before.lover_mode == null ||
                JsonConvert.SerializeObject(live.CaptureSnapshot()) != stateBaseline ||
                before.friend_mode.mail_callback_value_10 != callback10 ||
                before.friend_mode.mail_callback_value_1c != callback1C ||
                before.friend_mode.mail_callback_previous_10 != callbackPrevious10 ||
                before.friend_mode.mail_callback_previous_1c != callbackPrevious1C ||
                before.lover_mode.feeling != feelingBaseline)
                throw new InvalidOperationException("An invitation owner changed before the MailHost pulse.");
        }

        public void Commit(ScenarioRuntime runtime)
        {
            if (IsCommitted || runtime == null || !ReferenceEquals(runtime.GameState, State) || runtime.Status != ScenarioRuntimeStatus.Completed)
                throw new InvalidOperationException("Only a normally completed invitation may commit once.");
            if (IsSkip && (skip.ReturnCompleted || !ReferenceEquals(skip.State, live) || !ReferenceEquals(skip.Progression, progression) ||
                    !ReferenceEquals(skip.Appointments, liveAppointments) || skip.Plan.CurrentSlot != skipSlot || skip.Plan.Weekday != skipWeekday))
                throw new InvalidOperationException("The Skip invitation no longer owns the current plan slot.");
            if (JsonConvert.SerializeObject(live.CaptureSnapshot()) != stateBaseline ||
                JsonConvert.SerializeObject((IsSkip ? liveAppointments : lover.Appointments).CaptureSnapshot()) != appointmentBaseline ||
                JsonConvert.SerializeObject(progression.PlayerActive.CaptureSnapshot()) != activeBaseline ||
                progression.FriendMode.MailCallbacks.Value10 != callback10 || progression.FriendMode.MailCallbacks.Value1C != callback1C ||
                progression.FriendMode.MailCallbacks.Previous10 != callbackPrevious10 || progression.FriendMode.MailCallbacks.Previous1C != callbackPrevious1C ||
                lover.Feeling != feelingBaseline)
                throw new InvalidOperationException("An invitation owner changed during the call.");
            if (IncomingType == 1) callbacks.Add1C(Appointments.DraftCommitted ? 10 : -20);
            if (IncomingType == 2)
            {
                callbacks.Add1C(Appointments.DraftCommitted ? 10 : -20);
                if (!Appointments.DraftCommitted)
                    new LovePlusLoverStatisticsState(State).RecordDeclinedIncomingInvitation();
                else if (Appointments.MainDate?.Date != null && Appointments.MainDate.Date.Value.Date > Now.Date)
                {
                    var requests = LovePlusLoverDateMailRequests.FromGameState(State)
                        ?? throw new InvalidOperationException("Incoming invitation requires the original normal mail request bank.");
                    requests.SubmitIncomingInvitation((uint)lover.GirlId);
                    requests.StoreInGameState(State);
                }
            }
            telephoneManager.CompleteOriginalScript(State, Appointments.DraftCommitted, Appointments.Draft.IsGirlInvited);
            if ((OutgoingType == 2 || IncomingType == 2) && Appointments.DraftCommitted)
            {
                //Skip4c04f4 connects the shared mail task to Telephone+9c.
                var notifications = new LovePlusLoverMailNotificationState(State);
                notifications.ClearAfterSuccessfulInvitation();
                if (IncomingType != 0) notifications.ObservePrivateFlag(61, true); //Mail+410c bit29 (second private word).
            }
            if (OutgoingType == 2 && Appointments.DraftCommitted && Appointments.MainDate?.Date != null &&
                Appointments.MainDate.Date.Value.Date > Now.Date)
            {
                // 5d8b04..5d8b38 -> 27fe90(17): active slot1 sets bit 0x04000121; otherwise queues kind17.
                if (Appointments.Record(1)?.IsActive == true)
                    State.WriteBitFlag(0x04000121, 1);
                else
                {
                    var requests = LovePlusLoverDateMailRequests.FromGameState(State);
                    if (requests != null)
                    {
                        requests.SubmitOutgoingInvitation((uint)lover.GirlId);
                        requests.StoreInGameState(State);
                    }
                }
            }
            if (OutgoingType == 3 && Appointments.DraftCommitted && Appointments.Record(1).Date.Value.Date > Now.Date)
                State.WriteBitFlag(0x04000121, 1); //5d8a0c ->27fe90(17): active slot1 uses the bit, not a mail request.
            // Subsequent DatePlay owns the real map history only after a booking succeeds.
            if (Appointments.DraftCommitted && (Appointments.DraftKind == 0 || Appointments.DraftKind == 2))
                LovePlusSharedMapState.FillMissingRecords(State);
            live.RestoreSnapshot(State.CaptureSnapshot());
            if (IsSkip)
            {
                if (Appointments.DraftCommitted) skip.PublishTelephoneAppointments(Appointments);
            }
            else lover.CommitAppointments(Appointments);
            foreach (var delta in meetingFeelings) lover.ApplyDateFeelingDelta(delta);
            progression.CommitPlayerActive(Active);
            progression.FriendMode.MailCallbacks.Restore(callbacks.Value10, callbacks.Value1C, callbacks.Previous10, callbacks.Previous1C);
            telephoneManager.Publish();
            IsCommitted = true;
        }
    }
}
