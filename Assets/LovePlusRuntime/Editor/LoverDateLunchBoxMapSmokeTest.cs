using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateLunchBoxMapSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var doc = JObject.Parse(File.ReadAllText("tools/data/date_lunch_box_map_native.json"));
            var maps = doc["maps"].ToDictionary(row => (short)row["map"], row => (short)row["background"]);
            for (uint raw = 0; raw < 65536; raw++)
            {
                var expected = maps.TryGetValue(unchecked((short)raw), out var background) ? background : (short)-1;
                Require(LovePlusLoverDateLunchBoxMap.Background(raw) == expected, "35fa58 full map domain " + raw);
            }
            foreach (var row in doc["dispatch"])
            {
                var game = new ScenarioGameState();
                var before = JsonConvert.SerializeObject(game.CaptureSnapshot());
                var vm = new ScenarioRuntime(game, LovePlusNativeCommands.CreateDefault(null)) { RejectGenericPortableCommands = true };
                Require(Execute(vm, Call((int)row["native"], row["arguments"].ToObject<uint[]>())) == (uint)row["result"],
                    "1068/1089 signed16/tail argument " + row);
                Require(JsonConvert.SerializeObject(game.CaptureSnapshot()) == before, "1068/1089 must not change inventory/state");
            }
            Debug.Log("LOVEPLUS_LOVER_DATE_LUNCH_BOX_MAP_OK: 65536 maps,240 original1068/1089 strict dispatch calls");
        }

        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
