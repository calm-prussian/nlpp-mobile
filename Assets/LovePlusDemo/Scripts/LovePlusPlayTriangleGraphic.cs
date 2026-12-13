using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>The play symbol uses geometry so its original proportions do not depend on a font glyph.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class LovePlusPlayTriangleGraphic : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = rectTransform.rect;
            mesh.AddVert(new Vector2(rect.xMin, rect.yMin), color, Vector2.zero);
            mesh.AddVert(new Vector2(rect.xMin, rect.yMax), color, Vector2.zero);
            mesh.AddVert(new Vector2(rect.xMax, rect.center.y), color, Vector2.zero);
            mesh.AddTriangle(0, 1, 2);
        }
    }
}
