using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>
    /// Applies the four independent BCLYT pane vertex colours to a uGUI image.
    /// Nintendo's layout renderer interpolates these colours over the quad;
    /// a stock Image only supports one uniform tint.
    /// </summary>
    public sealed class LovePlusVertexColorImage : LovePlusHighDefinitionUiImage
    {
        private Color32 topLeft = Color.white;
        private Color32 topRight = Color.white;
        private Color32 bottomLeft = Color.white;
        private Color32 bottomRight = Color.white;

        public void SetVertexColors(
            Color32 newTopLeft,
            Color32 newTopRight,
            Color32 newBottomLeft,
            Color32 newBottomRight)
        {
            if (SameColor(topLeft, newTopLeft) && SameColor(topRight, newTopRight) &&
                SameColor(bottomLeft, newBottomLeft) && SameColor(bottomRight, newBottomRight))
                return;
            topLeft = newTopLeft;
            topRight = newTopRight;
            bottomLeft = newBottomLeft;
            bottomRight = newBottomRight;
            SetVerticesDirty();
        }

        private static bool SameColor(Color32 left, Color32 right) =>
            left.r == right.r && left.g == right.g && left.b == right.b && left.a == right.a;

        protected override void OnPopulateMesh(VertexHelper vertexHelper)
        {
            base.OnPopulateMesh(vertexHelper);
            var bounds = rectTransform.rect;
            var width = Mathf.Max(0.0001f, bounds.width);
            var height = Mathf.Max(0.0001f, bounds.height);
            for (var index = 0; index < vertexHelper.currentVertCount; index++)
            {
                var vertex = new UIVertex();
                vertexHelper.PopulateUIVertex(ref vertex, index);
                var x = Mathf.Clamp01((vertex.position.x - bounds.xMin) / width);
                var y = Mathf.Clamp01((vertex.position.y - bounds.yMin) / height);
                var bottom = Color.Lerp(bottomLeft, bottomRight, x);
                var top = Color.Lerp(topLeft, topRight, x);
                var paneColor = Color.Lerp(bottom, top, y);
                var imageColor = (Color)vertex.color;
                vertex.color = imageColor * paneColor;
                vertexHelper.SetUIVertex(vertex, index);
            }
        }
    }
}
