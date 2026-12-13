using System;
using System.Collections.Generic;
using System.Linq;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private GameObject loverInventoryRoot;
        private bool loverInventoryReceived;
        private LovePlusFriendMailTextCatalog loverInventoryText;
        private LovePlusLoverItemSession loverItemSession;

        private bool HasNewLoverInventory()
        {
            var state = persistentSession.ScenarioState;
            var inventory = persistentSession.Progression.LoverMode.Inventory;
            var stock = new LovePlusLoverSharedStock(state, inventory);
            var coupons = new LovePlusLoverCouponInventory(state);
            return state.ReadBitFlag(0x04000699) != 0 ||
                state.ReadBitFlag(0x0400069a) != 0 ||
                inventory?.newGiftItems?.Any(value => value == true) == true ||
                inventory?.newReceivedItems?.Any(value => value == true) == true ||
                stock.HasAnyNew() ||
                coupons.HasAnyNew();
        }

        private void ShowLoverInventory()
        {
            loverInventoryReceived = false;
            ShowLoverInventoryPage();
        }

        private void ShowLoverInventoryPage()
        {
            StopLoverInventoryUi();
            HideLoverHome();
            loverInventoryRoot = CreateLoverRoomPage("Lover Inventory", "物品列表");
            AddInventoryTabs(loverInventoryReceived ? 0 : 1);
            var inventory = persistentSession.Progression.LoverMode.Inventory;
            try
            {
                if (inventory == null) throw new InvalidOperationException("此存档缺少物品记录。");
                loverInventoryText ??= LovePlusFriendMailTextCatalog.LoadFromResources();
                var items = loverInventoryReceived ? ReceivedLoverInventoryItems(inventory)
                    : LovePlusLoverItemCatalog.OwnedItems(inventory);
                if (persistentSession.ScenarioState.ReadBitFlag(0x04000699) != 0)
                {
                    persistentSession.ScenarioState.WriteBitFlag(0x04000699, 0);
                    MarkBrowsingViewFlagDirty("inventory-opened");
                }
                SetInventoryListMessage(items.Count, loverInventoryReceived ? "尚未收到礼物。" : "还没有礼物。可以去商店挑选。");
                foreach (var item in items)
                    CreateInventoryRow(loverInventoryRoot.transform,
                        loverInventoryText.Resolve((ushort)(loverInventoryReceived ? 0x040a : 0x0404), item),
                        Vector2.zero, () => ShowLoverInventoryItem(item),
                        loverInventoryReceived ? inventory.IsReceivedNew(item) : inventory.IsGiftNew(item)).name = "Inventory Gift " + item;
            }
            catch (Exception exception) { SetInventoryListMessage(0, "物品暂时无法显示：" + exception.Message); }
            AddInventoryBackButton();
            loverInventoryRoot.transform.SetAsLastSibling();
        }

        private void ShowLoverInventoryItem(int item)
        {
            if (loverInventoryReceived) { ShowReceivedLoverInventoryItem(item); return; }
            var inventory = persistentSession.Progression.LoverMode.Inventory;
            var metadata = LovePlusInventoryPresentationCatalog.Resolve(6, item);
            var statusKnown = inventory.TryReadStatus(item, out var status);
            var entry = statusKnown ? LovePlusInventoryDetailRules.GiftFooter(status) : -1;
            var footer = entry < 0 ? "" : loverInventoryText.Resolve(0x040d, entry);
            if (statusKnown && (status == 6 || status == 12) &&
                (footer.Contains(loverInventoryText.Resolve(0x0200, 10)) || footer.Contains(loverInventoryText.Resolve(0x0200, 11))))
            {
                if (inventory.TryReadGivenDate(item, out var givenDate) && givenDate.HasValue)
                    footer = BindInventoryDateText(footer, givenDate.Value.Month, givenDate.Value.Day);
                else footer = ""; // Do not infer a missing historical date from a purchase or the current clock.
            }
            var description = loverInventoryText.Resolve((ushort)metadata.DescriptionTable, metadata.DescriptionEntry);
            inventory.MarkViewed(item, false);
            TryPersistBrowsingMutation("inventory-gift-viewed");
            ShowInventoryDetail(loverInventoryText.Resolve(0x0404, item), description, footer, metadata.Artwork);
        }

        private static IReadOnlyList<int> ReceivedLoverInventoryItems(LovePlusLoverItemInventory inventory)
        {
            if (inventory.specialAccessoryOwned == null)
                throw new NotSupportedException("此存档缺少收到礼物的持有记录。");
            var items = new List<int>();
            //Original48f148 traverses category3 from59 down to0.
            for (var item = 59; item >= 0; item--) if (inventory.ReadDateAccessoryOwnership(item)) items.Add(item);
            return items;
        }

        private void ShowReceivedLoverInventoryItem(int item)
        {
            var inventory = persistentSession.Progression.LoverMode.Inventory;
            var metadata = LovePlusInventoryPresentationCatalog.Resolve(3, item);
            var received = new LovePlusLoverReceivedGiftState(persistentSession.ScenarioState);
            var footer = "";
            if (received.TryReadStatus(item, out var status))
            {
                var entry = LovePlusInventoryDetailRules.ReceivedFooter(status);
                footer = entry < 0 ? "" : loverInventoryText.Resolve(0x040d, entry);
            }
            inventory.MarkViewed(item, true);
            TryPersistBrowsingMutation("inventory-received-viewed");
            ShowInventoryDetail(loverInventoryText.Resolve(0x040a, item),
                loverInventoryText.Resolve((ushort)metadata.DescriptionTable, metadata.DescriptionEntry),
                footer, metadata.Artwork);
        }

        private void ConfigureLoverItemRuntime(NativeCommandRegistry commands)
        {
            loverItemSession = null;
            if (!ScheduledLoverProgression.LoverMode.IsActive ||
                ScheduledLoverProgression.LoverMode.Inventory == null) return;
            // Shopping owns a different transaction and must not publish a stale
            // nested clone over the purchase. Replay has no persistent item owner.
            if (!IsScheduledLoverScene &&
                activePlayMode != DemoPlayMode.PostActionReaction &&
                activePlayMode != DemoPlayMode.StoryOpening) return;
            LovePlusLoverItemSession.Register(commands);
            var clock = CurrentLoverScriptTime;
            if (IsDeferredScene)
                loverItemSession = LovePlusLoverItemSession.AttachForDate(scenarioDriver.Runtime,
                    ScheduledLoverProgression.LoverMode.Inventory, LovePlusLoverDateStageRules.Clock.FromDateTime(clock.Value));
            else
            {
                loverItemSession = new LovePlusLoverItemSession(ScheduledLoverProgression.LoverMode.Inventory);
                LovePlusLoverItemSession.Attach(scenarioDriver.Runtime, loverItemSession);
            }
            if (clock.HasValue)
            {
                LovePlusLoverEventGiftSelection.ConfigureDate(commands, loverItemSession.Inventory,
                    ScheduledLoverStory.Profile, () => clock.Value);
                if (IsScheduledLoverScene)
                {
                    new LovePlusLoverGiftSession(scenarioDriver.Runtime.GameState,
                        ScheduledLoverProgression.LoverMode,
                        () => LovePlusLoverDateStageRules.Clock.FromDateTime(clock.Value),
                        loverItemSession.Inventory).Configure(commands);
                    ConfigureScheduledGiftSelection(commands, loverItemSession, clock.Value);
                }
            }
        }

        private void ConfigureScheduledGiftSelection(NativeCommandRegistry commands,
            LovePlusLoverItemSession owner, DateTime clock)
        {
            var runtime = scenarioDriver.Runtime;
            commands.Register(968, context =>
            {
                if (!ReferenceEquals(context.Runtime, runtime) || !ReferenceEquals(scenarioDriver?.Runtime, runtime) ||
                    !ReferenceEquals(loverItemSession, owner))
                    throw new InvalidOperationException("Scheduled gift selection belongs to a retired Process.");
                ScenarioCommandResult ShowGift(bool registered) => registered
                    ? OpenLoverGiftSelection(runtime.GameState, owner.Inventory, () => ReferenceEquals(loverItemSession, owner),
                        (current, submit) => ShowSharedGiftPanel(() => LovePlusLoverGiftSession.GiftCandidates(owner.Inventory), owner.Inventory,
                            submit, current, () => { }))
                    : OpenLoverSelectionWait(968, false, "scheduled-gift",
                    () => ReferenceEquals(loverItemSession, owner), (current, completed) =>
                        ShowSharedGiftPanel(() => LovePlusLoverGiftSession.GiftCandidates(owner.Inventory), owner.Inventory,
                            item => LovePlusLoverGiftSession.SelectGift(runtime.GameState, owner.Inventory, item), current, completed));
                return LovePlusLoverGiftSession.ExecuteSelection(context, owner.Inventory, clock,
                    () => ShowGift(false), () => ShowGift(true));
            }, replace: true);
        }

        private void CommitLoverItemRuntime()
        {
            if (loverItemSession == null || loverItemSession.IsCommitted) return;
            if (IsDeferredScene)
            {
                if (!ReferenceEquals(loverItemSession.Inventory, loverDeferred.Progression.LoverMode.Inventory))
                    throw new InvalidOperationException("Deferred inventory lost its enclosing activity owner.");
                return; //The enclosing deferred transaction alone publishes it.
            }
            loverItemSession.Commit(scenarioDriver.Runtime);
        }

        private void StopLoverInventoryUi()
        {
            StopLoverMediaPlayback();
            ClearLoverPhotoPreview();
            if (loverInventoryRoot == null) return;
            loverInventoryRoot.SetActive(false);
            if (Application.isPlaying) Destroy(loverInventoryRoot);
            else DestroyImmediate(loverInventoryRoot);
            loverInventoryRoot = null;
        }
    }
}
