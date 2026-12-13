using System;
using Newtonsoft.Json;

namespace LovePlus.Scenario
{
    /// <summary>Original non-appointment incoming calls. All VM changes and RNG
    /// are isolated until normal script completion. Calls which create/change
    /// appointments need a separate transaction for their active-cost mutations.</summary>
    public sealed class LovePlusLoverIncomingTelephoneTransaction
    {
        private readonly ScenarioGameState liveState;
        private readonly string baseline;
        private readonly LovePlusLoverModeState lover;
        private readonly LovePlusLoverCalendar calendar;
        private readonly DateTime now;
        public byte IncomingType { get; }
        private readonly LovePlusLoverTelephoneManagerSession.OutgoingCall telephoneManager;
        public ScenarioGameState State { get; }
        public ulong Token { get; }
        public bool IsCommitted { get; private set; }

        public LovePlusLoverIncomingTelephoneTransaction(ScenarioGameState state, LovePlusLoverModeState lover,
            DateTime now, LovePlusLoverCalendar calendar = null)
        {
            this.now = now; this.calendar = calendar;
            liveState = state ?? throw new ArgumentNullException(nameof(state));
            this.lover = lover ?? throw new ArgumentNullException(nameof(lover));
            if (!lover.IsActive || !lover.CharacterType.HasValue || !lover.Feeling.HasValue)
                throw new InvalidOperationException("Telephone requires an active native Lover owner.");
            baseline = JsonConvert.SerializeObject(state.CaptureSnapshot());
            State = ScenarioGameState.FromSnapshot(state.CaptureSnapshot());
            var manager = LovePlusLoverTelephoneManagerSession.For(state);
            IncomingType = manager.IncomingKind;
            if (!IsSupportedInformationalIncoming(IncomingType))
                throw new InvalidOperationException("No restored informational call is ringing.");
            //5d6990 sets this incoming flag then clears11..17 except the
            //current case. Incoming19 has original skip27, hence none survives.
            var record = new LovePlusLoverDateParentReturn(State);
            var mappedFlag = IncomingType < 4 || IncomingType > 34 ? -1 : IncomingType < 13 ? IncomingType - 4 : IncomingType < 15 ? 9 : IncomingType < 17 ? 10 : IncomingType < 24 ? IncomingType - 6 : IncomingType < 29 ? 18 : IncomingType - 10;
            if (mappedFlag >= 0) record.SetFlag(mappedFlag, 1);
            if (IncomingType >= 17 && IncomingType <= 23)
            {
                var keep = IncomingType == 19 ? 27 : IncomingType - 6;
                for (var bit = 11; bit <= 17; bit++) if (bit != keep) record.SetFlag(bit, 0);
            }
            //5d4c98(-1) consumes the meeting draw only for category1.
            if (LovePlusLoverTelephoneRules.FeelingCategory(lover.CharacterType.Value, lover.Feeling.Value) == 1)
                State.NextRandom(100);
            Token = LovePlusLoverTelephoneRules.ResolveToken(new LovePlusLoverTelephoneInput
            {
                RelationMode = lover.NativeMode, Girl = lover.GirlId, CharacterType = lover.CharacterType.Value,
                IncomingType = IncomingType, Now = now, TimeBand = LovePlusLoverTelephoneRules.TimeBandForHour(now.Hour),
                Appointments = lover.Appointments
            });
            if (Token == 0) throw new InvalidOperationException("Original telephone selector has no route for this character.");
            telephoneManager = manager.BeginDateFollowup(State, now, Token);
        }

        public static bool IsSupportedInformationalIncoming(byte kind)
            => kind >= 4 && kind <= 34;

        public void Configure(NativeCommandRegistry commands, ScenarioRuntime runtime, LovePlusFriendSpotVisitContext visit)
        {
            if (runtime == null || !ReferenceEquals(runtime.GameState, State))
                throw new InvalidOperationException("Telephone VM must use its transaction clone.");
            // The same explicit relationship/character bindings; this does not
            // create a date or a skinship owner.
            LovePlusLoverQuizContext.Configure(commands, runtime, lover, visit);
            LovePlusTelephoneSpecialDayCommands.ConfigureTransaction(commands, runtime, telephoneManager, () => !IsCommitted);
            commands.Register(129, context => ScenarioCommandResult.Completed((uint)
                LovePlusLoverTelephoneRules.TimeBandForHour(now.Hour)), replace: true);
            commands.Register(130, context => ScenarioCommandResult.Completed(now.Hour < 5 || now.Hour >= 18 ? 1u : 0u), replace: true);
            commands.Register(85, context =>
            {
                if (context.RequireLastArgument() != (uint)lover.GirlId)
                    throw new InvalidOperationException("Incoming telephone requested an unbound feeling owner.");
                return ScenarioCommandResult.Completed((uint)LovePlusGirlFeelingRules.Level(
                    lover.CharacterType.Value, lover.Feeling.Value));
            }, replace: true);
            commands.Register(86, context =>
            {
                if (context.RequireLastArgument() != (uint)lover.GirlId)
                    throw new InvalidOperationException("Telephone requested another relationship owner.");
                return ScenarioCommandResult.Completed((uint)
                    LovePlusLoverTelephoneRules.FeelingTier(lover.CharacterType.Value, lover.Feeling.Value));
            }, replace: true);
            LovePlusTelephoneAppointmentCommands.Bind(runtime, new LovePlusTelephoneAppointmentCommands.Inputs
            {
                AppointmentPresent = lover.Appointments != null, TelephonePresent = true,
                Owner = () => lover.Appointments,
                WeatherForecast = () => LovePlusTelephoneAppointmentCommands.ReadWeatherForecast(lover.Appointments,
                    date => (calendar ?? throw new NotSupportedException("Incoming forecast Calendar is unavailable.")).ForcedSunny(date)),
                Validate = () =>
                {
                    if (IsCommitted) throw new InvalidOperationException("The informational call has retired.");
                    _ = telephoneManager.ReadSpecialDay();
                }
            });
            commands.Register(112, context =>
            {
                LovePlusTelephoneAppointmentCommands.ValidateBound(context, runtime);
                return LovePlusTelephoneAppointmentCommands.Execute(context);
            }, replace: true);
            // Raw dispatcher native309 is the literal-zero path 3fc058. This is
            // not the generic handler's guessed absence of stored quarrel state.
            commands.Register(309, context => ScenarioCommandResult.Completed(0), replace: true);
            foreach (var id in new uint[] { 113, 114, 115, 116, 117,
                118, 119, 120, 121, 122, 124, 125, 126, 127 })
                commands.Register(id, context => throw new NotSupportedException(
                    "This telephone route needs its appointment/answerphone session: native " + context.Operation.function_id), replace: true);
            LovePlusTelephoneQueryCommands.ConfigureTransaction(commands, runtime, telephoneManager, lover,
                () => LovePlusTelephoneQueryCommands.ReadDateType(State, telephoneManager.Capture().outgoing_46,
                    lover.Appointments, now, calendar, runtime: runtime),
                () => LovePlusTelephoneQueryCommands.ReadCancelTiming(lover.Appointments, now),
                () => !IsCommitted);
        }

        public void Commit(ScenarioRuntime runtime)
        {
            if (IsCommitted) throw new InvalidOperationException("Telephone result was already committed.");
            if (runtime == null || !ReferenceEquals(runtime.GameState, State) || runtime.Status != ScenarioRuntimeStatus.Completed)
                throw new InvalidOperationException("Only a completed original telephone script may commit.");
            if (JsonConvert.SerializeObject(liveState.CaptureSnapshot()) != baseline)
                throw new InvalidOperationException("Live state changed during the call.");
            telephoneManager.CompleteOriginalScript(State, false);
            liveState.RestoreSnapshot(State.CaptureSnapshot());
            telephoneManager.Publish();
            IsCommitted = true;
        }
    }
}
