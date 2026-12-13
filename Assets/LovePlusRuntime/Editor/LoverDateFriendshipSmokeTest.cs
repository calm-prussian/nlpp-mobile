using System;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateFriendshipSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var doc = JObject.Parse(File.ReadAllText("tools/data/lover_date_friendship_native.json"));
            var count = 0;
            foreach (var row in doc["cases"])
            {
                if (!(bool)row["script"] || !(bool)row["player"]) continue;
                var progression = new LovePlusProgressionState();
                var girl = (int)row["active_girl"];
                progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl),
                    new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                var snapshot = progression.LoverMode.CaptureSnapshot();
                snapshot.friendship = (int)row["current"];
                snapshot.friendship_previous = (int)row["previous"];
                var lover = LovePlusLoverModeState.FromSnapshot(snapshot);
                var game = new ScenarioGameState();
                var before = JsonConvert.SerializeObject(game.CaptureSnapshot());
                var commands = LovePlusNativeCommands.CreateDefault(null);
                new LovePlusLoverDateRelationshipContext(lover, new LovePlusLoverDateScriptState(), 0)
                    .Configure(commands, (int)row["replay"] != 0);
                Execute(new ScenarioRuntime(game, commands), Call(84, row["arguments"].ToObject<uint[]>()));
                Require(lover.Friendship == (int)row["result"] && lover.PreviousFriendship == (int)row["result_previous"],
                    "84 original signed32/owner/replay differs: " + row);
                Require(JsonConvert.SerializeObject(game.CaptureSnapshot()) == before &&
                    progression.LoverMode.Friendship == 0, "84 escaped date transaction");
                var restored = LovePlusLoverModeState.FromSnapshot(JsonConvert.DeserializeObject<LovePlusLoverModeSnapshot>(
                    JsonConvert.SerializeObject(lover.CaptureSnapshot())));
                Require(restored.Friendship == lover.Friendship && restored.PreviousFriendship == lover.PreviousFriendship,
                    "84 previous value did not survive JSON");
                snapshot.friendship_previous = null;
                var legacy = LovePlusLoverModeState.FromSnapshot(snapshot);
                Require(legacy.PreviousFriendship == null, "Legacy previous value invented");
                legacy.AddFriendshipDelta(0);
                Require(legacy.PreviousFriendship == snapshot.friendship, "Zero delta must capture previous");
                count++;
            }
            var noops = JObject.Parse(File.ReadAllText("tools/data/date_spot_result_native.json"));
            foreach (var row in noops["cases"])
            {
                var game = new ScenarioGameState();
                var before = JsonConvert.SerializeObject(game.CaptureSnapshot());
                Execute(new ScenarioRuntime(game, LovePlusNativeCommands.CreateDefault(null)),
                    Call(150, row["arguments"].ToObject<uint[]>()));
                Require(JsonConvert.SerializeObject(game.CaptureSnapshot()) == before, "150 invented persistent result");
            }
            Debug.Log("LOVEPLUS_LOVER_DATE_FRIENDSHIP_OK: " + count + " original84 cases," +
                ((JArray)noops["cases"]).Count + " native150 no-ops; JSON/isolation/legacy");
        }

        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
