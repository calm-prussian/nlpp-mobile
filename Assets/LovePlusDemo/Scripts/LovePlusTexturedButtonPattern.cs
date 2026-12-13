using LovePlus.Content;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class LovePlusTexturedButtonPattern : MaskableGraphic
    {
        private const string Efe02 = "LovePlusDemo/UI/Title/C_Com_Btn_Efe02";
        private const string Efe04 = "LovePlusDemo/UI/Title/C_Com_Btn_Efe04";
        private const string Efe06 = "LovePlusDemo/UI/Title/C_Com_Btn_Efe06";
        private static readonly System.Random PatternRandom = new System.Random();

        private Texture2D texture;
        private float borderWidth;
        private float cropPosition;
        private bool arced;

        public LovePlusTexturedButtonPattern()
        {
            useLegacyMeshGeneration = false;
        }

        internal void Initialize(float borderWidth, string resource, bool arced)
        {
            this.borderWidth = borderWidth;
            this.arced = arced;
            raycastTarget = false;
            Randomize(resource);
        }

        internal void Randomize(string resource = null)
        {
            var alternate = arced ? Efe06 : Efe04;
            resource ??= PatternRandom.Next(2) == 0 ? Efe02 : alternate;
            texture = LovePlusResources.Load<Texture2D>(resource);
            cropPosition = (float)PatternRandom.NextDouble();
            SetAllDirty();
        }

        internal void CopyPatternFrom(LovePlusTexturedButtonPattern source)
        {
            texture = source.texture;
            cropPosition = source.cropPosition;
            SetAllDirty();
        }

        public override Texture mainTexture => texture != null ? texture : s_WhiteTexture;

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = rectTransform.rect;
            if (rect.width <= 0 || rect.height <= 0 || texture == null) return;
            // Scale to the full button height and keep the whole crop in the texture
            // whenever it fits. The border hides the outside edges of the crop.
            var buttonHeight = rect.height + 2 * borderWidth;
            var scaledWidth = buttonHeight * texture.width / texture.height;
            var cropStart = Mathf.Max(0, scaledWidth - rect.width - 2 * borderWidth) * cropPosition;
            var visibleWidth = Mathf.Min(rect.width, scaledWidth - cropStart - borderWidth);
            if (visibleWidth <= 0) return;

            var right = rect.xMin + visibleWidth;
            var u0 = (cropStart + borderWidth) / scaledWidth;
            var u1 = u0 + visibleWidth / scaledWidth;
            var v0 = borderWidth / buttonHeight;
            var v1 = 1 - v0;
            mesh.AddVert(new Vector2(rect.xMin, rect.yMin), color, new Vector2(u0, v0));
            mesh.AddVert(new Vector2(rect.xMin, rect.yMax), color, new Vector2(u0, v1));
            mesh.AddVert(new Vector2(right, rect.yMax), color, new Vector2(u1, v1));
            mesh.AddVert(new Vector2(right, rect.yMin), color, new Vector2(u1, v0));
            mesh.AddTriangle(0, 1, 2);
            mesh.AddTriangle(0, 2, 3);
        }
    }
}
