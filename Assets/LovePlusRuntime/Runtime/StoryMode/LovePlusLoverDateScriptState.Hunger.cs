using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverDateScriptState
    {
        public void AddHunger(short delta)
        {
            //3ac828: skill8 has precedence over9 even for a negative delta.
            if (CheckDateEffect(8))
            {
                if (delta > 0) delta = 3;
            }
            else if (CheckDateEffect(9) && delta < 0) delta = -3;
            var next = unchecked((short)(state.hunger + delta));
            state.hunger_previous = state.hunger;
            state.hunger = next >= state.hunger_upper ? state.hunger_upper :
                next <= state.hunger_lower ? state.hunger_lower : next;
        }

        internal static void ConfigureGlobalHungerCommands(NativeCommandRegistry commands, LovePlusScriptGlobalInputs globals)
        {
            commands.Register(590, _ => ScenarioCommandResult.Completed(globals?.ReadDateHungerPoint() ?? 0), replace: true);
            Action<short> apply = globals == null ? null : globals.AddDateHunger;
            commands.Register(591, c => ExecuteHungerChange(c, apply), replace: true);
        }

        internal void ConfigureHungerCommands(NativeCommandRegistry commands, Action<NativeCommandContext> validate = null)
        {
            commands.Register(590, c =>
            {
                validate?.Invoke(c);
                return ScenarioCommandResult.Completed(unchecked((uint)Hunger));
            }, replace: true);
            commands.Register(591, c =>
            {
                validate?.Invoke(c);
                return ExecuteHungerChange(c, AddHunger);
            }, replace: true);
        }

        public void ConfigureHungerChange(NativeCommandRegistry commands) =>
            commands.Register(591, c => ExecuteHungerChange(c, AddHunger), replace: true);

        private static ScenarioCommandResult ExecuteHungerChange(NativeCommandContext context, Action<short> apply)
        {
            // The dispatcher checks Process+298. DateContext+6e is independent.
            if (apply != null && (LovePlusScriptProcessCommands.GetProcess(context.Runtime)?.Replay ?? 0) == 0)
                apply(context.Arguments.Count == 0 ? (short)0 : unchecked((short)context.RequireLastArgument()));
            return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
        }
    }
}
