using System;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusCameraPresentationController
    {
        private float? legacyInteractionDistance;
        private uint legacyInteractionDistanceSelector;
        //22dc90 seeds global+2b8 from166144, the CDB eye-to-target distance.
        //166554 applies the requested98 distance along that same view vector.
        public float LegacyInteractionDistanceCentimeters
        {
            get
            {
                if (!hasCurrentPose) throw new InvalidOperationException("Original kiss camera has no CDB pose.");
                if (legacyInteractionDistanceSelector != CurrentSelector) legacyInteractionDistance = null;
                return legacyInteractionDistance ?? Vector3.Distance(currentPose.PositionCentimeters, currentPose.LookAtCentimeters);
            }
            set
            {
                if (!hasCurrentPose || float.IsNaN(value) || float.IsInfinity(value) || value <= 0) throw new ArgumentOutOfRangeException(nameof(value));
                legacyInteractionDistanceSelector = CurrentSelector; legacyInteractionDistance = value;
                RenderPose(currentPose);
            }
        }
        public void ClearLegacyInteractionDistance()
        {
            legacyInteractionDistance = null;
            if (hasCurrentPose) RenderPose(currentPose);
        }
        private void ApplyLegacyInteractionDistance(ref Vector3 position, Vector3 lookAt)
        {
            if (legacyInteractionDistanceSelector != CurrentSelector) legacyInteractionDistance = null;
            if (!legacyInteractionDistance.HasValue) return;
            position = lookAt + (position - lookAt).normalized * legacyInteractionDistance.Value / 100f;
        }
    }
}
