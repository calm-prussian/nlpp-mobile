using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class MapBackgroundSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var doc = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath, "../tools/data/map_background_native.json")));
            var cases = 0;
            foreach (var name in new[] { "map_to_background", "background_to_map" })
            {
                var native = (int)doc[name]["native"];
                Func<uint, int> read = native == 57 ? (Func<uint, int>)LovePlusMapBackgroundRules.Background : LovePlusMapBackgroundRules.MainMap;
                foreach (var run in doc[name]["runs"])
                    for (var value = (int)run[0]; value <= (int)run[1]; value++)
                        Require(read(unchecked((uint)value)) == (int)run[2], "Mapping differs: " + native + "/" + value);
                foreach (var row in doc[name]["dispatch"])
                {
                    var game = new ScenarioGameState();
                    var before = Newtonsoft.Json.JsonConvert.SerializeObject(game.CaptureSnapshot());
                    var runtime = new ScenarioRuntime(game, LovePlusNativeCommands.CreateDefault(null));
                    Require(Execute(runtime, Call(native, row["arguments"].ToObject<uint[]>())) == (uint)row["result"],
                        "Map/background ABI differs: " + native + " " + row);
                    Require(Newtonsoft.Json.JsonConvert.SerializeObject(game.CaptureSnapshot()) == before,
                        "Map/background query changed persistent state.");
                    cases++;
                }
            }
            Debug.Log("LOVEPLUS_MAP_BACKGROUND_OK: 2 signed16 domains, native57/58 dispatcher=" + cases);
        }

        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
