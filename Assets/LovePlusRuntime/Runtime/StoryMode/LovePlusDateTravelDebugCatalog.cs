using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    // Explicit QA initial conditions. This catalog never participates in normal
    // event selection or claims that the supplied prerequisites were unlocked.
    public sealed class LovePlusDateTravelDebugCase
    {
        public string Id, Group, Label;
        public int Spot, DateType, Ticket = -1, TravelKind, ObentoMain = -1;
        public int Month = 4, Day = 19, Hour = 12;
        public int RequiredGirl = -1;
        public bool Calling, Monthly, HomeEvent;
        public string Special;
    }

    public static class LovePlusDateTravelDebugCatalog
    {
        public const string TravelGroup = "旅行";
        public static readonly string[] Groups = {
            "普通预约约会", "女友邀约・下午", "女友邀约・其他时段", "额外票券约会",
            "即时见面", "纪念日与节日", "便当约会", TravelGroup };

        public static IReadOnlyList<LovePlusDateTravelDebugCase> Build(Func<int, string> mapName,
            Func<int, string> ticketName)
        {
            var rows = new List<LovePlusDateTravelDebugCase>();
            for (var type = 0; type < 3; type++)
                foreach (var spot in LovePlusLoverAppointmentCatalog.Entries)
                    rows.Add(new LovePlusDateTravelDebugCase {
                        Id = $"date-{type}-{spot.Spot}", Group = Groups[type], Label = mapName(spot.Spot),
                        Spot = spot.Spot, DateType = type, Hour = type == 1 ? 15 : type == 2 ? 18 : 12 });
            for (var ticket = 0; ticket < 30; ticket++)
            {
                var season = LovePlusLoverTelephoneMenuOwners.ExtraDateTicketSeasons[ticket];
                rows.Add(new LovePlusDateTravelDebugCase {
                    Id = "ticket-" + ticket, Group = Groups[3], Label = ticketName(ticket), Ticket = ticket,
                    Spot = LovePlusLoverExtraDateRules.Spot(ticket), DateType = 3, Hour = 18,
                    Month = season == 0 ? 4 : season == 1 ? 7 : season == 2 ? 10 : season == 3 ? 1 : 4 });
            }
            foreach (var spot in LovePlusLoverMeetingMap.Entries.Where(row => row.Cost > 0))
                rows.Add(new LovePlusDateTravelDebugCase {
                    Id = "calling-" + spot.Spot, Group = Groups[4], Label = mapName(spot.Spot),
                    Spot = spot.Spot, Calling = true, Day = spot.Area == 5 ? 20 : 19, Hour = spot.Area == 5 ? 12 : 16 });
            rows.Add(new LovePlusDateTravelDebugCase { Id = "monthly", Group = Groups[5], Label = "月纪念日约会", Spot = 1, Monthly = true });
            foreach (var name in new[] { "玩家生日", "女友生日", "交往周年", "情人节", "白色情人节", "圣诞节", "新年初诣", "烟花大会" })
                rows.Add(new LovePlusDateTravelDebugCase { Id = "special-" + name, Group = Groups[5], Label = name, Special = name, HomeEvent = true });
            rows.Add(new LovePlusDateTravelDebugCase { Id = "obento-ordinary", Group = Groups[6], Label = "普通便当约会", Spot = 1 });
            for (var main = 6; main <= 18; main++)
                rows.Add(new LovePlusDateTravelDebugCase {
                    Id = "obento-" + main, Group = Groups[6], Label = "高级便当・主菜 " + main,
                    Spot = 1, ObentoMain = main, Month = main == 14 ? 7 : main == 15 ? 12 : 4,
                    RequiredGirl = main == 11 || main == 16 ? 0 : main == 13 || main == 17 ? 1 : main == 18 ? 2 : -1 });
            for (var kind = 1; kind <= 3; kind++)
                rows.Add(new LovePlusDateTravelDebugCase {
                    Id = "travel-" + kind, Group = TravelGroup, Label = new[] { "首次住宿旅行", "鬼怒川／日光旅行", "箱根旅行" }[kind - 1],
                    TravelKind = kind, Hour = 8 });
            return rows.AsReadOnly();
        }
    }
}
