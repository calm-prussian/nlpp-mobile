using System;
using LovePlus.Content;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Shared embossed room button. Dimensions and pattern UVs use original logical pixels.</summary>
    internal static class LovePlusPillButton
    {
        internal const string PatternResource = "LovePlusDemo/UI/Common/map_icon_plus_RGBA4_NEW";

        internal static Button Create(Transform parent, Font font, string name, string label,
            Vector2 position, Action clicked, Vector2? size = null, bool showShadow = true)
        {
            var dimensions = size ?? new Vector2(62.4f, 26);
            var rect = NewRect(name, parent, position, dimensions);
            var surface = rect.gameObject.AddComponent<LovePlusPillButtonGraphic>();
            surface.ShowShadow = showShadow;
            surface.raycastTarget = true;
            var face = NewRect("Pattern Clip", rect, new Vector2(-.5f, 1.1f), dimensions - new Vector2(7, 8));
            var mask = face.gameObject.AddComponent<LovePlusRoundedMaskGraphic>();
            mask.Radius = face.sizeDelta.y * .30f; mask.raycastTarget = false;
            face.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            var pattern = NewRect("Pattern", face, Vector2.zero, face.sizeDelta).gameObject.AddComponent<LovePlusHighDefinitionUiRawImage>();
            pattern.texture = LovePlusResources.Load<Texture2D>(PatternResource);
            pattern.raycastTarget = false;
            if (pattern.texture != null)
            {
                // Fit the source height and crop its width. Never stretch the plus glyphs.
                var width = face.sizeDelta.x / face.sizeDelta.y * pattern.texture.height / pattern.texture.width;
                pattern.uvRect = new Rect(0, 0, Mathf.Min(1, width), 1);
            }
            var text = NewRect("Label", rect, new Vector2(-.5f, 1.1f), dimensions - new Vector2(7, 5)).gameObject.AddComponent<Text>();
            LovePlusFonts.Bind(text, font);
            text.text = label; text.fontSize = Mathf.RoundToInt(dimensions.y * .35f);
            text.fontStyle = FontStyle.Normal; text.color = new Color32(34, 34, 34, 255);
            text.alignment = TextAnchor.MiddleCenter; text.alignByGeometry = true;
            text.horizontalOverflow = HorizontalWrapMode.Overflow; text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = surface;
            button.colors = new ColorBlock { normalColor = Color.white, selectedColor = Color.white,
                highlightedColor = new Color(.93f, 1, 1), pressedColor = new Color(.75f, .95f, .95f),
                disabledColor = new Color(.7f, .7f, .7f), colorMultiplier = 1, fadeDuration = .06f };
            button.onClick.AddListener(() => { if (button.IsActive() && button.IsInteractable()) clicked?.Invoke(); });
            return button;
        }

        private static RectTransform NewRect(string name, Transform parent, Vector2 position, Vector2 size)
        {
            var rect = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer)).GetComponent<RectTransform>();
            rect.SetParent(parent, false); rect.anchoredPosition = position; rect.sizeDelta = size;
            return rect;
        }
    }

    public sealed class LovePlusPillButtonGraphic : MaskableGraphic
    {
        public bool ShowShadow = true;
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = rectTransform.rect;
            var shadow = new Rect(rect.xMin + 1, rect.yMin, rect.width - 1, rect.height - 2);
            if (ShowShadow) LovePlusRoundedMesh.Fill(mesh, shadow, shadow.height * .30f, new Color32(22, 22, 22, 255));
            var edge = new Rect(rect.xMin, rect.yMin + 2.5f, rect.width - 2, rect.height - 3.5f);
            LovePlusRoundedMesh.Fill(mesh, edge, edge.height * .30f, new Color32(221, 221, 221, 255), .55f);
            var border = Mathf.Min(3, rect.height * .09f);
            var face = new Rect(edge.xMin + border, edge.yMin + border, edge.width - border * 2, edge.height - border * 2);
            LovePlusRoundedMesh.Fill(mesh, face, face.height * .30f, Color.white, .35f);
        }
    }

    public sealed class LovePlusRoundedMaskGraphic : MaskableGraphic
    {
        public float Radius = 8;
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear(); LovePlusRoundedMesh.Fill(mesh, rectTransform.rect, Radius, color);
        }
    }

    internal static class LovePlusRoundedMesh
    {
        internal static void Fill(VertexHelper mesh, Rect rect, float radius, Color color, float fringe = 0)
        {
            radius = Mathf.Min(radius, Mathf.Min(rect.width, rect.height) / 2);
            const int cornerSteps = 10;
            const int count = 4 * (cornerSteps + 1);
            var start = mesh.currentVertCount;
            mesh.AddVert(rect.center, color, Vector2.zero);
            for (var corner = 0; corner < 4; corner++)
            {
                var center = new Vector2(corner == 0 || corner == 3 ? rect.xMax - radius : rect.xMin + radius,
                    corner < 2 ? rect.yMax - radius : rect.yMin + radius);
                for (var step = 0; step <= cornerSteps; step++)
                {
                    var angle = (corner * 90f + step * 90f / cornerSteps) * Mathf.Deg2Rad;
                    mesh.AddVert(center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius, color, Vector2.zero);
                }
            }
            for (var i = 0; i < count; i++) mesh.AddTriangle(start, start + 1 + i, start + 1 + (i + 1) % count);
            if (fringe <= 0) return;
            var outer = mesh.currentVertCount;
            for (var corner = 0; corner < 4; corner++)
            {
                var center = new Vector2(corner == 0 || corner == 3 ? rect.xMax - radius : rect.xMin + radius,
                    corner < 2 ? rect.yMax - radius : rect.yMin + radius);
                for (var step = 0; step <= cornerSteps; step++)
                {
                    var angle = (corner * 90f + step * 90f / cornerSteps) * Mathf.Deg2Rad;
                    mesh.AddVert(center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (radius + fringe),
                        new Color(color.r, color.g, color.b, 0), Vector2.zero);
                }
            }
            for (var i = 0; i < count; i++)
            {
                var next = (i + 1) % count;
                mesh.AddTriangle(start + 1 + i, outer + i, outer + next);
                mesh.AddTriangle(start + 1 + i, outer + next, start + 1 + next);
            }
        }
    }
}
