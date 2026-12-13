using System;

namespace LovePlus.Scenario
{
    /// <summary>269ba8: selected heroine's relationship owner+54/+6a.</summary>
    public static class LovePlusRenewalRomanticStatistics
    {
        private static uint Key(int girl)
        {
            if (girl < 0 || girl > 2) throw new ArgumentOutOfRangeException(nameof(girl));
            return 0xa5f67200u + (uint)girl * 4;
        }

        public static void InitializeNewRelationship(ScenarioGameState state, int girl)
        {
            var key = Key(girl);
            if (state == null) throw new ArgumentNullException(nameof(state));
            var values = state.SnapshotNativeValues();
            if (values.ContainsKey(key) || values.ContainsKey(key + 1) || values.ContainsKey(key + 2)) throw new InvalidOperationException("Romantic statistics are already initialized.");
            state.WriteNativeValue(key, 1);
            state.WriteNativeValue(key + 1, 0);
            state.WriteNativeValue(key + 2, 0);
        }

        public static bool TryReadTotal(ScenarioGameState state, int girl, out ushort total)
        {
            var key = Key(girl);
            total = 0;
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (state.ReadNativeValue(key) != 1 || !state.SnapshotNativeValues().ContainsKey(key + 1)) return false;
            var value = state.ReadNativeValue(key + 1);
            if (value > ushort.MaxValue) throw new FormatException("Invalid native romantic success total.");
            total = (ushort)value;
            return true;
        }

        public static uint ReadKnownAdditionalSuccesses(ScenarioGameState state, int girl) => state.ReadNativeValue(Key(girl) + 2);

        public static void RecordSuccess(ScenarioGameState state, int girl)
        {
            var key = Key(girl);
            if (TryReadTotal(state, girl, out var before))
                state.WriteNativeValue(key + 1, Math.Min(ushort.MaxValue, (uint)before + 1));
            else
                state.WriteNativeValue(key + 2, checked(state.ReadNativeValue(key + 2) + 1));
        }
    }
}
