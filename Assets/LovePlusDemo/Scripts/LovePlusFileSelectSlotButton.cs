using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>A card's own circular target; a press begun on a side card
    /// remains selection-only even if that card moves to the center before release.</summary>
    public sealed class LovePlusFileSelectSlotButton : Button, ICanvasRaycastFilter
    {
        public Func<bool> Ready;
        public Func<bool> IsCurrent;
        public Action<int> PageSwipe;
        private const float SwipeDistance = 20f; // Original FileSelect 0x89b9dc.
        private int pressedPointerId;
        private bool pressAllowed, selectedAtPress, dispatchingPointer;
        public bool ConfirmingSelected => dispatchingPointer ? selectedAtPress : IsCurrent?.Invoke() == true;

        public bool IsRaycastLocationValid(Vector2 point, Camera eventCamera)
        {
            var rect=(RectTransform)transform;
            return RectTransformUtility.ScreenPointToLocalPointInRectangle(rect,point,eventCamera,out var local) &&
                local.sqrMagnitude<=rect.rect.width*rect.rect.width*.25f;
        }

        public override void OnPointerDown(PointerEventData data)
        {
            pressAllowed=data.button==PointerEventData.InputButton.Left && IsInteractable() && Ready?.Invoke()==true;
            selectedAtPress=pressAllowed && IsCurrent?.Invoke()==true;
            if (pressAllowed) pressedPointerId = data.pointerId;
            base.OnPointerDown(data);
        }

        public override void OnPointerUp(PointerEventData data)
        {
            base.OnPointerUp(data);
            if (!pressAllowed || data.pointerId != pressedPointerId || data.button != PointerEventData.InputButton.Left ||
                Ready?.Invoke() != true || PageSwipe == null) return;
            var rect = (RectTransform)transform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, data.pressPosition, data.pressEventCamera, out var start) ||
                !RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, data.position, data.pressEventCamera, out var end)) return;
            var delta = end - start;
            if (Mathf.Abs(delta.x) < SwipeDistance || Mathf.Abs(delta.x) <= Mathf.Abs(delta.y)) return;
            pressAllowed = false;
            data.eligibleForClick = false;
            PageSwipe(delta.x < 0f ? 1 : -1);
        }

        public override void OnPointerClick(PointerEventData data)
        {
            var allowed=pressAllowed;pressAllowed=false;
            if(!allowed || Ready?.Invoke()!=true)return;
            dispatchingPointer=true;
            try {base.OnPointerClick(data);}
            finally {dispatchingPointer=false;}
        }

        public override void OnSubmit(BaseEventData data)
        {
            if(Ready?.Invoke()==true)base.OnSubmit(data);
        }

        protected override void OnDisable()
        {
            pressAllowed=false;dispatchingPointer=false;base.OnDisable();
        }
    }
}
