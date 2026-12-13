using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverExtraMapSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/lover_extra_map_native.json"));
            var game = new ScenarioGameState();
            for (var i = 0; i < 112; i++) game.WriteNativeValue(0xa5f60100u + (uint)i, 1u | (10u << 8));
            var calendar = new LovePlusLoverCalendar(LovePlusPlayerProfile.CreateDefault(), new DateTime(2012, 4, 9), 0);
            foreach (var row in proof["cases"])
            {
                var clock = LovePlusLoverDateStageRules.Clock.FromDateTime(new DateTime(2026,
                    (int)row["month"], (int)row["day"], (int)row["hour"], 0, 0));
                var excluded = row["excluded"].ToObject<int[]>();
                var candidates = LovePlusLoverDateRainyMapSelection.BuildExtraCandidates(game, clock,
                    (uint)row["weather"], calendar, excluded[0], excluded[1]);
                Require(candidates.Any(value => value.Spot == (int)row["spot"]) == ((int)row["enabled"] != 0),
                    "Original additional destination differs: " + row);
            }
            var time = LovePlusLoverDateStageRules.Clock.FromDateTime(new DateTime(2026, 4, 25, 12, 0, 0));
            var visited = new[] { 201, 205 };
            using var menu = new LovePlusLoverDateRainyMapSelection(game, time, () => 0, calendar, _ => { }, () => visited);
            var ticket = menu.Begin(4);
            Require(menu.Mode == 4 && menu.Candidates.All(row => row.Spot != 201 && row.Spot != 205),
                "Extra menu ignored real visited destinations.");
            visited[0] = 2;
            Require(menu.Candidates.Any(row => row.Spot == 2) && !menu.TryComplete(ticket, 201),
                "An open menu recomputed captured visit slots.");
            Require(menu.TryComplete(ticket, 2) && menu.NativeSelectedMap == 2 && game.ReadGlobal(1) == 0,
                "Extra selection failed to publish its original completion result.");
            using var missing = new LovePlusLoverDateRainyMapSelection(game, time, () => 0, calendar, _ => { });
            try { missing.Begin(4); throw new Exception("Extra map accepted absent visit owner."); }
            catch (InvalidOperationException) { }
            Require(!missing.IsPending, "Rejected extra menu left an active task.");
            Debug.Log("LOVEPLUS_EXTRA_MAP_OK: " + proof["cases"].Count() + " original mode4 night/weather/calendar/exclusion rows; captured real visits and choice publication");
        }
        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
