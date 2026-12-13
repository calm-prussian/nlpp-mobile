using System;
using System.IO;
using System.Linq;
using LovePlus.Content;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverShopOriginalScriptSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var root = Environment.GetEnvironmentVariable("LOVEPLUS_EXTERNAL_CONTENT_ROOT") ??
                Path.GetFullPath(Path.Combine(Application.dataPath, "..", "build", "LovePlusContentFull", "v1"));
            var scan = LovePlusExternalContentScanner.Scan(root);
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            var loaded = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, 0x1003ab0000000000ul);
            Run(loaded, "buy"); Run(loaded, "cancel"); Run(loaded, "abort"); Run(loaded, "conflict");
            Debug.Log("LOVEPLUS_LOVER_SHOP_ORIGINAL_SCRIPT_OK buy/cancel/abort/conflict/save");
        }
        private static void Run(LovePlusLoadedScenario loaded, string action)
        {
            var progression = new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession(0, progression.Relationship(0), progression.Calendar.OriginalDate);
            var live = new ScenarioGameState();
            LovePlusSharedMapState.InitializeNewPlayer(live); //Explicit fresh fixture, never legacy migration.
            var inventory = progression.LoverMode.Inventory;
            var wallet = progression.LoverMode.Wallet;
            var before = JsonConvert.SerializeObject(live.CaptureSnapshot());
            var transaction = new LovePlusLoverShopTransaction(live, inventory, wallet);
            transaction.State.WriteGlobal(10, 102); // Actual p936 shop9 caller argument.
            using (var player = new LovePlusScenarioPlayerSession(loaded))
            {
                var commands = player.CreateCommandRegistry();
                LovePlusLoverShopSession.Register(commands);
                var runtime = new ScenarioRuntime(transaction.State, commands,
                    new SceneDataPresentationDispatchHandler(loaded.Presentations, player.Presentation), loaded.Scripts);
                var shop = new LovePlusLoverShopSession(transaction.Inventory, new DateTime(2026, 10, 16, 12, 0, 0), 0,
                    _ => LovePlusFriendSpotHistory.ReadLevel(transaction.State, 302),
                    transaction.State.ReadU8Flag(0x0400081e), 1f, transaction.Wallet.TrySpend, _ => { });
                LovePlusLoverShopSession.Attach(runtime, shop);
                var status = runtime.Start(loaded.ScenarioObject);
                var shopping = false; var item = -1; var price = 0;
                for (var step = 0; status == ScenarioRuntimeStatus.Suspended && step < 2048; step++)
                {
                    var ticket = runtime.PendingTicket;
                    if (ticket.Label == "lover-item-shop")
                    {
                        Require(!shopping, "unexpected repeated shop request"); shopping = true;
                        if (action == "cancel") shop.Cancel();
                        else
                        {
                            var index = Enumerable.Range(0, shop.Offers.Count).First(i => shop.Offers[i].ItemId == 10);
                            item = shop.Offers[index].ItemId; price = shop.Price(index);
                            Require(shop.Purchase(index), "original offered product should be affordable");
                        }
                        Require(inventory.CountOwned() == 0 && wallet.balance == 50 &&
                            JsonConvert.SerializeObject(live.CaptureSnapshot()) == before, "pending shop leaked live state");
                        if (action == "abort")
                        {
                            var rejected = false;
                            try { transaction.Commit(runtime); } catch (InvalidOperationException) { rejected = true; }
                            Require(rejected && inventory.CountOwned() == 0 && wallet.balance == 50, "abort published a purchase");
                            return;
                        }
                    }
                    status = runtime.Resume(ticket, ticket.Kind == ScenarioTicketKind.Choice ? ticket.EncodeChoiceIndex(0) : 0);
                }
                Require(shopping && status == ScenarioRuntimeStatus.Completed,
                    "original p939 did not finish: " + runtime.Error);
                Require(transaction.State.ReadU8Flag(0x0400081a) == (action == "cancel" ? 0u : 1u),
                    "original p939 did not own the category6 selected-item counter");
                if (action == "conflict")
                {
                    live.WriteU8Flag(0x0400081a, 7);
                    var rejected = false;
                    try { transaction.Commit(runtime); } catch (InvalidOperationException) { rejected = true; }
                    Require(rejected && live.ReadU8Flag(0x0400081a) == 7 && inventory.CountOwned() == 0 && wallet.balance == 50,
                        "conflicting transaction partially published");
                    return;
                }
                transaction.Commit(runtime);
                Require(wallet.balance == 50 - price && inventory.CountStatus(1) == (action == "cancel" ? 0 : 1),
                    "completed purchase lost real inventory/wallet effects");
                if (item >= 0) Require(inventory.owned[item], "selected inventory item missing");
                var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(
                    LovePlusSaveCodec.Capture(progression, live, 1))));
                Require(restored.Progression.LoverMode.Inventory.CountStatus(1) == inventory.CountStatus(1) &&
                    restored.Progression.LoverMode.Wallet.balance == wallet.balance &&
                    restored.ScenarioState.ReadU8Flag(0x0400081a) == live.ReadU8Flag(0x0400081a),
                    "save/restore lost original shop state");
            }
        }
        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
