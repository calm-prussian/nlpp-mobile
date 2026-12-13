using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using static LovePlus.Demo.LovePlusIconMenuFrame;

namespace LovePlus.Demo
{
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class LovePlusCompactIconMenuFrame : MaskableGraphic
    {
        internal const float IconX = 15;
        internal const float IconDepth = 16;
        private const float BadgeRadius = 14.2f;
        internal const float LabelStart = IconX + BadgeRadius;
        internal const float LabelEndInset = 3.2f;
        private static readonly Vector2[] OuterLeft =
        {
            new Vector2(10, 4), new Vector2(6.5f, 7), new Vector2(3.7f, 15.5f),
            new Vector2(5.1f, 23.5f), new Vector2(9, 28.5f), new Vector2(14, 30.2f)
        };
        private static readonly Vector2[] OuterRight =
        {
            new Vector2(12, 7), new Vector2(8.2f, 10), new Vector2(3.7f, 16),
            new Vector2(3.2f, 23), new Vector2(6, 29.6f), new Vector2(10.8f, 32.1f)
        };
        private static readonly Vector2[] InnerLeft =
        {
            new Vector2(13, 7), new Vector2(9, 10), new Vector2(7.2f, 16),
            new Vector2(8, 23), new Vector2(10.5f, 28), new Vector2(14, 29.8f)
        };
        private static readonly Vector2[] InnerRight =
        {
            new Vector2(12, 7), new Vector2(8.3f, 10), new Vector2(6.4f, 16),
            new Vector2(6.5f, 22), new Vector2(8.5f, 27), new Vector2(12, 29.8f)
        };

        private bool drawMedallion;
        private bool pressed;

        public LovePlusCompactIconMenuFrame()
        {
            useLegacyMeshGeneration = false;
        }

        internal void Initialize(bool useMedallion)
        {
            drawMedallion = useMedallion;
            SetVerticesDirty();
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
            if (rect.width <= 26 || rect.height <= 0) return;

            var outer = CapContour(rect, OuterLeft, OuterRight);
            var face = CapContour(rect, InnerLeft, InnerRight);
            var capPoints = (OuterRight.Length - 1) * CapSubdivisions + 1;
            var topSpan = 2 * capPoints + SpanSubdivisions - 1;
            var feather = new List<Vector2>(outer.Count);
            var fill = new List<Vector2>(face.Count);
            for (var i = 0; i < outer.Count; i++)
            {
                if (i >= topSpan)
                    outer[i] = Vector2.Lerp(outer[i], face[i], .65f * TopFade(outer[i].x));
            }
            for (var i = 0; i < outer.Count; i++)
            {
                feather.Add(outer[i] + OutwardNormal(outer, i) * .5f);
                fill.Add(face[i] - OutwardNormal(face, i) * .45f);
            }
            AddBand(mesh, feather, outer, Bevel, 0, 1);
            AddBand(mesh, outer, face, Bevel, 1, 1);
            AddBand(mesh, face, fill, Bevel, 1, 1, White);
            AddFace(mesh, fill, new Vector2(rect.center.x, rect.yMax - 18.4f), Color.white);

            if (drawMedallion)
                AddMedallion(mesh, new Vector2(rect.xMin + IconX, rect.yMax - IconDepth),
                    BadgeRadius, new Vector2(2.1f, -2.7f), pressed);

            float TopFade(float x) => Mathf.SmoothStep(0, 1,
                Mathf.InverseLerp(.62f, .76f, Mathf.InverseLerp(rect.xMin, rect.xMax, x)));

            Color32 Bevel(int index, Vector2 point, float alpha)
            {
                var depth = rect.yMax - point.y;
                var blue = index < capPoints
                    ? Mathf.SmoothStep(0, 1, Mathf.InverseLerp(8.3f, 11.8f, depth))
                    : Mathf.SmoothStep(0, 1, Mathf.InverseLerp(28, 31, depth));
                byte grayLevel = index >= topSpan ? (byte)139 : (byte)123;
                var gray = Color32.Lerp(new Color32(grayLevel, grayLevel, grayLevel, 255),
                    new Color32(220, 220, 220, 255), TopFade(point.x));
                var tint = Color32.Lerp(gray, new Color32(138, 204, 204, 255), blue);
                tint.a = (byte)Mathf.RoundToInt(255 * alpha);
                return tint;
            }

            Color32 White(int index, Vector2 point, float alpha) => Color.white;
        }
    }
}
