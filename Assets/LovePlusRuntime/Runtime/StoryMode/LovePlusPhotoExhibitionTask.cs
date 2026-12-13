using System;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    // ScriptProcess+14c owns the sequence independently of the registered wait.
    // The original p936/129 retires it before the first ContestUI update:
    // the scheduler skips the newly attached sequence, then its child.
    public sealed class LovePlusPhotoExhibitionTask
    {
        private static readonly ConditionalWeakTable<ScenarioRuntime, LovePlusPhotoExhibitionTask> tasksByRuntime = new();
        private readonly ScenarioRuntime runtime;
        private readonly LovePlusLoverScriptProcessState process;

        private LovePlusPhotoExhibitionTask(ScenarioRuntime runtime, LovePlusLoverScriptProcessState process)
        {
            this.runtime = runtime;
            this.process = process;
        }

        public bool IsRetired { get; private set; }

        internal static ScenarioCommandResult ExecuteStart(NativeCommandContext context)
        {
            var runtime = context.Runtime;
            var process = LovePlusScriptProcessCommands.GetProcess(runtime);
            if (process != null && process.CurrentPhotoExhibition == null)
            {
                Retire(runtime);
                var task = new LovePlusPhotoExhibitionTask(runtime, process);
                tasksByRuntime.Add(runtime, task);
                process.CurrentPhotoExhibition = task;
            }
            return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
        }

        internal static ScenarioCommandResult ExecuteEnd(NativeCommandContext context)
        {
            LovePlusScriptProcessCommands.GetProcess(context.Runtime)?.CurrentPhotoExhibition?.Retire();
            return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
        }

        internal static void Retire(ScenarioRuntime runtime)
        {
            if (runtime != null && tasksByRuntime.TryGetValue(runtime, out var task)) task.Retire();
        }

        private void Retire()
        {
            if (IsRetired) return;
            IsRetired = true;
            tasksByRuntime.Remove(runtime);
            if (ReferenceEquals(process.CurrentPhotoExhibition, this)) process.CurrentPhotoExhibition = null;
        }
    }
}
