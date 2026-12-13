using System;
using Newtonsoft.Json;

namespace LovePlus.Scenario
{
    /// <summary>Outgoing type4 clears the active appointment before t955 starts.
    /// The cleared owner stays private until the actual script ends.</summary>
    public sealed class LovePlusLoverCancellationTransaction
    {
        private readonly ScenarioGameState live;
        private readonly LovePlusProgressionState progression;
        private readonly LovePlusLoverModeState lover;
        private string stateBaseline, loverBaseline, mailBaseline;
        private readonly LovePlusLoverTelephoneManagerSession.OutgoingCall telephoneManager;
        private readonly LovePlusSkipSession skip;
        private readonly byte skipWeekday, skipSlot;
        private readonly string skipAppointmentBaseline;
        public ScenarioGameState State { get; }
        public LovePlusLoverAppointmentState Appointments { get; }
        public ulong Token { get; }
        public bool Cancelled { get; }
        public bool IsCommitted { get; private set; }
        public bool IsSkip => skip != null;
        public LovePlusProgressionState ParameterProgression => progression;

        public LovePlusLoverCancellationTransaction(ScenarioGameState state, LovePlusProgressionState progression,
            DateTime now, bool calendarBusy) : this(state, progression, now, calendarBusy, null, null) { }

        internal LovePlusLoverCancellationTransaction(LovePlusSkipSession skip, DateTime telephoneClock)
            : this(skip.State, skip.Progression, skip.ActionClock, false, skip, telephoneClock) { }

        private LovePlusLoverCancellationTransaction(ScenarioGameState state, LovePlusProgressionState progression,
            DateTime now, bool calendarBusy, LovePlusSkipSession skip, DateTime? telephoneClock)
        {
            this.skip = skip;
            live = state ?? throw new ArgumentNullException(nameof(state));
            this.progression = progression ?? throw new ArgumentNullException(nameof(progression));
            lover = progression.LoverMode;
            var activeAppointments = skip?.Appointments ?? lover?.Appointments;
            if (lover?.IsActive != true || !lover.CharacterType.HasValue || !lover.Feeling.HasValue ||
                activeAppointments?.HasDate != true)
                throw new InvalidOperationException("A current Lover date appointment is required for cancellation.");
            stateBaseline = JsonConvert.SerializeObject(state.CaptureSnapshot());
            loverBaseline = JsonConvert.SerializeObject(lover.CaptureSnapshot());
            mailBaseline = CaptureMail();
            State = ScenarioGameState.FromSnapshot(state.CaptureSnapshot());
            Appointments = LovePlusLoverAppointmentState.Restore(activeAppointments.CaptureSnapshot(), usesSkipDraft: IsSkip);
            if (IsSkip)
            {
                skipWeekday = skip.Plan.Weekday;
                skipSlot = skip.Plan.CurrentSlot;
                skipAppointmentBaseline = JsonConvert.SerializeObject(activeAppointments.CaptureSnapshot());
            }
            //5d4c98(-1) still consumes the low-feeling meeting RNG even though
            //the cancel script never reads its meeting acceptance result.
            if (LovePlusLoverTelephoneRules.FeelingCategory(lover.CharacterType.Value, lover.Feeling.Value) == 1)
                State.NextRandom(100);
            Token = LovePlusLoverTelephoneRules.ResolveToken(new LovePlusLoverTelephoneInput
            {
                RelationMode = lover.NativeMode, Girl = lover.GirlId, CharacterType = lover.CharacterType.Value,
                OutgoingType = 4, Now = now, TimeBand = LovePlusLoverTelephoneRules.TimeBandForHour(now.Hour),
                CalendarBusy = calendarBusy, Appointments = Appointments, IsSkipMode = IsSkip
            });
            if (Token == 0) throw new InvalidOperationException("Original cancellation has no telephone route.");
            telephoneManager = LovePlusLoverTelephoneManagerSession.For(state).BeginOutgoing(State, 4, now, Token,
                IsSkip ? (byte?)skipWeekday : null, telephoneClock);
            if (Token == 0x1000470006000000UL) return;
            if (IsSkip) telephoneManager.ClearSkipDateMarker((Appointments.Draft.Flags & 1) != 0);
            Appointments.ResetDraft();
            if (!IsSkip) Appointments.CancelMainDates();
            new LovePlusLoverStatisticsState(State).RecordCancelledDateCall();
            new LovePlusLoverMailDateEffects(State).ClearDateReplyState(progression.FriendMode.Communications.Mail);
            Cancelled = true;
        }

        public void Configure(NativeCommandRegistry commands, ScenarioRuntime runtime, LovePlusFriendSpotVisitContext visit)
        {
            if (runtime == null || !ReferenceEquals(runtime.GameState, State))
                throw new InvalidOperationException("Cancellation must use its transaction VM.");
            LovePlusLoverQuizContext.Configure(commands, runtime, lover, visit);
            LovePlusTelephoneSpecialDayCommands.ConfigureTransaction(commands, runtime, telephoneManager, () => !IsCommitted);
            if (IsSkip) commands.Register(4, _ => ScenarioCommandResult.Completed(1), replace: true);
            commands.Register(86, c => c.RequireLastArgument() == (uint)lover.GirlId
                ? ScenarioCommandResult.Completed((uint)LovePlusLoverTelephoneRules.FeelingTier(lover.CharacterType.Value, lover.Feeling.Value))
                : throw new InvalidOperationException("Cancellation requested another relationship."), replace: true);
            commands.Register(309, c => ScenarioCommandResult.Completed(0), replace: true);
            foreach (var id in new uint[] { 112,113,114,115,116,117,118,119,120,121,122,124,125,126,127 })
                commands.Register(id, c => throw new NotSupportedException("Cancellation requires another owner for native" + c.Operation.function_id), replace: true);
            DateTime Clock() => new DateTime(2000, 1, 1).AddMilliseconds(telephoneManager.Capture().clock);
            LovePlusTelephoneQueryCommands.ConfigureTransaction(commands, runtime, telephoneManager, lover,
                () => LovePlusTelephoneQueryCommands.ReadDateType(State, telephoneManager.Capture().outgoing_46,
                    Appointments, Clock(), skipWeekday: IsSkip ? (byte?)skipWeekday : null,
                    skipSlot: IsSkip ? (byte?)skipSlot : null),
                () => LovePlusTelephoneQueryCommands.ReadCancelTiming(Appointments, Clock(),
                    IsSkip ? (byte?)skipWeekday : null, IsSkip ? (byte?)skipSlot : null),
                () => !IsCommitted, answerphoneRecordPresent: !IsSkip);
        }

        /// <summary>Publish only the MailHost journal into the live Skip root;
        /// the cancellation's cleared draft and telephone writes stay private.</summary>
        public void AcceptMailPulse(ScenarioGameState prepared, int received)
        {
            if (received < 0) throw new ArgumentOutOfRangeException(nameof(received));
            ValidateMailPulse(prepared);
            live.ApplyMailPulse(prepared);
            stateBaseline = JsonConvert.SerializeObject(live.CaptureSnapshot());
            loverBaseline = JsonConvert.SerializeObject(lover.CaptureSnapshot());
            mailBaseline = CaptureMail();
        }

        public void ValidateMailPulse(ScenarioGameState prepared)
        {
            if (!IsSkip || IsCommitted || skip.ReturnCompleted || !ReferenceEquals(skip.State, live) ||
                !ReferenceEquals(skip.Progression, progression) || skip.Plan.Weekday != skipWeekday ||
                skip.Plan.CurrentSlot != skipSlot ||
                JsonConvert.SerializeObject(skip.Appointments.CaptureSnapshot()) != skipAppointmentBaseline)
                throw new InvalidOperationException("Only the active uncommitted Skip cancellation may accept its MailHost pulse.");
            if (prepared == null) throw new ArgumentNullException(nameof(prepared));
            var before = prepared.MailPulseProgressionBefore;
            if (before?.friend_mode == null || before.lover_mode == null ||
                JsonConvert.SerializeObject(live.CaptureSnapshot()) != stateBaseline ||
                JsonConvert.SerializeObject(before.lover_mode) != loverBaseline ||
                JsonConvert.SerializeObject(before.friend_mode.mail) != mailBaseline)
                throw new InvalidOperationException("A cancellation owner changed before the MailHost pulse.");
        }

        public void Commit(ScenarioRuntime runtime)
        {
            if (IsCommitted || runtime == null || !ReferenceEquals(runtime.GameState, State) || runtime.Status != ScenarioRuntimeStatus.Completed)
                throw new InvalidOperationException("Only a completed original cancellation may commit once.");
            if (JsonConvert.SerializeObject(live.CaptureSnapshot()) != stateBaseline || JsonConvert.SerializeObject(lover.CaptureSnapshot()) != loverBaseline || CaptureMail() != mailBaseline)
                throw new InvalidOperationException("Cancellation owners changed during the call.");
            if (IsSkip && (skip.ReturnCompleted || !ReferenceEquals(skip.Progression, progression) ||
                skip.Plan.Weekday != skipWeekday || skip.Plan.CurrentSlot != skipSlot ||
                JsonConvert.SerializeObject(skip.Appointments.CaptureSnapshot()) != skipAppointmentBaseline))
                throw new InvalidOperationException("Skip appointment or plan changed during cancellation.");
            telephoneManager.CompleteOriginalScript(State, false);
            live.RestoreSnapshot(State.CaptureSnapshot());
            if (IsSkip) skip.PublishTelephoneAppointments(Appointments);
            else lover.CommitAppointments(Appointments);
            telephoneManager.Publish();
            IsCommitted = true;
        }

        private string CaptureMail() => JsonConvert.SerializeObject(progression.FriendMode.CaptureSnapshot().mail);
    }
}
