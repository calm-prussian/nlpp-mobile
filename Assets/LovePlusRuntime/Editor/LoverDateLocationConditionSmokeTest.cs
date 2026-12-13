using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateLocationConditionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_date_location_condition_native.json")));
            var maps = proof["maps"].Select(value => (short)value).ToArray();
            var matches = 0;
            foreach (var row in proof["match_matrix"])
                for (var i = 0; i < maps.Length; i++)
                {
                    Require(LovePlusLoverDateLocationConditionRules.MatchesSelectedMap(maps[i], (uint)row["argument"]) ==
                        ((int)row["values"][i] != 0), "729d98 map=" + maps[i] + " enum=" + row["argument"]);
                    matches++;
                }
            foreach (var row in proof["match_dispatch"])
            {
                Require(LovePlusLoverDateLocationConditionRules.MatchesSelectedMap((short)row[1], (uint)row[0]) ==
                    ((int)row[3] != 0), "40628c161 must ignore operand " + row[2]);
                matches++;
            }
            for (var i = 0; i < proof["backgrounds"].Count(); i++)
                Require(LovePlusLoverDateLocationConditionRules.BackgroundForEnum((uint)i) == (int)proof["backgrounds"][i], "40be90 enum=" + i);
            Require(LovePlusLoverDateLocationConditionRules.BackgroundForEnum(uint.MaxValue) == -1, "Unknown enum");
            var special = 0;
            foreach (var row in proof["calendar"].Concat(proof["overrides"]))
            {
                var date = new DateTime((int)row["date"][0], (int)row["date"][1], (int)row["date"][2],
                    (int)row["date"][3], (int)row["date"][4], 0);
                var skills = row["skills"].Select(value => (int)value).ToArray();
                var calls = new List<int>();
                var actual = LovePlusLoverDateLocationConditionRules.EvaluateSpecialSpot((uint)row["argument"],
                    (short)row["operand"], (bool)row["date_present"], skill => skills.Contains(skill), date,
                    (background, currentDate) =>
                    {
                        Require(currentDate == date, "198 must pass the condition clock unchanged");
                        calls.Add(background);
                        return LovePlusRenewalEnvironment.ResolveWithoutReputation(background, currentDate,
                            query => query == (int)row["query"], (int)row["query"] == 999).SpecialSpot;
                    });
                Require(actual == ((int)row["result"] != 0), "40628c198 " + row.ToString(Newtonsoft.Json.Formatting.None));
                Require(calls.SequenceEqual(row["calls"].Select(value => (int)value[0])), "198 call order/override gate");
                special++;
            }
            foreach (var row in proof["collector_flag_copy"])
                Require(((int)row[0] == 0 ? 0 : 1) == (int)row[1], "6ec28c SINF byte normalization");
            // Existing programme requirements must remain explicit errors.
            var rejected = false;
            try
            {
                LovePlusLoverDateLocationConditionRules.EvaluateSpecialSpotWithoutReputation(10, 0, true,
                    skill => false, new DateTime(2012, 4, 15, 12, 0, 0), query => false, false);
            }
            catch (NotSupportedException) { rejected = true; }
            Require(rejected, "Unbound gallery programme owner must not become false");
            Debug.Log("LoverDateLocationConditionSmokeTest PASS map=" + matches + " special=" + special);
        }

        private static void Require(bool condition, string diagnostic)
        {
            if (!condition) throw new InvalidOperationException(diagnostic);
        }
    }
}
