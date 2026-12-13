using LovePlus.Content;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class LovePlusMailMenuPattern : MaskableGraphic
    {
        private Texture2D texture;
        private bool highlighted;

        public LovePlusMailMenuPattern()
        {
            useLegacyMeshGeneration = false;
        }

        internal void Initialize()
        {
            texture = LovePlusResources.Load<Texture2D>("LovePlusDemo/UI/Mail/milmnu_plus");
            raycastTarget = false;
            SetAllDirty();
        }

        public override Texture mainTexture => texture != null ? texture : s_WhiteTexture;

        internal void SetHighlighted(bool value)
        {
            if (highlighted == value) return;
            highlighted = value;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = rectTransform.rect;
            if (texture == null || rect.width <= 0 || rect.height <= 0) return;

            // Align the centers of the full PNG and menu rect, including the PNG's original padding.
            var width = rect.height * texture.width / texture.height;
            var textureLeft = rect.center.x - width / 2;
            var textureRight = textureLeft + width;
            const int segments = LovePlusMailMenuFrame.FaceSegments;
            var inset = highlighted ? LovePlusMailMenuFrame.HighlightBorderWidth : 0;
            for (var i = 0; i <= segments; i++)
            {
                var depth = Mathf.Lerp(LovePlusMailMenuFrame.FaceTop + inset,
                    LovePlusMailMenuFrame.FaceBottom - inset, (float)i / segments);
                var y = 1 - depth / LovePlusMailMenuFrame.ReferenceHeight;
                LovePlusMailMenuFrame.FaceEdges(rect, depth, out var faceLeft, out var faceRight, inset);
                var left = Mathf.Max(faceLeft, textureLeft);
                var right = Mathf.Min(faceRight, textureRight);
                var row = mesh.currentVertCount;
                mesh.AddVert(new Vector2(left, rect.yMin + y * rect.height), color, new Vector2((left - textureLeft) / width, y));
                mesh.AddVert(new Vector2(right, rect.yMin + y * rect.height), color, new Vector2((right - textureLeft) / width, y));
                if (i == 0) continue;
                mesh.AddTriangle(row - 2, row - 1, row + 1);
                mesh.AddTriangle(row - 2, row + 1, row);
            }
        }
    }
}
