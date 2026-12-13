using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverOrdinaryAppearanceSmokeTest
    {
        public static void RunFromCommandLine()
        {
            LovePlusNativeFriendPrelude.PrepareResourceData(File.ReadAllText("unity-assets/bootstrap/LovePlusDemo/NativeFriendPrelude.json"));
            var document = JObject.Parse(File.ReadAllText("tools/data/lover_ordinary_appearance_native.json"));
            foreach (var row in document["cases"])
            {
                var owner = row["appearance"].ToObject<LovePlusLoverAppearanceState>();
                var relationship = row["relationship"].ToObject<LovePlusLoverFashionRelationship>();
                var before = JObject.FromObject(owner);
                var result = LovePlusLoverOrdinaryAppearance.Rebuild((uint)row["girl"], owner,
                    relationship, (byte)row["equipment"], (sbyte)row["override"], (byte)row["strength"]);
                var actual = JObject.FromObject(result.Appearance);
                actual.Remove("IsValid");
                if (!JToken.DeepEquals(actual, row["visible"]) ||
                    result.BodyStyle != unchecked((int)(uint)row["body_style"]))
                    throw new InvalidOperationException("Original ordinary appearance differs: " + row + " actual=" + actual + " style=" + result.BodyStyle);
                if (!JToken.DeepEquals(before, JObject.FromObject(owner)))
                    throw new InvalidOperationException("Display rebuilding mutated persistent appearance");
            }
            LoverDateOutfitCompletionSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_LOVER_ORDINARY_APPEARANCE_OK: " + ((JArray)document["cases"]).Count + " live Lover native rebuilds, all girls/equipment/casual fallback/tan; existing ending regression.");
        }
    }
}
