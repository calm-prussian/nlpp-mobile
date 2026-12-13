using System;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    /// <summary>ScriptProcess+2b0/+2cf strings and+2ee/+2ef ready bits.
    /// Transient system-popup arguments; native1038 never opens a popup.</summary>
    public sealed class LovePlusProcessRichTextState
    {
        public string Amount { get; private set; } = string.Empty;
        public string Balance { get; private set; } = string.Empty;
        public bool AmountReady { get; private set; }
        public bool BalanceReady { get; private set; }

        public void Prepare(int amount, int balance)
        {
            //The original negative digit indices are outside TRB0100; don't
            //invent ASCII negatives or clamp them into a valid zero amount.
            var first = Format(amount); var second = Format(balance);
            Amount = first; Balance = second; AmountReady = BalanceReady = true;
        }
        public static string Format(int value)
        {
            if (value < 0) throw new NotSupportedException("Original rich text uses invalid TRB digit indices for a negative amount.");
            return value == 0 ? string.Empty : Math.Min(value, 999999).ToString(CultureInfo.InvariantCulture);
        }
        //3eedec: second is tested/consumed only inside the first-ready gate.
        //Null is an absent argument pointer, distinct from ready empty text.
        public void ConsumePending(out string amount, out string balance)
        {
            amount = balance = null;
            if (!AmountReady) return;
            amount = Amount; AmountReady = false;
            if (!BalanceReady) return;
            balance = Balance; BalanceReady = false;
        }
        //3f4180 clears ready bits but retains bytes;3f0e90 additionally clears
        //both31-byte buffers. Neither boundary reseeds or writes player data.
        public void ClearReady(bool clearBuffers = false)
        {
            AmountReady = BalanceReady = false;
            if (clearBuffers) Amount = Balance = string.Empty;
        }
    }

    public static class LovePlusProcessRichTextCommands
    {
        public sealed class Inputs
        {
            public bool? ProcessPresent, PlayerPresent, WalletPresent;
            public object ProcessOwner;
            public Func<int?> ReadWallet;
            public Action Validate;
        }
        private sealed class Owner { public readonly LovePlusProcessRichTextState State = new(); public Binding Active; public bool Retired; }
        private sealed class Binding
        {
            public Inputs Input;
            public ScenarioGameState Game;
            public LovePlusLoverScriptProcessState Process;
            public LovePlusLoverDateStageContext Stage;
            public Owner Owner;
            public bool Retired;
        }
        private static readonly ConditionalWeakTable<object, Owner> owners = new();
        private static readonly ConditionalWeakTable<ScenarioRuntime, Binding> bindings = new();

        public static void Bind(ScenarioRuntime runtime, Inputs input)
        {
            if (runtime == null || input == null) throw new ArgumentNullException();
            input.Validate?.Invoke();
            var binding = new Binding { Input = input, Game = runtime.GameState,
                Process = runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process, Stage = runtime.LoverDateStageContext };
            if (input.ProcessPresent == true)
            {
                object key = input.ProcessOwner ?? (object)binding.Process ?? runtime;
                binding.Owner = owners.GetValue(key, _ => new Owner());
                if (binding.Owner.Retired) throw new InvalidOperationException("The rich text Process owner has retired.");
                binding.Owner.Active = binding;
            }
            if (bindings.TryGetValue(runtime, out var old)) old.Retired = true;
            bindings.Remove(runtime); bindings.Add(runtime, binding);
        }
        private static Binding Read(ScenarioRuntime runtime)
        {
            if (!bindings.TryGetValue(runtime, out var binding)) return null;
            if (binding.Retired || !ReferenceEquals(binding.Game, runtime.GameState) ||
                !ReferenceEquals(binding.Process, runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process) ||
                !ReferenceEquals(binding.Stage, runtime.LoverDateStageContext) || binding.Stage?.IsDisposed == true ||
                binding.Process?.Kvs.IsDisposed == true || binding.Owner != null &&
                (binding.Owner.Retired || !ReferenceEquals(binding.Owner.Active, binding)))
                throw new InvalidOperationException("Rich text belongs to a retired or replaced script Process.");
            binding.Input.Validate?.Invoke(); return binding;
        }
        public static LovePlusProcessRichTextState ForProcess(ScenarioRuntime runtime)
        {
            var binding = Read(runtime);
            if (binding == null) return null;
            Known(binding.Input.ProcessPresent, "Process presence");
            return binding.Owner?.State;
        }
        public static ScenarioCommandResult Execute(NativeCommandContext command)
        {
            var count = (uint)command.Arguments.Count;
            if (count == 0) return ScenarioCommandResult.Completed(count);
            var binding = Read(command.Runtime);
            if (binding == null)
            {
                if (command.Runtime.LoverScriptProcess == null && command.Runtime.LoverDateStageContext?.Process == null &&
                    !command.Runtime.ScriptInputClock.HasValue) return ScenarioCommandResult.Completed(count);
                throw new NotSupportedException("Rich text has no observed Process/Player inputs.");
            }
            if (!Known(binding.Input.ProcessPresent, "Process presence")) return ScenarioCommandResult.Completed(count);
            var wallet = 0;
            if (Known(binding.Input.PlayerPresent, "Player presence"))
            {
                if (!Known(binding.Input.WalletPresent, "wallet presence"))
                    throw new NotSupportedException("Original rich text dereferences the absent Player wallet.");
                wallet = binding.Input.ReadWallet?.Invoke() ?? throw new NotSupportedException("Rich text wallet value is unknown.");
            }
            binding.Owner.State.Prepare(unchecked((int)command.RequireLastArgument()), wallet);
            return ScenarioCommandResult.Completed(count);
        }
        public static void ClearReady(ScenarioRuntime runtime, bool clearBuffers = false) => ForProcess(runtime)?.ClearReady(clearBuffers);
        //Root bookkeeping must not turn an unrelated command into a host
        //exception before Run can publish its normal Faulted status. A stale
        //binding is left untouched; command dispatch still enforces Read's
        //full lifetime and external-owner guard inside the VM.
        public static void BeginAdmittedRoot(ScenarioRuntime runtime)
        {
            if (!bindings.TryGetValue(runtime, out var binding) || binding.Retired ||
                !ReferenceEquals(binding.Game, runtime.GameState) ||
                !ReferenceEquals(binding.Process, runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process) ||
                !ReferenceEquals(binding.Stage, runtime.LoverDateStageContext) || binding.Stage?.IsDisposed == true ||
                binding.Process?.Kvs.IsDisposed == true || binding.Owner == null || binding.Owner.Retired ||
                !ReferenceEquals(binding.Owner.Active, binding)) return;
            binding.Owner.State.ClearReady();
        }
        public static void ConsumePending(ScenarioRuntime runtime, out string amount, out string balance)
        {
            var owner = ForProcess(runtime);
            if (owner == null) { amount = balance = null; return; }
            owner.ConsumePending(out amount, out balance);
        }
        public static void Retire(ScenarioRuntime runtime)
        {
            //Cleanup may be delivered after the UI/driver has switched VMs.
            //Do not validate a retired callback, or erase a newer binding's
            //shared Process buffers when an older VM finally retires.
            if (runtime != null && bindings.TryGetValue(runtime, out var binding))
            {
                if (binding.Owner != null && ReferenceEquals(binding.Owner.Active, binding))
                    binding.Owner.State.ClearReady(clearBuffers: true);
                binding.Retired = true;
            }
        }
        public static void RetireOwner(object owner)
        {
            if (owner != null && owners.TryGetValue(owner, out var value))
            { value.State.ClearReady(clearBuffers: true); value.Retired = true; }
        }
        private static bool Known(bool? value, string field) => value ?? throw new NotSupportedException("Rich text has no observed " + field + ".");
    }
}
