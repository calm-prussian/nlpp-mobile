using System;
using System.Collections.Generic;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Gift preview and confirmation. Only the host commits the native selection.</summary>
    public sealed class LovePlusGiftSelectionPanel : IDisposable
    {
        private readonly Func<bool> current;
        private readonly Action<int?> submit;
        private readonly LovePlusLoverItemInventory inventory;
        private readonly LovePlusFriendMailTextCatalog text;
        private readonly Font font;
        private readonly LovePlusInventoryPanelUi detail;
        private readonly Dictionary<int, LovePlusOptionMenuItem> rows = new Dictionary<int, LovePlusOptionMenuItem>();
        private readonly GameObject controls;
        private readonly LovePlusTexturedButton confirm;
        private int? selected;
        private bool disposed;
        public GameObject Root { get; }

        public LovePlusGiftSelectionPanel(Transform parent, Font font, IReadOnlyList<int> candidates,
            LovePlusLoverItemInventory inventory, Func<bool> current, Action<int?> submit)
        {
            this.font = font;
            this.inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
            this.current = current ?? throw new ArgumentNullException(nameof(current));
            this.submit = submit ?? throw new ArgumentNullException(nameof(submit));
            text = LovePlusFriendMailTextCatalog.LoadFromResources();
            Root = Rect("Calling Date Gift", parent).gameObject;
            Stretch((RectTransform)Root.transform);
            LovePlusUiOverlayLayer.Apply(Root);
            Root.AddComponent<Image>().color = Color.clear;
            detail = Root.AddComponent<LovePlusInventoryPanelUi>();
            var title = Rect("Gift Instruction", Root.transform);
            title.anchorMin = title.anchorMax = new Vector2(.5f, .88f);
            title.sizeDelta = new Vector2(220, 32);
            var heading = title.gameObject.AddComponent<Text>();
            LovePlusFonts.Bind(heading, font); heading.text = "请选择要带给她的礼物";
            heading.fontSize = 13; heading.alignment = TextAnchor.MiddleCenter;
            heading.color = new Color32(48, 66, 69, 255); heading.raycastTarget = false;
            var frame = LovePlusWindowFrame.Create(Root.transform, "Gift Inventory Window",
                LovePlusWindowStyle.InventoryPattern, Vector2.zero);
            var frameRect = (RectTransform)frame.transform;
            frameRect.anchorMin = new Vector2(.035f, .22f); frameRect.anchorMax = new Vector2(.965f, .82f);
            frameRect.offsetMin = frameRect.offsetMax = Vector2.zero;
            var viewport = Rect("Gift Viewport", frameRect); Stretch(viewport);
            viewport.offsetMin = new Vector2(7, 8); viewport.offsetMax = new Vector2(-7, -8);
            viewport.gameObject.AddComponent<Image>().color = Color.clear;
            viewport.gameObject.AddComponent<RectMask2D>();
            var content = Rect("Gift Content", viewport);
            content.anchorMin = new Vector2(0, 1); content.anchorMax = Vector2.one; content.pivot = new Vector2(.5f, 1);
            content.sizeDelta = new Vector2(0, candidates.Count * 48 + 4);
            Canvas.ForceUpdateCanvases();
            for (var i = 0; i < candidates.Count; i++)
            {
                var item = candidates[i];
                var row = LovePlusOptionMenuItem.Create(content, font, "Calling Date Gift " + item,
                    text.Resolve(0x0404, item), new Vector2(0, -26 - i * 48), () => Preview(item),
                    Mathf.Max(30, viewport.rect.width - 4), TextAnchor.MiddleCenter);
                var rect = (RectTransform)row.transform; rect.anchorMin = rect.anchorMax = new Vector2(.5f, 1);
                rows.Add(item, row);
            }
            var scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.content = content; scroll.viewport = viewport; scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped; scroll.scrollSensitivity = 24;
            controls = Rect("Gift Controls", Root.transform).gameObject; Stretch((RectTransform)controls.transform);
            var back = LovePlusTexturedButton.CreateArced(controls.transform, font, "Gift Cancel", "返回",
                Vector2.zero, arcOnRight: true, onClick: () => Choose(null));
            var backRect = (RectTransform)back.transform;
            backRect.anchorMin = backRect.anchorMax = backRect.pivot = Vector2.zero;
            confirm = LovePlusTexturedButton.CreateArced(controls.transform, font, "Gift Confirm", "确定",
                Vector2.zero, arcOnRight: false, onClick: () => { if (selected.HasValue) Choose(selected); });
            var confirmRect = (RectTransform)confirm.transform;
            confirmRect.anchorMin = confirmRect.anchorMax = confirmRect.pivot = new Vector2(1, 0);
            confirm.interactable = false;
        }

        private bool IsCurrent => !disposed && Root != null && Root.activeInHierarchy && current();

        private void Preview(int item)
        {
            if (!IsCurrent) return;
            selected = item;
            foreach (var pair in rows) pair.Value.Selected = pair.Key == item;
            confirm.interactable = true;
            var metadata = LovePlusInventoryPresentationCatalog.Resolve(6, item);
            var description = text.Resolve((ushort)metadata.DescriptionTable, metadata.DescriptionEntry);
            if (inventory.TryReadPurchaseRecord(item, out _, out var month, out var day) && month > 0)
                description += "\n" + month + "月" + day + "日 购买";
            var footer = inventory.TryReadStatus(item, out var status) ? LovePlusInventoryDetailRules.GiftFooter(status) : -1;
            controls.SetActive(false);
            detail.ShowDetail(font, text.Resolve(0x0404, item), description,
                footer < 0 ? "" : text.Resolve(0x040d, footer), metadata.Artwork,
                closed: () => { if (IsCurrent) controls.SetActive(true); }, confirmed: () => Choose(item));
        }

        private void Choose(int? item)
        {
            if (!IsCurrent) return;
            submit(item);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (Root == null) return;
            Root.SetActive(false);
            UnityEngine.Object.Destroy(Root);
        }

        private static RectTransform Rect(string name, Transform parent)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false); return rect;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }
    }
}
