using System;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>Port upgrade at the first accepted confession, not a save-load
    /// migration. Old Friend saves never had Lover calls or kiss sessions.</summary>
    internal static class LovePlusFirstRelationshipCompatibility
    {
        internal static void InitializeMissingOwners(LovePlusProgressionState progression, ScenarioGameState state)
        {
            if (!progression.FriendMode.IsCompleted || progression.FriendMode.LoverGirlId < 0 ||
                progression.LoverMode.Availability != LovePlusLoverStateAvailability.NotStarted)
                throw new InvalidOperationException("Compatibility initialization requires the first accepted confession.");

            CopyAbsentOwner(state, defaults => new LovePlusLoverDateParentReturn(defaults).InitializeNewSave(),
                key => key >= 0x4c500000 && key < 0x4c500100);
            CopyAbsentOwner(state, LovePlusRenewalKissStatistics.InitializeNewPlayer,
                key => key >= 0xa5f67100 && key <= LovePlusKissDontCount.AdditionalKey);
        }

        private static void CopyAbsentOwner(ScenarioGameState state, Action<ScenarioGameState> initialize,
            Func<uint, bool> ownsKey)
        {
            var defaults = new ScenarioGameState();
            initialize(defaults);
            var values = defaults.SnapshotNativeValues();
            var existing = state.SnapshotNativeValues();
            // Any saved member, even zero or a partial known mask, belongs to
            // the old record. Never infer a fresh owner from a zero read.
            // Include delta-only fields that a fresh constructor does not emit.
            if (existing.Keys.Any(key => ownsKey(key) || values.ContainsKey(key))) return;
            foreach (var pair in values) state.WriteNativeValue(pair.Key, pair.Value);
        }
    }
}
