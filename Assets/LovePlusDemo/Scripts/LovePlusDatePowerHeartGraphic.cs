using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Resolution-independent redraw of the retail dotted ability heart.
    /// No heart texture is sampled. Unavailable positions belong to the row's
    /// background; only the actual available hearts receive input controls.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class LovePlusDatePowerHeartGraphic : MaskableGraphic
    {
        private static readonly string[] Shape = {
            "011101110", "111111111", "111111111", "111111111",
            "011111110", "001111100", "000111000", "000010000" };
        private static readonly Color32[] AxisColors = {
            new Color32(74, 213, 218, 255), new Color32(159, 213, 55, 255),
            new Color32(255, 190, 43, 255), new Color32(176, 112, 218, 255) };
        // Original Pts_Status_Heart_{Mv,Kw,Sn,Cm} empty-pane alpha.
        private static readonly byte[] EmptyAlpha = { 110, 120, 90, 140 };
        private int axis;
        private bool selected, background;
        private Vector2 drawingSize;

        public static Color AxisColor(int axis) => AxisColors[axis];

        // Keep the native26x24 visible heart inside the larger input target.
        public void SetDrawingSize(Vector2 value) { drawingSize = value; SetVerticesDirty(); }

        public void Configure(int abilityAxis, bool isSelected, bool backgroundSlot = false)
        {
            if ((uint)abilityAxis >= 4) throw new System.ArgumentOutOfRangeException(nameof(abilityAxis));
            axis = abilityAxis; selected = isSelected; background = backgroundSlot;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = rectTransform.rect;
            var width = drawingSize.x > 0 ? Mathf.Min(rect.width, drawingSize.x) : rect.width;
            var height = drawingSize.y > 0 ? Mathf.Min(rect.height, drawingSize.y) : rect.height;
            var scale = Mathf.Min(width / 26, height / 24);
            var center = rect.center;
            var fill = background ? new Color32(9, 9, 9, 255) : AxisColors[axis];
            if (!background && !selected) fill.a = EmptyAlpha[axis];
            if (!background && selected && axis == 2) fill.a = 239;
            var tint = (Color)fill * color;
            var dot = scale * 2;
            for (var row = 0; row < Shape.Length; row++)
                for (var col = 0; col < Shape[row].Length; col++)
                {
                    if (Shape[row][col] != '1') continue;
                    var c = center + new Vector2(col * 3 - 12, 11 - row * 3) * scale;
                    var top = tint;
                    var bottom = tint;
                    if (!background && selected)
                    {
                        top = Color.Lerp(tint, new Color(1, 1, 1, tint.a), .12f);
                        bottom *= new Color(.9f, .9f, .9f, 1);
                    }
                    var i = mesh.currentVertCount;
                    mesh.AddVert(c + new Vector2(-dot, -dot) / 2, bottom, Vector2.zero);
                    mesh.AddVert(c + new Vector2(-dot, dot) / 2, top, Vector2.zero);
                    mesh.AddVert(c + new Vector2(dot, dot) / 2, top, Vector2.zero);
                    mesh.AddVert(c + new Vector2(dot, -dot) / 2, bottom, Vector2.zero);
                    mesh.AddTriangle(i, i + 1, i + 2); mesh.AddTriangle(i, i + 2, i + 3);
                }
        }
    }
}
