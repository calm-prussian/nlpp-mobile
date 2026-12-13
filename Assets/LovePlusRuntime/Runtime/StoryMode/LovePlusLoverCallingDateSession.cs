using System;
using System.Globalization;

namespace LovePlus.Scenario
{
    /// <summary>Independent task74 script context. Supplied owners must be transaction
    /// copies; publication belongs to the host after the original VM and return finish.</summary>
    public sealed partial class LovePlusLoverCallingDateSession : IDisposable
    {
        private ScenarioRuntime runtime;
        private bool returned;
        private bool disposed;
        public ScenarioGameState State { get; }
        public LovePlusProgressionState Progression { get; }
        public DateTime ExecutionClock { get; }
        public ulong Token { get; }
        public LovePlusLoverScriptProcessState ScriptProcess { get; }
        public LovePlusPhotographySession Photography { get; private set; }
        public LovePlusLoverAppointmentRecord Appointment => Progression.LoverMode.Appointments.Record(2);
        public bool ReturnCompleted => returned;
        public short SelectedPresent => ScriptProcess.SelectedPresent;

        public LovePlusLoverCallingDateSession(ScenarioGameState transactionState, LovePlusProgressionState transactionProgression,
            DateTime executionClock, LovePlusLoverScriptProcessState scriptProcess = null)
        {
            State = transactionState ?? throw new ArgumentNullException(nameof(transactionState));
            Progression = transactionProgression ?? throw new ArgumentNullException(nameof(transactionProgression));
            var lover = Progression.LoverMode;
            if (lover?.IsActive != true || !lover.CharacterType.HasValue || !lover.Feeling.HasValue ||
                lover.Appointments?.Record(2).IsActive != true)
                throw new InvalidOperationException("Task74 requires an active original record2 appointment and relationship.");
            if (!new LovePlusLoverDateArchiveHistory(State).IsAvailable)
                throw new InvalidOperationException("Original calling-date category8 history is unavailable.");
            ExecutionClock = DateTime.SpecifyKind(executionClock, DateTimeKind.Unspecified);
            Token = LovePlusLoverCallingDateRules.ResolveToken(lover.GirlId, lover.CharacterType.Value);
            ScriptProcess = scriptProcess ?? new LovePlusLoverScriptProcessState();
            if (ScriptProcess.Replay != 0) throw new NotSupportedException("Live calling-date task74 does not own retrospective playback.");
        }

        public void Configure(NativeCommandRegistry commands, ScenarioRuntime runtime)
        {
            if (disposed || this.runtime != null || returned) throw new InvalidOperationException("Calling-date VM is already bound or retired.");
            if (runtime == null || !ReferenceEquals(runtime.GameState, State))
                throw new InvalidOperationException("Calling-date VM must use the transaction state.");
            if (runtime.LoverScriptProcess != null && !ReferenceEquals(runtime.LoverScriptProcess, ScriptProcess))
                throw new InvalidOperationException("Calling-date VM already owns another ScriptProcess.");
            this.runtime = runtime;
            runtime.LoverScriptProcess = ScriptProcess;
            runtime.BindScriptClock(ExecutionClock);
            // Home event type8/subtype47 routes through 4b7ffc -> 173d28.
            var lover = Progression.LoverMode;
            Photography = new LovePlusPhotographySession(State, new LovePlusLoverSharedStock(State, lover.Inventory));
            Photography.BindPoseOwners(girl => girl == (uint)lover.GirlId
                    ? (uint)LovePlusGirlFeelingRules.Level(lover.CharacterType.Value, lover.Feeling.Value)
                    : (uint)LovePlusGirlFeelingRules.Level(Progression.Relationship(girl).CharacterType, Progression.Relationship(girl).Feeling),
                () => runtime.ScriptBackground, null, false);
            Photography.BindFeedbackPersonality(girl => LovePlusFriendModeNativeRules.ScriptNumberForCharacterType((uint)girl,
                girl == lover.GirlId
                    ? lover.CharacterType ?? throw new InvalidOperationException("Photography personality is unknown.")
                    : Progression.Relationship((uint)girl).CharacterType) - 1);
            if (Photography.HasCameraWork) Photography.InitializeSceneFilm();
            Photography.ConfigureStoryCameraCommands(commands, context =>
            {
                if (returned || !ReferenceEquals(context.Runtime, runtime) || !ReferenceEquals(context.GameState, State))
                    throw new InvalidOperationException("Photography command belongs to a retired meeting script.");
            }, runtime: runtime);
            //Until these distinct original owners are bound, fail at the real
            //command boundary. Generic native-value bookkeeping is not a
            //café script selection, walking conversation, gift UI or free-time task.
            foreach (var id in new uint[] { 43, 525, 968 })
                commands.Register(id, c => throw new NotSupportedException(
                    "Calling-date task74 needs its original owner for native" + c.Operation.function_id), replace: true);
            ConfigureBasicCommands(commands, runtime);
            ConfigureTalkCommands(commands);
            ScriptProcess.Configure(commands);
            void ValidateWriters()
            {
                if (disposed || returned || ScriptProcess.Kvs.IsDisposed ||
                    !ReferenceEquals(this.runtime, runtime) || !ReferenceEquals(runtime.GameState, State) ||
                    !ReferenceEquals(runtime.LoverScriptProcess, ScriptProcess))
                    throw new InvalidOperationException("Calling-date state/reward owner has retired.");
            }
            LovePlusCallingDateCommands.Configure(commands, runtime, new LovePlusCallingDateCommands.Inputs
            {
                Schedule = () => Progression.LoverMode.Appointments,
                Relationship = () => Progression.LoverMode,
                Clock = () => ExecutionClock,
                History = () => new LovePlusLoverDateArchiveHistory(State),
                Statistics = () => new LovePlusLoverStatisticsState(State),
                InvitationClock = () => new LovePlusLoverStatisticsState(State),
                Validate = ValidateWriters
            });
            //Home4b4e60 lends task74 the parent's B5+4c Context unchanged;
            //its+40 is the same C3 and persistent flag record, not a new phone.
            var writerInputs = LovePlusRelationshipStateWriteCommands.ForProcess(runtime, Progression, ScriptProcess.Replay, ValidateWriters, true, true);
            writerInputs.Clock = () => LovePlusLoverDateStageRules.Clock.FromDateTime(ExecutionClock);
            LovePlusRelationshipStateWriteCommands.Configure(commands, runtime, writerInputs);
            LovePlusRewardItemCommands.Configure(commands, runtime, new LovePlusRewardItemCommands.Inputs
            {
                Replay = ScriptProcess.Replay, Inventory = LovePlusLoverItemSession.BoundInventory(runtime) ?? Progression.LoverMode.Inventory,
                Clock = () => runtime.ScriptInputClock ?? ExecutionClock, Validate = ValidateWriters
            });
            LovePlusLoverRtcEventCommands.BindHistory(runtime, ValidateWriters);
            LovePlusSharedFlagProcessOwners.BindProgression(runtime, Progression, 0, ScriptProcess.Replay, ValidateWriters);
            LovePlusFoodProgressionCommands.BindProcess(runtime, ValidateWriters);
            LovePlusRelationshipParameterCommands.Configure(commands, runtime, new LovePlusRelationshipParameterCommands.Inputs
            {
                Replay = ScriptProcess.Replay, ContextMode = 0, Lover = Progression.LoverMode,
                Friends = Progression.Relationship, PlayerState = State,
                PlayerAxes = Progression.FriendMode.MailCallbacks, Validate = ValidateWriters
            });
            LovePlusGiftInventoryCommands.Configure(commands, runtime,
                LovePlusGiftInventoryCommands.ForProcess(runtime, Progression, ScriptProcess.Replay, 0, 1, ValidateWriters));
        }

        //4e5434 ->5d4864(1). Ending time is sampled at return, not copied from
        //the scheduled time or captured entry clock. Other appointment slots survive.
        public void CompleteReturn(DateTime actualClock)
        {
            if (disposed || returned || runtime == null || runtime.Status != ScenarioRuntimeStatus.Completed)
                throw new InvalidOperationException("Calling-date return requires one completed original script.");
            var lover = Progression.LoverMode;
            var snapshot = lover.Appointments.CaptureSnapshot();
            snapshot.records[2].status = 6;
            snapshot.records[2].date = DateTime.SpecifyKind(actualClock, DateTimeKind.Unspecified).ToString("O", CultureInfo.InvariantCulture);
            snapshot.records[2].native_empty_date_known = false;
            lover.CommitAppointments(LovePlusLoverAppointmentState.Restore(snapshot));
            new LovePlusLoverStatisticsState(State).RecordCallingDateFeeling((uint)
                LovePlusLoverTelephoneRules.FeelingCategory(lover.CharacterType.Value, lover.Feeling.Value));
            returned = true;
            LovePlusProcessKvsCommands.RetireProcess(ScriptProcess);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Photography?.RetireNativeGyroOwner();
            LovePlusProcessKvsCommands.RetireProcess(ScriptProcess);
            if (runtime != null) runtime.ExecutionStarted -= ResetTalk;
            if (runtime != null && ReferenceEquals(runtime.LoverScriptProcess, ScriptProcess))
                runtime.LoverScriptProcess = null;
            runtime = null;
        }
    }
}
