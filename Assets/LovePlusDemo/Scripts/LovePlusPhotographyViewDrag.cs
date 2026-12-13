using System;
using UnityEngine;
using UnityEngine.EventSystems;
namespace LovePlus.Demo
{
    public sealed class LovePlusPhotographyViewDrag : MonoBehaviour, IDragHandler
    {
        public Action<Vector2> Drag;
        public void OnDrag(PointerEventData data)
        {
            var rect=(RectTransform)transform;
            var root=rect.GetComponentInParent<Canvas>().rootCanvas;
            var width=((RectTransform)root.transform).rect.width*root.scaleFactor;
            if(width>0)Drag?.Invoke(data.delta/width);
        }
    }
}
