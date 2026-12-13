using System;

namespace LovePlus.Scenario
{
    /// <summary>487124 category9: fifteen12-byte study-start clocks.
    /// Independent of Conversation's question history and last-Quiz clock.</summary>
    public sealed class LovePlusLoverQuizHistory
    {
        public const int Capacity = 15;
        public const uint KnownMaskKey = 0x4c580000;
        private readonly ScenarioGameState state;

        public LovePlusLoverQuizHistory(ScenarioGameState state)
        { this.state = state ?? throw new ArgumentNullException(nameof(state)); }

        public uint KnownMask
        {
            get
            {
                uint mask = 0;
                for (var i = 0; i < Capacity; i++) if (TryRead(i, out _)) mask |= 1u << i;
                return mask;
            }
        }
        public bool IsFullyKnown => KnownMask == 0x7fff;

        public void InitializeNewSave()
        {
            for (uint word = 0; word <= Capacity * 3; word++)
                if (state.TryReadNativeValue(KnownMaskKey + word, out _))
                    throw new InvalidOperationException("Quiz start history or partial records already exist.");
            for (var i = 0; i < Capacity; i++) Write(i, default);
            state.WriteNativeValue(KnownMaskKey, 0x7fff);
        }

        public bool TryRead(int index, out LovePlusLoverDateStageRules.Clock clock)
        {
            if (index < 0 || index >= Capacity) throw new ArgumentOutOfRangeException(nameof(index));
            clock = default;
            if ((state.ReadNativeValue(KnownMaskKey) & 1u << index) == 0) return false;
            var key = Key(index);
            if (!state.TryReadNativeValue(key, out var year) || !state.TryReadNativeValue(key + 1, out var middle) ||
                !state.TryReadNativeValue(key + 2, out var tail)) return false;
            clock = new LovePlusLoverDateStageRules.Clock
            {
                year = year, month = (byte)middle, day = (byte)(middle >> 8), weekday = (byte)(middle >> 16),
                hour = (byte)(middle >> 24), minute = (byte)tail, second = (byte)(tail >> 8),
                millisecond = (ushort)(tail >> 16)
            };
            return true;
        }

        public void Append(DateTime clock) => Append(LovePlusLoverDateStageRules.Clock.FromDateTime(clock));
        public void Append(LovePlusLoverDateStageRules.Clock clock)
        {
            var mask = KnownMask;
            for (var i = Capacity - 1; i > 0; i--)
                for (uint word = 0; word < 3; word++)
                    state.CopyNativeValue(Key(i - 1) + word, Key(i) + word);
            Write(0, clock);
            state.WriteNativeValue(KnownMaskKey, ((mask << 1) | 1) & 0x7fff);
        }

        private static uint Key(int index) => KnownMaskKey + 1 + (uint)(index * 3);

        internal void RestoreImported(LovePlusLoverDateStageRules.Clock[] clocks)
        {
            if (clocks == null || clocks.Length < Capacity) return;
            for (var i = 0; i < Capacity; i++)
            {
                var key = Key(i);
                var c = clocks[i];
                state.WriteNativeValue(key, c.year);
                state.WriteNativeValue(key + 1, (uint)c.month | ((uint)c.day << 8) | ((uint)c.weekday << 16) | ((uint)c.hour << 24));
                state.WriteNativeValue(key + 2, (uint)c.minute | ((uint)c.second << 8) | ((uint)c.millisecond << 16));
            }
            state.WriteNativeValue(KnownMaskKey, 0x7fff);
        }
        private void Write(int index, LovePlusLoverDateStageRules.Clock clock)
        {
            var key = Key(index);
            state.WriteNativeValue(key, clock.year);
            state.WriteNativeValue(key + 1, (uint)clock.month | (uint)clock.day << 8 |
                (uint)clock.weekday << 16 | (uint)clock.hour << 24);
            state.WriteNativeValue(key + 2, (uint)clock.minute | (uint)clock.second << 8 | (uint)clock.millisecond << 16);
        }
    }
}
