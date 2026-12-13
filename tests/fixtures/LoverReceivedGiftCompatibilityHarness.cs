using System;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

public static class LoverReceivedGiftCompatibilityHarness
{
    private const uint Birthday = LovePlusLoverReceivedGiftState.AvailabilityKey + 1;
    private const uint Meeting = Birthday + 1;
    private const uint Receipt = LovePlusLoverReceivedGiftState.AvailabilityKey + 16;
    private const uint Status = LovePlusLoverReceivedGiftState.AvailabilityKey + 80;
    private const uint First = LovePlusLoverReceivedGiftState.AvailabilityKey + 144;
    private static readonly LovePlusLoverDateStageRules.Clock Clock = LovePlusLoverDateStageRules.Clock.FromDateTime(new DateTime(2026, 10, 29));
    private static int checks;

    public static void Run(string root, bool native)
    {
        if (native) VerifyNative(root);
        else VerifyPartial();
        Console.WriteLine("RECEIVED_GIFT_" + (native ? "NATIVE" : "PARTIAL") + " checks=" + checks);
    }

    private static void VerifyPartial()
    {
        for (var item = 0; item < 60; item++)
        {
            var state = MarkerOnly(); var history = new LovePlusLoverReceivedGiftState(state);
            Reject(() => history.ReadReceipt(item)); Reject(() => history.ReadStatus(item));
            Reject(() => history.IsFirstReceiptMarked(item));
            if (item < 48) Reject(() => history.ReadEffectCounter(item));
            else Need(history.ReadEffectCounter(item) == 0, "No-effect category3 item gained an effect.");
            var inventory = LovePlusLoverItemInventory.CreateNew();
            history.Receive(inventory, item, Clock);
            Need(inventory.ReadDateAccessoryOwnership(item) && history.ReadReceipt(item) == 0x1d0a1a &&
                state.ReadBitFlag(0x04000699) == 1, "Real receipt did not establish its actual new date/ownership.");
            Need(!state.TryReadNativeValue(First + (uint)item, out _), "Unknown old receipt was declared first.");
            history.SetStatus(item, 17);
            Need(history.ReadStatus(item) == 17 && !state.TryReadNativeValue(Birthday, out _),
                "New birthday status invented the unknown first birthday gift.");
            Need(history.ReadEffectCounter(item) == (item >= 48 ? 0 : item >= 8 && item <= 11 ? 15 : item >= 15 && item <= 17 ? 60 : 30),
                "Real receipt failed to establish its observed effect.");
            Reject(() => history.LatestGift());
            var document = LovePlusSaveCodec.Capture(new LovePlusProgressionState(), state, 1, DateTimeOffset.UnixEpoch);
            var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(document))).ScenarioState;
            Need(Snapshot(restored) == Snapshot(state), "Receipt partial fields changed during serialization.");
        }
        foreach (var key in new[] { LovePlusLoverReceivedGiftState.AvailabilityKey, Birthday, Meeting, Receipt + 20, Status + 40, First + 59 })
        {
            var state = new ScenarioGameState(); state.WriteNativeValue(key, 0); var before = Snapshot(state); var rejected = false;
            try { new LovePlusLoverReceivedGiftState(state).InitializeNewSave(); }
            catch (InvalidOperationException) { rejected = true; }
            Need(rejected && Snapshot(state) == before, "Received-gift constructor overwrote partial fields.");
        }
        var partial = MarkerOnly(); var owner = new LovePlusLoverReceivedGiftState(partial);
        Reject(() => owner.FirstBirthdayGift); Reject(() => owner.AlternateFirstMeeting);
        partial.WriteNativeValue(Receipt + 4, 0); partial.WriteNativeValue(First + 4, 0);
        owner.Receive(LovePlusLoverItemInventory.CreateNew(), 4, Clock);
        Need(owner.IsFirstReceiptMarked(4), "A saved empty date no longer permits an actual first receipt.");
        partial.WriteNativeValue(Birthday, 255); owner.SetStatus(4, 17); owner.SetStatus(5, 17);
        Need(owner.FirstBirthdayGift == 4, "Known birthday sentinel was not written exactly once.");
        var invalidInventory = new LovePlusLoverItemInventory(); var beforeFailure = Snapshot(partial);
        Reject(() => owner.Receive(invalidInventory, 0, Clock));
        Need(Snapshot(partial) == beforeFailure, "Missing accessory ownership mutated receipt/effect state.");
        VerifyQuizAvailability();
    }

    private static void VerifyQuizAvailability()
    {
        var state = new ScenarioGameState(); var stats = new LovePlusLoverStatisticsState(state); stats.InitializeNewSave();
        new LovePlusLoverGiftHistory(state).InitializeNewSave();
        var history = new LovePlusLoverReceivedGiftState(state); history.InitializeNewSave();
        var progression = new LovePlusProgressionState(); var lover = progression.LoverMode;
        lover.CompleteConfession(0, progression.Relationship(0), new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
        Need(LovePlusLoverRelationshipQuiz.IsAvailable(state, lover, new DateTime(2012, 4, 9)), "Fresh empty original quiz inputs became unavailable.");
        var full = state.CaptureSnapshot();
        foreach (var key in new[] { Birthday, Meeting, Receipt, Receipt + 59 })
        {
            var snapshot = state.CaptureSnapshot(); snapshot.native_values = full.native_values.Where(v => v.id != key).ToArray();
            var partial = ScenarioGameState.FromSnapshot(snapshot); var before = Snapshot(partial);
            Need(!LovePlusLoverRelationshipQuiz.IsAvailable(partial, lover, new DateTime(2012, 4, 9)),
                "Incomplete receipt history entered relationship quiz with false answers.");
            Reject(() => LovePlusLoverRelationshipQuiz.RequireAvailable(partial, lover, new DateTime(2012, 4, 9)));
            var quiz = new LovePlusLoverQuizSession { Lover = lover, ProfileConfessionDate = new DateTime(2012, 4, 9) };
            quiz.Initialize(0); quiz.SetCategory(5);
            Reject(() => quiz.Show(partial, null));
            Need(!quiz.HasQuestion, "Unavailable quiz published a partial question.");
            Need(Snapshot(partial) == before, "Quiz availability consumed RNG or repaired old history.");
        }
    }

    private static void VerifyNative(string root)
    {
        var proof = Load(root, "lover_received_gift_native.json");
        var fresh = new ScenarioGameState(); new LovePlusLoverReceivedGiftState(fresh).InitializeNewSave();
        var inventory = LovePlusLoverItemInventory.CreateNew();
        for (var item = 0; item < 60; item++) Compare(fresh, inventory, item, proof["initial"][item]);
        foreach (var row in proof["receipts"])
        {
            var state = new ScenarioGameState(); new LovePlusLoverReceivedGiftState(state).InitializeNewSave();
            inventory = LovePlusLoverItemInventory.CreateNew();
            var registry = new NativeCommandRegistry(); LovePlusLoverItemSession.Register(registry);
            var vm = new ScenarioRuntime(state, registry) { RejectGenericPortableCommands = true };
            LovePlusLoverItemSession.AttachForDate(vm, inventory, new LovePlusLoverDateStageRules.Clock
                { year = (uint)row["year"], month = (byte)row["month"], day = (byte)row["day"] });
            var item = (int)row["item"];
            Call(vm, 352, (uint)item, 3); Compare(state, inventory, item, row["before"]);
            Call(vm, 894, 17, (uint)item, 3); Compare(state, inventory, item, row["after"]);
            Call(vm, 894, 17, (uint)((item + 1) % 60), 3);
            Need(new LovePlusLoverReceivedGiftState(state).FirstBirthdayGift == (byte)row["preserved"], "First birthday receipt overwritten.");
            Need(Call(vm, 911, (uint)item, 3) == 1, "Native category3 ownership getter differs.");
        }
        foreach (var row in proof["ties"])
        {
            var state = new ScenarioGameState(); var history = new LovePlusLoverReceivedGiftState(state); history.InitializeNewSave();
            inventory = LovePlusLoverItemInventory.CreateNew();
            foreach (var item in row["items"].Values<int>()) history.Receive(inventory, item,
                LovePlusLoverDateStageRules.Clock.FromDateTime(new DateTime(2012, 4, 15)));
            Need(history.LatestGift() == (int)row["latest"], "Descending latest-receipt tie rule changed.");
        }
        foreach (var row in proof["decays"])
        {
            var state = new ScenarioGameState(); var before = row["before"].Values<short>().ToArray();
            for (var i = 0; i < before.Length; i++) state.WriteNativeValue(LovePlusOriginalAbilityEffectResolver.ModifierStateKey(i), unchecked((uint)(ushort)before[i]));
            LovePlusOriginalAbilityEffectResolver.AdvanceModifierCounters(state, (int)row["days"]);
            Need(row["after"].Values<short>().SequenceEqual(Enumerable.Range(0, before.Length)
                .Select(i => unchecked((short)state.ReadNativeValue(LovePlusOriginalAbilityEffectResolver.ModifierStateKey(i))))),
                "Original effect expiry arithmetic changed.");
        }
        VerifyQuizNative(root);
    }

    private static ScenarioGameState NewQuizState()
    {
        var state = new ScenarioGameState(); new LovePlusLoverStatisticsState(state).InitializeNewSave();
        new LovePlusLoverGiftHistory(state).InitializeNewSave(); new LovePlusLoverReceivedGiftState(state).InitializeNewSave();
        new LovePlusPlayerAbilityState(state).InitializeOriginalDefaults(); return state;
    }
    private static LovePlusLoverModeState NewLover(int girl)
    {
        var p = new LovePlusProgressionState();
        p.LoverMode.CompleteConfession(girl, p.Relationship((uint)girl),
            new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id)); return p.LoverMode;
    }
    private static void FullQuizHistory(ScenarioGameState state, LovePlusLoverModeState lover, int firstGift = 464)
    {
        var stats = new LovePlusLoverStatisticsState(state); stats.RecordDateStartCounters(0);
        stats.RecordDateLocation(201, LovePlusLoverDateStageRules.Clock.FromDateTime(new DateTime(2012, 12, 31)));
        new LovePlusLoverGiftHistory(state).RecordFirstGift((ushort)firstGift);
        var history = new LovePlusLoverReceivedGiftState(state);
        history.Receive(lover.Inventory, 42, LovePlusLoverDateStageRules.Clock.FromDateTime(new DateTime(2012, 4, 15)));
        history.SetStatus(59, 17);
    }
    private static void Seed(ScenarioGameState state, uint seed)
    {
        var snapshot = state.CaptureSnapshot(); snapshot.random_state_words = new uint[4]; snapshot.random_state_words[0] = seed;
        for (var i = 1; i < 4; i++) snapshot.random_state_words[i] = unchecked(snapshot.random_state_words[i - 1] * 1812433253u + 1);
        state.RestoreSnapshot(snapshot);
    }
    private static void VerifyQuizNative(string root)
    {
        var catalog = JsonConvert.DeserializeObject<LovePlusLoverQuizCatalog>(File.ReadAllText(Path.Combine(
            Path.GetDirectoryName(typeof(LoverReceivedGiftCompatibilityHarness).Assembly.Location), "quiz.json")));
        Func<int, int, string[]> labels = (table, size) => Enumerable.Range(0, size).Select(i => table.ToString("x") + ":" + i).ToArray();
        catalog.months = labels(0x103, 12); catalog.days = labels(0x102, 31); catalog.giftNames = labels(0x404, 513);
        catalog.receivedGiftNames = labels(0x40a, 60); catalog.spotNames = labels(0x301, 200); catalog.rinkoFirstMeeting = new[] { "6106:11", "6106:10" };
        foreach (var question in catalog.relationshipQuestions) for (var i = 0; i < 3; i++)
            question.answers[i] = question.textIds[i + 1] == 65535 ? null : question.tableId.ToString("x") + ":" + question.textIds[i + 1];
        var proof = Load(root, "lover_relationship_quiz_native.json");
        foreach (var row in proof["answers"])
        {
            var state = NewQuizState(); var lover = NewLover((int)row["girl"]);
            FullQuizHistory(state, lover, (int)row["firstgift"]); state.WriteBitFlag(0x8b000000, (uint)row["meeting"]);
            new LovePlusLoverReceivedGiftState(state).BindSharedLoverOwner(lover); Seed(state, (uint)row["seed"]);
            var question = catalog.relationshipQuestions[(int)row["girl"] * 15 + (int)row["index"]];
            var answers = LovePlusLoverRelationshipQuiz.Answers(state, lover, catalog, question, (int)row["count"], new DateTime(2012, 1, 1));
            Need(answers.Take((int)row["count"]).SequenceEqual(row["answers"].Values<string>()) &&
                state.CaptureRandomState().SequenceEqual(row["random_state"].Values<uint>()), "Original dynamic quiz answer/RNG differs.");
        }
        ScenarioGameState selectedState = null;
        foreach (var row in proof["selections"])
        {
            if ((int)row["turn"] == 0)
            { selectedState = NewQuizState(); if ((bool)row["available"]) FullQuizHistory(selectedState, NewLover((int)row["girl"])); Seed(selectedState, 1234); }
            var stats = new LovePlusLoverStatisticsState(selectedState); int index;
            do { index = (int)selectedState.NextRandom(15); }
            while (!LovePlusLoverRelationshipQuiz.IsEligible(selectedState, index) || stats.ContainsQuizQuestion((ushort)(0x500 + index), 9));
            stats.RecordQuizQuestion((ushort)(0x500 + index));
            Need(index == (int)row["index"] && selectedState.CaptureRandomState().SequenceEqual(row["random_state"].Values<uint>()),
                "Original relationship question selection/history/RNG differs.");
        }
    }

    private static void Compare(ScenarioGameState state, LovePlusLoverItemInventory inventory, int item, JToken row)
    {
        var history = new LovePlusLoverReceivedGiftState(state); var receipt = history.ReadReceipt(item);
        Need(inventory.ReadDateAccessoryOwnership(item) == ((int)row["owned"] != 0) &&
            new[] { (byte)receipt, (byte)(receipt >> 8), (byte)(receipt >> 16) }.SequenceEqual(row["record"].Values<byte>()) &&
            history.ReadStatus(item) == (byte)row["status"] && history.IsFirstReceiptMarked(item) == ((int)row["first_receipt"] != 0) &&
            history.FirstBirthdayGift == (byte)row["birthday"] && history.LatestGift() == unchecked((int)(uint)row["latest"]) &&
            history.ReadEffectCounter(item) == (ushort)row["effect"], "Original category3 state differs: " + row);
    }
    private static uint Call(ScenarioRuntime vm, int id, params uint[] args)
    {
        var result = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = 4 };
        var script = new ScenarioObjectIr { index = 0,
            entry_points = new[] { new ScenarioEntryPoint { index = 0, selector = 0, target = "entry" } },
            blocks = new[] { new ScenarioBasicBlock { label = "entry", offset = 0,
                operations = new[] { new ScenarioOperation { op = "call_native", function_id = id, argument_count = args.Length,
                    source_offsets = new[] { 4 }, arguments = args.Select((value, index) => new ScenarioArgument
                        { push_index = index, value = new ScenarioExpression { kind = "constant", value = new JValue(value) } }).ToArray() } },
                state_out = new ScenarioBlockState { accumulator = result, condition_flag = new ScenarioExpression { kind = "constant", value = new JValue(0) } },
                terminator = new ScenarioTerminator { op = "return", value = result } } } };
        Need(vm.Start(script) == ScenarioRuntimeStatus.Completed, "Strict original gift command failed: " + vm.Error);
        return vm.ReturnValue;
    }
    private static ScenarioGameState MarkerOnly()
    { var state = new ScenarioGameState(); state.WriteNativeValue(LovePlusLoverReceivedGiftState.AvailabilityKey, 1); return state; }
    private static JObject Load(string root, string name) => JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data", name)));
    private static string Snapshot(ScenarioGameState state) => JsonConvert.SerializeObject(state.CaptureSnapshot());
    private static void Reject(Action action)
    { var rejected = false; try { action(); } catch (NotSupportedException) { rejected = true; } Need(rejected, "Missing receipt data was treated as saved zero."); }
    private static void Reject<T>(Func<T> query) => Reject(() => { query(); });
    private static void Need(bool value, string message) { checks++; if (!value) throw new InvalidOperationException(message); }
}
