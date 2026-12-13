using System;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
#if UNITY_EDITOR
        // Home polling and transaction entry share the acceptance clock.
        // In production the device supplies the unadjusted clock.
        private Func<DateTime> loverEditorClock;
#endif
        private DateTime LoverLocalNow => persistentSession?.Progression.LoverMode.IsActive == true
            ? LoverDeviceNow + LovePlusLoverClockSynchronizationState.ReadOffset(persistentSession.ScenarioState)
            : LoverDeviceNow;

        private DateTime LoverDeviceNow
        {
            get
            {
                if (dateTravelDebugOriginal != null) return dateTravelDebugClock;
#if UNITY_EDITOR
                if (loverEditorClock != null) return loverEditorClock();
#endif
                return DateTime.Now;
            }
        }
    }
}
