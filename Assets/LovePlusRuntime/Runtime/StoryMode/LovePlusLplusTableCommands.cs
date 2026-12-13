using System;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;

namespace LovePlus.Scenario
{
    /// <summary>1f6bfc/1f6d1c table task, separate from its caller's Process.</summary>
    public sealed class LovePlusLplusTableTask : IDisposable
    {
        private readonly Func<uint, Task> load;
        private readonly Action clear;
        private readonly Action<bool> sceneGate;
        private bool disposed;
        public Task Loading { get; private set; }
        public uint Resource { get; private set; }
        public bool RetirementRequested { get; private set; }

        public LovePlusLplusTableTask(Func<uint, Task> load, Action clear, Action<bool> sceneGate = null)
        {
            this.load = load ?? throw new ArgumentNullException(nameof(load));
            this.clear = clear ?? throw new ArgumentNullException(nameof(clear));
            this.sceneGate = sceneGate;
        }

        public void Replace(uint selector)
            => ReplaceResource(LovePlusLplusSceneObjects.ScriptResource(selector), true);

        //1f6b3c differs from script485: invalid activity leaves+278=0.
        public void ReplaceActivity(sbyte activity)
            => ReplaceResource(LovePlusLplusSceneObjects.Resource(unchecked((uint)activity)), false);

        private void ReplaceResource(uint resource, bool enableWithoutModel)
        {
            RequireAlive();
            sceneGate?.Invoke(false);
            clear(); Loading = null;
            Resource = resource;
            Loading = Resource == 0 ? null : load(Resource) ?? throw new InvalidOperationException("Table loader returned no task.");
            if (enableWithoutModel || Resource != 0) sceneGate?.Invoke(true);
        }
        public void Release()
        {
            RequireAlive(); sceneGate?.Invoke(false);
            clear(); Loading = null; Resource = 0;
        }
        public bool IsBusy
        {
            get
            {
                RequireAlive();
                if (Loading == null) return false;
                if (Loading.IsCompleted) { Loading.GetAwaiter().GetResult(); return false; }
                return true;
            }
        }
        //116030 schedules retirement; it does not destruct inside native486.
        public void RequestRetirement() { RequireAlive(); RetirementRequested = true; }
        private void RequireAlive() { if (disposed) throw new ObjectDisposedException(nameof(LovePlusLplusTableTask)); }
        public void Dispose() { if (disposed) return; Release(); disposed = true; }
    }

    public sealed class LovePlusLplusStandaloneTable : IDisposable
    {
        private readonly Func<LovePlusLplusTableTask> create;
        private bool disposed;
        public LovePlusLplusTableTask Current { get; private set; }
        public LovePlusLplusStandaloneTable(Func<LovePlusLplusTableTask> create) =>
            this.create = create ?? throw new ArgumentNullException(nameof(create));
        public LovePlusLplusTableTask GetOrCreate()
        {
            if (disposed) throw new ObjectDisposedException(nameof(LovePlusLplusStandaloneTable));
            return Current ??= create() ?? throw new NotSupportedException("Original standalone table allocation failed.");
        }
        public void Tick()
        {
            if (Current?.RetirementRequested != true) return;
            Current.Dispose(); Current = null;
        }
        public void Dispose() { if (disposed) return; disposed = true; Current?.Dispose(); Current = null; }
    }

    public static class LovePlusLplusTableCommands
    {
        public sealed class Inputs
        {
            public bool LplusPresent;
            public LovePlusLplusTableTask Lplus;
            public LovePlusLplusStandaloneTable Standalone;
            public Action Validate;
        }
        private sealed class Binding
        {
            public Inputs Input;
            public ScenarioGameState State;
            public LovePlusLoverScriptProcessState Process;
            public LovePlusLoverDateStageContext Stage;
        }
        private static readonly ConditionalWeakTable<ScenarioRuntime, Binding> bindings = new();
        public static void Bind(ScenarioRuntime runtime, Inputs input)
        {
            if (runtime == null || input == null) throw new ArgumentNullException();
            bindings.Remove(runtime);
            bindings.Add(runtime, new Binding { Input = input, State = runtime.GameState,
                Process = runtime.LoverScriptProcess, Stage = runtime.LoverDateStageContext });
        }
        private static Inputs Read(ScenarioRuntime runtime)
        {
            if (!bindings.TryGetValue(runtime, out var bound))
                throw new NotSupportedException("The actual global L+ or standalone table owner has not been observed.");
            if (!ReferenceEquals(bound.State, runtime.GameState) || !ReferenceEquals(bound.Process, runtime.LoverScriptProcess) ||
                !ReferenceEquals(bound.Stage, runtime.LoverDateStageContext) || bound.Stage?.IsDisposed == true)
                throw new InvalidOperationException("Table command belongs to a replaced script owner.");
            bound.Input.Validate?.Invoke(); return bound.Input;
        }
        public static bool IsBusy(ScenarioRuntime runtime)
        {
            var input = Read(runtime);
            return (input.LplusPresent ? input.Lplus : input.Standalone?.Current)?.IsBusy == true;
        }
        public static ScenarioCommandResult Execute(NativeCommandContext command)
        {
            var input = Read(command.Runtime);
            if (command.Operation.function_id == 485)
            {
                var owner = input.LplusPresent ? input.Lplus : input.Standalone?.GetOrCreate();
                (owner ?? throw new NotSupportedException("The actual table task is unavailable."))
                    .Replace(command.Arguments.Count == 0 ? 0u : command.RequireLastArgument());
            }
            else if (command.Operation.function_id == 486)
            {
                if (input.LplusPresent)
                    (input.Lplus ?? throw new NotSupportedException("The actual L+ table task is unavailable.")).Release();
                else input.Standalone?.Current?.RequestRetirement();
            }
            else throw new ArgumentOutOfRangeException(nameof(command));
            return ScenarioCommandResult.Completed((uint)command.Arguments.Count);
        }
        public static void ConfigureDefault(NativeCommandRegistry commands)
        {
            foreach (var id in new uint[] { 485, 486 }) commands.Register(id, Execute, replace: true);
        }
    }
}
