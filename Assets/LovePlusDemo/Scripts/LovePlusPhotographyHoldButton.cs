using System;
using UnityEngine;
using UnityEngine.EventSystems;
namespace LovePlus.Demo
{
    //A phone press supplies a measured axis pulse; original lens arithmetic is
    //owned by PhotographyDistance. A quick click remains a single pulse.
    public sealed class LovePlusPhotographyHoldButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        public Action Pulse;
        private bool held;
        private double repeatAfter;
        public void OnPointerDown(PointerEventData data) { held=true;repeatAfter=Time.realtimeSinceStartupAsDouble+.2; }
        public void OnPointerUp(PointerEventData data) { held=false; }
        public void OnPointerExit(PointerEventData data) { held=false; }
        private void OnDisable() { held=false; }
        private void Update() { if(held&&Time.realtimeSinceStartupAsDouble>=repeatAfter)Pulse?.Invoke(); }
    }
}
