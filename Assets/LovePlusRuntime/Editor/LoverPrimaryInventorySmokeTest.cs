using System;
using System.IO;
using System.Linq;
using LovePlus.Content;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverPrimaryInventorySmokeTest
    {
        private static readonly string[] Fields = { "owned", "status", "purchaseRecord" };
        private static readonly DateTime Now = new DateTime(2026, 10, 30, 18, 37, 0);

        public static void RunFromCommandLine()
        {
            var count = 0;
            for (var girl = 0; girl < 3; girl++)
            for (var version = 1; version <= 3; version++)
            foreach (var explicitNull in new[] { false, true })
            for (var mask = 1; mask < 8; mask++)
            {
                var progression = new LovePlusProgressionState();
                progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl),
                    new LovePlusOriginalCalendarDate(2026, 1, 1, LovePlusOriginalCalendarDateSeed.Id));
                var inventory = progression.LoverMode.Inventory;
                inventory.RecordPurchase(17, 2026, 4, 15); inventory.SetStatus(17, 5);
                inventory.secondaryOwned[3] = true; inventory.mediaOwned[5] = true; inventory.specialAccessoryOwned[2] = true;
                var state = new ScenarioGameState();
                new LovePlusLoverReceivedGiftState(state).InitializeNewSave();
                new LovePlusLoverSpecialItemState(state).InitializeNewSave();
                var captured = LovePlusSaveCodec.Capture(progression, state, 1);
                captured.progression.profile_confession_date = new DateTime(2026, 1, 1).ToString("O");
                JObject document;
                using (var reader = new JsonTextReader(new StringReader(LovePlusSaveCodec.Serialize(captured)))
                    { DateParseHandling = DateParseHandling.None }) document = JObject.Load(reader);
                document["schema"] = "loveplus-save-v" + version; document["format_version"] = version;
                var raw = (JObject)document.SelectToken("progression.lover_mode.inventory");
                var before = (JObject)raw.DeepClone();
                for (var field = 0; field < Fields.Length; field++)
                    if ((mask & 1 << field) != 0)
                    {
                        if (explicitNull) raw[Fields[field]] = JValue.CreateNull(); else raw.Remove(Fields[field]);
                    }
                var loaded = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(document.ToString()));
                Need(loaded.Progression.ProfileConfessionDate == new DateTime(2026, 1, 1), "Known profile date changed during partial inventory restoration.");
                inventory = loaded.Progression.LoverMode.Inventory;
                Verify(inventory, mask, before);
                var snapshot = JsonConvert.SerializeObject(inventory);
                Reject(() => inventory.RecordPurchase(5, 2026, 5, 1));
                if ((mask & 3) != 0) Reject(() => LovePlusLoverGiftSession.BeginGiftSelection(inventory, Now));
                else
                {
                    Need(LovePlusLoverGiftSession.GiftCandidates(inventory).SequenceEqual(new[] { 17 }),
                        "Missing purchase history hid a known eligible gift.");
                    LovePlusLoverGiftSession.BeginGiftSelection(inventory, Now);
                }
                Need(snapshot == JsonConvert.SerializeObject(inventory), "Rejected purchase/selector altered known records.");
                if ((mask & 1) != 0)
                {
                    Reject(() => inventory.CountOwned());
                    Reject(() => inventory.RecordGiven(5, Now, true));
                    Need(snapshot == JsonConvert.SerializeObject(inventory), "Failed transfer changed secondary or date history.");
                }
                Need(LovePlusLoverItemCatalog.GivenItems(inventory, -1, out var complete).SequenceEqual(new[] { 3 }) && complete,
                    "Missing primary records hid the independent known given bank.");
                Verify(inventory.Copy(), mask, before);
                var roundtrip = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(
                    LovePlusSaveCodec.Capture(loaded.Progression, loaded.ScenarioState, 2))));
                Verify(roundtrip.Progression.LoverMode.Inventory, mask, before);
                ReceiveIndependently(roundtrip, mask, before);
                count++;
            }
            VerifyMalformedArrays();
            LoverItemSessionSmokeTest.RunFromCommandLine();
            LoverShopSmokeTest.RunFromCommandLine();
            LoverGiftSessionSmokeTest.RunRelatedFromCommandLine();
            Debug.Log("LOVER_PRIMARY_INVENTORY_OK cases=" + count + " v1/v2/v3 structural missing/null + clone/save + atomic rejection + independent category3 receipt + existing item/shop/gift regressions");
        }

        private static void Verify(LovePlusLoverItemInventory inventory, int mask, JObject before)
        {
            inventory.ValidateSavedShape();
            var known = inventory.TryReadOwned(17, out var owned);
            var statusKnown = inventory.TryReadStatus(17, out var status);
            var dateKnown = inventory.TryReadPurchaseRecord(17, out _, out var month, out var day);
            Need(known == ((mask & 1) == 0) && (!known || owned) && statusKnown == ((mask & 2) == 0) &&
                (!statusKnown || status == 5) && dateKnown == ((mask & 4) == 0) && (!dateKnown || month == 4 && day == 15),
                "Missing primary bank became default or known item17 changed.");
            //byte[] is a JTokenType.Bytes in FromObject but a base64 string
            //after JSON parsing. Compare the actual saved representation.
            var saved = JObject.Parse(JsonConvert.SerializeObject(inventory));
            for (var field = 0; field < Fields.Length; field++)
                Need((mask & 1 << field) != 0 ? saved[Fields[field]].Type == JTokenType.Null :
                    JToken.DeepEquals(saved[Fields[field]], before[Fields[field]]), "Primary bank did not preserve presence and bytes: mask=" + mask + " field=" + Fields[field]);
            Need(inventory.mediaOwned[5] && inventory.ReadDateAccessoryOwnership(2) &&
                inventory.TryReadSecondaryOwned(3, out var given) && given, "Unrelated known ownership was lost.");
        }

        private static void ReceiveIndependently(LovePlusLoadedSave save, int mask, JObject before)
        {
            var inventory = save.Progression.LoverMode.Inventory;
            var session = new LovePlusLoverItemSession(inventory);
            var commands = LovePlusNativeCommands.CreateDefault(null); LovePlusLoverItemSession.Register(commands);
            var runtime = new ScenarioRuntime(save.ScenarioState, commands);
            runtime.SpotVisitContext = new LovePlusFriendSpotVisitContext(new LovePlusOriginalCalendarDate(
                2026, 10, 30, LovePlusOriginalCalendarDateSeed.Id), 2, 0, false);
            LovePlusLoverItemSession.Attach(runtime, session);
            LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(352, 23, (uint)save.Progression.LoverMode.GirlId));
            session.Commit(runtime);
            Need(inventory.ReadDateAccessoryOwnership(23) && new LovePlusLoverReceivedGiftState(save.ScenarioState).ReadReceipt(23) != 0,
                "Known category3 receipt could not commit independently of missing primary banks.");
            Verify(inventory, mask, before);
        }

        private static void VerifyMalformedArrays()
        {
            var full = LovePlusLoverItemInventory.CreateNew(); full.Validate();
            Need(full.TryReadOwned(17, out var owned) && !owned && full.TryReadStatus(17, out var status) && status == 0 &&
                full.TryReadPurchaseRecord(17, out _, out var month, out _) && month == 0, "Explicit new empty inventory became unknown.");
            foreach (var field in Fields)
            {
                var raw = JObject.FromObject(full);
                raw[field] = field == "owned" ? JToken.FromObject(new bool[512]) :
                    JToken.FromObject(new byte[field == "status" ? 512 : 1538]);
                var rejected = false;
                try { JsonConvert.DeserializeObject<LovePlusLoverItemInventory>(raw.ToString()).ValidateSavedShape(); }
                catch (FormatException) { rejected = true; }
                Need(rejected, "Malformed known array was accepted as unavailable.");
            }
        }

        private static void Reject(Action action)
        {
            try { action(); } catch (NotSupportedException) { return; }
            throw new InvalidOperationException("Unavailable primary records were accepted.");
        }
        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
