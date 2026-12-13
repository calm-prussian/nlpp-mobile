using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace LovePlus.Scenario.Editor
{
    // Shared by the Unity smoke test and the standalone Mono contract test.
    public static class LoverDateCoordinateComparison
    {
        public static int Verify(string root)
        {
            LovePlusLoverDateAccessories.PrepareResourceData(File.ReadAllText(Path.Combine(root,
                "unity-assets/bootstrap/LovePlusDemo/NativeCoordinateMetadata.json")));
            var doc = JObject.Parse(File.ReadAllText(Path.Combine(root,
                "tools/data/lover_date_coordinate_native.json")));
            var count = 0;
            foreach (var row in doc["cases"])
            {
                var label = " girl=" + row["girl"] + " month=" + row["month"];
                var owner = row["appearance"].ToObject<LovePlusLoverAppearanceState>();
                var relationship = row["relationship"].ToObject<LovePlusLoverFashionRelationship>();
                var inventory = row["inventory"].ToObject<int[]>();
                var index = 0;
                var draws = (JArray)row["draws"];
                Func<uint, uint> next = bound =>
                {
                    Require(index < draws.Count && (uint)draws[index][0] == bound,
                        "RNG mismatch" + label + " draw=" + index + " actualBound=" + bound + " expected=" + draws.ElementAtOrDefault(index));
                    return (uint)draws[index++][1];
                };
                var originalOwner = JObject.FromObject(owner);
                var originalRelation = JObject.FromObject(relationship);
                var prepared = LovePlusLoverDateCoordinate.Prepare((uint)row["girl"], (int)row["context"],
                    (int)row["month"], (int)row["personality"], (int)row["feeling"],
                    (int)row["runtime_kind"], (int)row["charm"], (int)row["item_request"],
                    (int)row["background"], owner, relationship, inventory.Contains, item => false, next);
                Require(JToken.DeepEquals(originalOwner, JObject.FromObject(owner)) &&
                    JToken.DeepEquals(originalRelation, JObject.FromObject(relationship)), "Preparation mutated its source owners" + label);
                owner = prepared.Owner;
                relationship = prepared.Relationship;
                var result = prepared.Coordinate;
                Require(JToken.DeepEquals(JObject.FromObject(relationship), JObject.FromObject(row["relationship_after"].ToObject<LovePlusLoverFashionRelationship>())),
                    "Relationship side effects differ" + label + " actual=" + JObject.FromObject(relationship) + " expected=" + row["relationship_after"]);
                Require(index == draws.Count, "Coordinate skipped RNG draws" + label + " actual=" + index + " expected=" + draws.Count + " hair=" + result.Appearance.Hair);
                Check(result.Appearance, row["expected"], label + " output");
                Check(result.Temporary, row["expected"]["temporary"], label + " temporary");
                Require(result.ChangeFlags == (uint)row["change_flags"], "Change flags differ" + label + " actual=" + result.ChangeFlags + " expected=" + row["change_flags"]);
                Require(result.AccessoryToCheck == (int)row["accessory_to_check"], "Accessory check differs" + label);
                var after = JObject.FromObject(owner);
                foreach (var field in ((JObject)row["after"]).Properties())
                    Require(JToken.DeepEquals(after[field.Name], field.Value), "Persistent owner differs" + label + " field=" + field.Name + " actual=" + after[field.Name] + " expected=" + field.Value);
                count++;
            }
            return count;
        }

        public static int VerifyReuse(string root)
        {
            LovePlusLoverDateAccessories.PrepareResourceData(File.ReadAllText(Path.Combine(root,
                "unity-assets/bootstrap/LovePlusDemo/NativeCoordinateMetadata.json")));
            var doc = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_date_outfit_reuse_native.json")));
            var count = 0;
            foreach (var row in doc["cases"])
            {
                var girl = (uint)row["girl"];
                var personality = (int)row["personality"];
                var feeling = (int)row["feeling"];
                var label = " reuse girl=" + girl + " date=" + row["date"];
                var inventory = row["inventory"].ToObject<int[]>();
                var draws = (JArray)row["first_draws"];
                var index = 0;
                Func<uint, uint> next = bound =>
                {
                    Require(index < draws.Count && (uint)draws[index][0] == bound,
                        "Reuse RNG mismatch" + label + " draw=" + index + " bound=" + bound);
                    return (uint)draws[index++][1];
                };
                var prepared = LovePlusLoverDateCoordinate.Prepare(girl, 3,
                    DateTime.Parse((string)row["date"]).Month, personality, feeling,
                    FeelingLevel(personality, feeling), (int)row["charm"], 0, 0,
                    row["appearance"].ToObject<LovePlusLoverAppearanceState>(),
                    row["relationship"].ToObject<LovePlusLoverFashionRelationship>(), inventory.Contains, _ => false, next);
                Require(index == draws.Count, "Fresh outfit skipped native RNG draws" + label);
                var expectedState = (JObject)row["first_state"].DeepClone();
                var expectedOwner = (JObject)row["first_after"].DeepClone();
                Check(prepared.Coordinate.Appearance, expectedState, label);
                var relationship = JObject.FromObject(prepared.Relationship);
                Require(JToken.DeepEquals(relationship, JObject.FromObject(row["relationship_after"].ToObject<LovePlusLoverFashionRelationship>())), "Fresh relationship differs" + label);
                foreach (var step in row["steps"])
                {
                    draws = (JArray)step["draws"];
                    index = 0;
                    var previous = prepared.Coordinate;
                    prepared.Coordinate = LovePlusLoverDateCoordinate.Reuse(girl,
                        DateTime.Parse((string)step["date"]).Month, personality,
                        FeelingLevel(personality, (int)step["feeling"]), (int)row["charm"], prepared.Owner,
                        prepared.Relationship, previous, inventory.Contains, _ => false, next);
                    Require(index == draws.Count, "Reuse skipped native RNG draws" + label);
                    foreach (var field in ((JObject)step["state_changed"]).Properties())
                        expectedState[field.Name] = field.Value[1].DeepClone();
                    foreach (var field in ((JObject)step["appearance_changed"]).Properties())
                        expectedOwner[field.Name] = field.Value[1].DeepClone();
                    Check(prepared.Coordinate.Appearance, expectedState, label + " " + step["label"]);
                    Check(prepared.Coordinate.Temporary, expectedState["temporary"], label + " temporary");
                    Require(prepared.Coordinate.ChangeFlags == (uint)step["change_flags"][1] &&
                        prepared.Coordinate.AccessoryToCheck == (int)step["accessory_to_check"][1],
                        "Reuse overwrote original FashionCheck fields" + label);
                    var actual = JObject.FromObject(prepared.Owner);
                    foreach (var field in expectedOwner.Properties())
                        Require(JToken.DeepEquals(actual[field.Name], field.Value),
                            "Reuse persistent appearance differs" + label + " field=" + field.Name);
                    Require(JToken.DeepEquals(relationship, JObject.FromObject(prepared.Relationship)),
                        "Reuse changed the relationship" + label);
                    count++;
                }
            }
            return count;
        }

        // 726a30: keep this portable fixture reader independent of the full VM.
        private static int FeelingLevel(int personality, int feeling) => LovePlusGirlFeelingRules.Level(personality, feeling);

        private static LovePlusCoordinateAppearance Descriptor(JToken source)
        {
            var result = new LovePlusCoordinateAppearance();
            for (var i = 0; i < 4; i++)
            {
                result.Cloth[i] = (int)source["cloth"][i][0];
                result.Variants[i] = (uint)source["cloth"][i][1];
            }
            result.Items = source["items"].ToObject<int[]>();
            result.GeneratedItems = source["generated_items"].ToObject<int[]>();
            result.Hair = (int)source["hair"];
            result.HairVariant = unchecked((ushort)((int?)source["hair_variant"] ?? 0));
            result.Color = source["color"].ToObject<uint[]>();
            if (source["suntan"] != null)
            {
                result.SuntanMode = (int)source["suntan"][0];
                result.SuntanStrength = (uint)source["suntan"][1];
                result.ColorKind = (byte)source["suntan"][2];
            }
            return result;
        }
        internal static void Check(LovePlusCoordinateAppearance actual, JToken source, string label)
        {
            var expected = Descriptor(source);
            Require(actual.Cloth.SequenceEqual(expected.Cloth) && actual.Variants.SequenceEqual(expected.Variants), "Cloth differs" + label);
            Require(actual.Items.SequenceEqual(expected.Items), "Items differ" + label + " actual=" + string.Join(",", actual.Items) + " expected=" + string.Join(",", expected.Items));
            Require(actual.GeneratedItems.SequenceEqual(expected.GeneratedItems), "Generated items differ" + label);
            Require(actual.Hair == expected.Hair, "Hair differs" + label + " actual=" + actual.Hair + " expected=" + expected.Hair);
            Require(actual.Color.SequenceEqual(expected.Color), "Color differs" + label);
            if (source["suntan"] != null)
                Require(actual.ColorKind == expected.ColorKind && actual.SuntanMode == expected.SuntanMode && actual.SuntanStrength == expected.SuntanStrength && actual.HairVariant == expected.HairVariant, "Appearance scalar differs" + label);
        }
        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
