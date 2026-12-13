using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>A solid transfer arrow, independent of fonts and button chrome.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class LovePlusTransferArrowGraphic : MaskableGraphic
    {
        private static readonly Vector2[] Outline =
        {
            new Vector2(-4, 10), new Vector2(4, 10), new Vector2(4, 0),
            new Vector2(10, 0), new Vector2(0, -10), new Vector2(-10, 0), new Vector2(-4, 0)
        };

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Arrow(1.12f, new Vector2(0, -1.25f), new Color32(74, 117, 120, 40));
            Arrow(1.12f, Vector2.zero, Color.white);
            Arrow(1, Vector2.zero, new Color32(135, 196, 200, 255));

            void Arrow(float scale, Vector2 offset, Color tint)
            {
                var first = mesh.currentVertCount;
                Vertex(offset);
                foreach (var point in Outline) Vertex(point * scale + offset);
                for (var index = 0; index < Outline.Length; index++)
                    mesh.AddTriangle(first, first + 1 + index, first + 1 + (index + 1) % Outline.Length);

                void Vertex(Vector2 point)
                {
                    var rect = rectTransform.rect;
                    var unit = Mathf.Min(rect.width, rect.height) / 28;
                    mesh.AddVert(rect.center + point * unit, tint * color, Vector2.zero);
                }
            }
        }
    }
}
