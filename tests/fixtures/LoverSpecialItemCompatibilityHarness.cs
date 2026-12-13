using System;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

public static class LoverSpecialItemCompatibilityHarness
{
    private static int checks;
    public static void Run(string root, bool native)
    {
        if (native) VerifyNative(root);
        else VerifyPartial();
        Console.WriteLine("SPECIAL_ITEM_" + (native ? "NATIVE" : "PARTIAL") + " checks=" + checks);
    }

    private static ScenarioGameState Fresh()
    { var state = new ScenarioGameState(); new LovePlusLoverSpecialItemState(state).InitializeNewSave(); return state; }
    private static ScenarioGameState Without(ScenarioGameState state, uint key)
    { var copy = state.CaptureSnapshot(); copy.native_values = copy.native_values.Where(v => v.id != key).ToArray(); return ScenarioGameState.FromSnapshot(copy); }
    private static void VerifyPartial()
    {
        for (uint word = 0; word < 6; word++)
        {
            var item = word * 32 + 1;
            var missingOwned = Without(Fresh(), LovePlusLoverSpecialItemState.AcquiredKey + word);
            var owner = new LovePlusLoverSpecialItemState(missingOwned); var before = Snapshot(missingOwned);
            Need(!owner.TryOwns(item, out _), "Missing ownership word became an empty known bank.");
            Reject(() => owner.Acquire(item)); Need(Snapshot(missingOwned) == before, "Unknown ownership acquisition changed state.");
            var missingNew = Without(Fresh(), LovePlusLoverSpecialItemState.NewKey + word);
            owner = new LovePlusLoverSpecialItemState(missingNew); before = Snapshot(missingNew);
            Need(!owner.TryIsNew(item, out _), "Missing new-item word became a known false flag.");
            Reject(() => owner.Acquire(item)); Need(Snapshot(missingNew) == before, "Acquisition wrote ownership before detecting missing new bank.");
            var missingEnabled = Without(Fresh(), LovePlusLoverSpecialItemState.EnabledKey + word);
            owner = new LovePlusLoverSpecialItemState(missingEnabled); before = Snapshot(missingEnabled);
            Need(!owner.TryEnabled(item, out _), "Missing enabled word became known disabled.");
            Reject(() => owner.Enable(item)); owner.InitializePortableEnabledBank();
            Need(Snapshot(missingEnabled) == before, "Enable or compatibility initialization overwrote partial bank.");
        }
        {
            var state = Without(Fresh(), LovePlusLoverSpecialItemState.CountKey);
            var owner = new LovePlusLoverSpecialItemState(state); var before = Snapshot(state);
            Reject(() => owner.Count); Reject(() => owner.Acquire(46));
            Need(before == Snapshot(state), "Missing acquisition count was inferred as zero or detected after bank writes.");
            state = Without(Fresh(), LovePlusLoverSpecialItemState.NotificationKey); owner = new LovePlusLoverSpecialItemState(state);
            Reject(() => owner.Notification); owner.Acquire(46);
            Need(owner.Notification && owner.Count == 1, "Actual acquisition did not establish its current notification.");
            var owned = Fresh(); new LovePlusLoverSpecialItemState(owned).Acquire(46);
            owned = Without(Without(owned, LovePlusLoverSpecialItemState.CountKey), LovePlusLoverSpecialItemState.NewKey + 1);
            owner = new LovePlusLoverSpecialItemState(owned); before = Snapshot(owned); owner.Acquire(46);
            Need(Snapshot(owned) == before, "Already-owned original short circuit required unrelated missing history.");
        }
        foreach (var key in new[] { LovePlusLoverSpecialItemState.AvailabilityKey, LovePlusLoverSpecialItemState.AcquiredKey + 2,
            LovePlusLoverSpecialItemState.NewKey + 3, LovePlusLoverSpecialItemState.CountKey,
            LovePlusLoverSpecialItemState.NotificationKey, LovePlusLoverSpecialItemState.EnabledAvailabilityKey, LovePlusLoverSpecialItemState.EnabledKey + 7 })
        {
            var state = new ScenarioGameState(); state.WriteNativeValue(key, 0); var before = Snapshot(state);
            var rejected = false; try { new LovePlusLoverSpecialItemState(state).InitializeNewSave(); } catch (InvalidOperationException) { rejected = true; }
            Need(rejected && Snapshot(state) == before, "Special initialization overwrote partial records.");
        }
        {
            var state = new ScenarioGameState(); var owner = new LovePlusLoverSpecialItemState(state);
            owner.InitializePortableEnabledBank(); owner.Enable(191);
            Need(owner.TryEnabled(191, out var enabled) && enabled, "Absent old portable capability no longer initializes.");
            state = Without(state, LovePlusLoverSpecialItemState.EnabledAvailabilityKey); var before = Snapshot(state);
            var rejected = false; try { new LovePlusLoverSpecialItemState(state).InitializePortableEnabledBank(); } catch (InvalidOperationException) { rejected = true; }
            Need(rejected && before == Snapshot(state), "Compatibility initialization erased enabled residual bits.");
        }
        foreach (var missing in new[] { LovePlusLoverSpecialItemState.AcquiredKey + 1, LovePlusLoverSpecialItemState.NewKey + 1,
            LovePlusLoverSpecialItemState.CountKey }) VerifyThresholdFailure(missing);
    }
    private static void VerifyThresholdFailure(uint missing)
    {
        var state = Fresh(); new LovePlusLoverReceivedGiftState(state).InitializeNewSave(); state = Without(state, missing);
        var inventory = LovePlusLoverItemInventory.CreateNew();
        for (var i = 0; i < 9; i++) inventory.specialAccessoryOwned[i] = true;
        var before = Snapshot(state); var inventoryBefore = JsonConvert.SerializeObject(inventory);
        var commands = new NativeCommandRegistry(); LovePlusLoverItemSession.Register(commands);
        var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
        LovePlusLoverItemSession.AttachForDate(vm, inventory, LovePlusLoverDateStageRules.Clock.FromDateTime(new DateTime(2026, 10, 29)));
        Need(vm.Start(Receive(9)) == ScenarioRuntimeStatus.Faulted && Snapshot(state) == before &&
            JsonConvert.SerializeObject(inventory) == inventoryBefore, "Tenth-gift failure mutated receipt, effect or ownership before unlock validation.");
        var progression = new LovePlusProgressionState(); var lover = progression.LoverMode;
        lover.CompleteConfession(0, progression.Relationship(0), new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
        inventory = lover.Inventory;
        for (uint i = 0; i < 50; i++) { inventory.RecordGiven(i, new DateTime(2012, 4, 15), false); inventory.SetStatus(i, 6); }
        var gift = new LovePlusLoverGiftSession(state, lover, new LovePlusLoverDateScriptState(),
            () => LovePlusLoverDateStageRules.Clock.FromDateTime(new DateTime(2026, 10, 29)));
        before = Snapshot(state); inventoryBefore = JsonConvert.SerializeObject(lover.CaptureSnapshot());
        Reject(() => gift.Give(235));
        Need(Snapshot(state) == before && JsonConvert.SerializeObject(lover.CaptureSnapshot()) == inventoryBefore,
            "Fifty-gift failure mutated inventory/appearance before unlock validation.");
    }
    private static void VerifyNative(string root)
    {
        var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_special_item_native.json")));
        foreach (var row in proof["acquisitions"])
        {
            var state = Fresh(); var owner = new LovePlusLoverSpecialItemState(state);
            state.WriteNativeValue(LovePlusLoverSpecialItemState.CountKey, (uint)row["before"]);
            foreach (var key in new[] { "first", "second" }) { owner.Acquire((uint)row["item"]); Compare(state, row[key]); }
        }
        foreach (var row in proof["thresholds"])
        {
            var state = Fresh(); var owner = new LovePlusLoverSpecialItemState(state);
            if ((int)row["already"] != 0) owner.Acquire(47);
            var inventory = LovePlusLoverItemInventory.CreateNew();
            for (uint i = 0; i < (uint)row["count"]; i++)
            { inventory.RecordGiven(i, new DateTime(2012, 4, 15), false); inventory.SetStatus(i, (int)row["status"]); }
            if (owner.PlanGiftUnlock(inventory, uint.MaxValue)) owner.Acquire(47);
            Compare(state, row["after"]);
        }
        foreach (var row in JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_receive_command_native.json")))["thresholds"])
        {
            var count = (int)row["count"]; if (count == 0) continue;
            var state = Fresh(); new LovePlusLoverReceivedGiftState(state).InitializeNewSave(); var special = new LovePlusLoverSpecialItemState(state);
            if ((int)row["already"] != 0) special.Acquire(46);
            var inventory = LovePlusLoverItemInventory.CreateNew();
            for (var i = 0; i < count - 1; i++) inventory.specialAccessoryOwned[i] = true;
            var commands = new NativeCommandRegistry(); LovePlusLoverItemSession.Register(commands);
            var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            LovePlusLoverItemSession.AttachForDate(vm, inventory, LovePlusLoverDateStageRules.Clock.FromDateTime(new DateTime(2026, 11, 1)));
            Need(vm.Start(Receive(count - 1)) == ScenarioRuntimeStatus.Completed && special.TryOwns(46, out var owned) && owned == ((int)row["owned"] != 0),
                "Original tenth-gift threshold/VM changed.");
        }
    }
    private static void Compare(ScenarioGameState state, JToken row)
    {
        var owner = new LovePlusLoverSpecialItemState(state);
        Need(owner.Count == (uint)row["count"] && owner.Notification == ((int)row["notify"] != 0), "Original count/notification differs.");
        for (uint i = 0; i < 32; i++)
            Need(((state.ReadNativeValue(LovePlusLoverSpecialItemState.AcquiredKey + i / 4) >> ((int)(i % 4) * 8)) & 255) == (uint)row["owned"][(int)i] &&
                ((state.ReadNativeValue(LovePlusLoverSpecialItemState.NewKey + i / 4) >> ((int)(i % 4) * 8)) & 255) == (uint)row["new"][(int)i],
                "Original special-item bit banks differ.");
    }
    private static ScenarioObjectIr Receive(int item) => new ScenarioObjectIr { index = 0,
        entry_points = new[] { new ScenarioEntryPoint { index = 0, selector = 0, target = "entry" } },
        blocks = new[] { new ScenarioBasicBlock { label = "entry", offset = 0,
            operations = new[] { new ScenarioOperation { op = "call_native", function_id = 352, argument_count = 2, source_offsets = new[] { 4 },
                arguments = new[] { Argument(0, (uint)item), Argument(1, 0) } } },
            state_out = new ScenarioBlockState { accumulator = new ScenarioExpression { kind = "constant", value = new JValue(0) },
                condition_flag = new ScenarioExpression { kind = "constant", value = new JValue(0) } },
            terminator = new ScenarioTerminator { op = "return", value = new ScenarioExpression { kind = "constant", value = new JValue(0) } } } } };
    private static ScenarioArgument Argument(int index, uint value) => new ScenarioArgument
        { push_index = index, value = new ScenarioExpression { kind = "constant", value = new JValue(value) } };
    private static string Snapshot(ScenarioGameState state) => JsonConvert.SerializeObject(state.CaptureSnapshot());
    private static void Reject(Action action)
    { var rejected = false; try { action(); } catch (NotSupportedException) { rejected = true; } Need(rejected, "Missing special-item fields became zero."); }
    private static void Reject<T>(Func<T> query) => Reject(() => { query(); });
    private static void Need(bool value, string message) { checks++; if (!value) throw new InvalidOperationException(message); }
}
