using System;

namespace LovePlus.Scenario
{
    /// <summary>Original save-owner +10 and +60 (494e08), independent of the
    /// current task or relationship mode. The full Retrospect host must finish
    /// its separate Friend-state reset before publishing BeginAfterReset.</summary>
    public sealed class LovePlusRetrospectProgress
    {
        private const uint KnownKey = 0x52540000;
        private readonly ScenarioGameState state;

        public LovePlusRetrospectProgress(ScenarioGameState state)
        {
            this.state = state ?? throw new ArgumentNullException(nameof(state));
        }

        public void InitializeNewSave()
        {
            RestoreNative(0, 0);
        }

        internal void RestoreNative(byte inProgress, ushort entries)
        {
            state.WriteNativeValue(KnownKey + 1, inProgress);
            state.WriteNativeValue(KnownKey + 2, entries);
            state.WriteNativeValue(KnownKey, 1);
        }

        public bool TryRead(out byte inProgress, out ushort entries)
        {
            inProgress = 0;
            entries = 0;
            if (state.ReadNativeValue(KnownKey) != 1) return false;
            var active = state.ReadNativeValue(KnownKey + 1);
            var count = state.ReadNativeValue(KnownKey + 2);
            if (active > byte.MaxValue || count > ushort.MaxValue)
                throw new FormatException("Invalid Retrospect save owner.");
            inProgress = (byte)active;
            entries = (ushort)count;
            return true;
        }

        // 4096b8 sign-extends the saved byte then uses boolean comparator
        // 78b438: XOR for equality and unsigned ordering, even for transported
        // non-canonical bytes. The ordinary constructors produce only 0/1.
        public static bool EvaluateSavedByte(int actual, int expected, short operand)
        {
            var value = unchecked((uint)actual);
            var target = unchecked((uint)expected);
            switch (operand)
            {
                case 0: return ((value ^ target) ^ 1) != 0;
                case 1: return (value ^ target) != 0;
                case 2: return value >= target;
                case 3: return value <= target;
                case 4: return value > target;
                case 5: return value < target;
                default: return false;
            }
        }

        // 4a3d34 gates the setter on +10==0. Re-entering an unfinished save
        // does not increment +60 again. This method does not reset Friend data.
        public bool BeginAfterReset()
        {
            if (!TryRead(out var active, out var count))
                throw new InvalidOperationException("Retrospect progress is unavailable in this save.");
            if (active != 0) return false;
            state.WriteNativeValue(KnownKey + 1, 1);
            state.WriteNativeValue(KnownKey + 2, (uint)Math.Min(ushort.MaxValue, count + 1));
            return true;
        }

        // 4ba8e0: ordinary mid-session save keeps the byte; completion flags
        // home+fc/fd clear it. The independent +115 archive flag does not.
        public void CompleteSaveBoundary(bool completed, bool ended)
        {
            if (!TryRead(out _, out _))
                throw new InvalidOperationException("Retrospect progress is unavailable in this save.");
            if (completed || ended) state.WriteNativeValue(KnownKey + 1, 0);
        }
    }
}
