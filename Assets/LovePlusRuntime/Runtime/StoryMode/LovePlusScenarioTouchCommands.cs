using System;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    public interface IScenarioProcessTouchSink : IScenarioTouchSink
    {
        ScenarioAsyncTicket CreateTouchWaitTicket(ScenarioRuntime runtime, uint milliseconds);
        uint GetLastTouchStatus(ScenarioRuntime runtime);
    }

    /// <summary>ScriptProcess+280 is reset by an admitted root and shared by
    /// its nested scripts. A retired touch cannot publish into a later root.</summary>
    internal static class LovePlusScenarioTouchCommands
    {
        internal sealed class Result
        {
            public uint Value = 6;
            public long Generation;
            public ScenarioRuntime Runtime;
        }

        internal sealed class Owner
        {
            private readonly Result result;
            private readonly LovePlusLoverScriptProcessState process;
            private readonly LovePlusLoverDateStageContext stage;
            private readonly long generation;
            internal ScenarioRuntime Runtime { get; }

            internal Owner(ScenarioRuntime runtime, LovePlusLoverScriptProcessState owner, Result value)
            {
                Runtime = runtime;
                process = owner;
                stage = runtime.LoverDateStageContext;
                result = value;
                generation = value.Generation;
            }

            internal bool IsCurrent
            {
                get
                {
                    if (process.Kvs.IsDisposed || stage?.IsDisposed == true ||
                        !ReferenceEquals(stage, Runtime.LoverDateStageContext) ||
                        !ReferenceEquals(result.Runtime, Runtime) || result.Generation != generation) return false;
                    try { return ReferenceEquals(process, LovePlusScriptProcessCommands.GetProcess(Runtime)); }
                    catch (InvalidOperationException) { return false; }
                }
            }

            internal void Publish(uint value)
            {
                if (!IsCurrent) throw new InvalidOperationException("The touch result belongs to a retired script root.");
                result.Value = value;
            }
        }

        private static readonly ConditionalWeakTable<LovePlusLoverScriptProcessState, Result> results = new();

        internal static void BeginAdmittedRoot(ScenarioRuntime runtime)
        {
            var process = LovePlusScriptProcessCommands.GetProcess(runtime);
            if (process == null) return;
            var result = results.GetOrCreateValue(process);
            result.Value = 6;
            result.Generation++;
            result.Runtime = runtime;
        }

        internal static Owner Capture(ScenarioRuntime runtime)
        {
            var process = LovePlusScriptProcessCommands.GetProcess(runtime);
            if (process == null) return null;
            var result = results.GetOrCreateValue(process);
            if (result.Runtime == null) result.Runtime = runtime;
            if (!ReferenceEquals(result.Runtime, runtime))
                throw new InvalidOperationException("Another script root owns this touch result.");
            return new Owner(runtime, process, result);
        }

        internal static uint Read(ScenarioRuntime runtime)
        {
            var process = LovePlusScriptProcessCommands.GetProcess(runtime);
            return process == null ? 5u : results.GetOrCreateValue(process).Value;
        }
    }
}
