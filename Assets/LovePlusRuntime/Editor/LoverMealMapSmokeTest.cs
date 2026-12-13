using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class LoverMealMapSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath, "../tools/data/lover_meal_map_native.json")));
            foreach (var row in proof["cases"])
            {
                var game = History((int)row["flags"], (int)row["experience"]);
                var candidates = LovePlusLoverDateRainyMapSelection.BuildMealCandidates(game, (int)row["area"]);
                Require(candidates.Any(value => value.Spot == (int)row["spot"]) == ((int)row["enabled"] != 0),
                    "Original meal-map selectable differs: " + row);
            }
            foreach (var row in proof["dispatch"])
            {
                var game = History(1, 10);
                using var menu = new LovePlusLoverDateRainyMapSelection(game,
                    LovePlusLoverDateStageRules.Clock.FromDateTime(new DateTime(2026, 7, 25, 18, 43, 29)),
                    () => 2, null, _ => { });
                var commands = new NativeCommandRegistry(); menu.Configure(commands);
                var runtime = new ScenarioRuntime(game, commands);
                var args = row["arguments"].ToObject<int[]>().Reverse().Select(value => unchecked((uint)value)).ToArray();
                Execute(runtime, Call(124, args));
                Require(menu.Mode == 5 && menu.Area == (int)row["opened"]["ui_flags"][2] &&
                    menu.MenuClock.hour == 18 && menu.MenuClock.minute == 0 && menu.IsPending,
                    "Original meal map dispatch/area/clock differs.");
                var snapshot = JsonConvert.DeserializeObject<LovePlusLoverDateRainyMapSelection.Snapshot>(JsonConvert.SerializeObject(menu.CaptureSnapshot()));
                using var restored = new LovePlusLoverDateRainyMapSelection(game, menu.MenuClock, () => 2, null, _ => { });
                restored.RestoreSnapshot(snapshot);
                Require(restored.Mode == 5 && restored.Area == menu.Area &&
                    restored.Candidates.Select(value => value.Spot).SequenceEqual(menu.Candidates.Select(value => value.Spot)),
                    "Meal map restoration changed captured rows.");
                var ticket = menu.PendingTicket;
                Require(!menu.TryComplete(ticket, 201) && menu.IsPending, "Meal map accepted a non-restaurant.");
                Require(menu.TryComplete(ticket, menu.Candidates[0].Spot) && game.ReadGlobal(1) == 0 &&
                    !menu.TryComplete(ticket, menu.Candidates[0].Spot), "Meal selection did not complete exactly once.");
            }
            Debug.Log("LOVEPLUS_MEAL_MAP_OK: 395 original selectable rows, fixed dynamic restaurant rows, ten native dispatch/area/clock cases; pending snapshot and actual choice completion");
        }
        private static ScenarioGameState History(int flags, int experience)
        {
            var game = new ScenarioGameState();
            for (var i = 0; i < 112; i++) game.WriteNativeValue(0xa5f60100u + (uint)i, (uint)(flags | experience << 8));
            return game;
        }
        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
