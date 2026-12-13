using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverCallingDateSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var doc = JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/lover_calling_date_native.json")));
            var count = 0;
            foreach (var row in doc["tokens"])
            {
                Require(LovePlusLoverCallingDateRules.ResolveToken((int)row["girl"],(int)row["character"]).ToString("x16") == (string)row["token"], "Task74 token differs.");
                count++;
            }
            foreach (var row in doc["arrivals"])
            {
                var hour = (int)row["hour"];
                var now = new DateTime(2012,4,9,hour,0,0).AddSeconds((int)row["lateness"]);
                var owner = new LovePlusLoverAppointmentState(); owner.BeginDraft(2);owner.SelectDate(new DateTime(2012,4,9,hour,0,0));owner.SelectSpot((int)row["spot"]);owner.CommitDraft(true);
                var actual = LovePlusLoverCallingDateRules.CheckTime(0,(int)row["character"],(int)row["feeling"],owner.Record(2),now);
                Require(actual == (uint)row["result"], "Calling arrival differs: "+row+" actual="+actual);
                count++;
            }
            var fresh = new ScenarioGameState(); var statistics = new LovePlusLoverStatisticsState(fresh);statistics.InitializeNewSave();
            Require(statistics.TryReadCallingDateFeeling(out var value) && value == 2, "Original+ac constructor differs.");
            var old = new LovePlusLoverStatisticsState(new ScenarioGameState());
            Require(!old.TryReadCallingDateFeeling(out _), "Legacy calling feeling was fabricated.");
            foreach (var row in doc["returns"])
            {
                statistics.RecordCallingDateFeeling((uint)LovePlusLoverTelephoneRules.FeelingCategory((int)row["character"], (int)row["feeling"]));
                Require(statistics.TryReadCallingDateFeeling(out value) && value == (uint)row["category"], "5d4864 category differs.");count++;
            }
            var restored = new LovePlusLoverStatisticsState(ScenarioGameState.FromSnapshot(fresh.CaptureSnapshot()));
            Require(restored.TryReadCallingDateFeeling(out var saved) && saved == value, "Calling feeling did not persist.");
            Debug.Log("LOVEPLUS_LOVER_CALLING_DATE_OK: "+count+" original token/arrival/return cases.");
        }
        private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    }
}
