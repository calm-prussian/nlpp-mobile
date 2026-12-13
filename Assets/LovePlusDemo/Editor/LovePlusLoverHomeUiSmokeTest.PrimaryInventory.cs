using System;
using System.Collections.Generic;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static bool testPrimaryInventory;
        private static int primaryInventoryMask, primaryInventoryPhase;
        private static int primaryLastPhase;
        private static string primaryInventoryBaseline;
        private static readonly HashSet<long> primaryPreludeDialogues = new HashSet<long>();
        private static object PrimaryInventoryReport => new { enabled = testPrimaryInventory,
            missingMask = primaryInventoryMask, phase = primaryInventoryPhase, allowanceDialogues = primaryPreludeDialogues.Count };

        public static void RunPrimaryInventoryFromCommandLine()
        {
            RunRoomSubpagesFromCommandLine();
            testPrimaryInventory = true;
            primaryInventoryMask = int.TryParse(Environment.GetEnvironmentVariable("LOVEPLUS_PRIMARY_INVENTORY_UI_MASK"), out var mask) ? mask : 1;
            Require(primaryInventoryMask >= 1 && primaryInventoryMask <= 7, "Invalid missing inventory fixture.");
            primaryInventoryPhase = 0; primaryInventoryBaseline = null;
            primaryLastPhase = -1;
            primaryPreludeDialogues.Clear();
        }

        private static void InitializePrimaryInventory(LovePlusPersistentSession persistent)
        {
            var inventory = persistent.Progression.LoverMode.Inventory;
            inventory.RecordPurchase(17, 2026, 4, 15); inventory.SetStatus(17, 5);
            inventory.RecordGiven(3, new DateTime(2026, 4, 10), false); inventory.SetStatus(3, 6);
        }

        private static LovePlusSaveDocument RemovePrimaryInventoryFields(LovePlusSaveDocument document)
        {
            //Edit only the inventory. Parsing the entire document as JObject
            //would convert exact O-format profile dates into DateTime tokens.
            var inventory = JObject.Parse(JsonConvert.SerializeObject(document.progression.lover_mode.inventory));
            var fields = new[] { "owned", "status", "purchaseRecord" };
            for (var index = 0; index < fields.Length; index++)
                if ((primaryInventoryMask & 1 << index) != 0) inventory.Remove(fields[index]);
            document.progression.lover_mode.inventory = JsonConvert.DeserializeObject<LovePlusLoverItemInventory>(inventory.ToString());
            return document;
        }

        private static void TickPrimaryInventory(LovePlusPersistentSession persistent, GameObject home)
        {
            if (EditorApplication.timeSinceStartup < nextInput) return;
            nextInput = EditorApplication.timeSinceStartup + .2;
            if (primaryLastPhase != primaryInventoryPhase)
            {
                Debug.Log("LOVER_PRIMARY_INVENTORY_UI: mask=" + primaryInventoryMask + " phase=" + primaryInventoryPhase);
                primaryLastPhase = primaryInventoryPhase;
            }
            var root = Get<GameObject>("loverInventoryRoot");
            string Texts(GameObject page) => string.Join("\n", page.GetComponentsInChildren<Text>()
                .Where(value => value.gameObject.activeInHierarchy).Select(value => value.text));
            bool ClickText(GameObject page, string text)
            {
                //Common room buttons keep their Label beside a transparent
                //child hit target. Reuse the existing parent-label locator.
                return ClickPanelButton(page, text);
            }
            if (primaryInventoryPhase == 0)
            {
                if (home == null || !home.activeInHierarchy)
                {
                    if (!Get<bool>("titleLoading") && !roomSubpagesReloaded && Get<GameObject>("titleRoot").activeInHierarchy)
                    {
                        roomSubpagesReloaded = true;
                        Call("StartOrContinueStory", true, true);
                    }
                    var runtime = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
                    Require(runtime?.Status != ScenarioRuntimeStatus.Faulted, "Initial inventory prelude fault: " + runtime?.Error);
                    if (runtime?.PendingTicket?.Kind == ScenarioTicketKind.Dialogue)
                    {
                        var scheduler = Get<LovePlusStoryModeSession>("storyModeSession");
                        Require(scheduler.IsExecutingLoverHomeInterrupt && scheduler.CurrentExecutingEvent?.Token == 0x1000460064000000UL,
                            "Unexpected initial event; do not auto-complete a different activity.");
                        primaryPreludeDialogues.Add(runtime.PendingTicket.Id);
                        Call("OnScenarioAdvance");
                    }
                    return;
                }
                var sd = Get<LovePlusHomeSdPresenter>("loverHomeSd");
                Require(sd != null && sd.LoadError == null, "Partial inventory Home SD failed: " + sd?.LoadError);
                if (!sd.IsReady) return;
                NormalizeRoomSubpageViewport();
                primaryInventoryBaseline = JsonConvert.SerializeObject(persistent.Progression.LoverMode.Inventory);
                Call("ShowLoverInventory"); primaryInventoryPhase = 1; return;
            }
            if (primaryInventoryPhase == 1)
            {
                if (root == null || !root.activeInHierarchy) return;
                if ((primaryInventoryMask & 1) != 0)
                {
                    Require(Texts(root).Contains("缺少物品持有记录"), "Unknown ownership was displayed as empty inventory.");
                    Capture("primary-unknown-ownership");
                    var inventory=persistent.Progression.LoverMode.Inventory;
                    Require(inventory.TryReadGivenDate(3,out var given) && given==new DateTime(2026,4,10),
                        "Removing filters must not erase independent given history.");
                    primaryInventoryPhase = 4;
                }
                else
                {
                    var item = root.GetComponentsInChildren<Button>().FirstOrDefault(value => value.name == "Inventory Gift 17");
                    Require(item != null, "Known held item17 disappeared with unrelated missing data.");
                    Capture("primary-known-ownership");
                    if (TryClick(item)) primaryInventoryPhase = 3;
                }
                return;
            }
            if (primaryInventoryPhase == 3)
            {
                if (root == null || !root.GetComponent<LovePlusInventoryPanelUi>().HasDetail) return;
                var footer=root.GetComponentsInChildren<Text>(true).Single(t=>t.name=="Detail");
                if ((primaryInventoryMask & 2) != 0) Require(!footer.gameObject.activeSelf,"Unknown status became a default footer.");
                Require(!Texts(root).Contains("购入日期"),"Hidden purchase date was reintroduced.");
                Capture("primary-item-detail");
                if (ClickText(root, "关闭")) primaryInventoryPhase = 4;
                return;
            }
            if (primaryInventoryPhase == 4)
            {
                if (root != null && TryClick(root.GetComponentsInChildren<Button>().Single(b=>b.name=="Back Button"))) primaryInventoryPhase = 5;
                return;
            }
            if (primaryInventoryPhase == 5 && home != null && home.activeInHierarchy)
            {
                Require(JsonConvert.SerializeObject(persistent.Progression.LoverMode.Inventory) == primaryInventoryBaseline,
                    "Read-only inventory UI changed known or missing records.");
                persistent.Save(); Require(persistent.TryLoad(), "Partial inventory save failed disk reload.");
                Require(JsonConvert.SerializeObject(persistent.Progression.LoverMode.Inventory) == primaryInventoryBaseline,
                    "UI return/save invented inventory records.");
                primaryInventoryPhase = 6; Capture("primary-home-and-disk-reload"); Finish();
            }
        }
    }
}
