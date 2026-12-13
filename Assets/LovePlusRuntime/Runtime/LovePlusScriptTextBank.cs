using System;

namespace LovePlus.Scenario
{
    /// <summary>Observed display values for the original 8bfacc owner's 44 slots.
    /// This is transient Unicode presentation state, not a saved bank or a
    /// reconstruction of the native token/value byte buffers.</summary>
    public sealed class LovePlusScriptTextBank : IDisposable
    {
        public const int SlotCount = 44;
        private readonly string[] values = new string[SlotCount];
        private readonly bool[] observed = new bool[SlotCount];
        internal event Action<int> Changed;
        internal event Action Retired;
        public bool IsRetired { get; private set; }

        public bool TryRead(int slot, out string value)
        {
            RequireSlot(slot);
            value = values[slot];
            return observed[slot] && value != null;
        }

        internal bool TryReadObservation(int slot, out string value)
        {
            RequireSlot(slot);
            value = values[slot];
            return observed[slot];
        }

        public void Write(int slot, string value)
        {
            RequireSlot(slot);
            values[slot] = value ?? string.Empty;
            observed[slot] = true;
            Changed?.Invoke(slot);
        }

        //An unknown historical input must mask older/profile fallbacks. It is
        //not an original write of an empty string.
        public void SetUnavailable(int slot)
        {
            RequireSlot(slot);
            values[slot] = null;
            observed[slot] = true;
            Changed?.Invoke(slot);
        }

        private void RequireSlot(int slot)
        {
            if (IsRetired) throw new ObjectDisposedException(nameof(LovePlusScriptTextBank));
            if (slot < 0 || slot >= SlotCount) throw new ArgumentOutOfRangeException(nameof(slot));
        }

        public void Dispose()
        {
            if (IsRetired) return;
            IsRetired = true;
            Array.Clear(values, 0, values.Length);
            Array.Clear(observed, 0, observed.Length);
            Retired?.Invoke();
            Changed = null;
            Retired = null;
        }
    }
}
