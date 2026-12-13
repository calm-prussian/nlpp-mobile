using System;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    /// <summary>Actual ScriptProcess+174/+178 naming children. The public
    /// session wrappers are not native children until their IsCreated is true.
    /// Eligibility, data ownership and persistent writes stay in those cores.</summary>
    public static class LovePlusCallingNameCommands
    {
        public sealed class Inputs
        {
            public bool? ProcessPresent;
            public object ProcessOwner;
            //Date can lend its existing wrappers. Other hosts supply factories
            //capturing their actual Player/Relationship/Profile/Bit/U8/global
            //Map and current44-slot text scope. A null factory is unknown;
            //a factory returning null is observed unavailable allocation.
            public LovePlusLoverHerNameSession HerSession;
            public LovePlusLoverPlayerNameSession PlayerSession;
            public Func<LovePlusLoverHerNameSession> CreateHer;
            public Func<LovePlusLoverPlayerNameSession> CreatePlayer;
            public Func<LovePlusLoverHerNameSession, ScenarioCommandResult> ShowHer;
            public Func<LovePlusLoverPlayerNameSession, ScenarioCommandResult> ShowPlayer;
            //960 refreshes parent text even if+174 is absent. This callback
            //must not allocate a native naming child merely to refresh names.
            public Action RefreshHerNames;
            //Cleanup must be safe after host retirement. The native argument
            //identifies which naming view may be closed (959 or973).
            public Action<uint> CloseSelection;
            //205 reads only the cached actual CafeToken; null means unknown.
            public Func<ulong?> ReadCafeToken;
            public Action Validate;
        }

        private sealed class Owner
        {
            public LovePlusLoverHerNameSession Her;
            public LovePlusLoverPlayerNameSession Player;
            public uint OpenSelection;
            public Binding Active;
            public bool Retired;
        }
        private sealed class Binding
        {
            public ScenarioRuntime Runtime;
            public Inputs Input;
            public ScenarioGameState Game;
            public LovePlusLoverScriptProcessState Process;
            public LovePlusLoverDateStageContext Stage;
            public Owner Owner;
            public bool Retired;
        }

        private static readonly ConditionalWeakTable<object, Owner> owners = new();
        private static readonly ConditionalWeakTable<ScenarioRuntime, Binding> bindings = new();
        private static readonly uint[] ids = { 205, 331, 332, 333, 334, 335, 336, 337, 928, 959, 960, 973, 974 };

        public static void ConfigureDefault(NativeCommandRegistry commands)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            foreach (var native in ids) commands.Register(native, Execute, replace: true);
        }

        public static void Bind(ScenarioRuntime runtime, Inputs input)
        {
            if (runtime == null || input == null) throw new ArgumentNullException();
            input.Validate?.Invoke();
            var binding = new Binding
            {
                Runtime = runtime, Input = input, Game = runtime.GameState,
                Process = runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process,
                Stage = runtime.LoverDateStageContext
            };
            if (input.ProcessPresent == true)
            {
                object key = input.ProcessOwner ?? (object)binding.Process ?? runtime;
                var owner = owners.GetValue(key, _ => new Owner());
                if (owner.Retired) throw new InvalidOperationException("The actual calling-name Process has retired.");
                if (owner.Active != null && !ReferenceEquals(owner.Active.Runtime, runtime) &&
                    (owner.Her?.IsCreated == true || owner.Player?.IsCreated == true || owner.OpenSelection != 0))
                    throw new InvalidOperationException("Complete or retire the live naming root before binding another VM.");
                if (input.HerSession != null)
                {
                    if (owner.Her?.IsCreated == true && !ReferenceEquals(owner.Her, input.HerSession))
                        throw new InvalidOperationException("A live HerName child cannot be replaced by another wrapper.");
                    owner.Her = input.HerSession;
                }
                if (input.PlayerSession != null)
                {
                    if (owner.Player?.IsCreated == true && !ReferenceEquals(owner.Player, input.PlayerSession))
                        throw new InvalidOperationException("A live PlayerName child cannot be replaced by another wrapper.");
                    owner.Player = input.PlayerSession;
                }
                owner.Active = binding;
                binding.Owner = owner;
            }
            if (bindings.TryGetValue(runtime, out var previous)) previous.Retired = true;
            bindings.Remove(runtime); bindings.Add(runtime, binding);
        }

        //Registration can inspect presence before the full host is sealed.
        //Dispatch through a retired binding must still fail, never fall back
        //to an old unguarded component handler.
        public static bool IsBound(ScenarioRuntime runtime) => runtime != null && bindings.TryGetValue(runtime, out _);

        public static bool TryExecuteBound(NativeCommandContext context, out ScenarioCommandResult result)
        {
            if (context == null) throw new ArgumentNullException(nameof(context));
            if (!IsBound(context.Runtime)) { result = default; return false; }
            result = Execute(context); return true;
        }

        private static bool IsCurrent(ScenarioRuntime runtime, Binding binding) =>
            !binding.Retired && ReferenceEquals(binding.Game, runtime.GameState) &&
            ReferenceEquals(binding.Process, runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process) &&
            ReferenceEquals(binding.Stage, runtime.LoverDateStageContext) && binding.Stage?.IsDisposed != true &&
            binding.Process?.Kvs.IsDisposed != true &&
            (binding.Owner == null || !binding.Owner.Retired && ReferenceEquals(binding.Owner.Active, binding));

        private static Binding Read(ScenarioRuntime runtime)
        {
            if (!bindings.TryGetValue(runtime, out var binding)) return null;
            if (!IsCurrent(runtime, binding))
                throw new InvalidOperationException("Calling-name commands belong to a retired or replaced Process.");
            binding.Input.Validate?.Invoke();
            return binding;
        }

        public static LovePlusLoverHerNameSession HerForProcess(ScenarioRuntime runtime) => Read(runtime)?.Owner?.Her;
        public static LovePlusLoverPlayerNameSession PlayerForProcess(ScenarioRuntime runtime) => Read(runtime)?.Owner?.Player;

        private static bool StandaloneAbsent(ScenarioRuntime runtime) =>
            runtime.LoverScriptProcess == null && runtime.LoverDateStageContext == null &&
            !runtime.ScriptInputClock.HasValue && !runtime.ScriptClockHour.HasValue;

        public static ScenarioCommandResult Execute(NativeCommandContext context)
        {
            if (context == null) throw new ArgumentNullException(nameof(context));
            var native = unchecked((uint)context.Operation.function_id);
            var argc = unchecked((uint)context.Arguments.Count);
            if (Array.BinarySearch(ids, native) < 0) throw new ArgumentOutOfRangeException(nameof(context));
            //These arity checks precede the original Process dereference.
            if (native == 331 && argc == 0 || native == 334 && argc < 2)
                return ScenarioCommandResult.Completed(argc);
            var binding = Read(context.Runtime);
            if (binding == null)
            {
                if (!StandaloneAbsent(context.Runtime))
                    throw Unknown("actual ScriptProcess inputs");
                return Absent(native, argc);
            }
            if (!(binding.Input.ProcessPresent ?? throw Unknown("Process presence"))) return Absent(native, argc);
            var owner = binding.Owner ?? throw Unknown("actual Process lifetime");
            var input = binding.Input;
            if (native == 205)
            {
                var token = input.ReadCafeToken?.Invoke() ?? throw Unknown("cached CafeToken");
                return ScenarioCommandResult.Completed(LovePlusLoverCallingTalkResolver.IsNameChange(token) ? 1u : 0u);
            }
            if (native == 331)
            {
                if (owner.Her == null) owner.Her = input.HerSession ?? (input.CreateHer ?? throw Unknown("HerName allocation service"))();
                return owner.Her == null ? ScenarioCommandResult.Completed(argc) : owner.Her.ExecuteCore(context, ShowHer);
            }
            if (native == 334)
            {
                if (owner.Player == null) owner.Player = input.PlayerSession ?? (input.CreatePlayer ?? throw Unknown("PlayerName allocation service"))();
                return owner.Player == null ? ScenarioCommandResult.Completed(argc) : owner.Player.ExecuteCore(context, ShowPlayer);
            }
            if (native == 959) return NormalizeWait(ShowHer(owner.Her?.IsCreated == true ? owner.Her : null), argc);
            if (native == 973) return NormalizeWait(ShowPlayer(owner.Player?.IsCreated == true ? owner.Player : null), argc);
            if (native == 928)
            {
                owner.Her?.Destroy(); owner.Her = null; Close(owner, input, 959);
                return ScenarioCommandResult.Completed(argc);
            }
            if (native == 974)
            {
                owner.Player?.Destroy(); owner.Player = null; Close(owner, input, 973);
                return ScenarioCommandResult.Completed(argc);
            }
            if (native == 960)
            {
                var shim = owner.Her ?? input.HerSession;
                if (shim != null) return shim.ExecuteCore(context, ShowHer);
                (input.RefreshHerNames ?? throw Unknown("parent calling-name text refresh"))();
                return ScenarioCommandResult.Completed(argc);
            }
            if (native == 332 || native == 333)
                return owner.Her?.IsCreated == true ? owner.Her.ExecuteCore(context, ShowHer) : Absent(native, argc);
            return owner.Player?.IsCreated == true ? owner.Player.ExecuteCore(context, ShowPlayer) : Absent(native, argc);

            ScenarioCommandResult ShowHer(LovePlusLoverHerNameSession session)
            {
                owner.OpenSelection = 959;
                return (input.ShowHer ?? throw Unknown("actual HerName SelectWindow consumer"))(session);
            }
            ScenarioCommandResult ShowPlayer(LovePlusLoverPlayerNameSession session)
            {
                owner.OpenSelection = 973;
                return (input.ShowPlayer ?? throw Unknown("actual PlayerName SelectWindow consumer"))(session);
            }
        }

        private static ScenarioCommandResult Absent(uint native, uint argc) =>
            native == 333 ? ScenarioCommandResult.Completed(1) :
            native == 205 || native == 336 ? ScenarioCommandResult.Completed(0) :
            native == 959 || native == 973 ? ScenarioCommandResult.CompletedNativeWait(argc) :
            ScenarioCommandResult.Completed(argc);

        private static ScenarioCommandResult NormalizeWait(ScenarioCommandResult result, uint argc)
        {
            if (!result.IsSuspended) return ScenarioCommandResult.CompletedNativeWait(argc);
            if (result.Ticket.Kind != ScenarioTicketKind.Choice ||
                result.Ticket.ResumeValueBinding != ScenarioResumeValueBinding.ArgumentSlot0)
                throw new InvalidOperationException("Original naming selection publishes argument0 without replacing the native argc result.");
            return ScenarioCommandResult.Suspended(result.Ticket, argc, preserveNativeReturnValue: true);
        }

        private static void Close(Owner owner, Inputs input, uint native)
        {
            if (owner.OpenSelection != native) return;
            owner.OpenSelection = 0;
            input.CloseSelection?.Invoke(native);
        }

        //This shared root hook never validates retired fields outside Run.
        //3f4180 leaves the two children intact; only success/abort cleanup or
        //the explicit928/974 deletes them, never nested calls or async resume.
        public static void BeginAdmittedRoot(ScenarioRuntime runtime)
        {
            if (runtime == null) throw new ArgumentNullException(nameof(runtime));
            if (!bindings.TryGetValue(runtime, out var binding) || !IsCurrent(runtime, binding)) return;
        }

        public static void EndRoot(ScenarioRuntime runtime)
        {
            if (runtime == null || !bindings.TryGetValue(runtime, out var binding) ||
                binding.Retired || binding.Owner == null || binding.Owner.Retired ||
                !ReferenceEquals(binding.Owner.Active, binding)) return;
            ClearChildren(binding);
        }

        private static void ClearChildren(Binding binding)
        {
            binding.Owner.Her?.Destroy(); binding.Owner.Player?.Destroy();
            //A factory closes over one root's real text/transaction inputs.
            //A later root may share the native Process but has a new scope.
            //Keep no dead wrapper that could write through the former scope.
            binding.Owner.Her = null; binding.Owner.Player = null;
            var open = binding.Owner.OpenSelection;
            binding.Owner.OpenSelection = 0;
            if (open != 0) binding.Input.CloseSelection?.Invoke(open);
        }

        public static void Retire(ScenarioRuntime runtime)
        {
            if (runtime == null || !bindings.TryGetValue(runtime, out var binding)) return;
            if (!binding.Retired && binding.Owner != null && !binding.Owner.Retired &&
                ReferenceEquals(binding.Owner.Active, binding)) ClearChildren(binding);
            binding.Retired = true;
        }

        public static void RetireOwner(object processOwner)
        {
            if (processOwner == null || !owners.TryGetValue(processOwner, out var owner)) return;
            if (!owner.Retired && owner.Active != null) ClearChildren(owner.Active);
            owner.Retired = true;
        }

        private static NotSupportedException Unknown(string value) => new("Calling-name commands have no observed " + value + ".");
    }
}
