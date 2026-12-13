using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverDateScriptState
    {
        private static LovePlusLoverDateLocationVisits.Snapshot CopyLocationVisits(
            LovePlusLoverDateLocationVisits.Snapshot source)
        {
            if (source == null) return null; // Unknown old transaction, not an empty original owner.
            var owner = new LovePlusLoverDateLocationVisits();
            owner.RestoreSnapshot(source);
            return owner.CaptureSnapshot();
        }

        public LovePlusLoverDateLocationVisits CaptureLocationVisits()
        {
            if (state.location_visits == null)
                throw new InvalidOperationException("Date transaction has no recovered location visit owner.");
            var owner = new LovePlusLoverDateLocationVisits();
            owner.RestoreSnapshot(state.location_visits);
            return owner;
        }

        public void StoreLocationVisits(LovePlusLoverDateLocationVisits owner)
        {
            if (owner == null) throw new ArgumentNullException(nameof(owner));
            state.location_visits = owner.CaptureSnapshot();
        }
    }
}
