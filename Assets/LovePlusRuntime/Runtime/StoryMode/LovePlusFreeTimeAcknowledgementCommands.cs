using System;

namespace LovePlus.Scenario
{
    /// <summary>Accesses the actual ScriptProcess+128, including an idle
    /// task with no UI. Private replay Processes never borrow a live menu.</summary>
    public static class LovePlusFreeTimeAcknowledgementCommands
    {
        internal static LovePlusLoverScriptProcessState Process(ScenarioRuntime runtime)
        {
            var stage = runtime.LoverDateStageContext;
            if (stage?.IsDisposed == true)
                throw new InvalidOperationException("Free-time command belongs to a retired Date stage.");
            if (runtime.LoverScriptProcess != null && stage?.Process != null &&
                !ReferenceEquals(runtime.LoverScriptProcess, stage.Process))
                throw new InvalidOperationException("Free-time command cannot borrow a different Process.");
            var process = LovePlusScriptProcessCommands.GetProcess(runtime);
            if (process?.Kvs.IsDisposed == true)
                throw new InvalidOperationException("Free-time command belongs to a retired Process.");
            return process;
        }
        public static void ConfigureDefault(NativeCommandRegistry commands)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            commands.Register(525, c =>
            {
                var process = Process(c.Runtime);
                if (process != null && c.Arguments.Count >= 2)
                    throw new NotSupportedException("Free-time startup requires this Process's descriptor and presentation owners.");
                return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
            }, replace: true);
            commands.Register(526, c => ScenarioCommandResult.Completed(
                Process(c.Runtime)?.GetOrCreateFreeTimeTask().State ?? (uint)c.Arguments.Count), replace: true);
            commands.Register(527, c => ScenarioCommandResult.Completed(
                Process(c.Runtime)?.GetOrCreateFreeTimeTask().State ?? 0u), replace: true);
            commands.Register(532, c => ScenarioCommandResult.Completed(
                Process(c.Runtime)?.GetOrCreateFreeTimeTask().EndType ?? 0u), replace: true);
            commands.Register(531, c =>
            {
                var process = Process(c.Runtime);
                if (process != null)
                {
                    process.GetOrCreateFreeTimeTask().ClearEndRequest();
                    if (process.FreeTimePresentation != null) process.FreeTimePresentation.End();
                    else process.ReleaseFreeTimeTask();
                }
                return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
            }, replace: true);
            foreach (var native in new uint[] { 528, 529 })
                commands.Register(native, c =>
                {
                    Process(c.Runtime)?.GetOrCreateFreeTimeTask().Acknowledge();
                    return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
                }, replace: true);
        }

        public static bool PollRegistered526(ScenarioRuntime runtime)
        {
            var process = Process(runtime);
            if (process == null) return false;
            return process.FreeTimePresentation?.PollRegistered526() ?? process.CurrentFreeTimeTask?.PollBusy() ?? false;
        }
    }
}
