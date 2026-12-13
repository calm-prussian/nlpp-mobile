using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>The dotted rule sits above the italic pagination; edge layers use the original book texture.</summary>
    public sealed class LovePlusAlbumFooterRule : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear(); var rect = rectTransform.rect;
            for (var x = rect.xMin + 1; x <= rect.xMax - 1; x += 3)
                LovePlusRoundedMesh.Fill(mesh, new Rect(x, -.4f, .8f, .8f), .25f, new Color32(216, 195, 175, 150));
        }
    }
    public sealed class LovePlusAlbumMoreGraphic : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear(); var rect = rectTransform.rect;
            LovePlusRoundedMesh.Fill(mesh, rect, 3, new Color(1, 1, 1, .9f));
            for (var y = -3f; y <= 3; y += 3)
                LovePlusRoundedMesh.Fill(mesh, new Rect(-.8f, y - .8f, 1.6f, 1.6f), .8f, new Color32(135, 125, 115, 255));
        }
    }
    public sealed class LovePlusAlbumNewBadge : MonoBehaviour
    {
        private CanvasGroup visibility;
        private GameObject original, clear;
        public string PhotoId { get; private set; }
        public void Initialize(string id, Font font, Texture2D source)
        {
            PhotoId = id; visibility = gameObject.AddComponent<CanvasGroup>(); visibility.blocksRaycasts = false;
            original = LovePlusPhotoAlbumView.Rect("Original NEW", transform, Vector2.zero, new Vector2(28, 12)).gameObject;
            var image = original.AddComponent<RawImage>(); image.texture = source; image.raycastTarget = false;
            clear = LovePlusPhotoAlbumView.Rect("HD NEW", transform, Vector2.zero, new Vector2(30, 14)).gameObject;
            var text = clear.AddComponent<Text>(); LovePlusFonts.Bind(text, font); text.text = "NEW"; text.fontSize = 11; text.fontStyle = FontStyle.Bold;
            text.color = new Color32(238, 137, 143, 255); text.alignment = TextAnchor.MiddleCenter; text.raycastTarget = false;
            var outline = clear.AddComponent<Outline>(); outline.effectColor = Color.white; outline.effectDistance = new Vector2(.65f, -.65f);
            Refresh();
        }
        internal void Apply(float time) { if (visibility != null) visibility.alpha = .3f + .7f * (.5f + .5f * Mathf.Cos(time * Mathf.PI * 2 / 2.8f)); }
        private void Update() { Apply(Time.unscaledTime); }
        private void Refresh() { if (original != null) { original.SetActive(!LovePlusHighDefinitionUi.Enabled); clear.SetActive(LovePlusHighDefinitionUi.Enabled); } }
        private void OnEnable() { LovePlusHighDefinitionUi.Changed += Refresh; Refresh(); }
        private void OnDisable() { LovePlusHighDefinitionUi.Changed -= Refresh; }
    }
}
