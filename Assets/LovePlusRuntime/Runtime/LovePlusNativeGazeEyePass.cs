using UnityEngine;

namespace LovePlus.Models
{
    [DefaultExecutionOrder(11000)]
    public sealed class LovePlusNativeGazeEyePass : MonoBehaviour
    {
        public LovePlusNativeGazeController Owner { get; set; }
        private void LateUpdate() => Owner?.SampleEyes(Time.unscaledDeltaTime);
    }
}
