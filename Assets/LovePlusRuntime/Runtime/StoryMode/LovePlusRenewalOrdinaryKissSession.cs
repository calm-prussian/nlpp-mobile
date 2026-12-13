using System;

namespace LovePlus.Scenario
{
    /// <summary>Normal/short56b3c0 with real controller hearts and scene gates.</summary>
    public sealed class LovePlusRenewalOrdinaryKissSession : LovePlusRenewalTutorialKissSession
    {
        public LovePlusRenewalOrdinaryKissSession(int girl, int initialHearts, int environmentClass,
            int touchScore, float romanticGauge, LovePlusRenewalOrdinaryContext context, LovePlusRenewalVoiceCatalog voices, bool shortSession = false, byte shortSceneKind = 0)
            : base(girl, voices, context ?? throw new ArgumentNullException(nameof(context)), initialHearts,
                environmentClass, touchScore, romanticGauge, shortSession, shortSceneKind) { }
    }
}
