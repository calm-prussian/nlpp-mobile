using System;

namespace LovePlus.Scenario
{
    /// <summary>1117/1118: Process-scoped memorial item and actual archive chain.</summary>
    public static class LovePlusMemorialPresentCommands
    {
        public static void ConfigureDefault(NativeCommandRegistry commands)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            commands.Register(1117, context =>
            {
                var process = Process(context);
                if (context.Arguments.Count > 0) process?.SetMemorialPresent(context.RequireLastArgument());
                return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
            }, replace: true);
            commands.Register(1118, context =>
            {
                //The original always calls3f3ca0, which dereferences Process.
                //Absent Process is an invalid original owner, not a safe464.
                var process = Process(context) ?? throw new NotSupportedException(
                    "Native1118 requires its actual ScriptProcess memorial/archive owner.");
                return ScenarioCommandResult.Completed(process.ReadMemorialPresent(context.Arguments.Count));
            }, replace: true);
        }

        private static LovePlusLoverScriptProcessState Process(NativeCommandContext context) =>
            context.Runtime.LoverScriptProcess ?? context.Runtime.LoverDateStageContext?.Process;
    }
}
