using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateAddedMapSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var rows = JObject.Parse(File.ReadAllText("tools/data/lover_date_added_map_native.json"))["rows"];
            foreach (var row in rows)
            {
                var snapshot = new LovePlusLoverDateScriptState((byte)row["replay"] != 0).CaptureSnapshot();
                snapshot.stage = 17;
                snapshot.main_map = 201;
                snapshot.dining_map = 307;
                snapshot.extra_map = 211;
                snapshot.remembered_map = 401;
                snapshot.waypoint = 1;
                var date = LovePlusLoverDateScriptState.Restore(snapshot);
                var registry = LovePlusNativeCommands.CreateDefault(null);
                if ((bool)row["present"])
                    date.Configure(registry, rawScriptReplay: (byte)row["replay"]);
                var state = new ScenarioGameState();
                var beforeState = JsonConvert.SerializeObject(state.CaptureSnapshot());
                var runtime = new ScenarioRuntime(state, registry) { RejectGenericPortableCommands = true };
                var result = Execute(runtime, Call(839, row["arguments"].Values<uint>().ToArray()));
                Require(result == (uint)row["result"], "Original839 VM return differs.");
                var raw = ConvertHex((string)row["after"]);
                snapshot.main_map = BitConverter.ToInt16(raw, 8);
                snapshot.dining_map = BitConverter.ToInt16(raw, 10);
                snapshot.extra_map = BitConverter.ToInt16(raw, 12);
                snapshot.remembered_map = BitConverter.ToInt16(raw, 14);
                Require(JsonConvert.SerializeObject(date.CaptureSnapshot()) == JsonConvert.SerializeObject(snapshot),
                    "Original839 must update exactly the three maps: " + row);
                Require(JsonConvert.SerializeObject(state.CaptureSnapshot()) == beforeState,
                    "Date-local map setter changed unrelated persistent state.");
                var copy = LovePlusLoverDateScriptState.Restore(JsonConvert.DeserializeObject<LovePlusLoverDateScriptState.Snapshot>(
                    JsonConvert.SerializeObject(date.CaptureSnapshot())));
                Require(copy.Destination == snapshot.extra_map && copy.DiningMap == 307,
                    "Added destination was lost on owner snapshot restore.");
                copy.SetPart(11);
                Require(copy.Destination == snapshot.remembered_map, "Added destination did not update remembered map.");
            }
            Debug.Log("LOVEPLUS_DATE_ADDED_MAP_OK: " + rows.Count() + " original VM cases, exact map writes and snapshot restore.");
        }

        private static byte[] ConvertHex(string text) => Enumerable.Range(0, text.Length / 2)
            .Select(index => Convert.ToByte(text.Substring(index * 2, 2), 16)).ToArray();

        private static void Require(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }
    }
}
