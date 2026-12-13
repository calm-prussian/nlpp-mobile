using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLplusKeywordSession
    {
        public void BindNative487(NativeCommandRegistry commands, ScenarioRuntime runtime, Action validate = null)
        {
            Alive(); if (commands == null || runtime == null) throw new ArgumentNullException();
            var state = runtime.GameState;
            var process = runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process;
            var stage = runtime.LoverDateStageContext;
            commands.Register(487, context =>
            {
                Alive(); validate?.Invoke();
                if (!ReferenceEquals(context.Runtime, runtime) || !ReferenceEquals(context.GameState, state) ||
                    !ReferenceEquals(runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process, process) ||
                    !ReferenceEquals(runtime.LoverDateStageContext, stage) || stage?.IsDisposed == true)
                    throw new InvalidOperationException("L+ keyword query belongs to a retired VM or Process.");
                return ScenarioCommandResult.Completed(KeywordMode);
            }, replace: true);
        }
    }
}
