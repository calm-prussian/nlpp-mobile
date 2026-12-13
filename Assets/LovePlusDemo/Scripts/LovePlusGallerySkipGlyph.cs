using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class LovePlusGallerySkipGlyph : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = rectTransform.rect;
            var width = rect.width * .43f;
            for (var index = 0; index < 2; index++)
            {
                var left = index == 0 ? rect.xMin : rect.xMax - width;
                var first = mesh.currentVertCount;
                mesh.AddVert(new Vector2(left, rect.yMin), color, Vector2.zero);
                mesh.AddVert(new Vector2(left, rect.yMax), color, Vector2.zero);
                mesh.AddVert(new Vector2(left + width, rect.center.y), color, Vector2.zero);
                mesh.AddTriangle(first, first + 1, first + 2);
            }
        }
    }
}
