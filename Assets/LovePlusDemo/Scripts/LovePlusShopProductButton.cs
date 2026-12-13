using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Retail shop artwork variant layered over the shared textured-button input.</summary>
    public sealed class LovePlusShopProductButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        private LovePlusTexturedButton button;
        private RawImage cursor;
        private bool selected, pressed;
        public bool Selected { get => selected; set { selected = value; Refresh(); } }
        public static LovePlusShopProductButton Attach(LovePlusTexturedButton button, LovePlusShopUiAssets.Skin skin, int category, string artwork)
        {
            var view = button.gameObject.AddComponent<LovePlusShopProductButton>(); view.button = button;
            // Replace visuals externally, preserving common input, disabled state and lifetime.
            button.transform.Find("Face").gameObject.SetActive(false); button.targetGraphic.enabled = false;
            var art = NewRect("Retail Product Artwork", button.transform);
            art.gameObject.AddComponent<AspectRatioFitter>().aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            art.GetComponent<AspectRatioFitter>().aspectRatio = 80f / 96;
            var background = Picture("Shop Product Base", LovePlusShopUiAssets.Texture("Shop_Pnl4_base"), art);
            background.color = skin.TileColor; background.raycastTarget = true;
            Picture("Shop Product Border", LovePlusShopUiAssets.Texture("Shop_Pnl4_line"), art);
            var label = Picture("Shop Product Category", LovePlusShopUiAssets.Texture("Shop_Pnl4_category" + category.ToString("00")), art);
            label.rectTransform.anchorMin = new Vector2(.05f, 73f / 96); label.rectTransform.anchorMax = new Vector2(.95f, 89f / 96);
            var picture = NewRect("Product Artwork", art); picture.anchorMin = new Vector2(.1f, 10f / 96);
            picture.anchorMax = new Vector2(.9f, 74f / 96); picture.offsetMin = picture.offsetMax = Vector2.zero;
            picture.gameObject.AddComponent<LovePlusInventoryArtwork>().Load(artwork);
            view.cursor = Picture("Shop Product Selection", LovePlusShopUiAssets.Texture("Shop_Cursor01"), art);
            view.Refresh(); return view;
        }
        public void OnPointerDown(PointerEventData e) { pressed = button.IsInteractable(); Refresh(); }
        public void OnPointerUp(PointerEventData e) { pressed = false; Refresh(); }
        public void OnPointerExit(PointerEventData e) { pressed = false; Refresh(); }
        private void Refresh() { if (cursor != null) cursor.gameObject.SetActive(button.IsInteractable() && (selected || pressed)); }
        private static RectTransform NewRect(string name, Transform parent)
        { var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>(); rect.SetParent(parent, false); return rect; }
        private static RawImage Picture(string name, Texture texture, Transform parent)
        {
            var rect = NewRect(name, parent); rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var image = rect.gameObject.AddComponent<RawImage>(); image.texture = texture; image.raycastTarget = false; return image;
        }
    }
}
