#if UNITY_EDITOR
using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class LoverTravelConditionSmokeTest
    {
        public static int Verify(string root)
        {
            var database = LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes(Path.Combine(root,
                "unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes")));
            var doc = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_travel_condition_native.json")));
            var count = 0;
            foreach (var row in (JArray)doc["cases"])
            {
                var policy = (int)row["policy"];
                var visited = new List<string>();
                var actual = database.EvaluateTravelCaptured((string)row["query"], p =>
                {
                    visited.Add(p.Selector + ":" + p.Operand + ":" + p.Argument + ":" + p.AuxiliaryArgument);
                    return policy == 1 || policy == 2 && p.Selector != 81 && p.Selector != 119 ||
                        policy == 3 && p.Selector != 18 && p.Selector != 22 && p.Selector != 26 && p.Selector != 31 && p.Selector != 32;
                });
                // 291 is handled in the actual native derived backend, outside
                // this callback; the oracle records that supplied dispatcher too.
                var expectedVisits = ((JArray)row["visited"]).Where(p => (int)p[0] != 291)
                    .Select(p => p[0] + ":" + p[1] + ":" + p[2] + ":" + p[3]).ToArray();
                Require(visited.SequenceEqual(expectedVisits), "Travel graph predicate traversal differs, case " + count);
                var expected = (JArray)row["output"];
                Require(actual.Count == expected.Count, "Travel captured result count differs, case " + count);
                for (var i = 0; i < actual.Count; i++)
                {
                    Require(actual[i].Token.ToString("x16") == (string)expected[i]["token"], "Travel captured result order differs.");
                    var conditions = ((JArray)expected[i]["conditions"]).Where(c => (int)c["selector"] != 0).ToArray();
                    Require(actual[i].Conditions.Count == conditions.Length, "Travel captured condition count differs.");
                    for (var j = 0; j < conditions.Length; j++)
                        Require(actual[i].Conditions[j].Selector == (ushort)conditions[j]["selector"] &&
                            actual[i].Conditions[j].Operand == (ushort)conditions[j]["operand"] &&
                            actual[i].Conditions[j].Argument == (uint)conditions[j]["argument"], "Travel captured path differs.");
                }
                count++;
            }
            return count;
        }
        public static void RunFromCommandLine() => Debug.Log("LOVER_TRAVEL_CONDITION_SMOKE_PASS checks=" + Verify(Directory.GetCurrentDirectory()));
        private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
#endif
