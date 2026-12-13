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
    public static class LovePlusLoverInventoryUiSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        public static void RunFromCommandLine()
        {
            var host = new GameObject("Inventory UI Test"); host.SetActive(false);
            var canvas = new GameObject("Inventory Canvas", typeof(RectTransform), typeof(Canvas));
            var directory = Path.Combine(Path.GetTempPath(), "loveplus-inventory-ui-" + Guid.NewGuid().ToString("N"));
            try
            {
                var demo = host.AddComponent<LovePlusDemoBootstrap>();
                Set(demo, "canvas", canvas.GetComponent<Canvas>());
                Set(demo,"safeAreaRoot",canvas.GetComponent<RectTransform>());
                Set(demo,"uiFont",LovePlus.Content.LovePlusResources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular"));
                var persistent = new LovePlusPersistentSession(new LovePlusJsonSaveStore(directory));
                persistent.Progression.LoverMode.CompleteConfession(0,persistent.Progression.Relationship(0),
                    new LovePlusOriginalCalendarDate(2012,4,9,LovePlusOriginalCalendarDateSeed.Id));
                persistent.Progression.OpeningProfile.SetRoomStyle(1);
                Set(demo,"persistentSession",persistent);
                Set(demo,"gallerySaveRoot",directory);
                var inventory=persistent.Progression.LoverMode.Inventory;
                var received=new LovePlusLoverReceivedGiftState(persistent.ScenarioState);
                var clock=LovePlusLoverDateStageRules.Clock.FromDateTime(new DateTime(2012,4,15));
                received.Receive(inventory,42,clock);received.SetStatus(42,17);received.Receive(inventory,59,clock);
                var before=JsonConvert.SerializeObject(persistent.ScenarioState.CaptureSnapshot());
                var expectedInventory=inventory.Copy(); expectedInventory.MarkViewed(42,true);
                var catalog=LovePlusFriendMailTextCatalog.LoadFromResources();
                Invoke(demo,"ShowLoverInventory");
                var receivedTab=Panel(demo).GetComponentsInChildren<Button>().Single(b=>b.transform.parent.name=="Inventory Tab 0");
                receivedTab.onClick.Invoke();
                Need(Panel(demo).GetComponentsInChildren<ScrollRect>().Length==1,"Received items must use one continuous scroll list");
                var names=Panel(demo).GetComponentsInChildren<Button>().Select(b=>b.transform.parent.name).Where(name=>name==catalog.Resolve(0x40a,42)||name==catalog.Resolve(0x40a,59)).ToArray();
                Need(names.SequenceEqual(new[]{catalog.Resolve(0x40a,59),catalog.Resolve(0x40a,42)}),"Received gifts lost original descending ownership order");
                Button(demo,catalog.Resolve(0x40a,42)).onClick.Invoke();
                var detail=Panel(demo).GetComponentsInChildren<Text>().Single(t=>t.name=="Detail").text;
                Need(detail==catalog.Resolve(0x40d,15),"Received-gift detail must show only the original status, without an appended receipt date");
                Need(Panel(demo).GetComponent<LovePlusInventoryPanelUi>().HasDetail,"Received gift did not use the shared detail overlay");
                Button(demo,"关闭").onClick.Invoke();
                Panel(demo).GetComponentsInChildren<Button>().Single(b=>b.transform.parent.name=="Inventory Tab 1").onClick.Invoke();
                Need(!Panel(demo).GetComponentsInChildren<Text>().Any(t=>t.text=="持有 ▾"||t.text=="全部分类 ▾"),"Removed filters reappeared");
                Need(before==JsonConvert.SerializeObject(persistent.ScenarioState.CaptureSnapshot())&&
                    JsonConvert.SerializeObject(expectedInventory)==JsonConvert.SerializeObject(inventory),
                    "Viewing a gift changed data beyond its native NEW record");
                var loaded=new LovePlusPersistentSession(new LovePlusJsonSaveStore(directory));
                Need(loaded.TryLoad()&&!loaded.Progression.LoverMode.Inventory.IsReceivedNew(42)&&
                    loaded.Progression.LoverMode.Inventory.IsReceivedNew(59),"Detail did not persist only the viewed gift's NEW record");
                Invoke(demo,"StopLoverInventoryUi");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host); UnityEngine.Object.DestroyImmediate(canvas);
                if(Directory.Exists(directory)) Directory.Delete(directory,true);
            }
            Debug.Log("LOVEPLUS_LOVER_INVENTORY_UI_OK: category tabs, continuous received list, original order/status with no added dates, shared detail and isolated NEW save/reload. No rendered-frame claim.");
        }
        private static GameObject Panel(LovePlusDemoBootstrap demo)=>(GameObject)typeof(LovePlusDemoBootstrap).GetField("loverInventoryRoot",Private).GetValue(demo);
        private static Button Button(LovePlusDemoBootstrap demo,string label)=>Panel(demo).GetComponentsInChildren<Button>().Single(b=>b.transform.parent.name==label);
        private static void Set(LovePlusDemoBootstrap demo,string name,object value)=>typeof(LovePlusDemoBootstrap).GetField(name,Private).SetValue(demo,value);
        private static void Invoke(LovePlusDemoBootstrap demo,string name)=>typeof(LovePlusDemoBootstrap).GetMethod(name,Private).Invoke(demo,null);
        private static void Need(bool value,string message){if(!value)throw new InvalidOperationException(message);}
    }
}
