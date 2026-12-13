using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using static LovePlus.Demo.LovePlusIconMenuFrame;
using static LovePlus.Demo.LovePlusRoundedRectGraphic;

namespace LovePlus.Demo
{
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class LovePlusTelephoneMenuFrame : MaskableGraphic
    {
        internal const float DefaultHeight = 52f;
        internal const float ReferenceHeight = 58f;
        internal const float IconX = 36;
        internal const float IconDepth = 25;
        private static readonly Color32 Gray = new Color32(221, 221, 221, 255);
        private static readonly Color32 Cyan = new Color32(119, 255, 255, 255);
        private bool pressed;

        public LovePlusTelephoneMenuFrame()
        {
            useLegacyMeshGeneration = false;
        }

        internal void SetPressed(bool value)
        {
            if (pressed == value) return;
            pressed = value;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = rectTransform.rect;
            if (rect.width <= 12 || rect.height <= 15) return;
            var heightScale = rect.height / ReferenceHeight;
            var body = Rect.MinMaxRect(rect.xMin + 2.5f, rect.yMin + 10 * heightScale,
                rect.xMax - 8.5f, rect.yMax - 4.8f * heightScale);
            var radius = new Vector2(10, body.height / 2);
            var outer = Points(body, radius);
            var shadowMiddle = new List<Vector2>(outer.Count);
            var shadowEnd = new List<Vector2>(outer.Count);
            var feather = new List<Vector2>(outer.Count);
            for (var i = 0; i < outer.Count; i++)
            {
                var normal = OutwardNormal(outer, i);
                var spread = new Vector2(Mathf.Max(0, normal.x) * 5.5f, Mathf.Min(0, normal.y) * 6 * heightScale);
                shadowMiddle.Add(outer[i] + spread * .42f);
                shadowEnd.Add(outer[i] + spread);
                feather.Add(outer[i] + normal * .55f);
            }
            var shadow = new Color32(0, 0, 0, 104);
            var softShadow = new Color32(0, 0, 0, 51);
            AddRing(mesh, shadowEnd, shadowMiddle, Color.clear, softShadow);
            AddRing(mesh, shadowMiddle, outer, softShadow, shadow);

            var border = pressed ? Cyan : Gray;
            var clear = border;
            clear.a = 0;
            var innerRect = Rect.MinMaxRect(body.xMin + 3, body.yMin + 3, body.xMax - 3, body.yMax - 3);
            var inner = Points(innerRect, radius - Vector2.one * 3);
            AddRing(mesh, feather, outer, clear, border);
            AddRing(mesh, outer, inner, border, border);
            AddFace(mesh, inner, body.center, Color.white);

            var center = new Vector2(rect.xMin + IconX, rect.yMax - IconDepth * heightScale);
            var ringRadius = 24.5f * heightScale;
            var circle = Circle(center, ringRadius);
            var opening = Circle(center, 21 * heightScale);
            AddMedallionShadow(mesh, center, circle, ringRadius, new Vector2(5, -3.6f * heightScale));
            AddRing(mesh, Circle(center, ringRadius + .6f), circle, clear, border);
            AddRing(mesh, circle, opening, border, border);
            AddFace(mesh, opening, center, Color.white);
        }
    }
}
