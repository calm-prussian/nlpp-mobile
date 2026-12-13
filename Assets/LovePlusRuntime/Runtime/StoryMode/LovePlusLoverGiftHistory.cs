using System;

namespace LovePlus.Scenario
{
    /// <summary>Original487124 category5 FIFO:15 raw12-byte clocks. Separate
    /// from4871a8's girl×8 date records. Unknown legacy entries stay unknown.</summary>
    public sealed class LovePlusLoverGiftHistory
    {
        public const int Capacity = 15;
        public const uint KnownMaskKey = 0x4c470000;
        public const uint FirstGiftKnownKey = KnownMaskKey + 48;
        public const uint FirstGiftKey = KnownMaskKey + 49;
        private const uint FirstClockKey = KnownMaskKey + 1;
        private readonly ScenarioGameState state;
        public LovePlusLoverGiftHistory(ScenarioGameState state)
        { this.state = state ?? throw new ArgumentNullException(nameof(state)); }
        public uint KnownMask
        {
            get
            {
                uint known = 0;
                for (var i = 0; i < Capacity; i++)
                    if (TryRead(i, out _)) known |= 1u << i;
                return known;
            }
        }
        public bool IsFullyKnown => KnownMask == 0x7fff;

        //486e40→486da0(-1) initializes all fifteen records to zero clocks.
        public void InitializeNewSave()
        {
            for (uint i = 0; i <= Capacity * 3; i++)
                if (state.TryReadNativeValue(KnownMaskKey + i, out _))
                    throw new InvalidOperationException("Gift history or partial records already exist.");
            if (state.TryReadNativeValue(FirstGiftKnownKey, out _) || state.TryReadNativeValue(FirstGiftKey, out _))
                throw new InvalidOperationException("First-gift history or partial records already exist.");
            for (var i = 0; i < Capacity; i++) Write(i, default(LovePlusLoverDateStageRules.Clock));
            state.WriteNativeValue(KnownMaskKey, 0x7fff);
            state.WriteNativeValue(FirstGiftKnownKey, 1);
            state.WriteNativeValue(FirstGiftKey, 65535);
        }

        public bool TryRead(int index, out LovePlusLoverDateStageRules.Clock clock)
        {
            if (index < 0 || index >= Capacity) throw new ArgumentOutOfRangeException(nameof(index));
            clock = default(LovePlusLoverDateStageRules.Clock);
            if ((state.ReadNativeValue(KnownMaskKey) & (1u << index)) == 0) return false;
            var key = FirstClockKey + (uint)(index * 3);
            if (!state.TryReadNativeValue(key, out var year) || !state.TryReadNativeValue(key + 1, out var middle) ||
                !state.TryReadNativeValue(key + 2, out var last)) return false;
            clock = new LovePlusLoverDateStageRules.Clock
            {
                year = year, month = (byte)middle, day = (byte)(middle >> 8),
                weekday = (byte)(middle >> 16), hour = (byte)(middle >> 24), minute = (byte)last,
                second = (byte)(last >> 8), millisecond = (ushort)(last >> 16)
            };
            return true;
        }

        //487584(queue, ScriptProcess+50,0): no same-day deduplication.
        public void Append(LovePlusLoverDateStageRules.Clock clock)
        {
            var known = KnownMask;
            for (var i = Capacity - 1; i > 0; i--)
                for (uint word = 0; word < 3; word++)
                    state.CopyNativeValue(FirstClockKey + (uint)(i - 1) * 3 + word,
                        FirstClockKey + (uint)i * 3 + word);
            Write(0, clock);
            state.WriteNativeValue(KnownMaskKey, ((known << 1) | 1) & 0x7fff);
        }

        internal void RestoreImported(LovePlusLoverDateStageRules.Clock[] clocks)
        {
            if (clocks == null || clocks.Length < Capacity) return;
            for (var i = 0; i < Capacity; i++) Write(i, clocks[i]);
            state.WriteNativeValue(KnownMaskKey, 0x7fff);
        }

        // 4914fc only writes when the original owner+c still holds 0xffff.
        public bool TryReadFirstGift(out ushort item)
        {
            item = 0;
            if (state.ReadNativeValue(FirstGiftKnownKey) != 1 || !state.TryReadNativeValue(FirstGiftKey, out var value))
                return false;
            item = (ushort)value;
            return true;
        }

        public void RecordFirstGift(ushort item)
        {
            if (TryReadFirstGift(out var current) && current == 65535)
                state.WriteNativeValue(FirstGiftKey, item);
        }

        internal void RestoreImportedFirstGift(ushort item)
        {
            state.WriteNativeValue(FirstGiftKey, item);
            state.WriteNativeValue(FirstGiftKnownKey, 1);
        }

        private void Write(int index, LovePlusLoverDateStageRules.Clock clock)
        {
            var key = FirstClockKey + (uint)(index * 3);
            state.WriteNativeValue(key, clock.year);
            state.WriteNativeValue(key + 1, (uint)clock.month | ((uint)clock.day << 8) |
                ((uint)clock.weekday << 16) | ((uint)clock.hour << 24));
            state.WriteNativeValue(key + 2, (uint)clock.minute | ((uint)clock.second << 8) |
                ((uint)clock.millisecond << 16));
        }
    }
}
