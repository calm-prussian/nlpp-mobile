using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LplusNightwearSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var count = Verify(Directory.GetCurrentDirectory());
            Debug.Log("LOVEPLUS_LPLUS_NIGHTWEAR_OK: " + count + " original ARM clothing/cache/RNG and full coordinate comparisons.");
        }

        public static int Verify(string root, string proofPath = null)
        {
            LovePlusNativeFriendPrelude.PrepareResourceData(File.ReadAllText(Path.Combine(root,
                "unity-assets/bootstrap/LovePlusDemo/NativeFriendPrelude.json")));
            LovePlusLoverDateAccessories.PrepareResourceData(File.ReadAllText(Path.Combine(root,
                "unity-assets/bootstrap/LovePlusDemo/NativeCoordinateMetadata.json")));
            var document = proofPath == null ? JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lplus_nightwear_native.json"))) : new JObject { ["cases"] = new JArray() };
            var count = 0;
            foreach (var row in document["cases"])
            {
                var owner = LovePlusLoverAppearanceState.CreateNew();
                owner.leg_kind_26a = (byte)row["legkind"];
                if ((int)row["seen"] != 0) Array.Fill(owner.clothing_owned_1f4, uint.MaxValue);
                var draws = new List<uint[]>();
                uint seed = 3;
                LovePlusLplusNightwear.Resolve((int)row["girl"], 10, (int)row["month"], (int)row["personality"],
                    owner, _ => (int)row["inventory"] != 0, bound =>
                    {
                        seed = unchecked(1664525 * seed + 1013904223);
                        var result = seed % bound; draws.Add(new[] { bound, result }); return result;
                    });
                var cache = new int[] { owner.nightwear_body_308.Value, owner.nightwear_body_variant_30a.Value,
                    owner.nightwear_leg_30c.Value, owner.nightwear_leg_variant_30e.Value };
                Require(JToken.DeepEquals(JArray.FromObject(cache), row["cache"]) &&
                    JToken.DeepEquals(JArray.FromObject(draws), row["draws"]), "Nightwear candidate/cache/RNG differs: " + count);
                count++;
            }
            document = JObject.Parse(File.ReadAllText(proofPath ?? Path.Combine(root, "tools/data/lplus_nightwear_coordinate_native.json")));
            foreach (var row in document["cases"])
            {
                var owner = row["appearance"].ToObject<LovePlusLoverAppearanceState>();
                var relation = row["relationship"].ToObject<LovePlusLoverFashionRelationship>();
                var originalRelation = JObject.FromObject(relation);
                var inventory = row["inventory"].ToObject<int[]>();
                LovePlusCoordinateAppearance previousCasual = null;
                foreach (var expected in new[] { row, row["repeat"] })
                {
                    var draws = (JArray)expected["draws"]; var index = 0;
                    var label = "Nightwear coordinate " + count;
                    var prepared = LovePlusLplusNightwear.Prepare((uint)row["girl"], (int)row["context"],
                        new DateTime(2026, (int)row["month"], 15), (int)row["personality"], (int)row["feeling"],
                        owner, relation, inventory.Contains, _ => false, bound =>
                        {
                            Require(index < draws.Count && (uint)draws[index][0] == bound,
                                label + " RNG " + index + " bound=" + bound + " expected=" + draws.ElementAtOrDefault(index));
                            return (uint)draws[index++][1];
                        }, 1, (int)row["charm"], previousCasual, activityMode: (byte?)row["mode"] ?? 0);
                    Require(index == draws.Count, label + " skipped RNG draws.");
                    LoverDateCoordinateComparison.Check(prepared.Visible, expected["expected"], label);
                    LoverDateCoordinateComparison.Check(prepared.Casual, expected["expected"]["casual"], label + " casual");
                    var actual = JObject.FromObject(owner);
                    foreach (var field in ((JObject)expected["after"]).Properties())
                        Require(JToken.DeepEquals(actual[field.Name], field.Value), label + " owner " + field.Name +
                            " actual=" + actual[field.Name] + " expected=" + field.Value);
                    Require(JToken.DeepEquals(originalRelation, JObject.FromObject(relation)), label + " mutated relationship.");
                    previousCasual = prepared.Casual;
                    count++;
                }
            }
            return count;
        }

        private static void Require(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }
    }
}
