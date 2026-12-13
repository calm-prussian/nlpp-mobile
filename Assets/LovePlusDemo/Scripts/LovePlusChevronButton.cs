using System;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Borderless navigation chevron with an independent rectangular touch target.</summary>
    public static class LovePlusChevronButton
    {
        public static Button Create(Transform parent, string name, Vector2 position, bool right, Action activate)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false); rect.sizeDelta = new Vector2(26, 24); rect.anchoredPosition = position;
            var hit = rect.gameObject.AddComponent<Image>(); hit.color = Color.clear;
            var visual = new GameObject("Chevron", typeof(RectTransform), typeof(CanvasRenderer)).GetComponent<RectTransform>();
            visual.SetParent(rect, false); visual.anchorMin = Vector2.zero; visual.anchorMax = Vector2.one;
            visual.offsetMin = visual.offsetMax = Vector2.zero;
            var graphic = visual.gameObject.AddComponent<Chevron>(); graphic.Right = right; graphic.raycastTarget = false;
            graphic.color = new Color32(52, 52, 52, 255);
            var button = rect.gameObject.AddComponent<Button>(); button.targetGraphic = graphic;
            var colors = button.colors; colors.normalColor = colors.highlightedColor = colors.selectedColor = new Color32(52, 52, 52, 255);
            colors.pressedColor = new Color32(70, 160, 172, 255); colors.disabledColor = new Color32(52, 52, 52, 90); button.colors = colors;
            button.onClick.AddListener(() => { if (button != null && button.IsActive() && button.IsInteractable()) activate?.Invoke(); });
            return button;
        }
        private sealed class Chevron : MaskableGraphic
        {
            public bool Right;
            protected override void OnPopulateMesh(VertexHelper mesh)
            {
                mesh.Clear(); var r = rectTransform.rect;
                var direction = Right ? 1 : -1;
                var a = new Vector2(r.center.x-2.5f*direction,r.center.y+6);
                var b = new Vector2(r.center.x+2.5f*direction,r.center.y);
                var c = new Vector2(r.center.x-2.5f*direction,r.center.y-6);
                Segment(a,b); Segment(b,c);
                void Segment(Vector2 from, Vector2 to)
                {
                    var delta = to-from; var n = new Vector2(-delta.y,delta.x).normalized*.45f;
                    var first=mesh.currentVertCount;
                    foreach(var p in new[]{from+n,to+n,to-n,from-n}) mesh.AddVert(p,color,Vector2.zero);
                    mesh.AddTriangle(first,first+1,first+2);mesh.AddTriangle(first,first+2,first+3);
                }
            }
        }
    }
}
