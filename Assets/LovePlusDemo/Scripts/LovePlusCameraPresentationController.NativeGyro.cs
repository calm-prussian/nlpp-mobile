using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusCameraPresentationController
    {
        private bool nativeGyroApplied;
        private Quaternion nativeGyroBase, nativeGyroPublished;
        private bool aiParallaxEnabled, aiParallaxApplied;
        private Vector2 aiParallaxDegrees;
        private Vector3 aiParallaxBasePos, aiParallaxPublishedPos;
        private Quaternion aiParallaxBaseRot, aiParallaxPublishedRot;

        public void SetAiGyroParallax(bool enabled, Vector2 degrees = default)
        {
            aiParallaxEnabled = enabled;
            aiParallaxDegrees = enabled ? degrees : Vector2.zero;
            if (!enabled && aiParallaxApplied && worldCamera != null)
            {
                var target = worldCamera.transform;
                if ((target.position - aiParallaxPublishedPos).sqrMagnitude < .000001f &&
                    Quaternion.Angle(target.rotation, aiParallaxPublishedRot) < .001f)
                {
                    target.SetPositionAndRotation(aiParallaxBasePos, aiParallaxBaseRot);
                }
                aiParallaxApplied = false;
            }
        }

        private void ApplyNativeGyroInput()
        {
            if (worldCamera == null) return;
            var target = worldCamera.transform;
            if (aiParallaxApplied)
            {
                if ((target.position - aiParallaxPublishedPos).sqrMagnitude < .000001f &&
                    Quaternion.Angle(target.rotation, aiParallaxPublishedRot) < .001f)
                {
                    target.SetPositionAndRotation(aiParallaxBasePos, aiParallaxBaseRot);
                }
                aiParallaxApplied = false;
            }
            //Restore only our own last publication. A camera command or another
            //owner may have replaced it since the preceding rendered frame.
            if (nativeGyroApplied && Quaternion.Angle(target.rotation, nativeGyroPublished) < .0001f)
                target.rotation = nativeGyroBase;
            nativeGyroApplied = false;
            //Photography owns its existing calibrated input and film camera.
            if (photographyCoordinatesActive || photographyOrbit != null) return;
            if (UnityScenarioGyroInputSource.NativeState.TryReadDelta(out var delta))
            {
                nativeGyroBase = target.rotation;
                nativeGyroPublished = nativeGyroBase * delta;
                target.rotation = nativeGyroPublished;
                nativeGyroApplied = true;
                return;
            }
            if (aiParallaxEnabled && aiParallaxDegrees.sqrMagnitude > 0.0001f && hasCurrentLookAt)
            {
                aiParallaxBasePos = target.position;
                aiParallaxBaseRot = target.rotation;
                var pivot = currentLookAtWorld;
                var up = originalCharacterRoot != null ? originalCharacterRoot.up : Vector3.up;
                var right = target.right;
                var orbit = Quaternion.AngleAxis(aiParallaxDegrees.x, up) *
                            Quaternion.AngleAxis(aiParallaxDegrees.y, right);
                var nextPos = pivot + orbit * (aiParallaxBasePos - pivot);
                var nextRot = Quaternion.LookRotation(pivot - nextPos, up);
                target.SetPositionAndRotation(nextPos, nextRot);
                aiParallaxPublishedPos = nextPos;
                aiParallaxPublishedRot = nextRot;
                aiParallaxApplied = true;
            }
        }
    }
}
