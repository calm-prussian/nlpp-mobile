using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Shared retail 240x144 food/product preview, with live name, description and price.</summary>
    public sealed class LovePlusItemDetailCard
    {
        public RectTransform Rect { get; }
        public Vector2 VisibleSize { get; }
        private readonly Text title, body, price;
        public LovePlusItemDetailCard(Transform parent, Font font, string prefix, Texture skin, Rect uv, Rect visible,
            Texture border, Texture divider, Color titleColor)
        {
            Rect = NewRect(prefix + " Detail Window", parent); VisibleSize = visible.size;
            var art = NewRect(prefix + " Detail Artwork", Rect);
            art.anchorMin = new Vector2(-visible.xMin / visible.width, -(144 - visible.yMax) / visible.height);
            art.anchorMax = new Vector2(1 + (240 - visible.xMax) / visible.width, 1 + visible.yMin / visible.height);
            art.offsetMin = art.offsetMax = Vector2.zero;
            Picture(prefix + " Detail Skin", skin, uv);
            Picture(prefix + " Detail Border", border, new Rect(0, 0, 1, 1));
            var line = Picture(prefix + " Detail Divider", divider, new Rect(0, 0, 1, 1));
            line.anchorMin = new Vector2(32f / 240, 36f / 144); line.anchorMax = new Vector2(208f / 240, 52f / 144);
            line.offsetMin = line.offsetMax = Vector2.zero;
            title = Label(prefix + " Detail Title", 13, titleColor, Vector2.zero, Vector2.zero);
            title.rectTransform.anchorMin = new Vector2(0, .75f); title.rectTransform.anchorMax = new Vector2(1, .91f);
            title.rectTransform.offsetMin = new Vector2(12, 0); title.rectTransform.offsetMax = new Vector2(-12, 0);
            body = Label(prefix + " Detail Description", 12, new Color32(52, 52, 52, 255), Vector2.zero, Vector2.zero);
            body.rectTransform.anchorMin = new Vector2(0, .37f); body.rectTransform.anchorMax = new Vector2(1, .66f);
            body.rectTransform.offsetMin = new Vector2(26, 0); body.rectTransform.offsetMax = new Vector2(-26, 0);
            body.alignment = TextAnchor.UpperLeft;
            var row = NewRect(prefix + " Price Row", art);
            row.anchorMin = new Vector2(.5f, .08f); row.anchorMax = new Vector2(.5f, .29f); row.sizeDelta = new Vector2(100, 0);
            price = Label(prefix + " Detail Price", 20, new Color32(51, 168, 218, 255), new Vector2(-14, 0), new Vector2(38, 28), row);
            price.alignment = TextAnchor.MiddleRight;
            Label(prefix + " Price Unit", 13, new Color32(52, 52, 52, 255), new Vector2(25, -2), new Vector2(38, 22), row).text = "金钱";
            Rect.gameObject.SetActive(false);

            RectTransform Picture(string name, Texture texture, Rect bounds)
            {
                var node = NewRect(name, art); node.anchorMin = Vector2.zero; node.anchorMax = Vector2.one;
                node.offsetMin = node.offsetMax = Vector2.zero;
                var image = node.gameObject.AddComponent<RawImage>(); image.texture = texture; image.uvRect = bounds; image.raycastTarget = false;
                return node;
            }
            Text Label(string name, int size, Color color, Vector2 position, Vector2 dimensions, Transform owner = null)
            {
                var text = NewRect(name, owner == null ? art : owner).gameObject.AddComponent<Text>();
                text.rectTransform.anchoredPosition = position; text.rectTransform.sizeDelta = dimensions;
                LovePlusFonts.Bind(text, font); text.fontSize = size; text.color = color;
                text.alignment = TextAnchor.MiddleCenter; text.raycastTarget = false; text.supportRichText = false;
                text.resizeTextForBestFit = true; text.resizeTextMinSize = 9; text.resizeTextMaxSize = size; return text;
            }
        }
        public void Show(string name, string description, int amount)
        { title.text = name; body.text = description; price.text = amount.ToString(); Rect.gameObject.SetActive(true); }
        private static RectTransform NewRect(string name, Transform parent)
        { var node = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>(); node.SetParent(parent, false); return node; }
    }
}
