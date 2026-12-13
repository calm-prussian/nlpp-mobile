using System;

namespace LovePlus.Scenario
{
    /// <summary>Player+a4 bounded task points (3c3fb4), also native749.
    /// U16 flags837/839 belong to the shared byte bank, not this Player.</summary>
    public sealed class LovePlusPlayerEventCounterState
    {
        public const uint ValueKey = 0xA5000000u + 749u * 65537u;
        public const uint KnownKey = 0x4c570000;
        public const uint PreviousKey = KnownKey + 1;
        public const uint SharedKnownKey = KnownKey + 2;
        private readonly ScenarioGameState state;
        public LovePlusPlayerEventCounterState(ScenarioGameState state)
        { this.state = state ?? throw new ArgumentNullException(nameof(state)); }

        public void InitializeNewPlayer()
        {
            state.WriteNativeValue(ValueKey, 0);
            state.WriteNativeValue(PreviousKey, 0);
            state.WriteNativeValue(KnownKey, 1);
        }

        public void InitializeNewSharedFlags()
        {
            WriteWord(0x04000837, 0); WriteWord(0x04000839, 0);
            state.WriteNativeValue(SharedKnownKey, 1);
        }

        public bool TryRead(out int value)
        {
            value = 0;
            var known = state.ReadNativeValue(KnownKey);
            // Older builds already serialized this exact scalar via native749.
            if (known == 2 || !state.TryReadNativeValue(ValueKey, out var raw)) return false;
            if (raw > 100000000) throw new FormatException("Invalid Player task-point scalar.");
            value = (int)raw; return true;
        }

        private void Set(int value)
        {
            var available = TryRead(out _);
            state.WriteNativeValue(PreviousKey, state.ReadNativeValue(ValueKey));
            state.WriteNativeValue(ValueKey, (uint)Math.Max(0, Math.Min(100000000, value)));
            state.WriteNativeValue(KnownKey, available ? 1u : 2u);
        }

        //4a3d34 explicitly sets this scalar to zero each new replay attempt.
        public void ResetForRetrospect()
        {
            Set(0); state.WriteNativeValue(KnownKey, 1);
        }

        public ushort ReadWord(uint id) => (ushort)(state.ReadU8Flag(id) | state.ReadU8Flag(id + 1) << 8);
        private void WriteWord(uint id, ushort value)
        { state.WriteU8Flag(id, value); state.WriteU8Flag(id + 1, (uint)value >> 8); }

        public void RequireSharedFlags()
        {
            if (state.ReadNativeValue(SharedKnownKey) != 1)
                throw new NotSupportedException("Original shared task-point words are unavailable in this save.");
        }

        internal ushort ConsumeAllowancePoints()
        {
            RequireSharedFlags();
            const uint key = 0x04000837;
            var points = ReadWord(key);
            WriteWord(key, 0);
            return points;
        }

        //Unchanged3c3e48: signed bounded Player total, unsigned word caps.
        public void AddOriginal(int delta, bool ordinaryFriend, bool retrospect) =>
            AddOriginal(delta, ordinaryFriend, retrospect, state);

        public void AddOriginal(int delta, bool ordinaryFriend, bool retrospect, ScenarioGameState processU8)
        {
            var shared = processU8 == null ? null : new LovePlusPlayerEventCounterState(processU8);
            var writeShared = shared != null && (!ordinaryFriend || retrospect) && delta > 0;
            if (writeShared) shared.RequireSharedFlags();
            Set(unchecked((int)state.ReadNativeValue(ValueKey) + delta));
            if (!writeShared) return;
            shared.AddSharedWord(0x04000837, delta);
            if (retrospect)
                shared.AddSharedWord(0x04000839, delta);
        }

        private void AddSharedWord(uint id, int delta) =>
            WriteWord(id, (ushort)Math.Min(10000u, unchecked((uint)(ReadWord(id) + delta))));

        //4a33d8 ->3c3f1c after binding the normal Player. Transfer once, then
        //clear even an out-of-range pending word; preserve the shared837 total.
        public void ApplyPendingRetrospectPoints()
        {
            RequireSharedFlags();
            var pending = ReadWord(0x04000839);
            if (pending > 0 && pending <= 10000)
                Set(unchecked((int)state.ReadNativeValue(ValueKey) + pending));
            WriteWord(0x04000839, 0);
        }
    }
}
