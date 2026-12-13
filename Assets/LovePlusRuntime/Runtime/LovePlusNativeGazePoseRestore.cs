using UnityEngine;

namespace LovePlus.Models
{
    [DefaultExecutionOrder(-10001)]
    public sealed class LovePlusNativeGazePoseRestore : MonoBehaviour
    {
        public LovePlusNativeGazeController Owner { get; set; }
        private void Update() => Owner?.RestoreAnimation();
    }
}
