using System;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateArrivalSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var doc = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath, "../tools/data/lover_date_arrival_dispatch_native.json")));
            var count = 0;
            foreach (var row in doc["cases"])
            {
                var input = row["input"];
                var clock = input["execution"].ToObject<int[]>();
                //Current live-entry API uses validated DateTime and a real
                //calendar. Raw invalid clock bytes, Skip, programme301 and
                //missing calendar are retained as native-only evidence.
                if (!(bool)input["date_present"] || !(bool)input["context_present"] || !(bool)input["calendar_present"] ||
                    (int)input["arrival_mode"] == 0 || clock[4] > 23 || clock[5] > 59 || clock[6] > 59 ||
                    (int)input["scheduled_hour"] > 23 || (int)input["scheduled_minute"] > 59 ||
                    (int)input["feeling"] < 0 || (int)input["feeling"] > 255 || (long)input["character"] > 3) continue;
                var map = unchecked((short)(int)input["main_map"]);
                if (map == 301) continue;
                try { LovePlusLoverAppointmentCatalog.Find(map); }
                catch (ArgumentOutOfRangeException) { continue; }
                var profile = new LovePlusPlayerProfile("主人", "公", "しゅじん", "こう", 4, 14);
                var confession = new DateTime(2012, 4, 9);
                var calendar = new LovePlusLoverCalendar(profile, confession, (int)input["active_girl"]);
                var progression = new LovePlusProgressionState();
                LovePlusLoverModeState lover = null;
                var mode = (int)input["relationship_mode"];
                if ((bool)input["player_present"] && (mode == 2 || mode == 3))
                {
                    var girl = (uint)input["active_girl"];
                    progression.LoverMode.CompleteConfession((int)girl, progression.Relationship(girl),
                        new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                    var saved = progression.LoverMode.CaptureSnapshot();
                    saved.native_mode = mode; saved.shared.character_type = (int)input["character"];
                    saved.feeling = (int)input["feeling"];
                    lover = LovePlusLoverModeState.FromSnapshot(saved);
                }
                var appointments = new LovePlusLoverAppointmentState();
                appointments.BeginDraft(0);
                appointments.SelectDate(new DateTime(2012, 1, 1, (int)input["scheduled_hour"], (int)input["scheduled_minute"], 0));
                appointments.SelectSpot(map); appointments.CommitDraft(false);
                var executed = new DateTime(clock[0], clock[1], clock[2], clock[4], clock[5], clock[6], clock[7]);
                var entry = LovePlusLoverDateEntryContext.FromMainDateTask(appointments, executed);
                var date = new LovePlusLoverDateScriptState((int)input["context_replay"] != 0);
                date.InitializeEntryLocationAndHunger(map, executed);
                date.SetResolvedBackground((int)input["current_background"]);
                var before = JsonConvert.SerializeObject(date.CaptureSnapshot());
                var beforeLover = lover == null ? null : JsonConvert.SerializeObject(lover.CaptureSnapshot());
                var context = new LovePlusLoverDateArrivalContext(date, entry, lover, calendar);
                var commands = LovePlusNativeCommands.CreateDefault(null); context.Configure(commands);
                var runtime = new ScenarioRuntime(new ScenarioGameState(), commands);
                Require(Execute(runtime, Call(140, row["vm_push_arguments"].ToObject<uint[]>())) == (uint)row["result"],
                    "Native140 live arrival differs: " + input + " gate=" + row["gate"]);
                Require(JsonConvert.SerializeObject(date.CaptureSnapshot()) == before &&
                    (lover == null ? null : JsonConvert.SerializeObject(lover.CaptureSnapshot())) == beforeLover,
                    "Arrival query mutated its Date or Lover owner.");
                count++;
            }
            Debug.Log("LOVEPLUS_LOVER_DATE_ARRIVAL_OK nativeLiveCases=" + count +
                "; real calendar, mutable main map, matching mode2/3 Lover, zero-patience missing relationship and VM stack.");
        }

        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
