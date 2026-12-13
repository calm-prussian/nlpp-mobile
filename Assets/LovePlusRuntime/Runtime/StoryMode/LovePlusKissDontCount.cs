using System;

namespace LovePlus.Scenario
{
    /// <summary>Player Conversation+2c, native269/3e633c. Unknown old totals
    /// retain only observed increments and never become a fabricated zero.</summary>
    public static class LovePlusKissDontCount
    {
        public const uint KnownKey = 0xa5f67110, TotalKey = KnownKey + 1, AdditionalKey = KnownKey + 2;

        public static void InitializeNewPlayer(ScenarioGameState state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (state.SnapshotNativeValues().ContainsKey(KnownKey) || state.SnapshotNativeValues().ContainsKey(TotalKey) ||
                state.SnapshotNativeValues().ContainsKey(AdditionalKey))
                throw new InvalidOperationException("Don't-kiss history already exists.");
            state.WriteNativeValue(KnownKey, 1);
            state.WriteNativeValue(TotalKey, 0); //3e66a8
            state.WriteNativeValue(AdditionalKey, 0);
        }

        public static bool TryRead(ScenarioGameState state, out ushort total)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            total = 0;
            if (state.ReadNativeValue(KnownKey) != 1 || !state.SnapshotNativeValues().ContainsKey(TotalKey)) return false;
            var value = state.ReadNativeValue(TotalKey);
            if (value > ushort.MaxValue) throw new FormatException("Invalid native don't-kiss counter.");
            total = (ushort)value;
            return true;
        }

        public static uint ReadKnownAdditional(ScenarioGameState state) => state.ReadNativeValue(AdditionalKey);

        public static void Record(ScenarioGameState state)
        {
            if (TryRead(state, out var before))
                state.WriteNativeValue(TotalKey, (uint)Math.Min(65530, (int)unchecked((ushort)(before + 1))));
            else
                state.WriteNativeValue(AdditionalKey, checked(ReadKnownAdditional(state) + 1));
        }

        internal static void RestoreImported(ScenarioGameState state, ushort total)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            state.WriteNativeValue(KnownKey, 1);
            state.WriteNativeValue(TotalKey, total);
            state.WriteNativeValue(AdditionalKey, 0);
        }
    }
}
