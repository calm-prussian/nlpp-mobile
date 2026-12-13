#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class TownMapNpcSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var rows = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/town_map_npc_native.json")))["rows"];
            foreach (var row in rows)
            {
                var date = DateTime.Parse((string)row["date"], System.Globalization.CultureInfo.InvariantCulture);
                var actual = LovePlusTownMapNpc.Select(date, (int)row["area"], (int)row["weather"], _ => false, () => false, null)
                    .Select(value => new[] { value.Bank, value.Index });
                var expected = row["primary"].Concat(row["announcements"]).Select(value => value.Values<int>().ToArray());
                if (!JToken.DeepEquals(JArray.FromObject(actual), JArray.FromObject(expected)))
                    throw new InvalidOperationException("NPC original4d3ac8 mismatch: " + row + " actual=" + JArray.FromObject(actual));
            }
            // Query 0xc5 is used by actual NPC rows but is absent from the
            // recovered calendar. It must leave the predicate unavailable.
            var liveDate = new DateTime(2026, 11, 3, 8, 0, 0);
            var calendar = new LovePlusLoverCalendar(null, null, 0);
            var queriedMissingDay = false;
            var liveMessages = LovePlusTownMapNpc.Select(liveDate, 0, 0, query =>
            {
                if (query == 0xc5) queriedMissingDay = true;
                return calendar.TryIsDay(liveDate, query, out var value) ? value : (bool?)null;
            }, () => true, null);
            if (!queriedMissingDay || liveMessages.Count == 0 ||
                calendar.TryIsDay(liveDate, 0xc5, out _))
                throw new InvalidOperationException("Unavailable NPC calendar query interrupted local map dialogue.");

            var information = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/town_map_info_native.json")))["cases"];
            foreach (var row in information)
            {
                var date = DateTime.Parse((string)row["date"], System.Globalization.CultureInfo.InvariantCulture);
                if (!LovePlusTownMapInfo.Texts((int)row["spot"], date).SequenceEqual(row["texts"].Values<int>()))
                    throw new InvalidOperationException("Original4d3954 location description mismatch: " + row);
            }
            Debug.Log("LOVEPLUS_TOWN_MAP_INFO_SMOKE_PASS: " + information.Count() + " original ARM descriptions");
            Debug.Log("LOVEPLUS_TOWN_MAP_NPC_SMOKE_PASS: " + rows.Count() + " original ARM selections");
        }
    }
}
#endif
