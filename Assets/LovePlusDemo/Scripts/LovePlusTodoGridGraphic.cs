using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>
    /// Resolution-independent recreation of the original Quest window grid.
    /// It keeps the pattern crisp when the portrait canvas is wider or taller
    /// than the Nintendo DS reference layout.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class LovePlusTodoGridGraphic : MaskableGraphic
    {
        [SerializeField] private float cellSize = 4f;
        [SerializeField] private Color alternateColor = new Color(0.78f, 0.84f, 0.84f, 0.42f);

        public void Configure(float newCellSize, Color newAlternateColor)
        {
            cellSize = Mathf.Max(2f, newCellSize);
            alternateColor = newAlternateColor;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vertexHelper)
        {
            vertexHelper.Clear();
            var rect = rectTransform.rect;
            if (rect.width <= 0f || rect.height <= 0f)
            {
                return;
            }

            AddQuad(vertexHelper, rect, color);
            var columns = Mathf.CeilToInt(rect.width / cellSize);
            var rows = Mathf.CeilToInt(rect.height / cellSize);
            for (var row = 0; row < rows; row++)
            {
                for (var column = row & 1; column < columns; column += 2)
                {
                    var xMin = rect.xMin + column * cellSize;
                    var yMin = rect.yMin + row * cellSize;
                    AddQuad(vertexHelper, new Rect(
                        xMin,
                        yMin,
                        Mathf.Min(cellSize, rect.xMax - xMin),
                        Mathf.Min(cellSize, rect.yMax - yMin)), alternateColor);
                }
            }
        }

        private static void AddQuad(VertexHelper helper, Rect rect, Color quadColor)
        {
            var start = helper.currentVertCount;
            helper.AddVert(rect.min, quadColor, Vector2.zero);
            helper.AddVert(new Vector2(rect.xMin, rect.yMax), quadColor, Vector2.zero);
            helper.AddVert(rect.max, quadColor, Vector2.zero);
            helper.AddVert(new Vector2(rect.xMax, rect.yMin), quadColor, Vector2.zero);
            helper.AddTriangle(start, start + 1, start + 2);
            helper.AddTriangle(start, start + 2, start + 3);
        }
    }
}
