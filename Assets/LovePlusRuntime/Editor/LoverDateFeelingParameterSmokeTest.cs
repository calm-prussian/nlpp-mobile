using System;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateFeelingParameterSmokeTest
    {
        public static void RunFromCommandLine() => Debug.Log("LOVEPLUS_DATE_FEELING_PARAMETER_OK: " + Verify(Directory.GetCurrentDirectory()));
        public static int Verify(string root)
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_date_feeling_parameter_native.json")));
            var count = 0;
            foreach (var row in proof["rows"])
            {
                var p = row["input"];
                var progression = new LovePlusProgressionState();
                progression.LoverMode.CompleteConfession(0, progression.Relationship(0),
                    new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                var snapshot = progression.LoverMode.CaptureSnapshot();
                snapshot.shared.character_type = (int)p["character"];
                snapshot.feeling = (int)p["feeling"]; snapshot.feeling_previous = (int)p["previous"];
                var lover = LovePlusLoverModeState.FromSnapshot(snapshot);
                var dateSnapshot = new LovePlusLoverDateScriptState().CaptureSnapshot();
                dateSnapshot.flags[22] = (byte)p["flag_435"];
                var date = LovePlusLoverDateScriptState.Restore(dateSnapshot);
                date.SetSelectedSkills(p["skills"].ToObject<int[]>());
                var context = new LovePlusLoverDateRelationshipContext(lover, date, (int)p["date_type"], progression.Relationship);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                context.Configure(commands, (byte)p["replay"] != 0);
                var state = new ScenarioGameState();
                var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
                Execute(new ScenarioRuntime(state, commands), Call(87, row["arguments"].ToObject<uint[]>()));
                var expected = row["after"]["records"]["lover"];
                if (lover.Feeling != (int)expected["current"] || lover.PreviousFeeling != (int)expected["previous"] ||
                    date.CaptureSnapshot().flags[22] != (byte)row["after"]["flag_435"])
                    throw new InvalidOperationException("Date87 original owner/rules differ: " + row);
                if (before != JsonConvert.SerializeObject(state.CaptureSnapshot()))
                    throw new InvalidOperationException("Date87 leaked into generic native-value state.");
                count++;
            }
            return count;
        }
    }
}
