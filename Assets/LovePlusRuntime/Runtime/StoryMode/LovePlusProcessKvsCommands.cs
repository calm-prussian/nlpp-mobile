using System;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    /// <summary>562/563 use the actual process table and its registration wait.</summary>
    public static class LovePlusProcessKvsCommands
    {
        public sealed class Inputs
        {
            public bool ProcessPresent = true;
            public bool KvsOwnerPresent = true;
            public Action Validate;
        }
        private sealed class Binding
        {
            public Inputs Input;
            public ScenarioGameState State;
            public LovePlusLoverScriptProcessState Process;
            public LovePlusLoverDateStageContext Stage;
        }
        private sealed class StandaloneOwner { public readonly LovePlusProcessKvs Kvs = new LovePlusProcessKvs(); }
        private static readonly ConditionalWeakTable<ScenarioRuntime, Binding> inputs = new ConditionalWeakTable<ScenarioRuntime, Binding>();
        private static readonly ConditionalWeakTable<ScenarioRuntime, StandaloneOwner> standalone = new ConditionalWeakTable<ScenarioRuntime, StandaloneOwner>();
        private static readonly ConditionalWeakTable<LovePlusProcessKvs, LovePlusProcessKvsWait> waits = new ConditionalWeakTable<LovePlusProcessKvs, LovePlusProcessKvsWait>();

        public static void Bind(ScenarioRuntime runtime, Inputs input)
        {
            if (runtime == null || input == null) throw new ArgumentNullException();
            inputs.Remove(runtime); inputs.Add(runtime, new Binding
            {
                Input = input, State = runtime.GameState, Process = runtime.LoverScriptProcess,
                Stage = runtime.LoverDateStageContext
            });
        }
        private static Inputs Input(ScenarioRuntime runtime)
        {
            if (runtime == null) throw new ArgumentNullException(nameof(runtime));
            if (runtime.LoverDateStageContext?.IsDisposed == true)
                throw new InvalidOperationException("Process KVS command belongs to a retired Date stage.");
            if (!inputs.TryGetValue(runtime, out var binding)) return null;
            if (!ReferenceEquals(runtime.GameState, binding.State) ||
                !ReferenceEquals(runtime.LoverScriptProcess, binding.Process) ||
                !ReferenceEquals(runtime.LoverDateStageContext, binding.Stage))
                throw new InvalidOperationException("Process KVS binding belongs to a retired or replaced script owner.");
            binding.Input.Validate?.Invoke();
            return binding.Input;
        }
        public static LovePlusProcessKvs ForProcess(ScenarioRuntime runtime)
        {
            var input = Input(runtime);
            if (input?.ProcessPresent == false || input?.KvsOwnerPresent == false) return null;
            var process = runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process;
            if (process != null && standalone.TryGetValue(runtime, out var former) && !former.Kvs.IsDisposed)
                throw new InvalidOperationException("Retire the standalone Process KVS before installing a different actual process owner.");
            return process != null ? process.Kvs : standalone.GetValue(runtime, _ => new StandaloneOwner()).Kvs;
        }
        public static LovePlusProcessKvsWait WaitForProcess(ScenarioRuntime runtime)
        {
            var kvs = ForProcess(runtime);
            return kvs == null ? null : waits.GetValue(kvs, value => new LovePlusProcessKvsWait(value));
        }
        public static void RetireProcess(LovePlusLoverScriptProcessState process)
        {
            if (process == null) return;
            process.AccessoryConversation.End();
            Retire(process.Kvs);
        }
        public static void RetireStandalone(ScenarioRuntime runtime)
        {
            if (runtime != null && standalone.TryGetValue(runtime, out var owner))
                Retire(owner.Kvs);
        }
        private static void Retire(LovePlusProcessKvs kvs)
        {
            if (kvs == null) return;
            if (waits.TryGetValue(kvs, out var wait)) { wait.Dispose(); waits.Remove(kvs); }
            kvs.Dispose();
        }
        public static ScenarioCommandResult ExecuteWait(NativeCommandContext command)
        {
            var wait = WaitForProcess(command.Runtime);
            return wait == null ? ScenarioCommandResult.Completed((uint)command.Arguments.Count) : wait.Execute(command);
        }
        public static ScenarioCommandResult ExecuteGet(NativeCommandContext command)
        {
            var input = Input(command.Runtime);
            if (input?.ProcessPresent == false || command.Arguments.Count != 1)
                return ScenarioCommandResult.Completed((uint)command.Arguments.Count);
            var kvs = ForProcess(command.Runtime);
            return ScenarioCommandResult.Completed(kvs?.Read(command.RequireLastArgument()) ?? 0);
        }
        public static void ConfigureDefault(NativeCommandRegistry commands)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            commands.Register(562, ExecuteWait, replace: true);
            commands.Register(563, ExecuteGet, replace: true);
        }
    }
}
