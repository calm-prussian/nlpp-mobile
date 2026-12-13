using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusCameraPresentationController
    {
        private bool nativeGyroApplied;
        private Quaternion nativeGyroBase, nativeGyroPublished;

        private void ApplyNativeGyroInput()
        {
            if (worldCamera == null) return;
            var target = worldCamera.transform;
            //Restore only our own last publication. A camera command or another
            //owner may have replaced it since the preceding rendered frame.
            if (nativeGyroApplied && Quaternion.Angle(target.rotation, nativeGyroPublished) < .0001f)
                target.rotation = nativeGyroBase;
            nativeGyroApplied = false;
            //Photography owns its existing calibrated input and film camera.
            if (photographyCoordinatesActive || photographyOrbit != null ||
                !UnityScenarioGyroInputSource.NativeState.TryReadDelta(out var delta)) return;
            nativeGyroBase = target.rotation;
            nativeGyroPublished = nativeGyroBase * delta;
            target.rotation = nativeGyroPublished;
            nativeGyroApplied = true;
        }
    }
}
