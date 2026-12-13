using System;
using System.IO;
using LovePlus.Scenario;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusLoverVisibleFashionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var database = LovePlusFashionDocument.FromJson(File.ReadAllText("build/LovePlusContentFull/v1/performance/unity_fashion_v1.json"));
            var document = JObject.Parse(File.ReadAllText("tools/data/lover_visible_fashion_native.json"));
            foreach (var row in document["cases"])
            {
                var owner = row["owner"].ToObject<LovePlusLoverAppearanceState>();
                var before = row["before"].ToObject<LovePlusCoordinateAppearance>();
                var serialized = JObject.FromObject(before);
                var visible = LovePlusVisibleFashion.PrepareLover((uint)row["girl"], before,
                    (int)row["background"], (int)row["mode"], (uint)row["coat"], (uint)row["outer"], database,
                    owner, filterBackground: (bool)row["filtering"]);
                var actual = JObject.FromObject(visible); actual.Remove("IsValid");
                if (!JToken.DeepEquals(actual, row["expected"]) || owner.flags_20c != (uint)row["flags"] ||
                    owner.display_accessory_seen_32c != (uint)row["seen"])
                    throw new InvalidOperationException("Lover visible descriptor differs from original: " + row + " actual=" + actual);
                if (!JToken.DeepEquals(serialized, JObject.FromObject(before)))
                    throw new InvalidOperationException("Visible filtering changed the persistent outfit descriptor");
            }
            LovePlusVisibleFashionSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_LOVER_VISIBLE_FASHION_OK: actual live41d7ac, filtered/unfiltered entry, allgirls, native extra accessory history, persistent descriptor isolation; Friend regression");
        }
    }
}
