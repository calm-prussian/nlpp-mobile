using System;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private void ShowLoverFoodCollection(int page)
        {
            StopLoverInventoryUi();
            loverInventoryRoot = CreateLoverRoomPage("Food Collection", "物品列表");
            AddInventoryTabs(2);
            try
            {
                loverInventoryText ??= LovePlusFriendMailTextCatalog.LoadFromResources();
                var entries = LovePlusFoodCollection.Read(persistentSession.ScenarioState);
                SetInventoryListMessage(entries.Count, "还没有用餐记录。");
                for (var index = 0; index < entries.Count; index++)
                {
                    var item = entries[index];
                    CreateInventoryRow(loverInventoryRoot.transform, loverInventoryText.Resolve(0x6300, item.Food),
                        Vector2.zero, () => ShowLoverFoodCollectionDetail(item.Index, 0),
                        persistentSession.ScenarioState.ReadBitFlag(LovePlusFoodCollection.ViewedFlag(item.Index)) != 0)
                        .name = "Food Collection " + item.Food;
                }
            }
            catch (Exception error)
            {
                SetInventoryListMessage(0, error.Message);
            }
            AddInventoryBackButton();
        }

        private void ShowLoverFoodCollectionDetail(int index, int page)
        {
            if (!LovePlusFoodCollection.Open(persistentSession.ScenarioState, index, out var item))
            { ShowLoverFoodCollection(page); return; }
            MarkBrowsingViewFlagDirty("inventory-food-viewed");
            ShowInventoryDetail(loverInventoryText.Resolve(0x6300, item.Food),
                loverInventoryText.Resolve(0x6301, item.Food), "", null, hasFoodPreview: true);
            InventoryPanelUi().ShowFoodPreview(persistentSession.Progression.LoverMode.Inventory,
                (uint)persistentSession.Progression.LoverMode.GirlId, item.Food,
                startupContentScan?.Status == System.Threading.Tasks.TaskStatus.RanToCompletion ? startupContentScan.Result : null, importBudget);
        }
    }
}
