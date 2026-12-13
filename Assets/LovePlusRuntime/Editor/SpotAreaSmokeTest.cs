using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class SpotAreaSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var document = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/spot_area_native.json")));
            var count = 0;
            foreach (var range in document["runs"])
            for (var value = (int)range[0]; value <= (int)range[1]; value++)
            {
                Require(LovePlusSpotAreaRules.Area(unchecked((uint)value)) == (int)range[2],
                    "Native35f030 spot area differs: " + value);
                count++;
            }
            foreach (var row in document["dispatch"])
            {
                var game = new ScenarioGameState();
                var vm = new ScenarioRuntime(game, LovePlusNativeCommands.CreateDefault(null));
                Require(LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(1085,
                    row["arguments"].ToObject<uint[]>())) == (uint)row["result"], "1085 ABI differs: " + row);
            }
            Require(LovePlusSpotAreaRules.Area(0) == 0 && LovePlusMapAreaRules.Area(0) == -1 &&
                LovePlusSpotAreaRules.Area(176) == 7 && LovePlusSpotAreaRules.Area(490) == 5,
                "Spot IDs were substituted with map IDs.");
            var stations = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/station_background_native.json")));
            foreach (var row in stations["cases"])
                Require(unchecked((uint)LovePlusSpotAreaRules.StationBackground(unchecked((uint)(int)row["area"]))) ==
                    (uint)row["result"], "Station background mapping differs: " + row);
            var stationVm = new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(null));
            foreach (var row in stations["dispatch"])
                Require(LoverDateScriptSmokeTest.Execute(stationVm, LoverDateScriptSmokeTest.Call(60,
                    row["arguments"].ToObject<uint[]>())) == (uint)row["result"], "60 ABI differs: " + row);
            Debug.Log("LOVEPLUS_SPOT_AREA_OK: " + count + " original signed-short cases; " +
                document["dispatch"].Count() + " dispatcher cases; station256 signed-byte values +266 ABI.");
        }
        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
