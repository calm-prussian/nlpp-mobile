using System;
using System.Linq;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static bool testSharedInventory;
        private static int sharedInventoryCategory;
        private static int sharedMediaPhase;
        private static uint? sharedMediaPrevious;
        private static int[] sharedMediaPreviousSources;


        public static void RunSharedInventoryFromCommandLine() => Run(false, inventory: true);

        private static void TickSharedInventory(LovePlusPersistentSession persistent)
        {
            if (testFoodCollection) { TickFoodCollection(persistent); return; }
            var stock = new LovePlusLoverSharedStock(persistent.ScenarioState, persistent.Progression.LoverMode.Inventory);
            for (var category = 0; category < 3; category++)
                Require(stock.CountOwned(category) == 1 && stock.IsOwned(category, category + 1),
                    "Viewing an inventory category changed its actual ownership.");
            if (stage == 109)
            {
                var todo = Get<GameObject>("todoRoot");
                if (todo == null || !todo.activeInHierarchy || LovePlusMenuSlide.IsPlaying(todo.transform)) return;
                if (!ClickCollection(todo, "Inventory Button")) return;
                stage = 110;
                return;
            }
            if (stage == 117)
            {
                var todo = Get<GameObject>("todoRoot");
                if (todo == null || !todo.activeInHierarchy || LovePlusMenuSlide.IsPlaying(todo.transform)) return;
                if (!ClickCollection(todo, "Back Button")) return;
                stage = 118;
                return;
            }
            if (stage == 118)
            {
                if (Get<GameObject>("loverHomeRoot")?.activeInHierarchy != true) return;
                Require(persistent.TryLoad(), "Inventory checkpoint could not reload.");
                var restored = new LovePlusLoverSharedStock(persistent.ScenarioState, persistent.Progression.LoverMode.Inventory);
                for (var category = 0; category < 3; category++)
                    Require(restored.ReadRecord(category, category + 1) == stock.ReadRecord(category, category + 1),
                        "Viewing stock changed the saved acquisition/ownership record.");
                Debug.Log("LOVEPLUS_SHARED_INVENTORY_UI_OK: Home, three actual stock categories, original names/descriptions/footer visibility, actual CD audio start/stop/back/BGM restore and disk reload.");
                Finish();
                return;
            }
            var panel = Get<GameObject>("loverInventoryRoot");
            if (panel == null || !panel.activeInHierarchy || LovePlusMenuSlide.IsPlaying(panel.transform)) return;
            bool ClickNamed(string name)
            {
                var button = panel.GetComponentsInChildren<Button>().SingleOrDefault(value => value.name == name);
                Require(button != null, "Missing visible inventory action: " + name);
                return TryClick(button);
            }
            if (stage == 110 || stage == 111)
            {
                var arrowName = sharedInventoryCategory == 2 ? "Inventory Tab Previous" : "Inventory Tab Next";
                var control = panel.GetComponentsInChildren<Button>().Single(b => b.transform.parent.name == arrowName);
                if (!TryClick(control)) return;
                var opened = Get<GameObject>("loverInventoryRoot");
                if (opened.GetComponentsInChildren<Button>().Any(b => b.name == "Inventory Stock " + sharedInventoryCategory + " " + (sharedInventoryCategory + 1))) stage = 112;
            }
            else if (stage == 112)
            {
                Require(panel.name == "Shared Inventory", "Stock list did not open.");
                Capture("stock-" + sharedInventoryCategory);
                if (!ClickNamed("Inventory Stock " + sharedInventoryCategory + " " + (sharedInventoryCategory + 1))) return;
                stage = 113;
            }
            else if (stage == 113)
            {
                Require(panel.GetComponent<LovePlusInventoryPanelUi>().HasDetail, "Stock detail did not open.");
                var expected=LovePlusInventoryDetailRules.SharedFooter(sharedInventoryCategory,sharedInventoryCategory+1);
                var footer=panel.GetComponentsInChildren<Text>(true).Single(t=>t.name=="Detail");
                Require(expected<0 ? !footer.gameObject.activeSelf : footer.text==LovePlusFriendMailTextCatalog.LoadFromResources().Resolve(0x40d,expected),
                    "Stock footer differs from original vtable dispatch.");
                var description = panel.GetComponentsInChildren<Text>().Single(value => value.name == "Description");
                Require(description.text == LovePlusFriendMailTextCatalog.LoadFromResources().Resolve(
                    new ushort[] { 0x403, 0x407, 0x401 }[sharedInventoryCategory], sharedInventoryCategory + 1),
                    "Original item description differs.");
                if (sharedInventoryCategory == 1)
                {
                    var audio = Get<UnityScenarioAudioSink>("audioPresentation");
                    var expectedMusic = LovePlusLoverMediaPlayback.MusicSelector(2);
                    if (sharedMediaPhase == 0)
                    {
                        sharedMediaPrevious = audio.ActiveBackgroundMusicSelector;
                        sharedMediaPreviousSources = audio.GetComponentsInChildren<AudioSource>().Select(value => value.GetInstanceID()).ToArray();
                        if (!ClickNamed("Inventory Media Play")) return;
                        sharedMediaPhase = 1;
                        return;
                    }
                    if (sharedMediaPhase == 1)
                    {
                        Require(audio.ActiveBackgroundMusicSelector == expectedMusic, "Music button selected a different native sound.");
                        if (!audio.GetComponentsInChildren<AudioSource>().Any(value => value.isPlaying &&
                            !sharedMediaPreviousSources.Contains(value.GetInstanceID()))) return;
                        Require(panel.GetComponentsInChildren<Text>().Any(value => value.text == "停止播放"), "Music stop action was not visible.");
                        Capture("stock-media-playing");
                        if (!ClickNamed("Inventory Media Play")) return;
                        Require(audio.ActiveBackgroundMusicSelector == sharedMediaPrevious, "Stopping CD did not restore original BGM.");
                        sharedMediaPhase = 2;
                        return;
                    }
                    if (sharedMediaPhase == 2)
                    {
                        if (!ClickNamed("Inventory Media Play")) return;
                        Require(audio.ActiveBackgroundMusicSelector == expectedMusic, "CD could not restart.");
                        sharedMediaPhase = 3;
                        return;
                    }
                }
                Capture("stock-detail-" + sharedInventoryCategory);
                if (!ClickPanelButton(panel, "关闭")) return;
                if (sharedInventoryCategory == 1)
                    Require(Get<UnityScenarioAudioSink>("audioPresentation").ActiveBackgroundMusicSelector == sharedMediaPrevious,
                        "Leaving the CD detail did not stop preview and restore BGM.");
                stage = 114;
            }
            else if (stage == 114)
            {
                if (++sharedInventoryCategory < 3) stage = 111;
                else stage = 115;
            }
            else if (stage == 115)
            {
                if (panel.name == "Lover Inventory") { stage = 116; return; }
                var prev = panel.GetComponentsInChildren<Button>().Single(b => b.transform.parent.name == "Inventory Tab Previous");
                if (!TryClick(prev)) return;
            }
            else
            {
                if (!ClickNamed("Back Button")) return;
                stage = 117;
            }
        }
    }
}
