using System;
using LovePlus.Content;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private void FitCollectionPage(GameObject page)
        {
            // Design coordinates are280x480. Scale content, not the full-screen
            // background, so both240x426 and tall phone safe areas remain usable.
            Canvas.ForceUpdateCanvases();
            var rect = ((RectTransform)safeAreaRoot).rect;
            var scale = Mathf.Min(1f, Mathf.Min(rect.width / 280f, rect.height / 480f));
            foreach (Transform child in page.transform)
            {
                var item = child as RectTransform;
                if (item == null) continue;
                item.anchoredPosition *= scale;
                item.localScale *= scale;
            }
        }

        private void CollectionArt(Transform parent, string group, string name, Vector2 position, Vector2 size)
        {
            var texture = LovePlusResources.Load<Texture2D>("LovePlusDemo/UI/" + group + "/" + name);
            if (texture == null) return;
            var art = CreateRectObject(name, parent);
            SetRect((RectTransform)art.transform, position, size);
            var image = art.AddComponent<RawImage>(); image.texture = texture; image.raycastTarget = false;
        }

        private void AddInventoryTabs(int selected)
        {
            var frame = LovePlusMyroomListStyle.Panel(loverInventoryRoot.transform, "Inventory Panel");
            frame.anchorMin = Vector2.zero; frame.anchorMax = Vector2.one;
            frame.offsetMin = new Vector2(8, 42); frame.offsetMax = new Vector2(-8, -44);
            var parent = frame.transform;
            var tabs = new[] { "已收到", "礼物", "料理", "爱好", "事件", "CD/DVD", "优惠券", "约定", "已送出" };
            // Original 6cd428 category palette; extended tabs cover category4 coupons, category5 pledges, and given gifts.
            var colors = new[]
            {
                new Color32(197, 216, 221, 255), new Color32(239, 216, 175, 255),
                new Color32(246, 242, 188, 255), new Color32(234, 204, 204, 255),
                new Color32(213, 232, 188, 255), new Color32(215, 200, 225, 255),
                new Color32(204, 232, 224, 255), new Color32(242, 212, 226, 255),
                new Color32(228, 218, 198, 255)
            };
            LovePlusMyroomListStyle.Tabs(parent, uiFont, "Inventory Tab Stack", "Inventory Tab ",
                "Inventory Tab Previous", "Inventory Tab Next", new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8 }, selected, tabs, colors,
                SelectInventoryTab, fiveLayerStack: true, arrowActivated: () => PlayUiSoundEffect(0x0100031au));
            foreach (var name in new[] { "Inventory Tab Stack", "Inventory Tab Previous", "Inventory Tab Next" })
            {
                var rect = (RectTransform)parent.Find(name);
                rect.anchorMin = rect.anchorMax = new Vector2(.5f, 1);
                rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, name == "Inventory Tab Stack" ? -20.5f : -20);
            }
            BindRoomSubmenuPressSound(parent.Find("Inventory Tab Previous").GetComponentInChildren<Button>());
            BindRoomSubmenuPressSound(parent.Find("Inventory Tab Next").GetComponentInChildren<Button>());
            var ui = InventoryPanelUi(); ui.PanelColor = colors[selected]; ui.InitializeList(uiFont, frame);
        }

        private void SetInventoryListMessage(int count, string emptyMessage, int missing = 0) =>
            InventoryPanelUi().SetListMessage(count, emptyMessage, missing);

        private Button CreateInventoryButton(Transform parent, string label, Vector2 position,
            Vector2 size, int fontSize, Action action)
            => LovePlusMyroomListStyle.TextButton(parent, uiFont, "Button", label, position, size, action, fontSize);

        private LovePlusInventoryPanelUi InventoryPanelUi()
        {
            var ui = loverInventoryRoot.GetComponent<LovePlusInventoryPanelUi>();
            return ui != null ? ui : loverInventoryRoot.AddComponent<LovePlusInventoryPanelUi>();
        }

        private Button CreateInventoryRow(Transform parent, string label, Vector2 position, Action action, bool isNew = false)
            => InventoryPanelUi().AddRow(uiFont, label, position, isNew, () =>
            {
                PlayUiSoundEffect(0x01000319u);
                action();
            });

        private string BindInventoryDateText(string text, int month, int day) => text
            .Replace(loverInventoryText.Resolve(0x0200, 10), month.ToString())
            .Replace(loverInventoryText.Resolve(0x0200, 11), day.ToString());

        private RectTransform ShowInventoryDetail(string title, string description, string footer, string artwork, bool hasFoodPreview = false)
        {
            return InventoryPanelUi().ShowDetail(uiFont, title, description, footer, artwork, StopLoverMediaPlayback, hasFoodPreview);
        }

        private void AddInventoryBackButton(Action onBack = null, bool playNativeSound = true)
        {
            var button = LovePlusMyroomBackButton.Create(loverInventoryRoot.transform, uiFont, () =>
            {
                if (playNativeSound) PlayUiSoundEffect(0x0100031bu);
                if (onBack != null) onBack();
                else { StopLoverInventoryUi(); OpenLoverTodo(); }
            });
            if (playNativeSound) BindRoomSubmenuPressSound(button);
        }

        private void SelectInventoryTab(int index)
        {
            if (index == 0) { loverInventoryReceived = true; ShowLoverInventoryPage(); }
            else if (index == 1) ShowLoverInventory();
            else if (index == 2) ShowLoverFoodCollection(0);
            else if (index == 6) ShowLoverCouponInventory();
            else if (index == 7) ShowLoverPledgeInventory();
            else if (index == 8) ShowLoverGivenGiftInventory();
            else ShowLoverSharedInventory(index == 3 ? 0 : index == 4 ? 2 : 1, 0);
        }
    }
}
