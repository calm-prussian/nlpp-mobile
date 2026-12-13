using LovePlus.UiAnimation;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Original BCLYT corner colors and BCLAN UV0 transforms.</summary>
    public sealed class LovePlusDreamPaneImage : Image
    {
        private readonly Color[] corners = { Color.white, Color.white, Color.white, Color.white };
        private Vector2 textureOffset;
        private Vector2 textureScale = Vector2.one;
        private float textureRotation;
        private Rect textureRegion = new Rect(0, 0, 1, 1);

        public void SetTextureRegion(Rect region)
        {
            textureRegion = region;
            SetVerticesDirty();
        }

        public void SetCorners(LovePlusUiPaneData pane)
        {
            // Image's base color is the top-left BCLYT value; store ratios so
            // its shared CLVC pane-alpha animation remains authoritative.
            var top = new Color(pane.color_r / 255f, pane.color_g / 255f, pane.color_b / 255f, pane.color_a / 255f);
            corners[0] = Ratio(new Color(pane.color_bl_r / 255f, pane.color_bl_g / 255f, pane.color_bl_b / 255f, pane.color_bl_a / 255f), top);
            corners[1] = Color.white;
            corners[2] = Ratio(new Color(pane.color_tr_r / 255f, pane.color_tr_g / 255f, pane.color_tr_b / 255f, pane.color_tr_a / 255f), top);
            corners[3] = Ratio(new Color(pane.color_br_r / 255f, pane.color_br_g / 255f, pane.color_br_b / 255f, pane.color_br_a / 255f), top);
            SetVerticesDirty();
        }
        private static Color Ratio(Color value, Color basis) => new Color(
            basis.r > 0 ? value.r / basis.r : 0, basis.g > 0 ? value.g / basis.g : 0,
            basis.b > 0 ? value.b / basis.b : 0, basis.a > 0 ? value.a / basis.a : 0);

        public void SetTextureTransform(Vector2 offset, Vector2 scale, float rotation)
        {
            textureOffset = offset; textureScale = scale; textureRotation = rotation;
            SetVerticesDirty();
        }
        protected override void OnPopulateMesh(VertexHelper helper)
        {
            base.OnPopulateMesh(helper);
            for (var index = 0; index < helper.currentVertCount; index++)
            {
                var vertex = new UIVertex();
                helper.PopulateUIVertex(ref vertex, index);
                vertex.color = (Color)vertex.color * corners[index % 4];
                var authoredUv = textureRegion.position + Vector2.Scale(vertex.uv0, textureRegion.size);
                var uv = Vector2.Scale(authoredUv - Vector2.one * .5f, textureScale);
                var angle = textureRotation * Mathf.Deg2Rad;
                uv = new Vector2(uv.x * Mathf.Cos(angle) - uv.y * Mathf.Sin(angle), uv.x * Mathf.Sin(angle) + uv.y * Mathf.Cos(angle));
                vertex.uv0 = uv + Vector2.one * .5f - textureOffset;
                helper.SetUIVertex(vertex, index);
            }
        }
    }
}
