using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverTelephoneMenuOwnersSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/telephone_menu_owners_native.json"));
            var calendar = new LovePlusLoverCalendar(null, null, -1);
            foreach (var row in proof["travel_start_days"])
            {
                var year = (int)row["year"]; var month = (int)row["month"];
                var expected = row["days"].ToObject<int[]>();
                var actual = calendar.TravelStartDays(year, month);
                Require(actual.SequenceEqual(expected), "Original travel consecutive-pair list differs: " + row);
                var trip = new DateTime(year, month, 15, 18, 23, 45, 123);
                foreach (var day in expected)
                {
                    var now = new DateTime(year, month, day, 18, 23, 45, 123);
                    Require(calendar.CountFutureTravelStartDates(now, trip) == expected.Count(value => value > day),
                        "Travel candidate same-time boundary differs.");
                    Require(calendar.CountFutureTravelStartDates(now.AddTicks(-1), trip) == expected.Count(value => value >= day),
                        "Travel candidate strict future boundary differs.");
                }
            }
            for (var category = 0; category < 256; category++)
                Require(LovePlusLoverTelephoneMenuOwners.IsMeetingTaskBusy(category) == (bool)proof["meeting_categories"][category],
                    "Original Action category classifier differs.");

            var state = new ScenarioGameState();
            var inventory = LovePlusLoverItemInventory.CreateNew();
            var january = new DateTime(2026, 1, 15, 12, 0, 0);
            Require(!LovePlusLoverTelephoneMenuOwners.ReadExtraDateTickets(state, inventory, january).HasValue,
                "Missing legacy category2 inventory became an empty stock.");
            LovePlusLoverSharedStock.InitializeNewPlayer(state);
            var stock = new LovePlusLoverSharedStock(state, inventory);
            Require(LovePlusLoverTelephoneMenuOwners.ReadExtraDateTickets(state, inventory, january) == false, "New stock is not empty.");
            stock.Acquire(2, 0, january); // Spring-only; neither Jan nor Feb is spring.
            Require(LovePlusLoverTelephoneMenuOwners.ReadExtraDateTickets(state, inventory, january) == false, "Seasonal ticket was admitted too early.");
            Require(LovePlusLoverTelephoneMenuOwners.ReadExtraDateTickets(state, inventory, january.AddMonths(1)) == true,
                "Ticket eligibility did not include the following month's season.");
            stock.Acquire(2, 2, january); // Any season.
            Require(LovePlusLoverTelephoneMenuOwners.ReadExtraDateTickets(state, inventory, january) == true, "All-season ticket is unavailable.");
            stock.Remove(2, 2);
            Require(LovePlusLoverTelephoneMenuOwners.ReadExtraDateTickets(state, inventory, january) == false, "Removed ticket remained eligible.");
            var restored = new ScenarioGameState(); restored.RestoreSnapshot(state.CaptureSnapshot());
            Require(LovePlusLoverTelephoneMenuOwners.ReadExtraDateTickets(restored, inventory, january) == false,
                "Ticket ownership changed across save-state clone.");
            var record = new LovePlusLoverDateParentReturn(state);
            Require(!record.TryReadRecentCall(out _, out _), "Legacy recent-call record was fabricated.");
            record.InitializeNewSave();
            Require(record.TryReadRecentCall(out var priority, out _) && priority == 0 &&
                record.TryReadFlag(42, out var flag42) && !flag42, "New telephone record does not match original constructor.");
            record.CloseIncoming(new LovePlusLoverDateParentReturn.TelephoneManager
                { state_44 = 3, incoming_47 = 1, clock = 123456 });
            Require(record.TryReadRecentCall(out priority, out var clock) && priority == 4 && clock == 123456,
                "Actual dismissed call did not produce menu history.");
            var lover = new LovePlusLoverModeState();
            state.CopyNativeValue(0x4c50000a, 0x4c500006);
            Require(!record.TryReadRecentCall(out _, out _) &&
                LovePlusLoverTelephoneMenuOwners.Read(state, lover, null, calendar, january, false).HasCallHistory == true,
                "Known priority did not enable history with an incomplete call time.");
            state.WriteNativeValue(0x4c500004, 0);
            Require(LovePlusLoverTelephoneMenuOwners.Read(state, lover, null, calendar, january, false).HasCallHistory == false,
                "Known zero priority did not disable history with an incomplete call time.");
            state.CopyNativeValue(0x4c50000a, 0x4c500004);
            Require(!LovePlusLoverTelephoneMenuOwners.Read(state, lover, null, calendar, january, false).HasCallHistory.HasValue,
                "Missing priority became a known history state.");
            Debug.Log("LOVEPLUS_TELEPHONE_MENU_OWNERS_OK: 60 original monthly lists, future-time boundaries, 256 Action categories, stock acquisition/removal/legacy/clone, call-history production and partial records.");
        }

        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
