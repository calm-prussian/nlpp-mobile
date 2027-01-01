using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public class LovePlusHighDefinitionUiImage : Image
    {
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
            LovePlusHighDefinitionUi.Remap(mesh, LovePlusHighDefinitionUi.Resolve(base.mainTexture));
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
