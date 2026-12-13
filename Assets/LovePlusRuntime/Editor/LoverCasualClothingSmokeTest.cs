using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverCasualClothingSmokeTest
    {
        public static void RunFromCommandLine()
        {
            RunAll(Path.GetFullPath(Path.Combine(Application.dataPath, "..")));
            Debug.Log("LOVEPLUS_CASUAL_CLOTHING_OK:96 unchanged41c9c8,48 full419320 and32 daily-reset cases, RNG, private/date histories and save restoration.");
        }
        public static void RunAll(string root)
        {
            VerifyDailyReset(root);
            VerifyCoordinate(root);
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_casual_clothing_native.json")));
            foreach (var row in proof["rows"])
            {
                var owner = LovePlusLoverAppearanceState.CreateNew();
                owner.style_263 = (sbyte)row["style"]; owner.nightwear_palette_268 = (byte)row["palette"];
                owner.flags_20c = (uint)row["flags"]; owner.clothing_unlock_2bc = row["unlocks"].ToObject<uint[]>();
                owner.clothing_history_84 = row["histories"][0].ToObject<uint[]>();
                owner.clothing_history_124 = row["histories"][1].ToObject<uint[]>();
                owner.clothing_seen_298 = row["seen"].ToObject<uint[]>();
                var original = owner.Copy(); var inventory = row["inventory"].ToObject<int[]>();
                var index = 0; var draws = (JArray)row["draws"];
                Func<uint, uint> random = bound =>
                {
                    Need(index < draws.Count && (uint)draws[index][0] == bound,
                        "Casual RNG order differs: girl=" + row["girl"] + " month=" + row["month"] + " variant=" + row["variant"] + " index=" + index + " bound=" + bound + " expected=" + (index < draws.Count ? draws[index].ToString() : "end"));
                    return (uint)draws[index++][1];
                };
                var result = LovePlusLoverDateClothing.ResolveCasual((int)row["girl"], (int)row["month"],
                    (int)row["personality"], owner, inventory.Contains, random,
                    () => throw new InvalidOperationException("Unexpected casual school fallback: " + row));
                for (var slot = 0; slot < 4; ++slot)
                    Need(result.Selectors[slot] == (int)row["expected"]["cloth"][slot][0] &&
                        result.Variants[slot] == (byte)row["expected"]["cloth"][slot][1], "Casual clothing differs: " + row);
                Need(index == draws.Count, "Casual selection skipped original RNG draws.");
                Need(owner.clothing_history_84.SequenceEqual(row["history_after"][0].ToObject<uint[]>()) &&
                    owner.clothing_history_124.SequenceEqual(row["history_after"][1].ToObject<uint[]>()) &&
                    owner.clothing_history_124.SequenceEqual(original.clothing_history_124), "Casual selection changed the wrong history owner.");
                Need(owner.clothing_seen_298.SequenceEqual(row["seen_after"].ToObject<uint[]>()), "Casual seen-item bank differs.");
                Need(original.clothing_history_84.SequenceEqual(row["histories"][0].ToObject<uint[]>()), "Casual transaction aliases its baseline.");
                var restored = JsonConvert.DeserializeObject<LovePlusLoverAppearanceState>(JsonConvert.SerializeObject(owner));
                Need(restored.clothing_history_84.SequenceEqual(owner.clothing_history_84) &&
                    restored.clothing_history_124.SequenceEqual(owner.clothing_history_124), "Casual histories did not survive save restoration.");
            }
        }
        private static void VerifyDailyReset(string root)
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_daily_fashion_native.json")));
            LovePlusLoverDateAccessories.PrepareResourceData(File.ReadAllText(Path.Combine(root, "unity-assets/bootstrap/LovePlusDemo/NativeCoordinateMetadata.json")));
            foreach (var row in proof["rows"])
            {
                var owner = row["before"].ToObject<LovePlusLoverAppearanceState>();
                owner.casual_descriptor_0c = Descriptor(row["before_casual"]);
                var state = new ScenarioGameState();
                foreach (var flag in ((JObject)row["bit_flags"]).Properties()) state.WriteBitFlag(uint.Parse(flag.Name), (byte)flag.Value);
                foreach (var flag in ((JObject)row["byte_flags"]).Properties()) state.WriteU8Flag(uint.Parse(flag.Name), (byte)flag.Value);
                LovePlusLoverCasualCoordinate.ResetPersistentDailyOwner(owner, state, (int)row["days"], (bool)row["boundary"]);
                var after = JObject.FromObject(owner);
                foreach (var field in ((JObject)row["after"]).Properties())
                    Need(JToken.DeepEquals(after[field.Name], field.Value), "Daily Fashion owner differs field=" + field.Name + " actual=" + after[field.Name] + " expected=" + field.Value);
                Check(owner.casual_descriptor_0c, row["casual"], "daily reset");
                var restored = JsonConvert.DeserializeObject<LovePlusLoverAppearanceState>(JsonConvert.SerializeObject(owner));
                Need(JToken.DeepEquals(after, JObject.FromObject(restored)), "Daily Fashion did not survive save restoration.");
            }
            var unknown = new LovePlusLoverAppearanceState();
            LovePlusLoverCasualCoordinate.ResetPersistentDailyOwner(unknown, new ScenarioGameState(), 0, false);
            Need(!unknown.previous_display_accessory_332.HasValue && unknown.display_accessory_330 == -1 &&
                unknown.cached_clothing_304 == -1, "Daily reset invented the previous display accessory.");
        }
        public static int VerifyCoordinate(string root, string proofPath = null)
        {
            LovePlusLoverDateAccessories.PrepareResourceData(File.ReadAllText(Path.Combine(root, "unity-assets/bootstrap/LovePlusDemo/NativeCoordinateMetadata.json")));
            var proof = JObject.Parse(File.ReadAllText(proofPath ?? Path.Combine(root, "tools/data/lover_casual_coordinate_native.json")));
            var count = 0;
            foreach (var row in proof["rows"])
            {
                var owner = row["appearance"].ToObject<LovePlusLoverAppearanceState>();
                owner.casual_descriptor_0c = Descriptor(row["saved_casual"]);
                var relationship = row["relationship"].ToObject<LovePlusLoverFashionRelationship>();
                var temporary = Descriptor(row["temporary"]);
                var originalTemporary = temporary == null ? null : JObject.FromObject(temporary);
                var inventory = row["inventory"].ToObject<int[]>(); var draws = (JArray)row["draws"]; var index = 0;
                var label = " girl=" + row["girl"] + " variant=" + row["variant"] + " repeat=" + row["repeat"];
                Func<uint, uint> random = bound =>
                {
                    Need(index < draws.Count && (uint)draws[index][0] == bound,
                        "Full casual RNG differs" + label + " index=" + index + " bound=" + bound + " expected=" + draws.ElementAtOrDefault(index));
                    return (uint)draws[index++][1];
                };
                var prepared = LovePlusLoverCasualCoordinate.Prepare((uint)row["girl"], (int)row["context"],
                    new DateTime(2026, (int)row["month"], 15, 12, 0, 0), (int)row["personality"], (int)row["feeling"],
                    owner, relationship, inventory.Contains, _ => false, random, 1, 0, Descriptor(row["previous_casual"]), activityMode: (byte?)row["mode"] ?? 0, temporary: temporary);
                Need(index == draws.Count, "Full casual skipped RNG" + label);
                if (temporary != null)
                {
                    Need(JToken.DeepEquals(originalTemporary, JObject.FromObject(temporary)), "Temporary input was mutated" + label);
                    Check(temporary, row["expected"]["temporary"], label + " unchanged temporary");
                }
                Check(prepared.Visible, row["expected"], label + " visible");
                Check(prepared.Casual, row["expected"]["casual"], label + " runtime casual");
                Check(owner.casual_descriptor_0c, row["casual_after"], label + " saved casual");
                var after = JObject.FromObject(owner);
                foreach (var field in ((JObject)row["after"]).Properties())
                    Need(JToken.DeepEquals(after[field.Name], field.Value), "Full casual owner differs" + label + " field=" + field.Name);
                Need(JToken.DeepEquals(JObject.FromObject(relationship), JObject.FromObject(row["relationship_after"].ToObject<LovePlusLoverFashionRelationship>())), "Casual coordinate changed relationship" + label);
                count++;
            }
            return count;
        }
        internal static LovePlusCoordinateAppearance Descriptor(JToken token)
        {
            if (token == null || token.Type == JTokenType.Null) return null;
            var value = new LovePlusCoordinateAppearance();
            for (var i = 0; i < 4; ++i) { value.Cloth[i] = (int)token["cloth"][i][0]; value.Variants[i] = (uint)token["cloth"][i][1]; }
            value.Items = token["items"].ToObject<int[]>(); value.GeneratedItems = token["generated_items"].ToObject<int[]>();
            value.Hair = (int)token["hair"]; value.Color = token["color"].ToObject<uint[]>();
            value.HairVariant = unchecked((ushort)((int?)token["hair_variant"] ?? 0));
            if (token["suntan"] != null)
            { value.SuntanMode = (int)token["suntan"][0]; value.SuntanStrength = (uint)token["suntan"][1]; value.ColorKind = (byte)token["suntan"][2]; }
            return value;
        }
        internal static void Check(LovePlusCoordinateAppearance value, JToken expected, string label)
        {
            var target = Descriptor(expected);
            Need(value.Cloth.SequenceEqual(target.Cloth) && value.Variants.SequenceEqual(target.Variants), "Full casual clothes differ" + label);
            Need(value.Items.SequenceEqual(target.Items) && value.GeneratedItems.SequenceEqual(target.GeneratedItems), "Full casual items differ" + label);
            Need(value.Hair == target.Hair && value.Color.SequenceEqual(target.Color), "Full casual hair/color differ" + label + " actual=" + value.Hair + " expected=" + target.Hair);
            if (expected["suntan"] != null) Need(value.HairVariant == target.HairVariant && value.SuntanMode == target.SuntanMode &&
                value.SuntanStrength == target.SuntanStrength && value.ColorKind == target.ColorKind, "Full casual scalar differs" + label);
        }
        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
