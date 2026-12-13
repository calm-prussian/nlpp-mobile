using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class LoverCookingExpandedSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var doc = JObject.Parse(File.ReadAllText("tools/data/lover_cooking_expanded_native.json"));
            foreach (var row in doc["rows"])
            {
                var state = new ScenarioGameState();
                for (var i = 0u; i < 5; i++) state.WriteU8Flag(0x04000137u + i, (uint)row["skill"]);
                LovePlusLoverFoodRecord.RecordHomeCooking(state, (uint)row["food"], 2, 6, 10, 16);
                for (var flag = 0x04000000u; flag < 0x04000893; flag++)
                {
                    var expected = (uint?)row["bytes"][flag.ToString()] ??
                        (flag >= 0x04000137 && flag < 0x0400013c ? (uint)row["skill"] : 0);
                    Require(state.ReadU8Flag(flag) == expected, "Cooking food=" + row["food"] + " byte=" + flag.ToString("x"));
                }
                for (var flag = 0x04000000u; flag < 0x04000700; flag++)
                    Require(state.ReadBitFlag(flag) == ((uint?)row["bits"][flag.ToString()] ?? 0), "Cooking bit=" + flag.ToString("x"));
            }
            Debug.Log("LoverCookingExpandedSmokeTest PASS1412 original all-food cooking records.");
        }
        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
