using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverExtraDateReturnSmokeTest
    {
        private static int checks;
        private const uint SecondaryBase = LovePlusLoverSharedStock.KnownKey + 0x400;

        public static void RunFromCommandLine()
        {
            checks = 0;
            var proof = JObject.Parse(File.ReadAllText("tools/data/extra_date_return_native.json"));
            var count = 0;
            foreach (var row in proof["cases"])
            {
                var args = row["input"];
                // The redirected native owner and deliberately altered global
                // minimum-date source are independent native-only controls.
                if ((bool?)args["draft"] == true || args["global_date"] != null) continue;
                var state = new ScenarioGameState();
                var inventory = LovePlusLoverItemInventory.CreateNew();
                LovePlusLoverSharedStock.InitializeNewPlayer(state);
                var stock = new LovePlusLoverSharedStock(state, inventory);
                if ((bool?)args["owned"] != false)
                    for (var item = 0; item < 30; item++) stock.Acquire(2, item, new DateTime(2020, 7, 8));
                var snapshot = new LovePlusLoverAppointmentState().CaptureSnapshot();
                for (var slot = 0; slot < 2; slot++)
                {
                    snapshot.records[slot].date = new DateTime(2012, 4, 15, 18, 0, 0).ToString("O");
                    snapshot.records[slot].native_empty_date_known = false;
                    snapshot.records[slot].spot = slot == 0 ? 201 : (int)row["spot"];
                    snapshot.records[slot].status = (byte?)args["status" + slot] ?? (byte)(slot == 0 ? 0 : 1);
                    snapshot.records[slot].flags = (byte?)args["flags" + slot] ?? 0;
                }
                var appointments = LovePlusLoverAppointmentState.Restore(snapshot);
                var rng = state.CaptureRandomState();
                var actualOwner = (bool?)args["master"] == false || (bool?)args["category"] == false ? null : stock;
                Check(appointments, stock, row["before"], (int)row["ownership_offset"]);
                appointments.MarkDateExecuted(actualOwner);
                Check(appointments, stock, row["after"], (int)row["ownership_offset"]);
                appointments.MarkDateExecuted(actualOwner);
                Check(appointments, stock, row["repeat_after"], (int)row["ownership_offset"]);
                if (row["reacquired"].Type != JTokenType.Null)
                {
                    stock.Acquire(2, (int)args["ticket"], new DateTime(2027, 5, 6));
                    Check(appointments, stock, row["reacquired"], (int)row["ownership_offset"]);
                }
                Need(rng.SequenceEqual(state.CaptureRandomState()), "Ticket completion consumed RNG.");
                var restored = JsonConvert.DeserializeObject<ScenarioGameStateSnapshot>(JsonConvert.SerializeObject(state.CaptureSnapshot()));
                var copy = new LovePlusLoverSharedStock(ScenarioGameState.FromSnapshot(restored), inventory.Copy());
                for (var item = 0; item < 30; item++)
                    Need(copy.TryReadEventSecondaryDate(item, out var raw) && stock.TryReadEventSecondaryDate(item, out var expected) && raw == expected,
                        "Secondary date did not survive actual JSON/State copy.");
                count++;
            }
            VerifyUnknownRecords();
            SharedStockSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_EXTRA_DATE_RETURN_NATIVE_OK cases=" + count + " checks=" + checks +
                " original30/status/flags/absent-category/unowned/no-map/repeat/acquire/secondary/JSON/unknown/RNG; two native-only controls excluded");
        }

        private static void Check(LovePlusLoverAppointmentState appointments, LovePlusLoverSharedStock stock, JToken expected, int bitOffset)
        {
            var owned = Bytes(expected["ownership_hex"]); var fresh = Bytes(expected["new_hex"]);
            var acquired = Bytes(expected["acquisition_hex"]); var secondary = Bytes(expected["secondary_date_hex"]);
            for (var slot = 0; slot < 4; slot++) Need(appointments.Record(slot).Status == (byte)expected["status"][slot], "Original appointment completion priority differs.");
            for (var item = 0; item < 30; item++)
            {
                var record = stock.ReadRecord(2, item); var bit = bitOffset + item;
                Need(stock.IsOwned(2, item) == ((owned[bit / 8] & 1 << (bit % 8)) != 0) &&
                    stock.IsNew(2, item) == ((fresh[bit / 8] & 1 << (bit % 8)) != 0) &&
                    (record & 0xffffffu) == DateRaw(acquired, item), "Original ownership/NEW/acquisition record differs.");
                Need(stock.TryReadEventSecondaryDate(item, out var raw) && raw == DateRaw(secondary, item),
                    "Original independent secondary date differs.");
            }
        }

        private static void VerifyUnknownRecords()
        {
            var state = new ScenarioGameState(); LovePlusLoverSharedStock.InitializeNewPlayer(state);
            var saved = state.CaptureSnapshot(); saved.native_values = saved.native_values
                .Where(row => row.id < SecondaryBase || row.id >= SecondaryBase + 30).ToArray();
            state = ScenarioGameState.FromSnapshot(saved);
            var stock = new LovePlusLoverSharedStock(state, LovePlusLoverItemInventory.CreateNew());
            Need(!stock.TryReadEventSecondaryDate(2, out _), "Missing saved secondary date became constructor zero.");
            stock.Acquire(2, 2, new DateTime(2026, 11, 5));
            Need(!stock.TryReadEventSecondaryDate(2, out _), "Acquisition invented missing secondary history.");
            stock.ConsumeEventTicket(2);
            Need(stock.TryReadEventSecondaryDate(2, out var raw) && raw == 0x01019c && !stock.IsOwned(2, 2) &&
                !stock.TryReadEventSecondaryDate(1, out _), "Actual consumption did not write only its complete secondary row.");
            saved = state.CaptureSnapshot(); saved.native_values = saved.native_values
                .Where(row => row.id != LovePlusLoverSharedStock.KnownKey + 0x302).ToArray();
            state = ScenarioGameState.FromSnapshot(saved); stock = new LovePlusLoverSharedStock(state, LovePlusLoverItemInventory.CreateNew());
            var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
            try { stock.ConsumeEventTicket(2); throw new InvalidOperationException("Missing acquisition metadata was consumed."); }
            catch (NotSupportedException) { }
            Need(before == JsonConvert.SerializeObject(state.CaptureSnapshot()), "Failed consumption mutated partial stock.");
        }

        private static uint DateRaw(byte[] values, int item) =>
            (uint)(values[item * 3] | values[item * 3 + 1] << 8 | values[item * 3 + 2] << 16);
        private static byte[] Bytes(JToken value)
        {
            var hex = (string)value;
            return Enumerable.Range(0, hex.Length / 2).Select(i => Convert.ToByte(hex.Substring(i * 2, 2), 16)).ToArray();
        }
        private static void Need(bool value, string message) { checks++; if (!value) throw new InvalidOperationException(message); }
    }
}
