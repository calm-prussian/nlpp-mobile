using System;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    /// <summary>native961 reads the actual ScriptProcess+1e4 cache. The
    /// background writer and admitted host tick, rather than the getter,
    /// update its independent transient owner.</summary>
    public static class LovePlusProcessPersonEyesCommands
    {
        public sealed class Inputs
        {
            public bool ProcessPresent = true;
            public bool TickEnabled;
            public byte Replay;
            //Some portable scene wrappers are recreated per script while
            //their native parent B5 Process survives. Supply that lifetime.
            public object ProcessOwner;
            public Func<DateTime> HardwareClock;
            public Func<long> MonotonicNanoseconds;
            public Func<DateTime?> ProcessClock;
            // Null retains the existing cosmetic value when a host admits a legacy save.
            public Func<short, DateTime, int?> ResolveBaseline;
            //Null is observed absence of the actual loaded Renewal data
            //owner, not absence of an unrelated FEE/SSB/effects resource.
            public Func<int?> ReadRenewalValue;
            public Action<uint> Publish;
            public Action Validate;
        }

        private sealed class Owner
        {
            public LovePlusProcessPersonEyes State;
            public Binding Active;
            public bool Retired;
        }

        private sealed class Binding
        {
            public Inputs Input;
            public ScenarioGameState GameState;
            public LovePlusLoverScriptProcessState Process;
            public LovePlusLoverDateStageContext Stage;
            public Owner Owner;
            public bool Retired;
        }

        private static readonly ConditionalWeakTable<object, Owner> owners =
            new ConditionalWeakTable<object, Owner>();
        private static readonly ConditionalWeakTable<ScenarioRuntime, Binding> bindings =
            new ConditionalWeakTable<ScenarioRuntime, Binding>();

        //The native B5 constructor can precede its first script. Capture
        //the two RTC observations/private seed at that actual parent boundary,
        //rather than after an arbitrary idle interval at the first query.
        public static void PrepareOwner(object key, Func<DateTime> hardwareClock, Func<long> monotonicNanoseconds)
        {
            if (key == null || hardwareClock == null || monotonicNanoseconds == null) throw new ArgumentNullException();
            var owner = owners.GetValue(key, _ => new Owner());
            if (owner.Retired) throw new InvalidOperationException("The actual person-eye Process owner has retired.");
            if (owner.State == null) owner.State = CreateState(owner, hardwareClock, monotonicNanoseconds);
        }

        private static LovePlusProcessPersonEyes CreateState(Owner owner, Func<DateTime> hardwareClock, Func<long> monotonicNanoseconds) =>
            new LovePlusProcessPersonEyes(hardwareClock, monotonicNanoseconds,
                (background, clock) => (owner.Active ?? throw new InvalidOperationException("Person eyes has no admitted script.")).Input.ResolveBaseline(background, clock),
                () => (owner.Active ?? throw new InvalidOperationException("Person eyes has no admitted script.")).Input.ReadRenewalValue());

        public static void Bind(ScenarioRuntime runtime, Inputs input)
        {
            if (runtime == null || input == null) throw new ArgumentNullException();
            input.Validate?.Invoke();
            var binding = new Binding
            {
                Input = input, GameState = runtime.GameState,
                Process = runtime.LoverScriptProcess, Stage = runtime.LoverDateStageContext
            };
            if (input.ProcessPresent)
            {
                if (input.HardwareClock == null || input.MonotonicNanoseconds == null ||
                    input.ProcessClock == null || input.ResolveBaseline == null || input.ReadRenewalValue == null)
                    throw new ArgumentException("Person eyes requires the actual Process clocks and environment.");
                object key = input.ProcessOwner ?? runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process;
                var owner = owners.GetValue(key ?? runtime, _ => new Owner());
                if (owner.Retired) throw new InvalidOperationException("The actual person-eye Process owner has retired.");
                binding.Owner = owner;
                owner.Active = binding;
                if (owner.State == null)
                    owner.State = CreateState(owner, () => owner.Active.Input.HardwareClock(),
                        () => owner.Active.Input.MonotonicNanoseconds());
            }
            if (bindings.TryGetValue(runtime, out var previous)) previous.Retired = true;
            bindings.Remove(runtime);
            bindings.Add(runtime, binding);
        }

        private static Binding Read(ScenarioRuntime runtime)
        {
            if (runtime == null) throw new ArgumentNullException(nameof(runtime));
            if (!bindings.TryGetValue(runtime, out var binding)) return null;
            if (binding.Retired || !ReferenceEquals(binding.GameState, runtime.GameState) ||
                !ReferenceEquals(binding.Process, runtime.LoverScriptProcess) ||
                !ReferenceEquals(binding.Stage, runtime.LoverDateStageContext) || binding.Stage?.IsDisposed == true ||
                binding.Owner != null && (binding.Owner.Retired || !ReferenceEquals(binding.Owner.Active, binding)))
                throw new InvalidOperationException("Person eyes belongs to a retired or replaced ScriptProcess.");
            binding.Input.Validate?.Invoke();
            return binding;
        }

        public static LovePlusProcessPersonEyes ForProcess(ScenarioRuntime runtime) => Read(runtime)?.Owner?.State;

        public static ScenarioCommandResult Execute(NativeCommandContext command)
        {
            if (!bindings.TryGetValue(command.Runtime, out _) &&
                (command.Runtime.LoverScriptProcess != null || command.Runtime.LoverDateStageContext?.Process != null))
                throw new NotSupportedException("The actual Process person-eye owner has not been bound.");
            return ScenarioCommandResult.Completed(ForProcess(command.Runtime)?.Value ?? 0u);
        }

        //3f4180 changes mode before attempting a root load. It neither
        //reallocates this owner nor consumes its private RNG.
        internal static void BeginRoot(ScenarioRuntime runtime)
        {
            var binding = Read(runtime);
            binding?.Owner?.State.SetMode(binding.Input.Replay == 0 ? 2u : 0u);
        }

        //3f46f8 state2, after successful token resolution, calls35c638.
        //Nested calls and Resume do not enter this root-loading boundary.
        internal static void ResolveRoot(ScenarioRuntime runtime)
        {
            var binding = Read(runtime);
            binding?.Owner?.State.ResetCore();
            Publish(binding);
        }

        public static void BackgroundChanged(ScenarioRuntime runtime, int background)
        {
            var binding = Read(runtime);
            if (binding?.Owner == null) return;
            var clock = binding.Input.ProcessClock() ??
                throw new NotSupportedException("Person eyes requires the current captured ScriptProcess clock.");
            binding.Owner.State.BindBackground(unchecked((short)background), clock);
            Publish(binding);
        }

        //The actual driver admits only a live Process update; Context+9d
        //supplies its independent+e9 permission. Polling961 never calls this.
        public static void Tick(ScenarioRuntime runtime)
        {
            if (runtime == null || runtime.Status != ScenarioRuntimeStatus.Running &&
                runtime.Status != ScenarioRuntimeStatus.Suspended) return;
            var binding = Read(runtime);
            if (binding?.Owner == null || !binding.Input.TickEnabled) return;
            binding.Owner.State.Tick();
            Publish(binding);
        }

        private static void Publish(Binding binding)
        {
            if (binding?.Owner != null) binding.Input.Publish?.Invoke(binding.Owner.State.Value);
        }

        public static void Retire(ScenarioRuntime runtime)
        {
            if (runtime != null && bindings.TryGetValue(runtime, out var binding)) binding.Retired = true;
        }

        public static void RetireOwner(object owner)
        {
            if (owner != null && owners.TryGetValue(owner, out var value)) value.Retired = true;
        }
    }
}
