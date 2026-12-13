using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverPartialShopSmokeTest
    {
        private static readonly string[] Fields = { "owned", "status", "purchaseRecord" };
        private static readonly DateTime Clock = new DateTime(2026, 10, 30, 15, 0, 0);

        public static void RunFromCommandLine()
        {
            var count = 0;
            for (var girl = 0; girl < 3; girl++)
            for (var mask = 1; mask < 8; mask++)
            foreach (var shop in new[] { 0, 3 })
            foreach (var action in new[] { "buy", "cancel", "abort", "conflict" })
            {
                VerifyTransaction(girl, mask, shop, action);
                count++;
            }
            var blocked = 0;
            for (var girl = 0; girl < 3; girl++)
            for (var mask = 1; mask < 8; mask++)
            {
                if ((mask & 4) != 0) { VerifyMixedUnknownCatalog(girl, mask); blocked++; }
                else foreach (var action in new[] { "buy", "cancel", "abort", "conflict" })
                { VerifyTransaction(girl, mask, 20, action); count++; }
            }
            for (var mask = 1; mask < 8; mask++) VerifyGiftPreflight(mask);
            SharedStockSmokeTest.RunFromCommandLine();
            LoverShopOriginalScriptSmokeTest.RunFromCommandLine();
            LoverPrimaryInventorySmokeTest.RunFromCommandLine();
            Debug.Log("LOVER_PARTIAL_SHOP_OK transactions=" + count + " mixedCatalogRejected=" + blocked + " preflight=7 save/clone/buy/cancel/abort/conflict + original shop and stock regressions");
        }

        private static LovePlusLoadedSave PartialSave(int girl, int mask)
        {
            var progression = new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl),
                new LovePlusOriginalCalendarDate(2026, 1, 1, LovePlusOriginalCalendarDateSeed.Id));
            progression.LoverMode.Inventory.RecordPurchase(17, 2026, 4, 15);
            progression.LoverMode.Inventory.SetStatus(17, 5);
            progression.LoverMode.Wallet.Add(10000); //Explicit QA funding, not a new-game default.
            var state = new ScenarioGameState(); LovePlusLoverSharedStock.InitializeNewPlayer(state);
            var captured = LovePlusSaveCodec.Capture(progression, state, 1);
            captured.progression.profile_confession_date = new DateTime(2026, 1, 1).ToString("O");
            JObject document;
            using (var reader = new JsonTextReader(new StringReader(LovePlusSaveCodec.Serialize(captured)))
                { DateParseHandling = DateParseHandling.None }) document = JObject.Load(reader);
            var inventory = (JObject)document.SelectToken("progression.lover_mode.inventory");
            for (var field = 0; field < Fields.Length; field++)
                if ((mask & 1 << field) != 0) inventory.Remove(Fields[field]);
            return LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(document.ToString()));
        }

        private static void VerifyTransaction(int girl, int mask, int shopId, string action)
        {
            var save = PartialSave(girl, mask);
            var lover = save.Progression.LoverMode;
            var inventory = lover.Inventory; var wallet = lover.Wallet; var live = save.ScenarioState;
            var beforeInventory = JsonConvert.SerializeObject(inventory);
            var beforeWallet = JsonConvert.SerializeObject(wallet);
            var beforeState = JsonConvert.SerializeObject(live.CaptureSnapshot());
            var transaction = new LovePlusLoverShopTransaction(live, inventory, wallet);
            var stock = new LovePlusLoverSharedStock(transaction.State, transaction.Inventory);
            var commands = LovePlusNativeCommands.CreateDefault(null); LovePlusLoverShopSession.Register(commands);
            var vm = new ScenarioRuntime(transaction.State, commands) { RejectGenericPortableCommands = true };
            var clock = shopId == 20 ? Clock.AddHours(-3) : Clock;
            var shop = new LovePlusLoverShopSession(transaction.Inventory, clock, girl, _ => 3, 20, 1,
                transaction.Wallet.TrySpend, _ => { }, stock);
            LovePlusLoverShopSession.Attach(vm, shop);
            var status = vm.Start(Program(shopId));
            Need(status == ScenarioRuntimeStatus.Suspended && vm.PendingTicket == shop.Ticket,
                "Known independent shop did not suspend at its real task: girl=" + girl + " mask=" + mask + " shop=" + shopId + " action=" + action + " status=" + status + " error=" + vm.Error);
            var category = shopId == 0 ? 1 : shopId == 3 ? 0 : 2;
            var index = Enumerable.Range(0, shop.Offers.Count).First(i => shop.Offers[i].Category == category);
            var item = shop.Offers[index].ItemId; var price = shop.Price(index); var balance = wallet.balance;
            var ticket = shop.Ticket;
            if (action == "cancel") shop.Cancel();
            else
            {
                Need(shop.Purchase(index) && stock.IsOwned(category, item), "Independent purchase was rejected.");
                Need(!shop.Purchase(index) && transaction.Wallet.balance == balance - price, "Repeated click charged twice.");
            }
            Need(beforeInventory == JsonConvert.SerializeObject(inventory) && beforeWallet == JsonConvert.SerializeObject(wallet) &&
                beforeState == JsonConvert.SerializeObject(live.CaptureSnapshot()), "Pending shop leaked live roots.");
            if (action == "abort")
            {
                RejectCommit(() => transaction.Commit(vm));
                Need(beforeInventory == JsonConvert.SerializeObject(inventory) && beforeWallet == JsonConvert.SerializeObject(wallet) &&
                    beforeState == JsonConvert.SerializeObject(live.CaptureSnapshot()), "Aborted shop published state.");
                return;
            }
            Need(vm.Resume(ticket, 0) == ScenarioRuntimeStatus.Completed, "Shop task did not resume.");
            if (action == "conflict")
            {
                live.WriteU8Flag(0x0400081a, 7);
                var conflict = JsonConvert.SerializeObject(live.CaptureSnapshot());
                RejectCommit(() => transaction.Commit(vm));
                Need(beforeInventory == JsonConvert.SerializeObject(inventory) && beforeWallet == JsonConvert.SerializeObject(wallet) &&
                    conflict == JsonConvert.SerializeObject(live.CaptureSnapshot()), "Conflict partially published purchase.");
                return;
            }
            transaction.Commit(vm); RejectCommit(() => transaction.Commit(vm));
            Need(wallet.balance == balance - (action == "buy" ? price : 0) &&
                new LovePlusLoverSharedStock(live, inventory).IsOwned(category, item) == (action == "buy"),
                "Independent stock and wallet were not published together.");
            VerifyPrimary(beforeInventory, inventory);
            lover.CommitShopPurchase(inventory, wallet);
            VerifyPrimary(beforeInventory, lover.Inventory);
            var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(
                LovePlusSaveCodec.Capture(save.Progression, live, 2))));
            VerifyPrimary(beforeInventory, restored.Progression.LoverMode.Inventory);
            Need(restored.Progression.LoverMode.Wallet.balance == wallet.balance &&
                new LovePlusLoverSharedStock(restored.ScenarioState, restored.Progression.LoverMode.Inventory).IsOwned(category, item) == (action == "buy"),
                "Formal save lost independent stock or wallet.");
            if (action == "cancel") Need(beforeInventory == JsonConvert.SerializeObject(lover.Inventory), "Cancel changed inventory.");
        }

        private static void VerifyMixedUnknownCatalog(int girl, int mask)
        {
            //Shop20 actually also contains category6. Missing its purchase
            //history must still fail; do not hide those products to open it.
            var save = PartialSave(girl, mask); var lover = save.Progression.LoverMode;
            var before = JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(save.Progression, save.ScenarioState, 1, DateTimeOffset.UnixEpoch));
            var transaction = new LovePlusLoverShopTransaction(save.ScenarioState, lover.Inventory, lover.Wallet);
            var commands = LovePlusNativeCommands.CreateDefault(null); LovePlusLoverShopSession.Register(commands);
            var vm = new ScenarioRuntime(transaction.State, commands);
            var stock = new LovePlusLoverSharedStock(transaction.State, transaction.Inventory);
            var shop = new LovePlusLoverShopSession(transaction.Inventory, Clock.AddHours(-3), girl, _ => 3, 20, 1,
                _ => throw new Exception("Unknown mixed catalogue reached spending."), _ => { }, stock);
            LovePlusLoverShopSession.Attach(vm, shop);
            Need(vm.Start(Program(20)) == ScenarioRuntimeStatus.Faulted && vm.Error is NotSupportedException && !shop.IsPending,
                "Mixed shop bypassed required category6 purchase history.");
            Need(before == JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(save.Progression, save.ScenarioState, 1, DateTimeOffset.UnixEpoch)),
                "Unknown mixed catalogue changed live save.");
        }

        private static void VerifyPrimary(string before, LovePlusLoverItemInventory inventory)
        {
            var original = JObject.Parse(before); var current = JObject.Parse(JsonConvert.SerializeObject(inventory));
            foreach (var field in Fields)
                Need(JToken.DeepEquals(original[field], current[field]), "Shop changed known/unknown primary bank: " + field);
        }

        private static void VerifyGiftPreflight(int mask)
        {
            var inventory = LovePlusLoverItemInventory.CreateNew();
            var commands = LovePlusNativeCommands.CreateDefault(null); LovePlusLoverShopSession.Register(commands);
            var state = new ScenarioGameState(); var vm = new ScenarioRuntime(state, commands);
            var spends = 0;
            var shop = new LovePlusLoverShopSession(inventory, Clock, 0, _ => 3, 20, 1, _ => { spends++; return true; }, _ => { });
            LovePlusLoverShopSession.Attach(vm, shop);
            Need(vm.Start(Program(9)) == ScenarioRuntimeStatus.Suspended && shop.Offers.Count > 0, "Gift preflight fixture did not open.");
            if ((mask & 1) != 0) inventory.owned = null;
            if ((mask & 2) != 0) inventory.status = null;
            if ((mask & 4) != 0) inventory.purchaseRecord = null;
            var before = JsonConvert.SerializeObject(inventory); var ticket = shop.Ticket;
            var rejected = false;
            try { shop.Purchase(0); } catch (NotSupportedException) { rejected = true; }
            Need(rejected && spends == 0 && shop.Ticket == ticket && before == JsonConvert.SerializeObject(inventory),
                "Missing gift bank charged or modified pending purchase.");
            shop.Cancel(); Need(vm.Resume(ticket, 0) == ScenarioRuntimeStatus.Completed, "Failed purchase could not cancel.");
        }

        private static ScenarioObjectIr Program(int shop)
        {
            var zero = new ScenarioExpression { kind = "constant", value = 0 };
            return new ScenarioObjectIr { entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock { label = "main", operations = new[] { LoverDateScriptSmokeTest.Call(908, (uint)shop) },
                    state_out = new ScenarioBlockState { accumulator = zero, condition_flag = zero },
                    terminator = new ScenarioTerminator { op = "return", value = zero } } } };
        }
        private static void RejectCommit(Action action)
        { try { action(); } catch (InvalidOperationException) { return; } throw new InvalidOperationException("Invalid shop commit accepted."); }
        private static void Need(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
