using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Read-only previews and confirmation. Payment/inventory belong to the actual shop session.</summary>
    public sealed class LovePlusShopMenuPanel : IDisposable
    {
        public enum Style { Activity, GiftStore }
        public sealed class Product { public string Name, Description, Artwork; public int Price; public int CategoryLabel = 1; public bool Owned; }
        public sealed class Content
        {
            public string Title, ButtonPrefix;
            public int ShopIndex = -1;
            public IReadOnlyList<Product> Products;
            public Func<int> Balance;
            public Func<bool> IsCurrent;
            public Func<int, bool> Choose;
            public Action Cancel;
        }
        private static readonly Color Ink = new Color32(52, 52, 52, 255);
        private static readonly Color Blue = new Color32(51, 168, 218, 255);
        private readonly Font font;
        private readonly Content content;
        private readonly List<Button> buttons = new List<Button>();
        private readonly List<LovePlusShopProductButton> cards = new List<LovePlusShopProductButton>();
        private LovePlusWindowFrame money, window;
        private LovePlusItemDetailCard detail;
        private Text balance, pageLabel;
        private LovePlusTexturedButton accept;
        private GameObject modal;
        private bool closed, busy;
        private int page, generation;
        private int? selected;
        public GameObject Root { get; }
        public int Page => page;

        public LovePlusShopMenuPanel(GameObject root, Font font, Content content, Style style = Style.Activity)
        {
            Root = root != null ? root : throw new ArgumentNullException(nameof(root));
            this.font = font ?? throw new ArgumentNullException(nameof(font));
            this.content = content ?? throw new ArgumentNullException(nameof(content));
            if (content.Products == null || content.Balance == null || content.IsCurrent == null ||
                content.Choose == null || content.Cancel == null) throw new ArgumentException("Incomplete shop input model.");
            LovePlusUiOverlayLayer.Apply(Root);
            Root.AddComponent<LayoutObserver>().Changed = Layout;
            Build();
        }
        private bool Current => !closed && !busy && Root != null && Root.activeInHierarchy && content.IsCurrent();
        private void Build()
        {
            ClearPage(); selected = null;
            money = LovePlusWindowFrame.Create(Root.transform, "Shop Balance Window", LovePlusWindowStyle.TelephonePlus,
                Vector2.zero, new Vector2(228, 30));
            Label(money.transform, "Balance Caption", "持有金钱：", 12, new Vector2(-44, 0), new Vector2(100, 24)).alignment = TextAnchor.MiddleLeft;
            balance = Label(money.transform, "Balance", content.Balance().ToString(), 21, new Vector2(72, 0), new Vector2(62, 26));
            balance.color = Blue; balance.alignment = TextAnchor.MiddleRight;
            var skin = LovePlusShopUiAssets.Load(content.ShopIndex);
            detail = new LovePlusItemDetailCard(Root.transform, font, "Shop", skin.Detail, skin.DetailUv, skin.DetailBounds,
                LovePlusShopUiAssets.Texture("ShopPanel02_line"), LovePlusShopUiAssets.Texture("ShopPanel_Dot"), skin.TitleColor);
            window = LovePlusWindowFrame.Create(Root.transform, "Shop Products Window", LovePlusWindowStyle.InventoryPatternRounded,
                Vector2.zero, new Vector2(228, 270));
            for (var i = page * 4; i < Math.Min(content.Products.Count, (page + 1) * 4); i++)
            {
                var index = i;
                var card = Button(window.transform, "Product " + i, content.Products[i].Name, Vector2.zero,
                    new Vector2(96, 96), () => Select(index), 10);
                cards.Add(LovePlusShopProductButton.Attach(card, skin, content.Products[i].CategoryLabel, content.Products[i].Artwork));
            }
            if (content.Products.Count == 0)
                Label(window.transform, "Shop Empty", "今天没有可购买的商品。", 12, Vector2.zero, new Vector2(200, 60));
            pageLabel = Label(window.transform, "Shop Page", $"{page + 1:00} / {Math.Max(1, (content.Products.Count + 3) / 4):00}", 12,
                Vector2.zero, new Vector2(100, 22));
            if (content.Products.Count > 4)
            {
                Arrow("Previous", false, () =>
                { page = (page + (content.Products.Count + 3) / 4 - 1) % ((content.Products.Count + 3) / 4); Build(); });
                Arrow("Next", true, () =>
                { page = (page + 1) % ((content.Products.Count + 3) / 4); Build(); });
            }
            accept = Footer("Confirm", "确定", false, OpenConfirmation); accept.interactable = false;
            Footer("Cancel", "取消", true, () => { busy = true; content.Cancel(); });
            Layout(); Root.transform.SetAsLastSibling();
        }
        private LovePlusTexturedButton Button(Transform parent, string name, string text, Vector2 position,
            Vector2 size, Action action, int fontSize = 13)
        {
            var stamp = generation;
            LovePlusTexturedButton control = null;
            control = LovePlusTexturedButton.Create(parent, font, content.ButtonPrefix + " " + name, text,
                position, size, () =>
                {
                    if (Current && modal == null && stamp == generation && control != null && control.IsInteractable()) action();
                }, fontSize: fontSize);
            buttons.Add(control); return control;
        }
        private LovePlusTexturedButton Footer(string name, string text, bool left, Action action)
        {
            var stamp = generation;
            LovePlusTexturedButton control = null;
            control = LovePlusTexturedButton.CreateArced(Root.transform, font, content.ButtonPrefix + " " + name, text,
                Vector2.zero, left, () =>
                {
                    if (Current && modal == null && stamp == generation && control != null && control.IsInteractable()) action();
                });
            var rect = (RectTransform)control.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = left ? Vector2.zero : new Vector2(1, 0);
            buttons.Add(control); return control;
        }
        private void Arrow(string name, bool right, Action action)
        {
            var stamp = generation; Button control = null;
            control = LovePlusChevronButton.Create(window.transform, content.ButtonPrefix + " " + name, Vector2.zero, right, () =>
            {
                if (Current && modal == null && stamp == generation && control != null && control.IsInteractable()) action();
            });
            buttons.Add(control);
        }
        private void Select(int index)
        {
            selected = index;
            for (var i = 0; i < cards.Count; i++) cards[i].Selected = page * 4 + i == index;
            var product = content.Products[index];
            var description = product.Owned ? (string.IsNullOrEmpty(product.Description) ? "（已持有）" : product.Description + "\n（已持有）") : product.Description;
            detail.Show(product.Name, description, product.Price);
            balance.text = content.Balance().ToString(); accept.interactable = !product.Owned; Layout();
        }
        private void OpenConfirmation()
        {
            if (!selected.HasValue) return;
            var index = selected.Value; var stamp = generation;
            modal = Rect("Shop Confirmation Overlay", Root.transform).gameObject;
            var full = (RectTransform)modal.transform;
            full.anchorMin = Vector2.zero; full.anchorMax = Vector2.one; full.offsetMin = full.offsetMax = Vector2.zero;
            modal.AddComponent<Image>().color = new Color(1, 1, 1, .25f);
            var ownModal = modal;
            var dialog = LovePlusInformationDialog.Create(modal.transform, font, "Shop Purchase Confirmation", Vector2.zero);
            dialog.ShowConfirmation(content.Products[index].Name + "\n购买。确定吗？", () =>
            {
                if (!Current || stamp != generation || selected != index || modal != ownModal || ownModal == null) return;
                busy = true;
                if (content.Choose(index)) return;
                busy = false;
                if (closed || modal == null) return;
                balance.text = content.Balance().ToString();
                dialog.ShowAcknowledgement("持有金钱不足。", () =>
                { if (Current && stamp == generation && modal == ownModal) CloseConfirmation(); });
            }, () => { if (Current && stamp == generation && modal == ownModal) CloseConfirmation(); });
        }
        private void CloseConfirmation()
        {
            if (modal == null) return;
            foreach (var control in modal.GetComponentsInChildren<Button>(true)) control.onClick.RemoveAllListeners();
            modal.SetActive(false); DestroyObject(modal); modal = null;
        }
        private void Layout()
        {
            if (closed || money == null) return;
            var size = ((RectTransform)Root.transform).rect.size;
            var width = Mathf.Min(280, Mathf.Max(200, size.x - 12));
            Place(money.rectTransform, 2, width, 30);
            const float detailTop = 40f, footer = 42f;
            var detailHeight = Mathf.Min(width * detail.VisibleSize.y / detail.VisibleSize.x,
                Mathf.Max(1, size.y - detailTop - footer - 138));
            Place(detail.Rect, detailTop, width, detailHeight);
            var frameHeight = Mathf.Clamp(size.y - detailTop - detailHeight - 8 - footer, 130, 230);
            Place(window.rectTransform, size.y - footer - frameHeight, width, frameHeight);
            var cardWidth = (width - 42) / 2; var cardHeight = Mathf.Min(112, (frameHeight - 54) / 2);
            for (var i = 0; i < cards.Count; i++)
            {
                var rect = (RectTransform)cards[i].transform;
                rect.anchorMin = rect.anchorMax = new Vector2(.5f, 1);
                rect.sizeDelta = new Vector2(cardWidth, cardHeight);
                rect.anchoredPosition = new Vector2((i % 2 == 0 ? -1 : 1) * (cardWidth + 12) / 2, -12 - cardHeight / 2 - i / 2 * (cardHeight + 8));
            }
            pageLabel.rectTransform.anchorMin = pageLabel.rectTransform.anchorMax = new Vector2(.5f, 0);
            pageLabel.rectTransform.anchoredPosition = new Vector2(0, 17);
            foreach (var pair in new[] { ("Previous", -1), ("Next", 1) })
            {
                var node = window.transform.Find(content.ButtonPrefix + " " + pair.Item1) as RectTransform;
                if (node == null) continue;
                node.anchorMin = node.anchorMax = new Vector2(.5f, 0); node.anchoredPosition = new Vector2(pair.Item2 * (width / 2 - 27), 18);
            }
        }
        private Text Label(Transform parent, string name, string value, int size, Vector2 position, Vector2 dimensions)
        {
            var text = Rect(name, parent).gameObject.AddComponent<Text>();
            text.rectTransform.anchoredPosition = position; text.rectTransform.sizeDelta = dimensions;
            LovePlusFonts.Bind(text, font); text.text = value; text.fontSize = size; text.color = Ink;
            text.alignment = TextAnchor.MiddleCenter; text.raycastTarget = false; text.supportRichText = false;
            text.resizeTextForBestFit = true; text.resizeTextMinSize = 9; text.resizeTextMaxSize = size; return text;
        }
        private static RectTransform Rect(string name, Transform parent)
        { var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>(); rect.SetParent(parent, false); return rect; }
        private static void Place(RectTransform rect, float top, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, 1); rect.pivot = new Vector2(.5f, .5f);
            rect.sizeDelta = new Vector2(width, height); rect.anchoredPosition = new Vector2(0, -top - height / 2);
        }
        private void ClearPage()
        {
            generation++; CloseConfirmation();
            foreach (var control in buttons) if (control != null) control.onClick.RemoveAllListeners();
            buttons.Clear(); cards.Clear();
            for (var i = Root.transform.childCount - 1; i >= 0; i--)
            { var child = Root.transform.GetChild(i).gameObject; child.SetActive(false); DestroyObject(child); }
        }
        public void Dispose()
        {
            if (closed) return;
            closed = true; generation++;
            CloseConfirmation();
            foreach (var control in buttons) if (control != null) control.onClick.RemoveAllListeners();
            buttons.Clear();
            if (Root != null) { Root.SetActive(false); DestroyObject(Root); }
        }
        private static void DestroyObject(GameObject value)
        { if (Application.isPlaying) UnityEngine.Object.Destroy(value); else UnityEngine.Object.DestroyImmediate(value); }
        private sealed class LayoutObserver : MonoBehaviour
        { public Action Changed; private void OnRectTransformDimensionsChange() => Changed?.Invoke(); }
    }
}
