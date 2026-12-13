using System;

namespace LovePlus.Scenario
{
    /// <summary>Shared map records survive Player/Retrospect switches.
    /// Ordinary reads preserve missing records. Outing and invitation transactions can preview legacy defaults.</summary>
    public static class LovePlusSharedMapState
    {
        public static void InitializeNewPlayer(ScenarioGameState state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            foreach (var entry in state.SnapshotNativeValues())
                if (IsMapKey(entry.Key))
                    throw new InvalidOperationException("Shared map history already contains records.");
            FillMissingRecords(state);
        }

        internal static ScenarioGameState CreateLegacyPreview(ScenarioGameState state)
        {
            var preview = ScenarioGameState.FromSnapshot(state.CaptureSnapshot());
            FillMissingRecords(preview);
            return preview;
        }

        internal static void FillMissingRecords(ScenarioGameState state)
        {
            var initial = LovePlusFriendSpotHistoryTable.InitialRecords;
            for (var index = 0; index < initial.Length; index++)
                SetMissing(0xa5f60100u + (uint)index, initial[index]);
            var counts = LovePlusFriendSpotCountTable.Initial;
            for (var index = 0; index < counts.Length; index++)
                SetMissing(0xa5f61000u + (uint)index, (uint)counts[index]);
            SetMissing(0xa5f61fffu, byte.MaxValue);

            void SetMissing(uint key, uint value)
            {
                if (!state.TryReadNativeValue(key, out _)) state.WriteNativeValue(key, value);
            }
        }

        // Multiple native writers form one portable command. Validate using an
        // independent copy, then publish only changed map values. Do not rebind
        // the live RNG or replace unrelated state/owners at this boundary.
        internal static void Apply(ScenarioGameState state, Action<ScenarioGameState> update)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            var staged = ScenarioGameState.FromSnapshot(state.CaptureSnapshot());
            update(staged);
            var previous = state.SnapshotNativeValues();
            foreach (var entry in staged.SnapshotNativeValues())
                if (IsMapKey(entry.Key) && (!previous.TryGetValue(entry.Key, out var old) || old != entry.Value))
                    state.WriteNativeValue(entry.Key, entry.Value);
        }

        private static bool IsMapKey(uint key) =>
            key >= 0xa5f60100u && key < 0xa5f60100u + LovePlusFriendSpotHistoryTable.InitialRecords.Length ||
            key >= 0xa5f61000u && key < 0xa5f61000u + LovePlusFriendSpotCountTable.Initial.Length ||
            key == 0xa5f61fffu;
    }
}
