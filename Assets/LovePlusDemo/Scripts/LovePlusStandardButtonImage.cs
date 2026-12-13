using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Offsets only the rendered skin, preserving the button's root image and fixed hit rectangle.</summary>
    public sealed class LovePlusStandardButtonImage : LovePlusHighDefinitionUiImage
    {
        private Vector2 visualOffset;
        internal Vector2 VisualOffset
        {
            get => visualOffset;
            set
            {
                if (visualOffset == value) return;
                visualOffset = value;
                SetVerticesDirty();
            }
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            base.OnPopulateMesh(mesh);
            var vertex = default(UIVertex);
            for (var i = 0; i < mesh.currentVertCount; i++)
            {
                mesh.PopulateUIVertex(ref vertex, i);
                vertex.position += (Vector3)visualOffset;
                mesh.SetUIVertex(vertex, i);
            }
        }
    }
}
