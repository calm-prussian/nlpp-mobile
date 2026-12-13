using System;

namespace LovePlus.Scenario
{
    /// <summary>Standalone937 owns its food draw/input processes as well as QuizProcess.
    /// The original retry branch calls970/9 for home cooking before returning to937.</summary>
    public sealed class LovePlusLoverQuizActivity : IDisposable
    {
        public LovePlusLoverFoodManagerState FoodManager { get; }
        public LovePlusFoodInputSession FoodInput { get; }
        public LovePlusCosplayTimerSession Costume { get; }
        public LovePlusPhotographySession Photography { get; }
        private readonly LovePlusProcessKvsWait kvs;
        private readonly ScenarioRuntime runtime;
        private readonly bool ownsStandaloneProcess;
        public bool IsDisposed { get; private set; }
        public ScenarioAsyncTicket PendingKvsTicket => kvs.Ticket;
        public uint KvsResumeValue => kvs.ResumeValue;
        private bool IsKvsPending(uint hash)
        {
            if (FoodManager.TryReadProcessPending(hash, out var pending)) return pending;
            if (FoodInput.TryReadProcessPending(hash, out pending)) return pending;
            return false; //Original562 completes when its requested key is unregistered.
        }
        public void BindRegisteredFoodKvsWait(Func<LovePlusProcessKvsWait, ScenarioAsyncTicket> createWait) =>
            kvs.BindRegisteredWait(createWait);
        public bool AdvanceKvs() => kvs.Advance();

        public LovePlusLoverQuizActivity(NativeCommandRegistry commands, ScenarioRuntime runtime,
            LovePlusLoverModeState lover, LovePlusLoverDayState day,
            Action<LovePlusLoverFoodManagerState> loadResources,
            Action<LovePlusLoverFoodManagerState> showFoodset, Func<ulong> inputClock,
            Action<uint> inputSound = null, Action<int, string> setTextSlot = null)
        {
            if (commands == null || runtime == null || lover == null || day == null || !day.HasClockOwner)
                throw new ArgumentNullException();
            this.runtime = runtime;
            ownsStandaloneProcess = runtime.LoverScriptProcess == null && runtime.LoverDateStageContext == null;
            LovePlusLoverQuizContext.AttachActivityClock(runtime, day);
            LovePlusLoverFoodSession.Register(commands);
            var food = new LovePlusLoverFoodSession(runtime.ScriptInputClock.Value, day.ElapsedDays,
                () => runtime.ScriptBackground >= 0 ? runtime.ScriptBackground : runtime.SpotVisitContext?.CurrentBackground ?? -1);
            food.BindCookingOwners(() => (uint)lover.GirlId, lover.Inventory);
            LovePlusLoverFoodSession.Attach(runtime, food);
            void ValidateCookingOwners()
            {
                if (IsDisposed) throw new ObjectDisposedException(nameof(LovePlusLoverQuizActivity));
            }
            if (!LovePlusSharedFlagCommands.TryGetConfigurationInputs(runtime, out _))
                LovePlusSharedFlagProcessOwners.BindState(runtime, 0, runtime.LoverScriptProcess?.Replay ?? 0,
                    ValidateCookingOwners);
            LovePlusFoodProgressionCommands.BindProcess(runtime, ValidateCookingOwners);
            if (!LovePlusRelationshipParameterCommands.TryGetConfigurationInputs(runtime, out var cookingRelationship))
            {
                cookingRelationship = new LovePlusRelationshipParameterCommands.Inputs
                {
                    Replay = runtime.LoverScriptProcess?.Replay ?? 0, ContextMode = 0,
                    Lover = lover, PlayerState = runtime.GameState, Validate = ValidateCookingOwners
                };
                LovePlusRelationshipParameterCommands.Bind(runtime, cookingRelationship);
            }
            if (!LovePlusGiftInventoryCommands.TryGetBoundInputs(runtime, out _))
                LovePlusGiftInventoryCommands.Bind(runtime, new LovePlusGiftInventoryCommands.Inputs
                {
                    Replay = runtime.LoverScriptProcess?.Replay ?? 0, Inventory = lover.Inventory,
                    Relationship = cookingRelationship, Clock = () => runtime.ScriptInputClock,
                    ContextMode = 0, MapState = runtime.GameState, Validate = ValidateCookingOwners
                });
            FoodManager = new LovePlusLoverFoodManagerState(lover.Inventory, (uint)lover.GirlId,
                loadResources, showFoodset, () => { }, includeMenuResultKey: true); //No ShopSequence owner in standalone937.
            FoodManager.Configure(commands, runtime);
            LovePlusFoodDrawCommands.BindProcessOwners(runtime, lover, runtime.GameState);
            FoodManager.BindRecipeMenuTextSlots(setTextSlot);
            FoodInput = new LovePlusFoodInputSession(inputClock, inputSound);
            FoodInput.BindProcessKvs(runtime.ProcessKvs);
            FoodInput.Configure(commands, runtime);
            kvs = LovePlusProcessKvsCommands.WaitForProcess(runtime);
            kvs.Configure(commands, runtime);
            Costume = new LovePlusCosplayTimerSession(runtime.GameState, inputClock);
            Costume.Configure(commands, c =>
            {
                if (IsDisposed || !ReferenceEquals(c.Runtime, runtime) || runtime.ProcessKvs.IsDisposed ||
                    runtime.Status is ScenarioRuntimeStatus.Completed or ScenarioRuntimeStatus.Faulted)
                    throw new InvalidOperationException("The costume timer's Quiz Process has retired.");
            });
            Photography = new LovePlusPhotographySession(runtime.GameState, new LovePlusLoverSharedStock(runtime.GameState, lover.Inventory));
            Photography.BindPoseOwners(girl => girl == (uint)lover.GirlId
                ? (uint)LovePlusGirlFeelingRules.Level(lover.CharacterType.Value, lover.Feeling.Value)
                : throw new NotSupportedException("Quiz photography requested an unbound relationship."),
                () => runtime.ScriptBackground, null, false);
            Photography.BindFeedbackPersonality(girl => girl == lover.GirlId
                ? LovePlusFriendModeNativeRules.ScriptNumberForCharacterType((uint)girl, lover.CharacterType.Value) - 1
                : throw new NotSupportedException("Quiz photography requested an unbound personality."));
            Photography.BindFeedbackDate(() => 0); //This standalone task has no Date singleton.
            LovePlusLoverFoodTextCommands.Configure(commands, setTextSlot, runtime: runtime, validate: ValidateCookingOwners);
            //Original921 with the present ScriptProcess and absent GoOut task
            //returns0, independently of arity. Study937/2 uses it before testing
            //spot validity; its background fallback remains original script.
            commands.Register(921, c => ScenarioCommandResult.Completed(0), replace: true);
            //371 keeps its separately scoped compatibility handler.372 reads
            //this activity's saved Lover style, independently of a UI task.
            commands.Register(371, c => ScenarioCommandResult.Completed((uint)c.Arguments.Count), replace: true);
            LovePlusGirlsRoomQueryCommands.ConfigureRelationship(commands, runtime, lover, () =>
            {
                if (IsDisposed) throw new ObjectDisposedException(nameof(LovePlusLoverQuizActivity));
            });
            //The standalone activity has no Date singleton (original3ac40c/3ac7f8).
            foreach (var id in new uint[] { 141, 586 })
                commands.Register(id, c => ScenarioCommandResult.Completed(0), replace: true);
        }

        public void Dispose()
        {
            if (IsDisposed) return;
            IsDisposed = true;
            Costume.Dispose();
            FoodInput.Dispose();
            FoodManager.Dispose();
            if (ownsStandaloneProcess) LovePlusQuizCommands.Retire(runtime);
            //An embedded Quiz borrows its scheduled Process. Its parent owns
            //retirement; the independent937 runtime owns its standalone bank.
            if (ownsStandaloneProcess) LovePlusProcessKvsCommands.RetireStandalone(runtime);
        }
    }
}
