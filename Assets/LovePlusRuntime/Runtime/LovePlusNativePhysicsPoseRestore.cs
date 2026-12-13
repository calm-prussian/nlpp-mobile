using UnityEngine;

namespace LovePlus.Models
{
    [DefaultExecutionOrder(-10000)]
    public sealed class LovePlusNativePhysicsPoseRestore : MonoBehaviour
    {
        public LovePlusNativePhysicsController Owner { get; set; }
        private void Update() => Owner?.RestoreAnimatedPose();
    }
}
