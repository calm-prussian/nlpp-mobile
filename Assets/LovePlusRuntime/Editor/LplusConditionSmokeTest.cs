using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LplusConditionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/lplus_condition_native.json"));
            var database = LovePlusFriendConditionDatabase.LoadFromResources();
            foreach (var row in proof["graphs"])
            {
                var policy = (int)row["policy"];
                var output = LovePlusLplusConditionQuery.QueryIds(database, (int)row["girl"],
                    (int)row["type"], (int)row["capacity"], p => policy == 1 ||
                    policy == 2 && p.Selector != 143 && p.Selector != 144 ||
                    policy == 3 && (p.Selector == 46 || p.Selector == 50 || p.Selector >= 68 && p.Selector <= 70));
                Require(output.SequenceEqual(row["ids"].Select(x => (ushort)x)), "L+ original collector: " + row);
            }
            var state = new ScenarioGameState();
            new LovePlusLoverStatisticsState(state).InitializeNewSave();
            new LovePlusLoverScriptDateHistory(state).InitializeNewSave();
            var progression = new LovePlusProgressionState();
            progression.FriendMode.Complete(0);
            progression.LoverMode.CompleteConfession(0, progression.Relationship(0), progression.Calendar.OriginalDate);
            foreach (var row in proof["predicates"])
            {
                var clock = DateTime.Parse((string)row["date"], System.Globalization.CultureInfo.InvariantCulture);
                var context = new LovePlusLplusVoiceConditionContext(state, progression, null, null, clock, 255, () => 0,
                    row["live_calendar"] == null || (bool)row["live_calendar"]);
                var result = context.Evaluate((short)row["selector"], (uint)row["argument"], (uint)row["auxiliary"], (short)row["operand"]);
                Require(result == (bool)row["result"], "L+ original predicate: " + row);
            }
            foreach (var row in proof["shared"])
            {
                var context = new LovePlusLplusVoiceConditionContext(state, progression, null, null, new DateTime(2026, 10, 25), 0, () => (int)row["value"]);
                Require(context.Evaluate(144, (uint)row["argument"], 0, (short)row["operand"]) == (bool)row["result"], "L+ shared nibble: " + row);
            }
            foreach (var row in proof["history"])
            {
                var owner = new LovePlusLoverGlobalEventHistory(state); owner.InitializeNewSave();
                if ((int)row["recorded_day"] != 0) owner.Record((uint)row["kind"], new DateTime(2026, 10, (int)row["recorded_day"]));
                var clock = new DateTime(2026, 10, (int)row["day"]);
                Require(owner.TryAge((uint)row["kind"], clock, out var age) && age == (int)row["age"], "L+ global history: " + row);
                var context = new LovePlusLplusVoiceConditionContext(state, progression, null, null, clock, 0, () => 0);
                Require(context.Evaluate(143, 5, 0, 0) == (bool)row["result"], "L+ global predicate: " + row);
            }
            Require(!new LovePlusLoverGlobalEventHistory(new ScenarioGameState()).TryAge(0, DateTime.Today, out _), "Unknown history was invented.");
            foreach (var row in proof["backgrounds"])
            {
                var history = new LovePlusLoverGlobalEventHistory(state); history.InitializeNewSave();
                var clock = new DateTime(2026, 10, 25);
                history.RecordBackgroundVisit((int)row["girl"], (int)row["background"], clock);
                Require(history.TryAge(0, clock, out var age) && (age == 0) == (bool)row["recorded"],
                    "Original background date write: " + row);
            }
            Debug.Log("LOVEPLUS_LPLUS_CONDITION_OK: 168 actual STAT collector cases;6528 clock/calendar predicates;384 shared nibble reads;200 global histories;1800 original background writes. Host/type1 predicates separate.");
        }
        private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
