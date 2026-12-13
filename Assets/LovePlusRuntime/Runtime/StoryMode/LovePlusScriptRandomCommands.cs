using System;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    /// <summary>657/82 use ScriptProcess+2a0, independently of the shared RNG.</summary>
    public static class LovePlusScriptRandomCommands
    {
        public sealed class Inputs
        {
            public bool ProcessPresent = true;
            public Action Validate;
        }
        private sealed class Binding
        {
            public Inputs Inputs;
            public ScenarioGameState State;
            public LovePlusLoverScriptProcessState Process;
            public LovePlusLoverDateStageContext Stage;
        }
        private sealed class StandaloneValue { public uint Value = uint.MaxValue; }
        private static readonly ConditionalWeakTable<ScenarioRuntime, Binding> bindings = new();
        private static readonly ConditionalWeakTable<ScenarioRuntime, StandaloneValue> standalone = new();

        public static void Bind(ScenarioRuntime runtime, Inputs inputs)
        {
            if (runtime == null || inputs == null) throw new ArgumentNullException();
            bindings.Remove(runtime);
            bindings.Add(runtime, new Binding { Inputs = inputs, State = runtime.GameState,
                Process = runtime.LoverScriptProcess, Stage = runtime.LoverDateStageContext });
        }

        public static void ConfigureDefault(NativeCommandRegistry commands)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            commands.Register(657, c =>
            {
                var arity = (uint)c.Arguments.Count;
                if (arity == 1 && Present(c.Runtime)) Write(c.Runtime, c.RequireLastArgument());
                return ScenarioCommandResult.Completed(arity);
            }, replace: true);
            commands.Register(82, c =>
            {
                var bound = c.Arguments.Count == 0 ? 1u : c.RequireLastArgument();
                if (unchecked((int)bound) <= 0) bound = 1;
                return ScenarioCommandResult.Completed(ReadBounded(c.Runtime, bound));
            }, replace: true);
        }

        //3f4e20 also serves341's conditional100-way draw. Its future
        //host must use this same helper rather than bypassing Process+2a0.
        public static uint ReadBounded(ScenarioRuntime runtime, uint upper)
        {
            if (runtime == null) throw new ArgumentNullException(nameof(runtime));
            if (!Present(runtime)) return 0;
            if (upper == 0) throw new ArgumentOutOfRangeException(nameof(upper));
            var forced = ReadOverride(runtime);
            return forced == uint.MaxValue ? runtime.GameState.NextRandom(upper) : forced % upper;
        }

        private static bool Present(ScenarioRuntime runtime)
        {
            if (bindings.TryGetValue(runtime, out var binding))
            {
                if (!ReferenceEquals(binding.State, runtime.GameState) ||
                    !ReferenceEquals(binding.Process, runtime.LoverScriptProcess) ||
                    !ReferenceEquals(binding.Stage, runtime.LoverDateStageContext) || binding.Stage?.IsDisposed == true)
                    throw new InvalidOperationException("Random override belongs to a retired ScriptProcess.");
                binding.Inputs.Validate?.Invoke();
                return binding.Inputs.ProcessPresent;
            }
            if (runtime.LoverDateStageContext?.IsDisposed == true)
                throw new InvalidOperationException("Random override belongs to a retired Date stage.");
            //A standalone ScenarioRuntime is itself the explicit Process owner.
            //Native ABI fixtures bind ProcessPresent=false to model a missing one.
            return true;
        }

        public static uint ReadOverride(ScenarioRuntime runtime)
        {
            if (runtime == null) throw new ArgumentNullException(nameof(runtime));
            var process = runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process;
            return process != null ? process.ScriptRandomOverride :
                standalone.GetValue(runtime, _ => new StandaloneValue()).Value;
        }
        private static void Write(ScenarioRuntime runtime, uint value)
        {
            var process = runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process;
            if (process != null) process.ScriptRandomOverride = value;
            else standalone.GetValue(runtime, _ => new StandaloneValue()).Value = value;
        }
        internal static void ResetForAdmittedRoot(ScenarioRuntime runtime)
        {
            //3f445c is after root admission, not a call/return/resume hook.
            //Do not call host validation before ExecutionStarted has run.
            if (runtime.LoverDateStageContext?.IsDisposed == true) return;
            if (bindings.TryGetValue(runtime, out var binding) && (!binding.Inputs.ProcessPresent ||
                !ReferenceEquals(binding.State, runtime.GameState) || !ReferenceEquals(binding.Process, runtime.LoverScriptProcess) ||
                !ReferenceEquals(binding.Stage, runtime.LoverDateStageContext))) return;
            Write(runtime, uint.MaxValue);
        }
    }
}
