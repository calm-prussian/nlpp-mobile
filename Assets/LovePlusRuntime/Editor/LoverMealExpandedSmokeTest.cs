using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class LoverMealExpandedSmokeTest
    {
        public static void RunFromCommandLine()
        {
            foreach (var old in JObject.Parse(File.ReadAllText("tools/data/lover_food_record_native.json"))["rows"])
            {
                var legacy = new ScenarioGameState(); var snapshot = legacy.CaptureSnapshot(); snapshot.random_state_words = new uint[] { 1, 2, 3, 4 }; legacy.RestoreSnapshot(snapshot);
                foreach (var pair in ((JObject)old["initial"]).Properties()) legacy.WriteU8Flag(uint.Parse(pair.Name), (uint)pair.Value);
                LovePlusLoverFoodRecord.Record(legacy, (uint)old["first"], (uint)old["second"], 10, 16, 302, 9785);
                for (var flag = 0x04000000u; flag < 0x04000700; flag++)
                {
                    Require(legacy.ReadU8Flag(flag) == ((uint?)old["bytes"][flag.ToString()] ?? 0), "Existing42 meal bytes");
                    Require(legacy.ReadBitFlag(flag) == (old["bits"].Values<uint>().Contains(flag) ? 1 : 0), "Existing42 meal bits");
                }
            }
            var doc = JObject.Parse(File.ReadAllText("tools/data/lover_meal_expanded_native.json"));
            foreach (var row in doc["rows"])
            {
                var state = new ScenarioGameState();
                for (var i = 0u; i < 5; i++) state.WriteU8Flag(0x04000137u + i, (uint)row["skill"]);
                state.ReseedRandom(123);
                LovePlusLoverFoodRecord.Record(state, (uint)row["first"], (uint)row["second"], 10, 16, 302, 9785);
                for (var flag = 0x04000000u; flag < 0x04000893; flag++)
                {
                    var expected = (uint?)row["bytes"][flag.ToString()] ??
                        (flag >= 0x04000137 && flag < 0x0400013c ? (uint)row["skill"] : 0);
                    Require(state.ReadU8Flag(flag) == expected, "Cooking food=" + row["first"] + "/" + row["second"] + " byte=" + flag.ToString("x"));
                }
                for (var flag = 0x04000000u; flag < 0x04000700; flag++)
                    Require(state.ReadBitFlag(flag) == ((uint?)row["bits"][flag.ToString()] ?? 0), "Cooking bit=" + flag.ToString("x"));
                Require(state.CaptureRandomState().SequenceEqual(row["random"].Values<uint>()), "Extended meal PRNG");
                foreach (var time in row["time"])
                    Require(LovePlusFriendTimeFlags.IsEnabled(state, (uint)time[0], (uint)time[2], (int)time[3], (byte)time[1]), "Extended meal timeflag");
            }
            Debug.Log("LoverMealExpandedSmokeTest PASS300 original extended meal records plus42 existing randomized histories.");
        }
        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
