using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateAppearanceSmokeTest
    {
        private sealed class Draws
        {
            private readonly JArray rows;
            private int index;
            public Draws(JToken value) { rows = (JArray)value; }
            public uint Next(uint bound)
            {
                Require(index < rows.Count && (uint)rows[index][0] == bound, "Date appearance RNG bound/order differs at " + index);
                return (uint)rows[index++][1];
            }
            public void Complete() => Require(index == rows.Count, "Date appearance skipped original RNG draws.");
        }
        public static void RunFromCommandLine()
        {
            var clothing = Read("clothing");
            foreach (var row in clothing["cases"])
            {
                var a = LovePlusLoverAppearanceState.CreateNew();
                a.style_263 = (sbyte)row["style"]; a.preference_264 = (sbyte)row["preference"];
                a.leg_kind_26a = (byte)row["leg"]; a.color_request_31f = (byte)row["color"]; a.type_request_320 = (byte)row["type"];
                a.style_score_265 = (byte)row["scores"][0]; a.style_score_266 = (byte)row["scores"][1]; a.style_score_267 = (byte)row["scores"][2];
                a.flags_20c = (uint)row["flags"]; a.clothing_unlock_2bc = row["unlocks"].ToObject<uint[]>();
                a.clothing_owned_1f4 = row["owned"].ToObject<uint[]>();
                a.clothing_history_84 = row["histories"][0].ToObject<uint[]>();
                a.clothing_history_124 = row["histories"][1].ToObject<uint[]>();
                var inventory = row["inventory"].ToObject<int[]>();
                var draws = new Draws(row["draws"]);
                var result = LovePlusLoverDateClothing.Resolve((int)row["girl"], (int)row["month"], (int)row["personality"],
                    (int)row["feeling"], (int)row["change"] != 0, a, inventory.Contains, draws.Next,
                    () => throw new InvalidOperationException("Unexpected school fallback: " + row));
                for (var slot = 0; slot < 4; slot++)
                    Require(result.Selectors[slot] == (int)row["expected"]["cloth"][slot][0] &&
                        result.Variants[slot] == (int)row["expected"]["cloth"][slot][1], "Date clothing differs: " + row);
                Require(a.preference_264 == (int)row["preference_after"] &&
                    result.PreferredStyleSatisfied == ((int)row["satisfied"] != 0), "Date clothing preference differs.");
                Require(a.clothing_history_84.SequenceEqual(row["history_after"][0].ToObject<uint[]>()) &&
                    a.clothing_history_124.SequenceEqual(row["history_after"][1].ToObject<uint[]>()), "Date clothing history differs.");
                draws.Complete();
            }
            var hair = Read("hair");
            foreach (var row in hair["cases"])
            {
                var a = LovePlusLoverAppearanceState.CreateNew();
                a.hair_210 = (sbyte)row["family"]; a.hair_212 = (sbyte)row["style"];
                a.hair_request_31e = (byte)row["request"]; a.hair_213 = (sbyte)row["pending"];
                a.hair_214 = (byte)row["preferred"]; a.hair_preferences_215 = row["preferences"].ToObject<sbyte[]>();
                var draws = new Draws(row["draws"]);
                var result = LovePlusLoverDateHair.Resolve((int)row["girl"], (int)row["family"], (int)row["body"],
                    (int)row["background"], (int)row["runtime"], a, draws.Next);
                Require(result == (int)row["selector"] && a.hair_request_31e == (int)row["request_after"] &&
                    a.hair_213 == (int)row["pending_after"], "Date hair or request consumption differs: " + row);
                draws.Complete();
            }
            Require(LovePlusLoverDateAccessories.PrepareResourceData(File.ReadAllText(Path.Combine(Application.dataPath,
                "../unity-assets/bootstrap/LovePlusDemo/NativeCoordinateMetadata.json"))), "Date accessory metadata did not load.");
            var accessories = Read("accessories");
            foreach (var row in accessories["cases"])
            {
                var a = LovePlusLoverAppearanceState.CreateNew();
                a.flags_20c = (uint)row["flags"]; a.clothing_owned_1f4 = row["owned"].ToObject<uint[]>();
                a.accessory_special_2c4 = row["unlock"].ToObject<uint[]>();
                a.accessory_banned_282 = row["banned"].ToObject<short[]>();
                a.accessory_requested_26e = row["requested"].ToObject<short[]>();
                a.cooldown_26d = (sbyte)row["cool1"]; a.cooldown_2b8 = (sbyte)row["cool2"]; a.cooldown_31b = (byte)row["request"];
                var inventory = row["inventory"].ToObject<int[]>(); var special = row["special"].ToObject<int[]>();
                var draws = new Draws(row["draws"]);
                var result = new LovePlusLoverDateAccessories((uint)row["girl"], (int)row["body"], (int)row["family"],
                    (int)row["style"], (int)row["month"], (int)row["personality"], (int)row["runtime"], (int)row["charm"],
                    draws.Next, a, a.accessory_requested_26e, inventory.Contains, special.Contains);
                Require(JToken.DeepEquals(JToken.FromObject(result.CandidateSnapshot()), row["candidates"]), "Date accessory candidates differ.");
                result.GenerateDate(); result.AddSeasonalDefaults((int)row["month"]);
                var target = new LovePlusCoordinateAppearance(); result.CopyTo(target);
                Require(result.RequiredHair == (int)row["expected"]["required_hair"] && a.flags_20c == (uint)row["expected"]["flags"],
                    "Date accessory hair constraint or flags differ.");
                Require(target.Items.SequenceEqual(row["expected"]["items"].ToObject<int[]>()) &&
                    target.GeneratedItems.SequenceEqual(row["expected"]["generated"].ToObject<int[]>()), "Date accessories differ.");
                draws.Complete();
            }
            Debug.Log("LOVEPLUS_LOVER_DATE_APPEARANCE_OK clothing=180 hair=144 accessories=72 original-RNG/owners/requests/history; full419320 not claimed");
        }
        private static JObject Read(string kind) => JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath,
            "../tools/data/lover_date_" + kind + "_native.json")));
        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
