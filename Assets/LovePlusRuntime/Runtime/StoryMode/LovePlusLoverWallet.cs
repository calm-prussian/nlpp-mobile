using System;

namespace LovePlus.Scenario
{
    // Native master +a0 owner, 35969c. This is independent of quest points.
    // An absent legacy wallet remains unknown; initialize with a new profile.
    [Serializable]
    public sealed class LovePlusLoverWallet
    {
        public int balance = 50;
        public int previousBalance = 50;
        public int maximumBalance;
        public int earned;
        public byte? work_count_2c;
        public byte? work_previous_2d;
        public static LovePlusLoverWallet CreateNew() => new LovePlusLoverWallet { work_count_2c = 0, work_previous_2d = 0 };

        public void RecordSkipWork(byte category) => RecordWork(category, false);

        //359524 uses +1 for action settlement and +5 for4d0a9c's old-day
        //clock catch-up. This counts work; only35931c pays the allowance.
        public void RecordWork(byte category, bool clockCatchUp)
        {
            if (category < 12 || category > 17) return;
            if (!work_count_2c.HasValue) throw new NotSupportedException("Original work counter is unavailable.");
            work_previous_2d = work_count_2c;
            work_count_2c = (byte)Math.Min(200, (int)unchecked((byte)(work_count_2c.Value + (clockCatchUp ? 5 : 1))));
        }
        public LovePlusLoverWallet Copy() => (LovePlusLoverWallet)MemberwiseClone();

        public int ReceiveMonthlyAllowance(LovePlusPlayerEventCounterState counters)
        {
            var work = work_count_2c ?? throw new NotSupportedException("Original work counter is unavailable.");
            // 35931c consumes the shared word before updating the bounded
            // balance, then copies the work byte and resets it to its lower bound.
            var amount = 50 + Math.Min(75, (int)work) + 5 * (counters?.ConsumeAllowancePoints() ?? 0);
            Add(amount);
            work_previous_2d = work;
            work_count_2c = 0;
            return amount;
        }
        internal static ScenarioCommandResult ExecuteAllowance(NativeCommandContext context)
        {
            var argc = (uint)context.Arguments.Count;
            if (LovePlusScriptProcessCommands.GetProcess(context.Runtime)?.Replay != 0 ||
                !LovePlusRelationshipParameterCommands.TryGetBoundInputs(context.Runtime, out var owner) ||
                !owner.ProcessPresent || !owner.PlayerPresent)
                return ScenarioCommandResult.Completed(argc);
            owner.Validate?.Invoke();
            return ExecuteAllowance(context, owner.Lover?.Wallet ??
                throw new NotSupportedException("The actual Player wallet is unavailable."));
        }

        public static ScenarioCommandResult ExecuteAllowance(NativeCommandContext context, LovePlusLoverWallet wallet)
        {
            var argc = (uint)context.Arguments.Count;
            if (LovePlusScriptProcessCommands.GetProcess(context.Runtime)?.Replay != 0 || wallet == null)
                return ScenarioCommandResult.Completed(argc);
            var wordState = context.GameState;
            if (LovePlusSharedFlagCommands.TryGetBoundInputs(context.Runtime, out var flags))
            {
                flags.Validate?.Invoke();
                if (!flags.ProcessPresent) return ScenarioCommandResult.Completed(argc);
                wordState = flags.U8OwnerPresent switch
                {
                    false => null,
                    true => flags.U8State ?? throw new NotSupportedException("The allowance Word bank is unavailable."),
                    null => throw new NotSupportedException("The actual allowance Word bank has not been observed.")
                };
            }
            return ScenarioCommandResult.Completed((uint)wallet.ReceiveMonthlyAllowance(
                wordState == null ? null : new LovePlusPlayerEventCounterState(wordState)));
        }

        public void Validate()
        {
            if (balance < 0 || balance > 100000000 || previousBalance < 0 || previousBalance > 100000000 ||
                maximumBalance < 0 || maximumBalance > 100000000)
                throw new FormatException("Invalid native wallet state.");
        }
        public void Add(int amount)
        {
            previousBalance = balance;
            balance = Math.Max(0, Math.Min(100000000, unchecked(balance + amount)));
            maximumBalance = Math.Max(maximumBalance, balance);
            if (amount > 0) earned = unchecked(earned + amount);
        }
        public bool TrySpend(int amount)
        {
            if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
            if (amount > balance) return false;
            Add(-amount);
            return true;
        }
    }
}
