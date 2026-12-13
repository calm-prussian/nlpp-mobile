using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverModeState
    {
        //The original3a8804 shared.girl copy aliases owner+230 but does not
        //replace the separate current Sleep owner. This transient clone is
        //never a persisted-save validation path.
        internal void RetainSleepForArchiveReplay(LovePlusLoverSleepSnapshot snapshot)
        {
            if (!IsActive) throw new InvalidOperationException("Archive replay requires an active relationship.");
            CurrentSleep = snapshot == null ? null : LovePlusLoverSleepSession.Restore(snapshot);
        }
    }
}
