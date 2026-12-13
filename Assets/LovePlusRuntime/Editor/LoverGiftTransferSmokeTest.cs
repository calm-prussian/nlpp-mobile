using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverGiftTransferSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/lover_gift_transfer_native.json"));
            Require((string)proof["schema"] == "loveplus-lover-gift-transfer-native-v1", "Wrong gift transfer fixture");
            Require(proof["property_types"].Count() == 513 && proof["property_types"].All(value =>
                (int)value == 3 || (int)value == 4 || (int)value == 6), "Category6 acquired counter-changing properties");
            var count = 0;
            foreach (var row in proof["rows"])
            {
                var item = (int)row["item"];
                var inventory = LovePlusLoverItemInventory.CreateNew();
                if ((bool)row["before_owned"]) inventory.RecordPurchase(item, 2026, 10, 16);
                inventory.SetStatus((uint)item, 5);
                inventory.selected2 = inventory.selected5 = item;
                inventory.selected3 = (item + 1) % 513; inventory.selected7 = -1;
                var purchase = (byte[])inventory.purchaseRecord.Clone();
                inventory.RecordGiven((uint)item, new DateTime(2012, 4, 15), (int)row["consume"] != 0);
                Require(inventory.owned[item] == (bool)row["owned"] &&
                    inventory.TryReadSecondaryOwned(item, out var secondary) && secondary == (bool)row["secondary"] &&
                    inventory.status[item] == (byte)row["status"] &&
                    new[] { inventory.selected2, inventory.selected3, inventory.selected5, inventory.selected7 }.SequenceEqual(row["selected"].ToObject<int[]>()) &&
                    inventory.givenRecord.Skip(item * 3).Take(3).SequenceEqual(row["date"].ToObject<byte[]>()) &&
                    inventory.purchaseRecord.SequenceEqual(purchase), "Original gift transfer differs: " + row);
                count++;
            }
            VerifyLegacyAndSave();
            Debug.Log("LOVEPLUS_LOVER_GIFT_TRANSFER_OK: " + count +
                " full48fa8c cases; primary/secondary/date/slots/status, legacy availability, copies and disk save. Full351 host side effects remain separate.");
        }

        private static void VerifyLegacyAndSave()
        {
            var inventory = new LovePlusLoverItemInventory();
            Require(!inventory.TryReadSecondaryOwned(4, out _) && !inventory.TryReadGivenDate(4, out _),
                "Legacy gift history became known empty");
            var source = JsonConvert.SerializeObject(inventory);
            var copy = inventory.Copy();
            copy.RecordPurchase(4, 2012, 4, 15);
            copy.RecordGiven(4, new DateTime(2012, 4, 16), true);
            Require(copy.TryReadSecondaryOwned(4, out var given) && given && !copy.TryReadSecondaryOwned(5, out _) &&
                copy.TryReadGivenDate(4, out var date) && date == new DateTime(2012, 4, 16) && !copy.TryReadGivenDate(5, out _),
                "Gift observation invented other legacy records");
            var listed = LovePlusLoverItemCatalog.GivenItems(copy, -1, out var complete);
            Require(!complete && listed.SequenceEqual(new[] { 4 }) &&
                LovePlusLoverItemCatalog.OwnedItems(copy).Count == 0, "Gift list used the wrong ownership bank");
            var baseline = JsonConvert.SerializeObject(copy);
            copy.RecordGiven(uint.MaxValue, new DateTime(2012, 4, 17), true);
            Require(JsonConvert.SerializeObject(copy) == baseline && JsonConvert.SerializeObject(inventory) == source,
                "Invalid gift ID or clone changed source state");
            var second = copy.Copy(); second.givenRecordKnown[4] = false; second.secondaryOwnedKnown[4] = false;
            Require(copy.TryReadGivenDate(4, out _) && copy.TryReadSecondaryOwned(4, out _), "Gift known masks alias their copies");
            var progression = new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession(0, progression.Relationship(0),
                new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
            var document = LovePlusSaveCodec.Capture(progression, new ScenarioGameState(), 1);
            document.progression.lover_mode.inventory = copy;
            var store = new LovePlusJsonSaveStore(Path.Combine(Application.dataPath,
                "../build/lover-implementation-20261024/gift-transfer-save"));
            store.Save("gift", document);
            Require(store.TryLoad("gift", out var saved), "Gift transfer save missing");
            var restored = LovePlusSaveCodec.Restore(saved).Progression.LoverMode.Inventory;
            Require(restored.TryReadGivenDate(4, out date) && date == new DateTime(2012, 4, 16) &&
                !restored.TryReadGivenDate(5, out _) && restored.TryReadSecondaryOwned(4, out given) && given &&
                !restored.TryReadSecondaryOwned(5, out _), "Save/load changed partial gift history");
        }

        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
