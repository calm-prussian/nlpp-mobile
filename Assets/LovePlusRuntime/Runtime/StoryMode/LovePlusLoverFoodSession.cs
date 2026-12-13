using System;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverFoodSession
    {
        private static readonly ConditionalWeakTable<ScenarioRuntime, LovePlusLoverFoodSession> Sessions =
            new ConditionalWeakTable<ScenarioRuntime, LovePlusLoverFoodSession>();
        private readonly byte month, day;
        private readonly Func<int> background;
        private readonly Func<int?> globalDateHunger;
        private readonly byte scriptReplay;
        public LovePlusLoverFoodSession(DateTime date, uint calendarDay, Func<int> background,
            Func<int?> globalDateHunger = null, byte scriptReplay = 0)
        {
            this.globalDateHunger = globalDateHunger; this.scriptReplay = scriptReplay;
            month = (byte)date.Month; day = (byte)date.Day;
            //The retained calendarDay argument is not a statistics observation.
            //TIME writers resolve the actual bound Process+70 at execution.
            this.background = background ?? throw new ArgumentNullException(nameof(background));
        }
        private sealed class ComponentBinding
        {
            public ScenarioGameState State;
            public LovePlusLoverScriptProcessState Process;
            public LovePlusLoverDateStageContext Stage;
        }
        private static readonly ConditionalWeakTable<ScenarioRuntime, ComponentBinding> componentBindings = new();
        internal byte CommandMonth => month;
        internal byte CommandDay => day;
        internal byte CommandReplay => scriptReplay;
        internal Func<int> CommandBackground => background;
        internal bool CommandCookingBound => cookingOwnersBound;
        internal Func<uint> CommandGirl => cookingGirl;
        internal LovePlusLoverItemInventory CommandInventory => cookingInventory;
        internal bool CommandCookingDebug => debugCookingOverride;
        internal Func<int?> CommandDateHunger => globalDateHunger;
        public static void Attach(ScenarioRuntime runtime, LovePlusLoverFoodSession value)
        {
            if (runtime == null || value == null) throw new ArgumentNullException();
            Sessions.Remove(runtime); Sessions.Add(runtime, value);
            componentBindings.Remove(runtime);
            componentBindings.Add(runtime, new ComponentBinding { State = runtime.GameState,
                Process = runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process,
                Stage = runtime.LoverDateStageContext });
        }
        internal static bool TryGetComponent(ScenarioRuntime runtime, out LovePlusLoverFoodSession session)
        {
            if (!Sessions.TryGetValue(runtime, out session)) return false;
            var binding = componentBindings.GetValue(runtime, _ => throw new InvalidOperationException());
            if (!ReferenceEquals(runtime.GameState, binding.State) ||
                !ReferenceEquals(runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process, binding.Process) ||
                !ReferenceEquals(runtime.LoverDateStageContext, binding.Stage) || binding.Stage?.IsDisposed == true)
                throw new InvalidOperationException("The component FoodSession has retired.");
            return true;
        }
        public static void Register(NativeCommandRegistry commands)
        {
            ConfigureCookingRecords(commands);
            LovePlusLoverFoodRecord.ConfigureRecipeQueries(commands);
            commands.Register(607, c => ScenarioCommandResult.Completed((uint)c.Arguments.Count), replace: true);
            foreach (var id in new uint[] { 900 })
                commands.Register(id, ExecuteSkill, replace: true);
            LovePlusFoodSelectionCommands.ConfigureDefault(commands);
            //Install reviewed bodies last, inside the host's existing guard.
            LovePlusFoodProgressionCommands.ConfigureDefault(commands);
        }
        //Original701/702 depend only on the actual ScriptProcess month. Replay
        //does not need a Date hunger, day counter or writable inventory owner.
        public static void ConfigureMenuQueries(NativeCommandRegistry commands, int scriptMonth)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            foreach (var id in new uint[] { 701, 702 })
                commands.Register(id, c => LovePlusFoodSelectionCommands.ExecuteWithCapturedMonth(c, scriptMonth), replace: true);
        }

        private static ScenarioCommandResult ExecuteSkill(NativeCommandContext context) =>
            LovePlusFoodProgressionCommands.Execute(context);
        public static ScenarioCommandResult Execute(NativeCommandContext context) =>
            LovePlusFoodProgressionCommands.Execute(context);
    }
}
