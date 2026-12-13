using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverScheduledSkinshipSession
    {
        public LovePlusLoverFoodManagerState FoodManager { get; private set; }
        public LovePlusFoodInputSession FoodInput { get; private set; }
        private LovePlusProcessKvsWait foodKvs;
        public ScenarioAsyncTicket FoodKvsTicket => foodKvs?.Ticket;
        public uint FoodKvsResumeValue => foodKvs?.ResumeValue ?? 0;
        public void BindRegisteredFoodKvsWait(Func<LovePlusProcessKvsWait, ScenarioAsyncTicket> createWait) =>
            foodKvs.BindRegisteredWait(createWait);
        public bool AdvanceFoodKvs() => foodKvs?.Advance() == true;

        public void ConfigureFood(NativeCommandRegistry commands, LovePlusLoverDayState day,
            LovePlusLoverItemInventory inventory, Func<ulong> clock,
            LovePlusFoodInputReadinessPhase readiness,
            Action<LovePlusLoverFoodManagerState> loadFood, Action<LovePlusLoverFoodManagerState> showFood,
            Action<int, string> setTextSlot, Action<uint> sound = null,
            LovePlusLoverRecipeMenuBank recipeMenuBank = null, LovePlusScriptGlobalInputs globalInputs = null)
        {
            if (disposed) throw new ObjectDisposedException(nameof(LovePlusLoverScheduledSkinshipSession));
            if (runtime == null || runtime.Status != ScenarioRuntimeStatus.Idle || commands == null ||
                day == null || !day.HasClockOwner || clock == null || readiness == null ||
                loadFood == null || showFood == null || setTextSlot == null)
                throw new InvalidOperationException("Scheduled food requires its idle checkpoint VM, actual clock/day and output consumers.");
            if (FoodInput != null || FoodManager != null)
                throw new InvalidOperationException("This scheduled process already owns its food tasks.");
            //Outing/Item adapters can replace the inventory after early owner
            //configuration. Attach the final actual inventory once, never a
            //stale clone taken before those adapters.
            int? ReadAbsentDateHunger()
            {
                if (globalInputs?.DatePresent != false)
                    throw new NotSupportedException("Scheduled food requires the actual absent global Date observation.");
                //603/604 pass-1 to263020 when8bfa88 is absent. This skips
                //portion filtering; it is different from590's returned zero.
                return null;
            }
            var records = new LovePlusLoverFoodSession(Clock, day.ElapsedDays, background, ReadAbsentDateHunger);
            records.BindCookingOwners(() => (uint)lover.GirlId, inventory);
            LovePlusLoverFoodSession.Attach(runtime, records);
            if (LovePlusGiftInventoryCommands.TryGetBoundInputs(runtime, out var master))
                master.Inventory = inventory; //The same final Process Master as FoodDraw.
            var installed = new NativeCommandRegistry();
            LovePlusLoverFoodSession.Register(installed);
            if (commands.TryGetHandler(563, out var previous))
                installed.Register(563, previous, commands.GetImplementationStatus(563));
            FoodManager = new LovePlusLoverFoodManagerState(inventory, (uint)lover.GirlId,
                loadFood, showFood, () => { }, includeMenuResultKey: true, recipeMenuBank: recipeMenuBank);
            FoodManager.Configure(installed, runtime);
            LovePlusFoodDrawCommands.BindProcessOwners(runtime, lover, runtime.GameState);
            FoodInput = new LovePlusFoodInputSession(clock, sound);
            FoodInput.BindReadinessPhase(readiness);
            FoodInput.BindProcessKvs(runtime.ProcessKvs);
            FoodInput.Configure(installed, runtime);
            foodKvs = LovePlusProcessKvsCommands.WaitForProcess(runtime);
            foodKvs.Configure(installed, runtime);
            installed.TryGetHandler(563, out var get);
            installed.Register(563, c => c.Arguments.Count == 1 &&
                FoodInput.TryReadProcessPending(c.RequireLastArgument(), out _)
                ? ScenarioCommandResult.Completed(FoodInput.Read(c.RequireLastArgument())) : get(c), replace: true);
            LovePlusLoverFoodTextCommands.Configure(installed, setTextSlot, runtime: runtime);
            FoodManager.BindRecipeMenuTextSlots(setTextSlot);
            if (globalInputs != null)
                LovePlusLoverDateScriptState.ConfigureGlobalHungerCommands(installed, globalInputs);
            var generation = bindingGeneration;
            //Collect the actual registration set, including element/parent/
            //transform IDs outside564..572. No later adapter can bypass this
            //scene's identity by keeping an unguarded helper delegate.
            installed.CopyHandlersTo(commands, c => ValidateBinding(c, generation));
        }

        private void DisposeFood()
        {
            if ((FoodInput != null || FoodManager != null) && runtime != null &&
                ReferenceEquals(runtime.LoverScriptProcess, Process) && ReferenceEquals(runtime.LoverSkinshipHost, Host) &&
                runtime.Status != ScenarioRuntimeStatus.Completed && runtime.Status != ScenarioRuntimeStatus.Faulted)
                runtime.ReportExternalFailure(new OperationCanceledException("Scheduled food scene was retired."));
            //The wait is borrowed from the same Process across rebindings.
            //Only final session disposal retires the shared table and wait.
            foodKvs = null;
            FoodInput?.Dispose(); FoodInput = null;
            FoodManager?.Dispose(); FoodManager = null;
        }
    }
}
