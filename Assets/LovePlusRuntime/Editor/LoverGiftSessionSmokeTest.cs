using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverGiftSessionSmokeTest
    {
        public static void RunRelatedFromCommandLine()
        {
            RunFromCommandLine();
            LoverCallingDateSmokeTest.RunFromCommandLine();
            LoverCallingDatePublicationSmokeTest.RunFromCommandLine();
            LoverDatePreparationSmokeTest.RunFromCommandLine();
            LoverScriptProcessSmokeTest.RunFromCommandLine();
            LoverHomeRtcSmokeTest.RunFromCommandLine();
            Debug.Log("LOVER_GIFT_RELATED_OK transfer + calling/publication + Date preparation + ScriptProcess + Home RTC");
        }

        public static void RunFromCommandLine()
        {
            VerifyPresentQuery();
            VerifySharedScheduledInventory();
            var effects = JObject.Parse(File.ReadAllText("tools/data/lover_gift_effects_native.json"));
            foreach (var row in effects["appearance"])
            {
                foreach (var before in new[] {0u, uint.MaxValue})
                {
                    var state = new ScenarioGameState(); var a = LovePlusLoverAppearanceState.CreateNew();
                    a.flags_20c = before; a.gift_clothing_310 = 32767; a.gift_clothing_variant_312 = 255; a.gift_clothing_cooldown_318 = 254;
                    LovePlusLoverGiftEffects.Apply(a, state, (uint)row[0], (uint)row[1]);
                    Need(a.flags_20c == ((before | (uint)row[2]) & ~(uint)row[3]) &&
                        a.gift_clothing_310 == (int)row[4] && a.gift_clothing_variant_312 == (int)row[5] &&
                        a.gift_clothing_cooldown_318 == (int)row[6], "Gift4250e8 differs: " + row);
                    Need(state.ReadBitFlag(0x04000123) == (row[7].Any() ? 1u : 0u), "Gift accessory unlock differs");
                }
            }
            var scoreIndex = 0;
            for (uint girl = 0; girl < 3; girl++) for (uint type = 0; type < 4; type++) for (uint item = 0; item < 513; item++)
                Need(LovePlusLoverGiftEffects.Score(girl, type, item) == (int)effects["scores"][scoreIndex++], "Gift score48f824 differs");
            var proof = JObject.Parse(File.ReadAllText("tools/data/lover_gift_session_native.json"));
            foreach (var row in proof["rows"])
            {
                var state = new ScenarioGameState(); var progression = NewLover((int)row["girl"]);
                var lover = progression.LoverMode; var item = (uint)row["item"];
                var history = new LovePlusLoverGiftHistory(state); history.InitializeNewSave();
                lover.Inventory.RecordPurchase((int)item, 2012, 4, 15); lover.Inventory.SetStatus(item, 5); lover.Appearance.flags_20c = 8;
                var date = new LovePlusLoverDateScriptState(); var session = new LovePlusLoverGiftSession(state, lover, date, Clock);
                session.Give(item, (int)row["consume"] != 0, (byte)row["replay"]);
                Need(lover.Inventory.owned[item] == ((int)row["owned"] != 0) &&
                    lover.Inventory.TryReadSecondaryOwned((int)item, out var given) && given == ((int)row["given"] != 0), "Full351 ownership differs");
                Need(lover.Appearance.flags_20c == (uint)row["flags"] &&
                    lover.Appearance.gift_clothing_310 == (int)row["clothing"][0] &&
                    lover.Appearance.gift_clothing_variant_312 == (int)row["clothing"][1] &&
                    lover.Appearance.gift_clothing_cooldown_318 == (int)row["cooldown"], "Full351 appearance differs");
                Need(history.TryReadFirstGift(out var first) && first == (int)row["first"], "Full351 first gift differs");
                Need(history.TryRead(0, out var at) && Hex(at) == (string)row["history"], "Full351 Quest FIFO differs");
                Need(state.ReadBitFlag(0x04000123) == (row["bit_flags"].Any() ? 1u : 0u), "Full351 unlock differs");
            }
            VerifyCommandsAndSave();
            VerifySharedDateInventory();
            VerifySpecialGift();
            Debug.Log("LOVEPLUS_LOVER_GIFT_SESSION_OK: 3078 appearance effects; 6156 scores; " + proof["rows"].Count() +
                " unchanged3e9368 transactions; VM bindings, replay, first gift, FIFO, legacy, atomic rejection and disk save.");
        }

        private static void VerifyPresentQuery()
        {
            var document = JObject.Parse(File.ReadAllText("tools/data/lover_present_item_query_native.json"));
            foreach (var row in document["rows"])
            {
                var cursor = (uint)row["cursor"];
                var pool = new uint[] { 7, 464, 512, 65535 };
                var result = LovePlusLoverGiftSession.ReadPresentItem((bool)row["process"], (byte)row["replay"],
                    (bool)row["datePresent"], (byte)row["recordEnabled"], row["arguments"].Count(), () =>
                    {
                        var value = (bool)row["poolPresent"] && cursor < 4 ? pool[cursor] : 0;
                        cursor = unchecked(cursor + 1); return value;
                    });
                Need(result == (uint)row["result"] && cursor == (uint)row["cursorAfter"], "Original1000 query/cursor differs: " + row);
            }
            foreach (var replay in new byte[] { 0, 1, 2, 255 })
            {
                var state = new ScenarioGameState();
                var commands = LovePlusNativeCommands.CreateDefault(null);
                new LovePlusLoverScriptProcessState(replay).Configure(commands);
                var runtime = new ScenarioRuntime(state, commands);
                foreach (var arguments in new[] { Array.Empty<uint>(), new uint[] { 0 }, new uint[] { uint.MaxValue }, new uint[] { 123, 456 } })
                    Need(LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(1000, arguments)) == 464,
                        "Absent Date present query interpreted its argument or replay mode.");
            }
            foreach (var row in document["selection_rows"])
            {
                var process = new LovePlusLoverScriptProcessState((byte)row["replay"]);
                Need(process.SelectedPresent == 513, "ScriptProcess constructor did not retain original empty selection.");
                //Explicit retained-field fixture, including a non-constructor
                //zero. This is a component input, not a natural gift choice.
                typeof(LovePlusLoverScriptProcessState).GetProperty("SelectedPresent").SetValue(process, (short)row["initial"]);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                if ((bool)row["process"]) process.Configure(commands);
                var state = new ScenarioGameState(); var runtime = new ScenarioRuntime(state, commands);
                var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
                var setter = LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(1063,
                    row["arguments"].Select(value => (uint)value).ToArray()));
                var getter = LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(1064));
                Need(setter == (uint)row["setter"] && getter == (uint)row["getter"] && process.SelectedPresent == (short)row["selected"] &&
                    before == JsonConvert.SerializeObject(state.CaptureSnapshot()), "Original1063/1064 changed selection or persisted a transient field: " + row);
            }
            try
            {
                LovePlusLoverGiftSession.ReadPresentItem(true, 1, true, null, 1);
                throw new Exception("Unknown replay gift record accepted.");
            }
            catch (NotSupportedException) { }
            Debug.Log("LOVER_PRESENT_ITEM_QUERY_OK original=" + document["rows"].Count() + " plus selection=" + document["selection_rows"].Count() + " full VM + unknown replay owner rejection");
        }

        private static void VerifySharedScheduledInventory()
        {
            for (var girl = 0; girl < 3; girl++)
            {
                var state = new ScenarioGameState(); var progression = NewLover(girl);
                new LovePlusLoverGiftHistory(state).InitializeNewSave();
                new LovePlusLoverSpecialItemState(state).InitializeNewSave();
                var lover = progression.LoverMode;
                var items = new LovePlusLoverItemSession(lover.Inventory);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                LovePlusLoverItemSession.Register(commands);
                new LovePlusLoverGiftSession(state, lover, Clock, items.Inventory).Configure(commands);
                var runtime = new ScenarioRuntime(state, commands);
                LovePlusLoverItemSession.Attach(runtime, items);
                LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(351, 464, (uint)girl));
                LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(894, 9, 464, 6));
                Need(items.Inventory.TryReadSecondaryOwned(464, out var given) && given &&
                    lover.Inventory.TryReadSecondaryOwned(464, out var liveGiven) && !liveGiven,
                    "Scheduled sender bypassed its actual item transaction.");
                items.Commit(runtime);
                var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(
                    LovePlusSaveCodec.Capture(progression, state, 1))));
                Need(restored.Progression.LoverMode.Inventory.TryReadSecondaryOwned(464, out given) && given &&
                    restored.Progression.LoverMode.Inventory.GetStatus(464) == 9 &&
                    new LovePlusLoverGiftHistory(restored.ScenarioState).TryReadFirstGift(out var first) && first == 464,
                    "Scheduled gift transfer/status/history was overwritten by item commit or serialization.");
            }
            Debug.Log("LOVER_SCHEDULED_GIFT_OK girls=3 shared transfer/item transaction + formal save roundtrip");
        }

        private static void VerifySharedDateInventory()
        {
            var live = NewLover(0).LoverMode;
            live.Inventory.RecordPurchase(4, 2012, 4, 15);
            var baseline = JsonConvert.SerializeObject(live.CaptureSnapshot());
            var lover = LovePlusLoverModeState.FromSnapshot(live.CaptureSnapshot());
            var state = new ScenarioGameState();
            new LovePlusLoverGiftHistory(state).InitializeNewSave();
            new LovePlusLoverSpecialItemState(state).InitializeNewSave();
            var gift = new LovePlusLoverGiftSession(state, lover, new LovePlusLoverDateScriptState(), Clock);
            var commands = new NativeCommandRegistry(); gift.Configure(commands); LovePlusLoverItemSession.Register(commands);
            var runtime = new ScenarioRuntime(state, commands);
            var items = LovePlusLoverItemSession.AttachForDate(runtime, lover.Inventory);
            Need(ReferenceEquals(items.Inventory, lover.Inventory), "Date item binding created a competing clone");
            LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(894, 5, 4, 6));
            LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(351, 4, 0));
            LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(894, 6, 4, 6));
            LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(914, 4, 6));
            Need(LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(911, 4, 6)) == 0 &&
                lover.Inventory.GetStatus(4) == 6 && lover.Inventory.TryReadSecondaryOwned(4, out var given) && given,
                "Item status/use overwrote the real351 transfer");
            var rejected = false;
            try { items.Commit(runtime); } catch (InvalidOperationException) { rejected = true; }
            Need(rejected, "Nested item session independently published Date inventory");
            var next = new ScenarioRuntime(state, commands);
            LovePlusLoverItemSession.AttachForDate(next, lover.Inventory);
            Need(LoverDateScriptSmokeTest.Execute(next, LoverDateScriptSmokeTest.Call(1004, 4)) ==
                (uint)LovePlusLoverItemCatalog.Group(4), "Next stage lost shared item owner");
            Need(JsonConvert.SerializeObject(live.CaptureSnapshot()) == baseline, "Date item binding modified live inventory");
        }

        private static void VerifyCommandsAndSave()
        {
            var state = new ScenarioGameState(); var progression = NewLover(0); var lover = progression.LoverMode;
            var history = new LovePlusLoverGiftHistory(state);
            Need(!history.TryReadFirstGift(out _) && !history.TryRead(0, out _), "Legacy gift history invented");
            var date = new LovePlusLoverDateScriptState(); var session = new LovePlusLoverGiftSession(state, lover, date, Clock);
            lover.Inventory.RecordPurchase(4, 2012, 4, 15); lover.Inventory.SetStatus(4, 5);
            var commands = new NativeCommandRegistry(); session.Configure(commands); var runtime = new ScenarioRuntime(state, commands);
            LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(351, 0, 4, 0));
            Need(lover.Inventory.owned[4] && history.KnownMask == 0, "Non-consuming VM351 wrote history or consumed");
            LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(351, 4, 0));
            Need(!lover.Inventory.owned[4] && history.KnownMask == 1 && !history.TryReadFirstGift(out _), "VM351 legacy observation differs");
            var reaction = LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(1092, 4, 0));
            Need(reaction == session.Reaction(0, 4) && date.TryReadGiftReaction(out var cached) && cached == reaction, "VM1092 cache differs");
            Need(LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(345, 4, 0)) == reaction, "VM345 differs");
            Need(LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(972, (uint)lover.CharacterType.Value, 0, 4)) == 2 - reaction, "VM972 direction differs");
            session.Configure(commands, 1);
            Need(LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(1092, 512, 0)) == reaction, "Replay lost cached gift reaction");
            var before = JsonConvert.SerializeObject(lover.CaptureSnapshot()); var beforeState = JsonConvert.SerializeObject(state.CaptureSnapshot());
            LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(351, 235, 0));
            Need(before == JsonConvert.SerializeObject(lover.CaptureSnapshot()) && beforeState == JsonConvert.SerializeObject(state.CaptureSnapshot()), "Replay gift mutated live owners");
            session.Configure(commands);
            for (uint i = 0; i < 50; i++) { lover.Inventory.RecordGiven(i, new DateTime(2012, 4, 15), false); lover.Inventory.SetStatus(i, 6); }
            before = JsonConvert.SerializeObject(lover.CaptureSnapshot());
            try { session.Give(235); throw new Exception("Unsupported special unlock silently skipped"); }
            catch (NotSupportedException) { }
            Need(before == JsonConvert.SerializeObject(lover.CaptureSnapshot()), "Rejected special unlock partially mutated inventory");
            var store = new LovePlusJsonSaveStore(Path.Combine(Application.dataPath, "../build/lover-implementation-20261024/gift-session-save"));
            store.Save("gift-session", LovePlusSaveCodec.Capture(progression, state, 1));
            Need(store.TryLoad("gift-session", out var saved), "Gift save missing");
            var restored = LovePlusSaveCodec.Restore(saved);
            Need(JsonConvert.SerializeObject(restored.Progression.LoverMode.Appearance) == JsonConvert.SerializeObject(lover.Appearance), "Appearance gift state not saved");
            var savedHistory = new LovePlusLoverGiftHistory(restored.ScenarioState);
            Need(savedHistory.KnownMask == history.KnownMask && savedHistory.TryRead(0, out var at) && Hex(at) == Hex(Clock()), "Gift clock did not survive disk save");
            var fresh = new LovePlusLoverGiftHistory(new ScenarioGameState()); fresh.InitializeNewSave(); fresh.RecordFirstGift(4); fresh.RecordFirstGift(235);
            Need(fresh.TryReadFirstGift(out var first) && first == 4, "First gift overwritten");
            fresh.Append(Clock()); fresh.Append(Clock()); Need(fresh.TryRead(1, out at) && Hex(at) == Hex(Clock()), "Same-day gift history was deduplicated");
        }
        private static void VerifySpecialGift()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/lover_special_item_native.json"));
            foreach (var row in proof["acquisitions"])
            {
                var state = new ScenarioGameState(); var special = new LovePlusLoverSpecialItemState(state);
                special.InitializeNewSave(); state.WriteNativeValue(LovePlusLoverSpecialItemState.CountKey, (uint)row["before"]);
                foreach (var key in new[] { "first", "second" })
                {
                    special.Acquire((uint)row["item"]); var expected = row[key];
                    Need(special.Count == (uint)expected["count"] && special.Notification == ((int)expected["notify"] != 0), "Special acquisition counter differs");
                    for (uint i = 0; i < 32; i++)
                    {
                        Need(((state.ReadNativeValue(LovePlusLoverSpecialItemState.AcquiredKey + i / 4) >> ((int)(i % 4) * 8)) & 255) == (uint)expected["owned"][(int)i], "Special acquired bank differs");
                        Need(((state.ReadNativeValue(LovePlusLoverSpecialItemState.NewKey + i / 4) >> ((int)(i % 4) * 8)) & 255) == (uint)expected["new"][(int)i], "Special new bank differs");
                    }
                }
            }
            var game = new ScenarioGameState(); var owner = new LovePlusLoverSpecialItemState(game); owner.InitializeNewSave();
            var progression = NewLover(0); var inventory = progression.LoverMode.Inventory;
            for (uint i = 0; i < 50; i++) { inventory.RecordGiven(i, new DateTime(2012, 4, 15), false); inventory.SetStatus(i, 6); }
            var session = new LovePlusLoverGiftSession(game, progression.LoverMode, new LovePlusLoverDateScriptState(), Clock);
            session.Give(235, false); Need(owner.Count == 0, "Non-consuming gift triggered special unlock");
            session.Give(235); Need(owner.TryOwns(47, out var owned) && owned && owner.TryIsNew(47, out var isNew) && isNew && owner.Count == 1 && owner.Notification, "Fifty-gift unlock missing");
            session.Give(236); Need(owner.Count == 1, "Repeated threshold check incremented special count");
            var store = new LovePlusJsonSaveStore(Path.Combine(Application.dataPath, "../build/lover-implementation-20261024/gift-session-save"));
            store.Save("gift-special", LovePlusSaveCodec.Capture(progression, game, 1)); Need(store.TryLoad("gift-special", out var saved), "Special gift save missing");
            var restored = new LovePlusLoverSpecialItemState(LovePlusSaveCodec.Restore(saved).ScenarioState);
            Need(restored.TryOwns(47, out owned) && owned && restored.TryIsNew(47, out isNew) && isNew && restored.Count == 1 && restored.Notification, "Special gift owner did not survive save");
        }

        private static LovePlusProgressionState NewLover(int girl)
        {
            var p = new LovePlusProgressionState();
            p.LoverMode.CompleteConfession(girl, p.Relationship((uint)girl), new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
            return p;
        }
        private static LovePlusLoverDateStageRules.Clock Clock() => new LovePlusLoverDateStageRules.Clock
            { year = 2012, month = 4, day = 15, weekday = 0, hour = 12, minute = 34, second = 56, millisecond = 789 };
        private static string Hex(LovePlusLoverDateStageRules.Clock at)
        {
            using (var bytes = new MemoryStream()) using (var writer = new BinaryWriter(bytes))
            {
                writer.Write(at.year); writer.Write(at.month); writer.Write(at.day); writer.Write(at.weekday);
                writer.Write(at.hour); writer.Write(at.minute); writer.Write(at.second); writer.Write(at.millisecond);
                return BitConverter.ToString(bytes.ToArray()).Replace("-", "").ToLowerInvariant();
            }
        }
        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
