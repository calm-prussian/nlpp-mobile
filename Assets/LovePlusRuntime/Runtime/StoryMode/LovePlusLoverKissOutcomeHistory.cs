using System;
namespace LovePlus.Scenario
{
    /// <summary>History+fe4 (487214 index0), independent of Player kiss totals.
    /// Old saves preserve only the suffix actually observed by this port.</summary>
    public sealed class LovePlusLoverKissOutcomeHistory
    {
        public const uint KnownCountKey = 0x4c510300, ValueKey = KnownCountKey + 1;
        private readonly ScenarioGameState state;
        public LovePlusLoverKissOutcomeHistory(ScenarioGameState state) { this.state = state ?? throw new ArgumentNullException(nameof(state)); }
        public int KnownCount
        {
            get
            {
                var count = state.ReadNativeValue(KnownCountKey);
                if (count > 16) throw new FormatException("Invalid kiss outcome history known suffix.");
                return state.TryReadNativeValue(ValueKey, out _) ? (int)count : 0;
            }
        }
        public ushort KnownSuffix
        {
            get
            {
                var count = KnownCount;
                return unchecked((ushort)(state.ReadNativeValue(ValueKey) & (count == 16 ? 65535u : (1u << count) - 1)));
            }
        }
        internal void RequireCanInitializeNewHistory()
        {
            if (state.TryReadNativeValue(KnownCountKey, out _) || state.TryReadNativeValue(ValueKey, out _))
                throw new InvalidOperationException("Kiss outcome history or residual fields already exist.");
        }
        public void InitializeNewHistory()
        {
            RequireCanInitializeNewHistory();
            state.WriteNativeValue(KnownCountKey, 16); state.WriteNativeValue(ValueKey, 0);
        }
        public void Record(bool success)
        {
            var count = KnownCount;
            // Preserve the raw prefix while only the observed suffix is known.
            // A missing word starts with one real bit, never sixteen old zeros.
            state.WriteNativeValue(ValueKey, unchecked((ushort)((state.ReadNativeValue(ValueKey) << 1) | (success ? 1u : 0u))));
            state.WriteNativeValue(KnownCountKey, (uint)Math.Min(16, count + 1));
        }
        public bool TryRead(out ushort history) { history = KnownSuffix; return KnownCount == 16; }
    }
}
