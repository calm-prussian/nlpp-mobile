using System;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    /// <summary>158/159 count failure endings in the actual Date statistics root.
    /// ScriptProcess+298 and DateContext+6e are independent nonzero write gates.</summary>
    public static class LovePlusLoverDateFailureCommands
    {
        private sealed class Binding
        {
            public LovePlusLoverDateScriptState Date;
            public LovePlusLoverDateStageContext Stage;
            public ScenarioGameState State;
            public bool WarnedAnger, WarnedNeglect;
        }
        private static readonly ConditionalWeakTable<ScenarioRuntime, Binding> bindings =
            new ConditionalWeakTable<ScenarioRuntime, Binding>();

        public static void Bind(ScenarioRuntime runtime, LovePlusLoverDateScriptState date,
            LovePlusLoverDateStageContext stage)
        {
            if (runtime == null || date == null || stage == null) throw new ArgumentNullException();
            if (stage.IsDisposed || !ReferenceEquals(runtime.LoverDateStageContext, stage) ||
                !ReferenceEquals(stage.DateOwner, date))
                throw new InvalidOperationException("Date failure statistics require the current Date stage.");
            bindings.Remove(runtime);
            bindings.Add(runtime, new Binding { Date = date, Stage = stage, State = runtime.GameState });
        }

        public static void ConfigureDefault(NativeCommandRegistry commands)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            commands.Register(158, c => Execute(c, true), replace: true);
            commands.Register(159, c => Execute(c, false), replace: true);
        }

        private static ScenarioCommandResult Execute(NativeCommandContext context, bool anger)
        {
            var runtime = context.Runtime;
            var arity = (uint)context.Arguments.Count; //Arguments never change the increment.
            bindings.TryGetValue(runtime, out var binding);
            if (binding != null && (binding.Stage.IsDisposed ||
                !ReferenceEquals(runtime.LoverDateStageContext, binding.Stage) ||
                !ReferenceEquals(context.GameState, binding.State)))
                throw new InvalidOperationException("Date failure statistics belong to a retired Date stage.");
            var process = runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process;
            if (binding != null && runtime.LoverScriptProcess != null && binding.Stage.Process != null &&
                !ReferenceEquals(runtime.LoverScriptProcess, binding.Stage.Process))
                throw new InvalidOperationException("Date failure statistics cannot borrow another ScriptProcess.");
            if (process != null && process.Replay != 0) return ScenarioCommandResult.Completed(arity);
            if (binding == null)
            {
                if (runtime.LoverDateStageContext != null)
                    throw new NotSupportedException("Date failure statistics require their actual Date owner binding.");
                return ScenarioCommandResult.Completed(arity); //Original global Date singleton absent.
            }
            if (binding.Date.IsReplay) return ScenarioCommandResult.Completed(arity);
            var recorded = anger ? new LovePlusLoverDateAngerState(binding.State).TryIncrement() :
                new LovePlusLoverDateNeglectState(binding.State).TryIncrement();
            if (!recorded && !(anger ? binding.WarnedAnger : binding.WarnedNeglect))
            {
                UnityEngine.Debug.Log("LOVEPLUS_DATE_FAILURE_HISTORY_UNKNOWN: native=" + (anger ? 158 : 159) +
                    " legacy cumulative count remains unknown; ending continues.");
                if (anger) binding.WarnedAnger = true; else binding.WarnedNeglect = true;
            }
            return ScenarioCommandResult.Completed(arity);
        }
    }
}
