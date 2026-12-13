using System;
using System.Linq;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static bool testFoodCollection;
        private static int foodCollectionStage;

        public static void RunFoodCollectionFromCommandLine()
        {
            Run(false, inventory: true);
            testFoodCollection = true;
            foodCollectionStage = 0;
        }

        private static void InitializeFoodCollectionFixture(LovePlusPersistentSession persistent)
        {
            // Actual879 meal producer, before the initial fixture save. This is
            // collection UI acceptance, not a claim of natural meal reachability.
            foreach (var food in new uint[] {236, 237, 238, 239, 240})
                LovePlusLoverFoodRecord.Record(persistent.ScenarioState, 1, food, 11, 1, 99, 7);
            persistent.ScenarioState.WriteBitFlag(LovePlusFoodCollection.ViewedFlag(4), 1);
        }

        private static void TickFoodCollection(LovePlusPersistentSession persistent)
        {
            var panel = Get<GameObject>("loverInventoryRoot");
            Require(panel != null && panel.activeInHierarchy, "Food collection panel is not visible.");
            bool ClickNamed(string name)
            {
                var button = panel.GetComponentsInChildren<Button>().SingleOrDefault(value => value.name == name);
                Require(button != null && button.IsInteractable(), "Missing available collection button: " + name);
                return TryClick(button);
            }
            var entries = LovePlusFoodCollection.Read(persistent.ScenarioState);
            Require(entries.Select(entry => entry.Food).SequenceEqual(new ushort[] {1,236,237,238,239,240}),
                "Collection changed actual879 ownership/order.");
            if (foodCollectionStage == 0 || foodCollectionStage == 1)
            {
                var tab=panel.GetComponentsInChildren<Button>().Single(b=>b.transform.parent.name=="Inventory Tab 2");
                if(!TryClick(tab)) return; foodCollectionStage=2;
            }
            else if (foodCollectionStage == 2 || foodCollectionStage == 3)
            {
                Require(panel.name=="Food Collection" && panel.GetComponentInChildren<ScrollRect>().content.childCount==6,
                    "Collection must contain all recorded items without pagination.");
                Capture("food-collection-scroll");
                if(!ClickNamed("Food Collection 239")) return; foodCollectionStage=4;
            }
            else if (foodCollectionStage == 4)
            {
                Require(panel.GetComponent<LovePlusInventoryPanelUi>().HasDetail, "Actual food239 detail did not open.");
                var text = LovePlusFriendMailTextCatalog.LoadFromResources();
                Require(panel.GetComponentsInChildren<Text>().Any(value => value.text == text.Resolve(0x6300,239)) &&
                    panel.GetComponentsInChildren<Text>().Any(value => value.text == text.Resolve(0x6301,239)),
                    "Original collection name/description is absent.");
                Require(!panel.GetComponentsInChildren<Text>().Any(value=>value.name=="Detail"), "Original food footer must stay hidden.");
                Require(panel.GetComponentInChildren<LovePlusInventoryFoodPreview>()!=null,"Food preview missing.");
                Require(persistent.ScenarioState.ReadBitFlag(LovePlusFoodCollection.ViewedFlag(4)) == 0,
                    "Opening detail did not clear original viewed bit.");
                Capture("food-collection-detail");
                if (!ClickPanelButton(panel, "关闭")) return;
                foodCollectionStage = 5;
            }
            else if (foodCollectionStage == 5 || foodCollectionStage == 6)
            {
                Require(panel.GetComponentInChildren<ScrollRect>().content.childCount==6,"Detail lost its original scroll list.");
                foodCollectionStage=7;
            }
            else
            {
                if (!ClickNamed("Back Button")) return;
                Require(Get<GameObject>("loverHomeRoot").activeInHierarchy, "Collection did not return to actual Home.");
                Require(persistent.TryLoad(), "Collection saved document could not reload.");
                var restored = LovePlusFoodCollection.Read(persistent.ScenarioState);
                Require(restored.Select(entry => entry.Food).SequenceEqual(new ushort[]{1,236,237,238,239,240}) &&
                    restored[4].Month == 11 && restored[4].Day == 1 &&
                    persistent.ScenarioState.ReadBitFlag(LovePlusFoodCollection.ViewedFlag(4)) == 0,
                    "Disk reload lost collection/date/viewed state.");
                Debug.Log("LOVEPLUS_FOOD_COLLECTION_GRAPHICS_OK: actual Home/tab/scroll/detail clicks, original879 fixture, original text/hidden footer, rendered list and save/reload.");
                Finish();
            }
        }
    }
}
