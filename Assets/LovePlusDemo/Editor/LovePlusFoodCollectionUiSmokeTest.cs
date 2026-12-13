using System;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusFoodCollectionUiSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        public static void RunFromCommandLine()
        {
            var host = new GameObject("Food Collection Test"); host.SetActive(false);
            var canvas = new GameObject("Food Collection Canvas", typeof(RectTransform), typeof(Canvas));
            var directory = Path.Combine(Path.GetTempPath(), "loveplus-food-collection-" + Guid.NewGuid().ToString("N"));
            try
            {
                var demo = host.AddComponent<LovePlusDemoBootstrap>();
                Set(demo, "canvas", canvas.GetComponent<Canvas>());
                Set(demo, "safeAreaRoot", canvas.GetComponent<RectTransform>());
                Set(demo, "uiFont", LovePlus.Content.LovePlusResources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular"));
                var persistent = new LovePlusPersistentSession(new LovePlusJsonSaveStore(directory));
                persistent.Progression.LoverMode.CompleteConfession(0, persistent.Progression.Relationship(0),
                    new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                persistent.Progression.OpeningProfile.SetRoomStyle(1);
                Set(demo, "persistentSession", persistent);
                Set(demo, "gallerySaveRoot", directory);
                var state = persistent.ScenarioState;
                foreach (var food in new uint[] { 236, 237, 238, 239, 240 })
                    LovePlusLoverFoodRecord.Record(state, 1, food, 11, 1, 99, 7);
                state.WriteBitFlag(LovePlusFoodCollection.ViewedFlag(4), 1);
                var inventoryBefore = JsonConvert.SerializeObject(persistent.Progression.LoverMode.Inventory);
                var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
                Invoke(demo, "ShowLoverInventory");
                Panel(demo).GetComponentsInChildren<Button>().Single(b=>b.transform.parent.name=="Inventory Tab 2").onClick.Invoke();
                Need(Panel(demo).name == "Food Collection", "Collection is not reachable from actual category tab.");
                var scroll=Panel(demo).GetComponentInChildren<ScrollRect>();
                Need(scroll!=null && scroll.content.childCount==6,"Collection must display all six recorded foods without pages");
                scroll.verticalNormalizedPosition=.3f;
                var scrollPosition=scroll.content.anchoredPosition;
                Need(before == JsonConvert.SerializeObject(state.CaptureSnapshot()), "Scrolling the list mutated state.");
                NamedButton(demo, "Food Collection 239").onClick.Invoke();
                Need(Panel(demo).name == "Food Collection" && Panel(demo).GetComponent<LovePlusInventoryPanelUi>().HasDetail,
                    "Actual recorded food button did not open the shared detail overlay.");
                var catalog = LovePlusFriendMailTextCatalog.LoadFromResources();
                Need(Panel(demo).GetComponentsInChildren<Text>().Any(t => t.text == catalog.Resolve(0x6301, 239)), "Original description not displayed.");
                Need(!Panel(demo).GetComponentsInChildren<Text>().Any(t => t.name=="Detail"), "Food footer must be hidden");
                Need(Panel(demo).GetComponentInChildren<LovePlusInventoryFoodPreview>()!=null,"Food detail did not request original model presentation");
                Need(state.ReadBitFlag(LovePlusFoodCollection.ViewedFlag(4)) == 0, "Actual detail did not clear original read bit.");
                var loaded = new LovePlusPersistentSession(new LovePlusJsonSaveStore(directory));
                Need(loaded.TryLoad(), "Detail did not save a reloadable document.");
                Need(loaded.ScenarioState.ReadBitFlag(LovePlusFoodCollection.ViewedFlag(4)) == 0 &&
                    LovePlusFoodCollection.Read(loaded.ScenarioState).Count == 6, "Disk reload lost collection or viewed bit.");
                Need(inventoryBefore == JsonConvert.SerializeObject(persistent.Progression.LoverMode.Inventory), "Collection mutated gift inventory.");
                LabelButton(demo, "关闭").onClick.Invoke();
                Need(!Panel(demo).GetComponent<LovePlusInventoryPanelUi>().HasDetail, "Closing retained the detail overlay.");
                Need(ReferenceEquals(scroll,Panel(demo).GetComponentInChildren<ScrollRect>()), "Closing detail recreated the list and lost its scroll position.");
                Need(scroll.enabled && scroll.content.anchoredPosition==scrollPosition,"Closing detail changed the saved scroll position.");
                Panel(demo).GetComponentsInChildren<Button>().Single(b=>b.transform.parent.name=="Inventory Tab 1").onClick.Invoke();
                Invoke(demo, "StopLoverInventoryUi");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host); UnityEngine.Object.DestroyImmediate(canvas);
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
            Debug.Log("LOVEPLUS_FOOD_COLLECTION_UI_OK: category/scroll/detail clicks, original879 data, hidden date/status, model request, disk save/reload and return. No rendered-frame claim.");
        }
        private static GameObject Panel(LovePlusDemoBootstrap demo) => (GameObject)typeof(LovePlusDemoBootstrap).GetField("loverInventoryRoot", Private).GetValue(demo);
        private static Button NamedButton(LovePlusDemoBootstrap demo, string name) => Panel(demo).GetComponentsInChildren<Button>().Single(b => b.name == name);
        private static Button LabelButton(LovePlusDemoBootstrap demo, string name) => Panel(demo).GetComponentsInChildren<Button>().Single(b => b.transform.parent.name == name);
        private static void Set(LovePlusDemoBootstrap demo, string name, object value) => typeof(LovePlusDemoBootstrap).GetField(name, Private).SetValue(demo, value);
        private static void Invoke(LovePlusDemoBootstrap demo, string name) => typeof(LovePlusDemoBootstrap).GetMethod(name, Private).Invoke(demo, null);
        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
