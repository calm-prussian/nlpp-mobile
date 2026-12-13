using UnityEngine;
using UnityEngine.EventSystems;

namespace LovePlus.Demo
{
    /// <summary>Labels remain clickable while forwarding their pointer gesture stream to the map.</summary>
    public sealed class LovePlusTownMapTouchRelay : MonoBehaviour, IPointerDownHandler, IPointerUpHandler,
        IBeginDragHandler, IDragHandler, IEndDragHandler, IScrollHandler
    {
        public LovePlusTownMapPresentation Presentation { get; set; }
        public void OnPointerDown(PointerEventData data) => Presentation?.OnPointerDown(data);
        public void OnPointerUp(PointerEventData data) => Presentation?.OnPointerUp(data);
        public void OnBeginDrag(PointerEventData data) => Presentation?.OnBeginDrag(data);
        public void OnDrag(PointerEventData data) => Presentation?.OnDrag(data);
        public void OnEndDrag(PointerEventData data) => Presentation?.OnEndDrag(data);
        public void OnScroll(PointerEventData data) => Presentation?.OnScroll(data);
    }
}
