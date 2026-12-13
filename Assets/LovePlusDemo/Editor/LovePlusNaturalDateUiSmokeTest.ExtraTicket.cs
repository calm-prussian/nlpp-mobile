using System;
using System.Linq;
using LovePlus.Scenario;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusNaturalDateUiSmokeTest
    {
        private static int extraPhoneTicket, extraTicketEntries;
        private static bool extraTicketCancelVerified, extraTicketReturnVerified;
        private static uint[] extraTicketRecords;
        private static uint?[] extraTicketSecondary;
        private static bool IsExtraPhone => extraPhoneTicket >= 0;
        private static object ExtraPhoneReport => !IsExtraPhone ? null : new
        {
            extraPhoneTicket, extraTicketEntries, extraTicketCancelVerified, extraTicketReturnVerified,
            sourceRecords = extraTicketRecords, sourceSecondary = extraTicketSecondary,
            preparationGrades = activeDate?.Preparation.SelectedGrades,
            scope = "Continued actual shop purchase save, Home ExtraDate menu/original outgoing3, visible ticket/date selectors, slot1/18:00/reload, actual DateType3 entry/visible zero-grade preparation/cancel/re-entry/stage39/return/stock and secondary date/disk reload. No ticket, appointment, ability, Feeling, RNG or qualification injection after source load. Initial source relationship and ability fixture is described by its separate purchase receipt."
        };
        private static void ReadExtraPhoneInput()
        {
            extraPhoneTicket = ReadFixtureInteger("LOVEPLUS_NATURAL_DATE_EXTRA_TICKET", -1, -1, 29);
            extraTicketEntries = 0; extraTicketCancelVerified = extraTicketReturnVerified = false;
            extraTicketRecords = null; extraTicketSecondary = null;
            if (IsExtraPhone) fixtureSpot = LovePlusLoverExtraDateRules.Spot(extraPhoneTicket);
        }
        private static void CaptureExtraTicketSource(LovePlusPersistentSession persistent)
        {
            if (!IsExtraPhone) return;
            var stock = new LovePlusLoverSharedStock(persistent.ScenarioState, persistent.Progression.LoverMode.Inventory);
            Require(stock.IsOwned(2, extraPhoneTicket), "The continued purchase source does not own the requested ticket.");
            extraTicketRecords = Enumerable.Range(0, 30).Select(item => stock.ReadRecord(2, item)).ToArray();
            extraTicketSecondary = Enumerable.Range(0, 30).Select(item => stock.TryReadEventSecondaryDate(item, out var raw) ? (uint?)raw : null).ToArray();
        }
        private static void VerifyExtraTicketHeld(LovePlusPersistentSession persistent)
        {
            var stock = new LovePlusLoverSharedStock(persistent.ScenarioState, persistent.Progression.LoverMode.Inventory);
            for (var item = 0; item < 30; item++)
                Require(stock.ReadRecord(2, item) == extraTicketRecords[item] &&
                    (stock.TryReadEventSecondaryDate(item, out var raw) ? (uint?)raw : null) == extraTicketSecondary[item],
                    "Invitation or portable Date cancel consumed/changed ticket history.");
        }
        private static void VerifyExtraTicketEntry(LovePlusLoverDateSession session)
        {
            if (!IsExtraPhone) return;
            Require(session.Entry.SourceSlot == 1 && session.Entry.DateType == 3 && session.Entry.MainMap == fixtureSpot &&
                session.Entry.ScheduledAt.Hour == 18, "Actual extra-date admission lost the original slot/map/type/time.");
            extraTicketEntries++;
        }
        private static void VerifyExtraTicketReturn(LovePlusPersistentSession persistent)
        {
            if (!IsExtraPhone) return;
            var stock = new LovePlusLoverSharedStock(persistent.ScenarioState, persistent.Progression.LoverMode.Inventory);
            Require(extraTicketCancelVerified && extraTicketEntries == 2 && activeDate.Date.Stage == 39 &&
                !persistent.Progression.LoverMode.Appointments.Record(1).IsActive,
                "Extra date did not complete both admissions, cancel and actual return.");
            for (var item = 0; item < 30; item++)
                Require(stock.ReadRecord(2, item) == (item == extraPhoneTicket ? extraTicketRecords[item] & ~0x1000000u : extraTicketRecords[item]) &&
                    (stock.TryReadEventSecondaryDate(item, out var raw) ? (uint?)raw : null) ==
                    (item == extraPhoneTicket ? 0x01019cu : extraTicketSecondary[item]),
                    "Extra-date return changed acquisition/NEW/another ticket or omitted its independent secondary-date write.");
            extraTicketReturnVerified = true;
        }
    }
}
