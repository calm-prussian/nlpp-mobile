using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed class LovePlusHighDefinitionUiRawImage : RawImage
    {
        // Opt-in for standalone glyphs whose HD content has a different aspect.
        // Geometry stays inside the original logical bounds; atlas panes retain their existing mapping.
        public bool PreserveMappedAspect { get; set; }
        public override Texture mainTexture
        {
            get
            {
                var resolved = LovePlusHighDefinitionUi.Resolve(base.mainTexture);
                return resolved != null && resolved.Texture != null ? resolved.Texture : base.mainTexture;
            }
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            base.OnPopulateMesh(mesh);
            var entry = LovePlusHighDefinitionUi.Resolve(base.mainTexture);
            if (entry != null && entry.Texture == null) entry = null;
            LovePlusHighDefinitionUi.Remap(mesh, entry);
            if (!PreserveMappedAspect || entry == null) return;
            var rect = rectTransform.rect;
            if (rect.width <= 0 || rect.height <= 0 || uvRect.width <= 0 || uvRect.height <= 0) return;
            var contentMin = new Vector2((entry.sourceBounds.x - uvRect.x) / uvRect.width,
                (entry.sourceBounds.y - uvRect.y) / uvRect.height);
            var contentSize = new Vector2(entry.sourceBounds.width / uvRect.width, entry.sourceBounds.height / uvRect.height);
            var sourceAspect = rect.width * contentSize.x / (rect.height * contentSize.y);
            var targetAspect = entry.Texture.width * entry.targetBounds.width / (entry.Texture.height * entry.targetBounds.height);
            var scale = new Vector2(Mathf.Min(1, targetAspect / sourceAspect), Mathf.Min(1, sourceAspect / targetAspect));
            var center = new Vector2(rect.xMin + rect.width * (contentMin.x + contentSize.x / 2),
                rect.yMin + rect.height * (contentMin.y + contentSize.y / 2));
            var vertex = new UIVertex();
            for (var i = 0; i < mesh.currentVertCount; i++)
            {
                mesh.PopulateUIVertex(ref vertex, i);
                vertex.position = new Vector3(center.x + (vertex.position.x - center.x) * scale.x,
                    center.y + (vertex.position.y - center.y) * scale.y, vertex.position.z);
                mesh.SetUIVertex(vertex, i);
            }
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            LovePlusHighDefinitionUi.Changed += SetAllDirty;
        }

        protected override void OnDisable()
        {
            LovePlusHighDefinitionUi.Changed -= SetAllDirty;
            base.OnDisable();
        }
    }
}
