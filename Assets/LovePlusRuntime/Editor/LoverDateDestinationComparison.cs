using System;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateDestinationComparison
    {
        public static int Verify(string root)
        {
            var doc = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_date_destination_native.json")));
            var count = 0;
            foreach (var row in doc["preferences"])
            {
                Require(LovePlusLoverDateDestinationRules.LikesSpotWithoutMapOverrides((int)row["spot"],
                    (uint)row["girl"], (int)row["character"]) == ((int)row["result"] != 0),
                    "Date destination preference changed neutral/unknown/character behavior.");
                count++;
            }
            foreach (var row in doc["cases"])
            {
                var weather = new LovePlusNativeDateWeatherState
                {
                    selected = (uint)row["selected"], baseline = (uint)row["baseline"],
                    mode = (int)row["stage"], special = (int)row["replay"] != 0
                };
                var queries = 0;
                Func<bool> calendar = null;
                if (row["calendar"].Type != JTokenType.Null)
                    calendar = () => { queries++; return (int)row["calendar"] != 0; };
                var actual = LovePlusLoverDateDestinationRules.NeedsChangeWithoutMapOverrides(weather.Weather,
                    (int)row["spot"], (int)row["month"], (int)row["hour"], calendar);
                Require(actual == ((int)row["result"] != 0), "Original weather destination predicate differs: " + row);
                // 201's other calendar query discards its result; only305 uses129.
                if ((int)row["spot"] == 305)
                    Require(queries == ((JArray)row["calendar_calls"]).Count, "Calendar query was eager or bypassed.");
                count++;
            }
            foreach (var row in doc["umbrellas"])
            {
                var snapshot = new LovePlusLoverDateScriptState().CaptureSnapshot();
                snapshot.context_umbrella = (bool)row["context"] ? (byte?)row["umbrella"] : null;
                snapshot.pending_4ed = 23; snapshot.pending_4ee = 24;
                var owner = LovePlusLoverDateScriptState.Restore(snapshot);
                owner.StartUmbrella((uint)row["selected"]);
                var actual = owner.CaptureSnapshot();
                Require(actual.pending_4ed == (byte)row["pending"][0] && actual.pending_4ee == (byte)row["pending"][1] &&
                    actual.context_umbrella == ((bool)row["context"] ? (byte?)row["after"] : null),
                    "Original umbrella state differs.");
                var restored = LovePlusLoverDateScriptState.Restore(JsonConvert.DeserializeObject<LovePlusLoverDateScriptState.Snapshot>(
                    JsonConvert.SerializeObject(actual)));
                Require(JsonConvert.SerializeObject(restored.CaptureSnapshot()) == JsonConvert.SerializeObject(actual),
                    "Umbrella context byte failed JSON persistence.");
                count++;
            }
            foreach (var row in doc["changes"])
            {
                var owner = new LovePlusLoverDateScriptState(true);
                owner.SetPart(10); // remembered map remains the previous -1.
                var expected = owner.CaptureSnapshot();
                expected.main_map = (short)row["result"];
                owner.SetRainyMap((uint)row["request"]);
                Require(JsonConvert.SerializeObject(owner.CaptureSnapshot()) == JsonConvert.SerializeObject(expected),
                    "Rainy map setter changed another field or applied a replay guard.");
                count++;
            }
            return count;
        }

        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
