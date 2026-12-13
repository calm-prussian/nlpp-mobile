using System;
using System.Linq;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private static readonly string[] SharedInventoryNames = { "相机配件", "影音", "活动物品" };
        private static readonly ushort[] SharedInventoryText = { 0x0402, 0x0406, 0x0400 };

        private void ShowLoverInventoryKinds()
        {
            StopLoverInventoryUi();
            loverInventoryRoot = CreateLoverRoomPage("Inventory Kinds", "我的数据");
            AddText("Title", loverInventoryRoot.transform, "物品分类", 18, Ink,
                new Vector2(0, 160), new Vector2(220, 34), TextAnchor.MiddleCenter);
            CreateTextButton(loverInventoryRoot.transform, "礼物", new Vector2(0, 120), ShowLoverInventoryPage)
                .name = "Inventory Kind Gifts";
            for (var category = 0; category < SharedInventoryNames.Length; category++)
            {
                var selected = category;
                CreateTextButton(loverInventoryRoot.transform, SharedInventoryNames[category],
                    new Vector2(0, 75 - category * 45), () => ShowLoverSharedInventory(selected, 0))
                    .name = "Inventory Kind " + category;
            }
            CreateTextButton(loverInventoryRoot.transform, "料理收藏", new Vector2(0, -60),
                () => ShowLoverFoodCollection(0)).name = "Inventory Food Collection";
            CreateSizedTextButton(loverInventoryRoot.transform, "相机装备", new Vector2(-62, -105),
                new Vector2(110, 34), 12, ShowCameraEquipment, buttonOwnsVisuals: true).name = "Inventory Camera Equipment";
            CreateSizedTextButton(loverInventoryRoot.transform, "相册", new Vector2(62, -105),
                new Vector2(110, 34), 12, ShowLoverPhotoAlbum, buttonOwnsVisuals: true).name = "Inventory Photo Album";
            CreateTextButton(loverInventoryRoot.transform, "返回物品", new Vector2(0, -155), ShowLoverInventoryPage);
            FitCollectionPage(loverInventoryRoot);
        }

        private void ShowLoverSharedInventory(int category, int page)
        {
            StopLoverInventoryUi();
            loverInventoryRoot = CreateLoverRoomPage("Shared Inventory", "物品列表");
            AddInventoryTabs(category == 0 ? 3 : category == 1 ? 5 : 4);
            try
            {
                var stock = new LovePlusLoverSharedStock(persistentSession.ScenarioState, persistentSession.Progression.LoverMode.Inventory);
                loverInventoryText ??= LovePlusFriendMailTextCatalog.LoadFromResources();
                var allItems = Enumerable.Range(0, LovePlusLoverSharedStock.Capacity(category));
                var items = allItems.Where(item => stock.TryIsOwned(category, item, out var owned) && owned).ToArray();
                var missing = allItems.Count(item => !stock.TryIsOwned(category, item, out _));
                SetInventoryListMessage(items.Length, missing > 0 ? "此存档缺少部分物品记录。" : "尚未持有这类物品。", missing);
                for (var index = 0; index < items.Length; index++)
                {
                    var item = items[index];
                    CreateInventoryRow(loverInventoryRoot.transform, loverInventoryText.Resolve(SharedInventoryText[category], item),
                        Vector2.zero, () => ShowLoverSharedInventoryItem(category, item, 0), stock.IsNew(category, item))
                        .name = "Inventory Stock " + category + " " + item;
                }
            }
            catch (Exception error)
            {
                SetInventoryListMessage(0, error.Message);
            }
            AddInventoryBackButton();
        }

        private void ShowLoverSharedInventoryItem(int category, int item, int page)
        {
            var stock = new LovePlusLoverSharedStock(persistentSession.ScenarioState, persistentSession.Progression.LoverMode.Inventory);
            if (!stock.TryIsOwned(category, item, out var owned) || !owned) { ShowLoverSharedInventory(category, page); return; }
            var hasRecord = stock.TryReadRecord(category, item, out var record);
            var metadata = LovePlusInventoryPresentationCatalog.Resolve(category, item);
            if (hasRecord)
            {
                stock.MarkViewed(category, item);
                TryPersistBrowsingMutation("inventory-shared-viewed");
            }
            var description = loverInventoryText.Resolve((ushort)metadata.DescriptionTable, metadata.DescriptionEntry);
            var music = category == 1 && LovePlusLoverMediaPlayback.IsMusic(item);
            var footerEntry = LovePlusInventoryDetailRules.SharedFooter(category, item);
            var panel = ShowInventoryDetail(loverInventoryText.Resolve(SharedInventoryText[category], item),
                description, footerEntry < 0 ? "" : loverInventoryText.Resolve(0x040d, footerEntry), metadata.Artwork);
            if (music) AddLoverMediaPlaybackButton(stock, item, panel, new Vector2(0, -91), true);
            else if (category == 1)
            {
                LovePlusMyroomListStyle.TextButton(panel, uiFont, "Inventory Movie Play", "播放影片", new Vector2(0, -91),
                    new Vector2(160, 24), () =>
                    {
                        var message = loverInventoryRoot.GetComponent<LovePlusMyroomSaveDialog>();
                        if (message == null)
                        {
                            message = loverInventoryRoot.AddComponent<LovePlusMyroomSaveDialog>();
                            message.Initialize(loverInventoryRoot.transform, uiFont, () => false, null, null);
                        }
                        message.ShowMessage("原版 3DS 影片文件未包含在离线资源包中，暂不支持播放。");
                    });
            }
        }

        private void ShowLoverCouponInventory()
        {
            StopLoverInventoryUi();
            loverInventoryRoot = CreateLoverRoomPage("Coupon Inventory", "物品列表");
            AddInventoryTabs(6);
            try
            {
                loverInventoryText ??= LovePlusFriendMailTextCatalog.LoadFromResources();
                var coupons = new LovePlusLoverCouponInventory(persistentSession.ScenarioState);
                var owned = new System.Collections.Generic.List<int>();
                if (coupons.IsKnown)
                    for (var item = 0; item < 71; item++)
                        if (coupons.IsOwned(item)) owned.Add(item);
                SetInventoryListMessage(owned.Count, coupons.IsKnown ? "尚未持有优惠券或外出土产。" : "此存档缺少优惠券记录。");
                foreach (var item in owned)
                {
                    var captured = item;
                    var metadata = LovePlusInventoryPresentationCatalog.Resolve(4, captured);
                    var title = loverInventoryText.Resolve((ushort)metadata.NameTable, metadata.NameEntry);
                    CreateInventoryRow(loverInventoryRoot.transform, title, Vector2.zero,
                        () => ShowLoverCouponInventoryItem(captured), coupons.IsNew(captured))
                        .name = "Inventory Coupon " + captured;
                }
            }
            catch (Exception error) { SetInventoryListMessage(0, error.Message); }
            AddInventoryBackButton();
        }

        private void ShowLoverCouponInventoryItem(int item)
        {
            var coupons = new LovePlusLoverCouponInventory(persistentSession.ScenarioState);
            if (!coupons.IsKnown || !coupons.IsOwned(item)) { ShowLoverCouponInventory(); return; }
            var metadata = LovePlusInventoryPresentationCatalog.Resolve(4, item);
            coupons.MarkViewed(item);
            TryPersistBrowsingMutation("inventory-coupon-viewed");
            var title = loverInventoryText.Resolve((ushort)metadata.NameTable, metadata.NameEntry);
            var description = loverInventoryText.Resolve((ushort)metadata.DescriptionTable, metadata.DescriptionEntry);
            var footer = "";
            if (coupons.TryReadAcquiredDate(item, out var acquired))
            {
                footer = $"获得日期：{acquired:yyyy年M月d日}";
                if (item >= 48 && item <= 64)
                {
                    var active = unchecked((uint)(LoverLocalNow.Date - acquired.Date).Days) < 30;
                    footer += active ? "（30日半价有效）" : "（已过30日有效期）";
                }
            }
            ShowInventoryDetail(title, description, footer, metadata.Artwork);
        }

        private void ShowLoverPledgeInventory()
        {
            StopLoverInventoryUi();
            loverInventoryRoot = CreateLoverRoomPage("Pledge Inventory", "物品列表");
            AddInventoryTabs(7);
            try
            {
                loverInventoryText ??= LovePlusFriendMailTextCatalog.LoadFromResources();
                var pledges = new LovePlusLoverPledgeState(persistentSession.ScenarioState);
                var girl = persistentSession.Progression.LoverMode.GirlId;
                var owned = new System.Collections.Generic.List<int>();
                if (pledges.IsKnown)
                    for (var item = 0; item < 20; item++)
                        if (pledges.IsOwned(item)) owned.Add(item);
                SetInventoryListMessage(owned.Count, pledges.IsKnown ? "尚未收到约定卡片。" : "此存档缺少约定记录。");
                foreach (var item in owned)
                {
                    var captured = item;
                    var title = loverInventoryText.Resolve(0x040c, captured + girl * 20);
                    CreateInventoryRow(loverInventoryRoot.transform, title, Vector2.zero,
                        () => ShowInventoryDetail(title, $"与女友立下的约定（好感加成 +{LovePlusLoverPledgeState.Feeling(captured)}）。",
                            $"约定编号 #{captured + 1:00}", null), false)
                        .name = "Inventory Pledge " + captured;
                }
            }
            catch (Exception error) { SetInventoryListMessage(0, error.Message); }
            AddInventoryBackButton();
        }

        private void ShowLoverGivenGiftInventory()
        {
            loverInventoryReceived = false;
            StopLoverInventoryUi();
            loverInventoryRoot = CreateLoverRoomPage("Given Gift Inventory", "物品列表");
            AddInventoryTabs(8);
            try
            {
                var inventory = persistentSession.Progression.LoverMode.Inventory;
                if (inventory == null) throw new InvalidOperationException("此存档缺少物品记录。");
                loverInventoryText ??= LovePlusFriendMailTextCatalog.LoadFromResources();
                var given = new System.Collections.Generic.List<int>();
                for (var item = 0; item < 513; item++)
                    if (inventory.TryReadSecondaryOwned(item, out var wasGiven) && wasGiven)
                        given.Add(item);
                SetInventoryListMessage(given.Count, "尚未送出过礼物。");
                foreach (var item in given)
                {
                    var captured = item;
                    CreateInventoryRow(loverInventoryRoot.transform, loverInventoryText.Resolve(0x0404, captured),
                        Vector2.zero, () => ShowLoverInventoryItem(captured), false)
                        .name = "Inventory Given Gift " + captured;
                }
            }
            catch (Exception error) { SetInventoryListMessage(0, error.Message); }
            AddInventoryBackButton();
        }
    }
}
