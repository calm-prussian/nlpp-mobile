using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>HD geometry for the original226x170 panel's cyan/grid crosses.</summary>
    public sealed class LovePlusTownVoicePatternGraphic : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = GetPixelAdjustedRect();
            Vector2 P(float x, float y) => new Vector2(rect.xMin + x / 226 * rect.width, rect.yMax - y / 170 * rect.height);
            void Box(float x, float y, float width, float height, Color tint)
            {
                var start = mesh.currentVertCount;
                foreach (var point in new[] { P(x, y), P(x + width, y), P(x + width, y + height), P(x, y + height) })
                    mesh.AddVert(point, tint, Vector2.zero);
                mesh.AddTriangle(start, start + 1, start + 2); mesh.AddTriangle(start, start + 2, start + 3);
            }
            var cyan = new Color32(167, 210, 218, 190);
            foreach (var point in new[] { new Vector3(118, 16, 12), new Vector3(35, 89, 17), new Vector3(212, 124, 19),
                new Vector3(14, 119, 12), new Vector3(117, 158, 13) })
            {
                Box(point.x - point.z / 2, point.y - 1.1f, point.z, 2.2f, cyan);
                Box(point.x - 1.1f, point.y - point.z / 2, 2.2f, point.z, cyan);
            }
            var grey = new Color32(210, 215, 215, 140);
            foreach (var center in new[] { new Vector2(187, 28), new Vector2(116, 108) })
                for (var y = -9; y <= 9; y += 3)
                for (var x = -9; x <= 9; x += 3)
                    if (Mathf.Abs(x) <= 3 || Mathf.Abs(y) <= 3) Box(center.x + x, center.y + y, 2, 2, grey);
        }
    }
}
