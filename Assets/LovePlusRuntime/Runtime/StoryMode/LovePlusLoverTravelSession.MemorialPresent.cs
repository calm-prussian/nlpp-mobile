using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverTravelSession
    {
        public void ConfigureMemorialCommands(NativeCommandRegistry commands, DateTime clock)
        {
            if (commands == null || IsDisposed || !HomeOpened)
                throw new InvalidOperationException("Memorial gifts require the current live TripHome transaction.");
            new LovePlusLoverGiftSession(State, Progression.LoverMode,
                () => LovePlusLoverDateStageRules.Clock.FromDateTime(clock),
                Progression.LoverMode.Inventory).Configure(commands, Process.Replay);
            //997 ->3f3204 uses the same owned/status1..5 bank as968.
            commands.Register(997, _ => ScenarioCommandResult.Completed((uint)
                LovePlusLoverGiftSession.GiftCandidates(Progression.LoverMode.Inventory).Count), replace: true);
            foreach (var native in new uint[] { 351, 345, 972, 997 })
            {
                if (!commands.TryGetHandler(native, out var handler))
                    throw new InvalidOperationException("Travel gift command was not registered: " + native);
                commands.Register(native, context =>
                {
                    if (IsDisposed || runtime == null || !ReferenceEquals(context.Runtime, runtime) ||
                        !ReferenceEquals(context.GameState, State) || !ReferenceEquals(runtime.LoverScriptProcess, Process))
                        throw new InvalidOperationException("Travel gift command belongs to a retired ScriptProcess.");
                    return handler(context);
                }, replace: true);
            }
            //The real B5 is attached by BindScript after this command table
            //is assembled. That boundary binds its actual stock and calendar.
            LovePlusGiftInventoryCommands.ConfigureDefault(commands);
        }

        public void ConfigureMemorialGiftSelection(NativeCommandRegistry commands, DateTime clock,
            Func<ScenarioCommandResult> show, Func<ScenarioCommandResult> showRegistered = null)
        {
            if (commands == null || show == null) throw new ArgumentNullException();
            commands.Register(968, context =>
            {
                if (IsDisposed || runtime == null || !ReferenceEquals(context.Runtime, runtime) ||
                    !ReferenceEquals(context.GameState, State) || !ReferenceEquals(runtime.LoverScriptProcess, Process))
                    throw new InvalidOperationException("Travel gift selection belongs to a retired ScriptProcess.");
                return LovePlusLoverGiftSession.ExecuteSelection(context, Progression.LoverMode.Inventory,
                    clock, show, showRegistered);
            }, replace: true);
        }

        private void BindMemorialInputArchive() => Process.BindTravelInputArchive(recordedInputs);
        private void RetireMemorialInputArchive() => Process.ReleaseTravelInputArchive(recordedInputs);
    }
}
