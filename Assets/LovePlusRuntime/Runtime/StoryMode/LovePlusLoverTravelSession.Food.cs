using System;
namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverTravelSession
    {
        public LovePlusLoverFoodManagerState FoodManager { get; private set; }
        public LovePlusLoverFoodMenuSession FoodMenu { get; private set; }
        public LovePlusFoodInputSession FoodInput { get; private set; }
        public void ConfigureFood(NativeCommandRegistry commands, ScenarioRuntime script, DateTime clock, LovePlusLoverDateScriptState globalDate,
            Action<LovePlusLoverFoodManagerState> loadResources, Action<LovePlusLoverFoodManagerState> showFoodset,
            Action<LovePlusLoverFoodMenuSession> showMenu, Func<ulong> inputClock, Action<uint> inputSound = null, Action<int, string> setTextSlot = null, LovePlusFriendMailTextCatalog textCatalog = null,
            Func<LovePlusLoverFoodMenuSession, ScenarioAsyncTicket> createFoodMenuWait = null)
        {
            if (!ReferenceEquals(script.GameState, State)) throw new InvalidOperationException("Travel food requires the transaction VM.");
            if (FoodMenu == null) FoodMenu = new LovePlusLoverFoodMenuSession(State, Progression.LoverMode.Wallet,
                clock, skill => globalDate?.CheckDateEffect((int)skill) == true ? 1 : 0, showMenu);
            else FoodMenu.SetProcessClock(clock);
            FoodMenu.BindProcessKvs(script.ProcessKvs);
            FoodMenu.Configure(commands, createFoodMenuWait);
            LovePlusLoverFoodTextCommands.Configure(commands, setTextSlot, textCatalog, runtime: script);
            if (FoodManager == null) FoodManager = new LovePlusLoverFoodManagerState(Progression.LoverMode.Inventory,
                (uint)Progression.LoverMode.GirlId, loadResources, showFoodset, FoodMenu.ClearProcessResult);
            FoodManager.Configure(commands, script);
            LovePlusFoodDrawCommands.BindProcessOwners(script, Progression.LoverMode, script.GameState);
            FoodManager.BindRecipeMenuTextSlots(setTextSlot, textCatalog);
            FoodInput?.Dispose();
            FoodInput = new LovePlusFoodInputSession(inputClock, inputSound);
            FoodInput.BindProcessKvs(script.ProcessKvs);
            FoodInput.Configure(commands, script);
            LovePlusProcessKvsCommands.ConfigureDefault(commands);
            LovePlusLoverFoodSession.Register(commands);
            LovePlusLoverFoodSession.ConfigureDateCookingRating(commands, Progression.LoverMode, Process.Replay, globalDate);
            var day = Story.LoverCurrentDay;
            if (day == null && !IsGalleryReplay)
                throw new InvalidOperationException("Travel food needs its actual accumulated-day owner.");
            // The shared gallery can replay a trip without an active Lover calendar.
            var foodSession = new LovePlusLoverFoodSession(clock, day?.ElapsedDays ?? 0u,
                () => script.ScriptBackground, () => globalDate?.Hunger, scriptReplay: Process.Replay);
            foodSession.BindCookingOwners(() => (uint)Progression.LoverMode.GirlId, Progression.LoverMode.Inventory);
            LovePlusLoverFoodSession.Attach(script, foodSession);
            if (globalDate != null) globalDate.ConfigureHungerCommands(commands);
        }
    }
}
