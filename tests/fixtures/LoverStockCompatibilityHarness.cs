using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

public static class LoverStockCompatibilityHarness
{
    private const uint Stock = 0x4c5a0000, Coupons = 0x4c590000;
    private static readonly DateTime Today = new DateTime(2026, 10, 29, 12, 0, 0);
    private static int checks;
    private static JObject menus;
    public static void Run(string root, bool native)
    {
        menus = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_food_menu_task_native.json")));
        if (native) { VerifyNative(root); VerifyNativeCoupons(root); VerifyShops(false); }
        else { VerifyInitialization(); VerifyPartialStock(); VerifyPartialCoupons(); VerifyShops(true); }
        Console.WriteLine("STOCK_" + (native ? "NATIVE" : "PARTIAL") + " checks=" + checks);
    }
    private static ScenarioGameState Fresh()
    { var state = new ScenarioGameState(); LovePlusLoverSharedStock.InitializeNewPlayer(state); LovePlusLoverCouponInventory.InitializeNewPlayer(state); return state; }
    private static uint Key(int category, int item) => Stock + 0x100 + (uint)(category * 0x100 + item);
    private static int CouponCategory(int item) => (int)menus["coupon_map"].First(row => (int)row[1] == item)[0];

    private static void VerifyInitialization()
    {
        var stockKeys = new[] { Stock }.Concat(Enumerable.Range(0, 3).SelectMany(c => Enumerable.Range(0, LovePlusLoverSharedStock.Capacity(c)).Select(i => Key(c, i))));
        foreach (var key in stockKeys)
        {
            var state = new ScenarioGameState(); state.WriteNativeValue(key, 0); var before = Snapshot(state);
            Reject(() => LovePlusLoverSharedStock.InitializeNewPlayer(state));
            Need(before == Snapshot(state) && !LovePlusRetrospectState.IsOwnerKey(key), "Stock initialization overwrote residual state or changed owner.");
        }
        foreach (var key in new[] { Coupons }.Concat(Enumerable.Range(0, 71).Select(i => Coupons + 0x10 + (uint)i)).Concat(Enumerable.Range(0, 17).Select(i => Coupons + 0x80 + (uint)i)))
        {
            var state = new ScenarioGameState(); state.WriteNativeValue(key, 0); var before = Snapshot(state);
            Reject(() => LovePlusLoverCouponInventory.InitializeNewPlayer(state));
            Need(before == Snapshot(state) && !LovePlusRetrospectState.IsOwnerKey(key), "Coupon initialization overwrote residual state or changed owner.");
        }
        var unrelated = new ScenarioGameState(); unrelated.WriteNativeValue(Stock + 1, 123); unrelated.WriteNativeValue(Coupons + 1, 456);
        LovePlusLoverSharedStock.InitializeNewPlayer(unrelated); LovePlusLoverCouponInventory.InitializeNewPlayer(unrelated);
        Need(unrelated.ReadNativeValue(Stock + 1) == 123 && unrelated.ReadNativeValue(Coupons + 1) == 456, "Initialization touched unrelated namespace gaps.");
    }

    private static void VerifyPartialStock()
    {
        for (var category = 0; category < 3; category++)
        for (var item = 0; item < LovePlusLoverSharedStock.Capacity(category); item++)
        {
            var state = Without(Fresh(), Key(category, item)); var inventory = LovePlusLoverItemInventory.CreateNew();
            if (category == 1) inventory.mediaOwned[item] = true;
            var stock = new LovePlusLoverSharedStock(state, inventory); var before = Fingerprint(state, inventory);
            Need(!stock.TryReadRecord(category, item, out var record) && record == 0, "Missing stock record became known zero.");
            Reject(() => stock.ReadRecord(category, item)); Reject(() => stock.ValidateAcquisition(category, item));
            Reject(() => stock.Acquire(category, item, Today)); Reject(() => stock.Remove(category, item));
            if (category == 1)
                Need(stock.TryIsOwned(1, item, out var owned) && owned && stock.CountOwned(1) == 1, "Independent actual media ownership was discarded with missing date metadata.");
            else
            {
                Need(!stock.TryIsOwned(category, item, out var owned) && !owned, "Unknown ownership became false.");
                Reject(() => stock.IsOwned(category, item)); Reject(() => stock.CountOwned(category));
            }
            Need(before == Fingerprint(state, inventory), "Rejected stock operation changed raw state, flags, inventory or RNG.");
            var restored = new LovePlusLoverSharedStock(RoundTrip(state), inventory.Copy());
            Need(!restored.TryReadRecord(category, item, out _) && restored.TryIsOwned(category, item, out _) == (category == 1), "Partial stock changed across save/clone.");
        }
        var game = Without(Fresh(), Stock); var media = LovePlusLoverItemInventory.CreateNew(); media.mediaOwned[35] = true;
        var owner = new LovePlusLoverSharedStock(game, media);
        Need(!owner.IsKnown && owner.IsOwned(1, 35) && owner.CountOwned(1) == 1 && !owner.TryReadRecord(1, 35, out _), "Known legacy media bank was tied to missing stock metadata marker.");
        foreach (var values in new[] { (bool[])null, new bool[35] })
        {
            var state = Fresh(); var inventory = LovePlusLoverItemInventory.CreateNew(); inventory.mediaOwned = values;
            var stock = new LovePlusLoverSharedStock(state, inventory); var before = Fingerprint(state, inventory);
            Reject(() => stock.Acquire(1, 0, Today)); Reject(() => stock.Remove(1, 0));
            Need(before == Fingerprint(state, inventory), "Absent/malformed media bank was detected after writing metadata.");
        }
    }

    private static void VerifyPartialCoupons()
    {
        for (var item = 0; item < 71; item++)
        {
            var state = Without(Fresh(), Coupons + 0x10 + (uint)item); var owner = new LovePlusLoverCouponInventory(state); var before = Snapshot(state);
            Reject(() => owner.Acquire(item, Today)); Reject(() => owner.AcquireAndApply(item, Today));
            if (item >= 48 && item <= 64) Reject(() => owner.HasDiscount(CouponCategory(item), Today));
            Need(Snapshot(state) == before && !RoundTrip(state).TryReadNativeValue(Coupons + 0x10 + (uint)item, out _), "Missing coupon was filled or effects applied before validation.");
        }
        for (var index = 0; index < 17; index++)
        {
            var state = Without(Fresh(), Coupons + 0x80 + (uint)index); var owner = new LovePlusLoverCouponInventory(state);
            Need(!owner.TryReadCouponEffect(index, out var count) && count == 0, "Missing effect counter became known zero.");
            state.WriteNativeValue(Coupons + 0x80 + (uint)index, 0x1234);
            Need(!owner.TryReadCouponEffect(index, out count) && count == 0, "Unknown effect leaked an authoritative out value.");
            owner.AcquireAndApply(48 + index, Today);
            owner = new LovePlusLoverCouponInventory(RoundTrip(state));
            Need(owner.TryReadCouponEffect(index, out count) && count == 5, "Actual effect assignment incorrectly required old missing counter history.");
        }
        var empty = new ScenarioGameState(); var coupon = new LovePlusLoverCouponInventory(empty); var fingerprint = Snapshot(empty);
        foreach (var row in menus["categories"].Where(row => LovePlusLoverFoodMenuCatalog.CouponItem((int)row[0]) < 48 || LovePlusLoverFoodMenuCatalog.CouponItem((int)row[0]) > 64))
            Need(!coupon.HasDiscount((int)row[0], Today), "Original non-coupon short circuit required unrelated missing inventory.");
        Need(fingerprint == Snapshot(empty), "Discount lookup initialized absent stock.");
        var category = CouponCategory(48); var background = (int)menus["categories"].First(row => (int)row[0] == category)[1];
        var partial = Without(Fresh(), Coupons + 0x10 + 48); var wallet = LovePlusLoverWallet.CreateNew(); wallet.Add(50); var shown = 0;
        var task = new LovePlusLoverFoodMenuSession(partial, wallet, Today, null, _ => shown++); var beforeTask = Snapshot(partial) + JsonConvert.SerializeObject(wallet);
        Reject(() => task.Begin(background, 1));
        Need(task.PendingTicket == null && shown == 0 && beforeTask == Snapshot(partial) + JsonConvert.SerializeObject(wallet), "Unknown coupon opened a food task or spent wallet funds.");
        partial.WriteNativeValue(Coupons + 0x10 + 48, 0); task.Begin(background, 1);
        Need(task.PendingTicket != null && shown == 1 && task.Multiplier == 1, "Failed coupon preflight blocked a later valid retry."); task.Dispose();
    }

    private static void VerifyShops(bool partial)
    {
        foreach (var shopId in new[] { 0, 3, 20 })
        {
            var live = Fresh(); var inventory = LovePlusLoverItemInventory.CreateNew(); var wallet = LovePlusLoverWallet.CreateNew(); wallet.Add(10000);
            var initialBalance = wallet.balance;
            var baseline = Fingerprint(live, inventory) + JsonConvert.SerializeObject(wallet);
            var transaction = new LovePlusLoverShopTransaction(live, inventory, wallet);
            var stock = new LovePlusLoverSharedStock(transaction.State, transaction.Inventory);
            var commands = LovePlusNativeCommands.CreateDefault(null); LovePlusLoverShopSession.Register(commands);
            var runtime = new ScenarioRuntime(transaction.State, commands) { RejectGenericPortableCommands = true }; var spends = 0;
            var shop = new LovePlusLoverShopSession(transaction.Inventory, Today, 0, _ => 3, 20, 1,
                amount => { spends++; return transaction.Wallet.TrySpend(amount); }, _ => { }, stock);
            LovePlusLoverShopSession.Attach(runtime, shop);
            Need(runtime.Start(Program(Call(908, (uint)shopId))) == ScenarioRuntimeStatus.Suspended && runtime.PendingTicket == shop.Ticket, "Shop did not wait for its actual ticket.");
            var category = shopId == 0 ? 1 : shopId == 3 ? 0 : 2;
            var index = Enumerable.Range(0, shop.Offers.Count).First(i => shop.Offers[i].Category == category);
            var item = shop.Offers[index].ItemId; var ticket = shop.Ticket;
            if (partial)
            {
                transaction.State.RestoreSnapshot(Without(transaction.State, Key(category, item)).CaptureSnapshot());
                var before = Fingerprint(transaction.State, transaction.Inventory) + JsonConvert.SerializeObject(transaction.Wallet);
                Reject(() => shop.Purchase(index));
                Need(spends == 0 && ReferenceEquals(shop.Ticket, ticket) && ReferenceEquals(runtime.PendingTicket, ticket) &&
                    before == Fingerprint(transaction.State, transaction.Inventory) + JsonConvert.SerializeObject(transaction.Wallet), "Stock failure occurred after spending or completing the selection.");
                shop.Cancel(); Need(runtime.Resume(ticket, 0) == ScenarioRuntimeStatus.Completed, "Rejected purchase could not cancel its original task.");
                Need(baseline == Fingerprint(live, inventory) + JsonConvert.SerializeObject(wallet), "Cancelled partial shop leaked to the live save.");
            }
            else
            {
                var price = shop.Price(index);
                Need(shop.Purchase(index) && spends == 1 && stock.IsOwned(category, item) && !shop.Purchase(index), "Original stock purchase failed or repeated.");
                Need(baseline == Fingerprint(live, inventory) + JsonConvert.SerializeObject(wallet), "Stock purchase published before END.");
                Need(runtime.Resume(ticket, 0) == ScenarioRuntimeStatus.Completed, "Actual shop result did not return from its wait."); transaction.Commit(runtime);
                Need(wallet.balance == initialBalance - price && new LovePlusLoverSharedStock(live, inventory).IsOwned(category, item), "Completed shop failed wallet/stock publication.");
                Need(Execute(runtime, Call(909)) == (uint)category && Execute(runtime, Call(910)) == (uint)item, "Original shop result pair differs.");
                var p = new LovePlusProgressionState(); p.LoverMode.CompleteConfession(0, p.Relationship(0), new LovePlusOriginalCalendarDate(2012, 4, 8, LovePlusOriginalCalendarDateSeed.Id));
                p.LoverMode.CommitShopPurchase(inventory, wallet);
                var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(p, live, 0, DateTimeOffset.UnixEpoch))));
                Need(new LovePlusLoverSharedStock(restored.ScenarioState, restored.Progression.LoverMode.Inventory).IsOwned(category, item) &&
                    restored.Progression.LoverMode.Wallet.balance == wallet.balance, "Actual purchased stock/media/wallet failed formal save restore.");
            }
        }
    }

    private static void VerifyNative(string root)
    {
        var data = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/shared_stock_native.json")));
        foreach (var row in data["rows"])
        {
            var state = Fresh(); var stock = new LovePlusLoverSharedStock(state, LovePlusLoverItemInventory.CreateNew()); var category = (int)row["category"]; var item = (int)row["item"];
            if ((bool)row["previous"])
            { stock.Acquire(category, item, new DateTime(2004, 1, 2)); state.WriteNativeValue(Key(category, item), state.ReadNativeValue(Key(category, item)) & ~0x2000000u); }
            stock.Acquire(category, item, new DateTime(2026, 10, 25)); CheckRecord(stock.ReadRecord(category, item), row, "");
            Need(stock.CountOwned(category) == (int)row["count"], "Original stock count differs.");
            stock.Remove(category, item); CheckRecord(stock.ReadRecord(category, item), row, "removed_");
        }
        foreach (var row in data["coupons"])
        {
            var state = Fresh(); var owner = new LovePlusLoverCouponInventory(state); var item = (int)row["item"]; var key = Coupons + 0x10 + (uint)item;
            if ((int)row["previous"] > 0)
            { owner.Acquire(item, new DateTime(2004, 1, 2)); if ((int)row["previous"] == 1) state.WriteNativeValue(key, state.ReadNativeValue(key) & ~0x2000000u); }
            owner.Acquire(item, Today); CheckRecord(RoundTrip(state).ReadNativeValue(key), row, "");
        }
        foreach (var row in data["queries"])
        {
            var state = Fresh(); var stock = new LovePlusLoverSharedStock(state, LovePlusLoverItemInventory.CreateNew());
            for (var category = 0; category < 2; category++) for (var item = 0; item < Math.Min((int)row["owned"], LovePlusLoverSharedStock.Capacity(category)); item++) stock.Acquire(category, item, Today);
            var commands = LovePlusNativeCommands.CreateDefault(null); LovePlusLoverShopSession.Register(commands); var runtime = new ScenarioRuntime(state, commands);
            LovePlusLoverShopSession.Attach(runtime, new LovePlusLoverShopSession(LovePlusLoverItemInventory.CreateNew(), Today, 0, _ => 3, 20, 1, _ => true, _ => { }, stock));
            Need(Execute(runtime, Call(891, (uint)row["shop"])) == (uint)row["result"], "Original891 capacity query differs.");
        }
        Console.WriteLine("SHARED_STOCK_NATIVE rows=260 coupons=213 capacity_queries=84");
    }
    private static void VerifyNativeCoupons(string root)
    {
        foreach (var row in menus["coupons"])
        {
            var state = Fresh(); var owner = new LovePlusLoverCouponInventory(state); var category = (int)row["category"]; var item = LovePlusLoverFoodMenuCatalog.CouponItem(category); var now = new DateTime(2026, 10, 15);
            if (item >= 48 && item <= 64) owner.Acquire(item, now.AddDays(-(int)row["delta"]));
            Need(owner.HasDiscount(category, now) == ((float)row["multiplier"] == .5f) && new LovePlusLoverCouponInventory(RoundTrip(state)).HasDiscount(category, now) == owner.HasDiscount(category, now), "Original coupon expiry or formal save differs.");
        }
        var data = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/skip_outing_item_native.json")));
        foreach (var row in data["rows"])
        {
            var state = Fresh(); var owner = new LovePlusLoverCouponInventory(state); var commands = LovePlusNativeCommands.CreateDefault(null);
            owner.ConfigureOutingCommands(commands, () => new DateTime(2026, 10, 25, 12, 0, 0), (byte)row["replay"]); var runtime = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            Execute(runtime, Call(322, unchecked((uint)(int)row["item"])));
            for (var effect = 0; effect < 102; effect++) Need(LovePlusOriginalAbilityEffectResolver.GetModifierCount(state, effect) == (int)row["effects"][effect], "Original322 ability effect differs.");
            for (var effect = 0; effect < 17; effect++) Need(owner.TryReadCouponEffect(effect, out var count) && count == (ushort)row["coupons"][effect], "Original322 coupon effect differs.");
            for (uint item = 0; item < 71; item++)
            {
                var record = state.ReadNativeValue(Coupons + 0x10 + item); var expected = row["records"][(int)item];
                Need((record >> 24 & 1) == (uint)expected["owned"] && (record & 255) == (uint)expected["date"][0] &&
                    (record >> 8 & 255) == (uint)expected["date"][1] && (record >> 16 & 255) == (uint)expected["date"][2], "Original322 coupon receipt differs.");
            }
        }
        Console.WriteLine("COUPON_NATIVE expiry=372 dispatch=150");
    }
    private static void CheckRecord(uint value, JToken row, string prefix)
    { Need((value >> 24 & 1) == (uint)row[prefix + "owned"] && (value >> 25 & 1) == (uint)row[prefix + "new"] &&
        (value & 255) == (uint)row[prefix + "date"][0] && (value >> 8 & 255) == (uint)row[prefix + "date"][1] &&
        (value >> 16 & 255) == (uint)row[prefix + "date"][2], "Original item acquired/new/date record differs."); }
    private static ScenarioOperation Call(int id, params uint[] args) => new ScenarioOperation { op = "call_native", function_id = id, argument_count = args.Length, source_offsets = new[] { 0, 1 },
        arguments = args.Select((v, i) => new ScenarioArgument { push_index = i, value = new ScenarioExpression { kind = "constant", value = v } }).ToArray() };
    private static ScenarioObjectIr Program(ScenarioOperation operation)
    { var result = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = 0 }; return new ScenarioObjectIr { entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
        blocks = new[] { new ScenarioBasicBlock { label = "main", operations = new[] { operation }, state_out = new ScenarioBlockState { accumulator = result, condition_flag = result }, terminator = new ScenarioTerminator { op = "return", value = result } } } }; }
    private static uint Execute(ScenarioRuntime runtime, ScenarioOperation operation)
    { var status = runtime.Start(Program(operation)); Need(status == ScenarioRuntimeStatus.Completed, "Native stock/coupon VM failed: " + runtime.Error); return runtime.ReturnValue; }
    private static ScenarioGameState Without(ScenarioGameState state, uint key)
    { var snapshot = state.CaptureSnapshot(); snapshot.native_values = snapshot.native_values.Where(v => v.id != key).ToArray(); return ScenarioGameState.FromSnapshot(snapshot); }
    private static ScenarioGameState RoundTrip(ScenarioGameState state) => LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(
        LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(new LovePlusProgressionState(), state, 0, DateTimeOffset.UnixEpoch)))).ScenarioState;
    private static string Snapshot(ScenarioGameState state) => JsonConvert.SerializeObject(state.CaptureSnapshot());
    private static string Fingerprint(ScenarioGameState state, LovePlusLoverItemInventory inventory) => Snapshot(state) + JsonConvert.SerializeObject(inventory);
    private static void Reject(Action action)
    { var rejected = false; try { action(); } catch (InvalidOperationException) { rejected = true; } catch (NotSupportedException) { rejected = true; } catch (FormatException) { rejected = true; } Need(rejected, "Missing stock/coupon record was accepted as zero."); }
    private static void Need(bool value, string message) { checks++; if (!value) throw new InvalidOperationException(message); }
}
