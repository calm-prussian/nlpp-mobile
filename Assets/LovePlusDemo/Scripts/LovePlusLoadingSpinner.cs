using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using static LovePlus.Demo.LovePlusRoundedRectGraphic;

namespace LovePlus.Demo
{
    public enum LovePlusLoadingColor { White, Blue }

    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class LovePlusLoadingSpinner : MaskableGraphic
    {
        private const double LoopSeconds = 2.4;
        private static readonly Vector2[] DotCenters =
        {
            new Vector2(0, 20), new Vector2(-14, 14), new Vector2(-20, 0), new Vector2(-14, -14),
            new Vector2(0, -20), new Vector2(14, -14), new Vector2(20, 0), new Vector2(14, 14)
        };
        private static readonly byte[] DotAlpha = { 255, 238, 204, 170, 136, 102, 68, 34 };
        private double startedAt;

        public LovePlusLoadingSpinner()
        {
            useLegacyMeshGeneration = false;
        }

        public static LovePlusLoadingSpinner Create(Transform parent, string name, LovePlusLoadingColor style,
            Vector2 position, float size = 64)
        {
            if (!(size > 0) || float.IsInfinity(size))
                throw new System.ArgumentOutOfRangeException(nameof(size));
            var tint = style switch
            {
                LovePlusLoadingColor.White => new Color32(255, 255, 255, 255),
                LovePlusLoadingColor.Blue => new Color32(171, 212, 212, 255),
                _ => throw new System.ArgumentOutOfRangeException(nameof(style))
            };
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchoredPosition = position;
            rect.sizeDelta = new Vector2(size, size);
            var spinner = rect.gameObject.AddComponent<LovePlusLoadingSpinner>();
            spinner.color = tint;
            spinner.raycastTarget = false;
            return spinner;
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            startedAt = Time.unscaledTimeAsDouble;
            ApplyElapsedTime(0);
        }

        private void Update() => ApplyElapsedTime(Time.unscaledTimeAsDouble - startedAt);

        private void ApplyElapsedTime(double elapsed) =>
            rectTransform.localRotation = Quaternion.Euler(0, 0, (float)(elapsed % LoopSeconds / LoopSeconds * -360));

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = rectTransform.rect;
            var scale = Mathf.Min(rect.width, rect.height) / 64;
            if (scale <= 0) return;
            var radius = 4 * scale;
            var feather = .5f * scale;
            var clear = color;
            clear.a = 0;
            for (var i = 0; i < DotCenters.Length; i++)
            {
                var center = rect.center + DotCenters[i] * scale;
                var contour = Circle(center, radius);
                var tint = color;
                tint.a *= DotAlpha[i] / 255f;
                LovePlusIconMenuFrame.AddFace(mesh, contour, center, tint);
                AddRing(mesh, Circle(center, radius + feather), contour, clear, tint);
            }
        }

        private static List<Vector2> Circle(Vector2 center, float radius)
        {
            const int segments = 32;
            var contour = new List<Vector2>(segments);
            for (var index = 0; index < segments; index++)
            {
                var angle = index * (-2 * Mathf.PI / segments);
                contour.Add(center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius);
            }
            return contour;
        }
    }
}
