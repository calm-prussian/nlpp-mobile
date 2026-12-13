using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class LocalWebSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var doc = JObject.Parse(File.ReadAllText("tools/data/local_web_native.json"));
            foreach (var row in doc["freshness"])
            {
                var flags = (byte)row["before"];
                for (var page = 0; page < 4; page++)
                {
                    DateTime? read = row["dates"][page].Type == JTokenType.Null ? (DateTime?)null : DateTime.Parse((string)row["dates"][page]);
                    if (LovePlusLocalWebReadState.NeedsNew(page, read, DateTime.Parse((string)row["today"]))) flags |= (byte)(1 << page);
                }
                Need(flags == (byte)row["after"], "Original Web freshness differs: " + row + " actual=" + flags);
            }
            foreach (var row in doc["weather"])
            {
                var date = DateTime.Parse((string)row["date"]); var force = (bool)row["special"];
                Need(LovePlusLoverWeatherResolver.LocalWebSummary(date,force) == (byte)row["summary"], "Original local Web day weather: " + row);
                Need(LovePlusLoverWeatherResolver.LocalWebWeek(date,_ => force).SequenceEqual(row["week"].Values<byte>()),
                    "Original local Web week weather: " + row);
            }
            var state = new ScenarioGameState(); var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
            var readState = new LovePlusLocalWebReadState(state);
            Need(!readState.Refresh(new DateTime(2026,10,26)) && readState.IsNew(2) == null &&
                before == JsonConvert.SerializeObject(state.CaptureSnapshot()), "Legacy Web read history fabricated.");
            var dateRead = new DateTime(2026,10,26);
            Need(readState.MarkRead(2,dateRead) && !readState.MarkRead(2,dateRead) && readState.IsNew(2)==false &&
                readState.IsNew(0)==null, "Observed Web page initialized unrelated legacy history.");
            Need(readState.Refresh(dateRead.AddDays(1)) && readState.IsNew(2)==true, "Weather did not become new next day.");
            var restored = new LovePlusLocalWebReadState(ScenarioGameState.FromSnapshot(state.CaptureSnapshot()));
            Need(restored.IsNew(2)==true && restored.LastRead(2)==dateRead && restored.LastRead(0)==null, "Web read save roundtrip.");
            var fresh = new ScenarioGameState(); LovePlusLocalWebReadState.InitializeNewPlayer(fresh);
            var original = new LovePlusLocalWebReadState(fresh);
            for (var i=0;i<4;i++) Need(original.IsNew(i)==false && original.LastRead(i)==new DateTime(2000,1,1),"Original Web constructor.");
            Need(original.Refresh(dateRead), "Original Web constructor sentinel did not refresh.");
            for (var i=0;i<4;i++) Need(original.IsNew(i)==true,"Original fresh page update bit.");
            Debug.Log("LocalWebSmokeTest PASS266 original freshness boundaries,96 day/672 week weather summaries, shared read state and unknown legacy preservation.");
        }
        private static void Need(bool value,string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
