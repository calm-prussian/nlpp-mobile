using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class LoverTownMapSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var data = JObject.Parse(File.ReadAllText("tools/data/lover_town_map_native.json"));
            var count = 0;
            var labelKinds = new[] { LovePlusLoverTownMap.PlaceLabelKind.Normal,
                LovePlusLoverTownMap.PlaceLabelKind.Eat, LovePlusLoverTownMap.PlaceLabelKind.Date,
                LovePlusLoverTownMap.PlaceLabelKind.Normal };
            foreach (var fixture in data["cases"])
            {
                var state = new ScenarioGameState();
                var value = (uint)fixture["flags"] | ((uint)fixture["experience"] << 8);
                for (uint i = 0; i < 112; i++) state.WriteNativeValue(0xa5f60100u + i, value);
                var map = new LovePlusLoverTownMap(state);
                Need(map.AreaHasNewPlaces((int)fixture["area"]) == ((int)fixture["area_new_before"] != 0), "Original area new indicator before rows.");
                var rows = map.OpenArea((int)fixture["area"]);
                var expected = fixture["rows"].Where(r => (int)r["spot"] >= 0).ToArray();
                Need(rows.Count == expected.Length, "TownMap native local-row count.");
                for (var i = 0; i < rows.Count; i++)
                {
                    var row = rows[i]; var original = expected[i];
                    Need(row.NativeIndex == (int)original["index"] && row.Spot == (int)original["spot"] &&
                        row.NameIndex == (int)original["name_index"] && row.Level == (int)original["level"] &&
                        row.IsKnown == (((uint)fixture["flags"] & 1) != 0) && row.IsNew == ((int)original["is_new"] != 0), "TownMap original descriptor projection.");
                    Need(row.LabelKind == labelKinds[(int)original["kind"]],
                        "TownMap label category changed with familiarity or missing history.");
                    map.ReadPresentedRow(row);
                    Need(!map.ReadPresentedRow(row), "TownMap new marker consumed twice.");
                    count++;
                }
                for (uint i = 0; i < 112; i++)
                {
                    var change = fixture["changes"].FirstOrDefault(c => (int)c[0] == (int)i * 3);
                    var expectedFlags = change == null ? (uint)fixture["flags"] : (uint)change[2];
                    Need(LovePlusFriendSpotHistory.ReadRecord(state, (int)i) == (value & 0xffff00u | expectedFlags),
                        "TownMap changed more than native viewed bit.");
                }
                Need(map.AreaHasNewPlaces((int)fixture["area"]) == ((int)fixture["area_new_after"] != 0), "Original area new indicator after rows.");
                var stale = rows[0];
                map.OpenArea(((int)fixture["area"] + 1) % 7);
                try { map.ReadPresentedRow(stale); throw new Exception("Stale town-map row accepted."); }
                catch (InvalidOperationException) { }
            }
            var legacy = new ScenarioGameState();
            var beforeLegacy = Newtonsoft.Json.JsonConvert.SerializeObject(legacy.CaptureSnapshot());
            var legacyMap = new LovePlusLoverTownMap(legacy);
            for (var area = 0; area < 7; area++)
                foreach (var row in legacyMap.OpenArea(area)) Need(!legacyMap.ReadPresentedRow(row), "Absent history invented a new-marker write.");
            Need(beforeLegacy == Newtonsoft.Json.JsonConvert.SerializeObject(legacy.CaptureSnapshot()), "Reading absent legacy history initialized persistent fields.");
            Debug.Log("LoverTownMapSmokeTest PASS " + count + " original local rows, cached viewed-bit consumption and stale area rejection.");
        }
        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
