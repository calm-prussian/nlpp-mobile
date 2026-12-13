using System;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    /// <summary>747/748/849 share the transient ScriptProcess+17c child.</summary>
    public static class LovePlusUniqueRandomCommands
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

        private static readonly ConditionalWeakTable<ScenarioRuntime, Binding> bindings = new();
        private static readonly ConditionalWeakTable<LovePlusLoverScriptProcessState, ScenarioUniqueRandom> processes = new();
        private static readonly ConditionalWeakTable<ScenarioRuntime, ScenarioUniqueRandom> standalone = new();

        //163/164 and1010/1011 also access Runtime.UniqueRandom. Keep one child
        //when another VM borrows this same actual Process; nested/root starts
        //do not replace it. A new Process naturally starts with no child.
        internal static ScenarioUniqueRandom ForProcess(ScenarioRuntime runtime)
        {
            if (runtime == null) throw new ArgumentNullException(nameof(runtime));
            var process = runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process;
            return process == null ? standalone.GetValue(runtime, _ => new ScenarioUniqueRandom()) :
                processes.GetValue(process, _ => new ScenarioUniqueRandom());
        }

        public static void Bind(ScenarioRuntime runtime, Inputs inputs)
        {
            if (runtime == null || inputs == null) throw new ArgumentNullException();
            bindings.Remove(runtime);
            bindings.Add(runtime, new Binding
            {
                Inputs = inputs, State = runtime.GameState,
                Process = runtime.LoverScriptProcess, Stage = runtime.LoverDateStageContext
            });
        }

        public static void ConfigureDefault(NativeCommandRegistry commands)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            commands.Register(747, c =>
            {
                var arity = (uint)c.Arguments.Count;
                if (!Present(c.Runtime)) return ScenarioCommandResult.Completed(arity);
                //Unknown seed inputs must fail before disturbing an existing
                //child; never substitute the live RTC or a default birthday.
                var seed = c.Runtime.UniqueRandomSeed ?? throw new NotSupportedException(
                    "Unique random initialization requires its script clock and player birthday.");
                c.Runtime.UniqueRandom.Initialize(unchecked((byte)Last(c)), seed());
                return ScenarioCommandResult.Completed(arity);
            }, replace: true);
            commands.Register(748, c => ScenarioCommandResult.Completed(!Present(c.Runtime) ? 0u :
                c.Runtime.UniqueRandom.Next(unchecked((byte)Last(c)))), replace: true);
            commands.Register(849, c =>
            {
                var arity = (uint)c.Arguments.Count;
                if (Present(c.Runtime)) c.Runtime.UniqueRandom.Clear();
                return ScenarioCommandResult.Completed(arity);
            }, replace: true);
        }

        private static uint Last(NativeCommandContext context) =>
            context.Arguments.Count == 0 ? 0u : context.RequireLastArgument();

        private static bool Present(ScenarioRuntime runtime)
        {
            if (bindings.TryGetValue(runtime, out var binding))
            {
                if (!ReferenceEquals(binding.State, runtime.GameState) ||
                    !ReferenceEquals(binding.Process, runtime.LoverScriptProcess) ||
                    !ReferenceEquals(binding.Stage, runtime.LoverDateStageContext) || binding.Stage?.IsDisposed == true)
                    throw new InvalidOperationException("Unique random belongs to a retired ScriptProcess.");
                binding.Inputs.Validate?.Invoke();
                return binding.Inputs.ProcessPresent;
            }
            if (runtime.LoverDateStageContext?.IsDisposed == true)
                throw new InvalidOperationException("Unique random belongs to a retired Date stage.");
            //A standalone ScenarioRuntime is itself an explicit Process owner.
            //ABI fixtures bind ProcessPresent=false for actual native absence.
            return true;
        }
    }
}
