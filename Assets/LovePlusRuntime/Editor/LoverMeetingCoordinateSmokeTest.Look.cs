using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static partial class LoverMeetingCoordinateSmokeTest
    {
        public static void RunLookFromCommandLine()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var meetings = Verify(root);
            var wardrobe = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_look_metadata.json")))["wardrobe"];
            foreach (var row in wardrobe)
            {
                var owner = new LovePlusLoverAppearanceState { clothing_owned_1f4 = Enumerable.Repeat((uint)row[1], 6).ToArray() };
                Need(LovePlusLoverDateAccessories.WasUsed((int)row[0], (int)row[2], owner) == ((uint)row[4] != 0), "Original wardrobe read differs: " + row);
            }
            var document = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_look_native.json")));
            var count = 0;
            foreach (var row in document["rows"])
            {
                var label = "look girl=" + row["girl"] + " context=" + row["context"] + " date=" + row["date"] + " style=" + row["appearance"]["style_263"] + " stock=" + row["inventory"].Count();
                var owner = row["appearance"].ToObject<LovePlusLoverAppearanceState>();
                owner.casual_descriptor_0c = Descriptor(row["saved"]);
                var relation = row["relationship"].ToObject<LovePlusLoverFashionRelationship>();
                var inventory = row["inventory"].ToObject<int[]>(); var index = 0; var draws = (JArray)row["draws"];
                Func<uint, uint> random = bound =>
                {
                    Need(index < draws.Count && (uint)draws[index][0] == bound, label + " RNG " + index + " bound=" + bound + " expected=" + draws.ElementAtOrDefault(index));
                    return (uint)draws[index++][1];
                };
                var kind = (int)row["look_before"];
                var actual = LovePlusLoverMeetingCoordinate.PrepareLook((uint)row["girl"], (int)row["context"],
                    DateTime.Parse((string)row["date"]).AddHours((int)row["hour"]), -1,
                    (int)row["personality"], 0, owner, relation, inventory.Contains, _ => false, random,
                    (byte)row["equip"], 0, ref kind);
                Need(index == draws.Count && kind == (int)row["look_after"], label + " look=" + kind + "/" + row["look_after"] + " RNG=" + index + "/" + draws.Count);
                Check(actual.Visible, row["expected"], label);
                Check(actual.Casual, row["casual_after"], label + " saved casual");
                var after = JObject.FromObject(owner);
                foreach (var field in ((JObject)row["after"]).Properties())
                    Need(JToken.DeepEquals(after[field.Name], field.Value), label + " owner " + field.Name + " actual=" + after[field.Name] + " expected=" + field.Value);
                count++;
            }
            Debug.Log("LOVER_LOOK_COORDINATE_OK original=" + count + " wardrobe=" + wardrobe.Count() + " + meeting-regression=" + meetings);
            TravelCalendarSmokeTest.RunFromCommandLine();
            LoverDateCoordinateSmokeTest.RunFromCommandLine();
            LoverTravelCoordinateSmokeTest.RunFromCommandLine();
        }
    }
}
