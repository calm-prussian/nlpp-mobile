using System;
using Newtonsoft.Json;

namespace LovePlus.Scenario
{
    /// <summary>Original outgoing type9 conversation or answerphone playback. All VM changes and RNG are
    /// isolated until normal script completion. Appointment calls use a different
    /// session because their owner/active-cost mutations must be committed together.</summary>
    public sealed class LovePlusLoverTelephoneTransaction
    {
        private readonly ScenarioGameState liveState;
        private readonly string baseline;
        private readonly LovePlusLoverModeState lover;
        private readonly DateTime now;
        private readonly bool answerphone;
        private readonly LovePlusLoverTelephoneManagerSession.OutgoingCall telephoneManager;
        public ScenarioGameState State { get; }
        public ulong Token { get; }
        public bool IsAnswerphone => answerphone;
        public bool IsCommitted { get; private set; }
        public bool AnswerphonePlaybackStopped { get; private set; }

        public LovePlusLoverTelephoneTransaction(ScenarioGameState state, LovePlusLoverModeState lover,
            DateTime now, bool calendarBusy)
            : this(state, lover, now, calendarBusy, false)
        { }

        public static LovePlusLoverTelephoneTransaction CreateAnswerphone(ScenarioGameState state,
            LovePlusLoverModeState lover, DateTime now) =>
            new LovePlusLoverTelephoneTransaction(state, lover, now, false, true);

        private LovePlusLoverTelephoneTransaction(ScenarioGameState state, LovePlusLoverModeState lover,
            DateTime now, bool calendarBusy, bool answerphone)
        {
            this.now = now;
            this.answerphone = answerphone;
            liveState = state ?? throw new ArgumentNullException(nameof(state));
            this.lover = lover ?? throw new ArgumentNullException(nameof(lover));
            if (!lover.IsActive || !lover.CharacterType.HasValue || !lover.Feeling.HasValue)
                throw new InvalidOperationException("Telephone requires an active native Lover owner.");
            baseline = JsonConvert.SerializeObject(state.CaptureSnapshot());
            State = ScenarioGameState.FromSnapshot(state.CaptureSnapshot());
            // Both routes reach 5d4c98(-1) before script selection, consuming
            // meeting RNG when feeling category is 1.
            if (LovePlusLoverTelephoneRules.FeelingCategory(lover.CharacterType.Value, lover.Feeling.Value) == 1)
                State.NextRandom(100);
            Token = LovePlusLoverTelephoneRules.ResolveToken(new LovePlusLoverTelephoneInput
            {
                RelationMode = lover.NativeMode, Girl = lover.GirlId, CharacterType = lover.CharacterType.Value,
                OutgoingType = answerphone ? (byte)0 : (byte)9, HasAnswerphone = answerphone,
                Now = now, TimeBand = LovePlusLoverTelephoneRules.TimeBandForHour(now.Hour),
                CalendarBusy = calendarBusy, Appointments = lover.Appointments
            });
            if (Token == 0) throw new InvalidOperationException("Original telephone selector has no route for this character.");
            var manager = LovePlusLoverTelephoneManagerSession.For(state);
            telephoneManager = answerphone ? manager.BeginAnswerphone(State, now, Token) :
                manager.BeginOutgoing(State, 9, now, Token);
        }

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
                    throw new InvalidOperationException("Telephone requested an unbound feeling owner.");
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
            // Raw dispatcher native309 is the literal-zero path 3fc058. This is
            // not the generic handler's guessed absence of stored quarrel state.
            commands.Register(309, context => ScenarioCommandResult.Completed(0), replace: true);
            foreach (var id in new uint[] { 112, 113, 114, 115, 116, 117,
                118, 119, 120, 121, 122, 123, 124, 125, 126, 127 })
                commands.Register(id, context => throw new NotSupportedException(
                    "This telephone route needs its appointment/answerphone session: native " + context.Operation.function_id), replace: true);
            LovePlusTelephoneQueryCommands.ConfigureTransaction(commands, runtime, telephoneManager, lover,
                () => LovePlusTelephoneQueryCommands.ReadDateType(State, telephoneManager.Capture().outgoing_46,
                    lover.Appointments, now, runtime: runtime),
                () => LovePlusTelephoneQueryCommands.ReadCancelTiming(lover.Appointments, now),
                () => !IsCommitted);
        }

        public void Commit(ScenarioRuntime runtime)
        {
            if (IsCommitted) throw new InvalidOperationException("Telephone result was already committed.");
            if (runtime == null || !ReferenceEquals(runtime.GameState, State) || runtime.Status != ScenarioRuntimeStatus.Completed)
                throw new InvalidOperationException("Only a completed original telephone script may commit.");
            ValidateLive();
            telephoneManager.CompleteOriginalScript(State, false);
            liveState.RestoreSnapshot(State.CaptureSnapshot());
            telephoneManager.Publish();
            IsCommitted = true;
        }

        public void CompleteStoppedAnswerphone()
        {
            if (!answerphone || IsCommitted)
                throw new InvalidOperationException("Only the active answerphone task can retire this message.");
            ValidateLive();
            //5d83fc..5d8448 retires an absent/stopped task through 5d8a0c.
            //Publish the manager cleanup without publishing a partial script.
            telephoneManager.CompleteOriginalScript(liveState, false);
            telephoneManager.Publish();
            AnswerphonePlaybackStopped = IsCommitted = true;
        }

        private void ValidateLive()
        {
            if (JsonConvert.SerializeObject(liveState.CaptureSnapshot()) != baseline)
                throw new InvalidOperationException("Live state changed during the call.");
        }
    }
}
