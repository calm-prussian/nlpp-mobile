using System;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateSpotLevelSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var doc = JObject.Parse(File.ReadAllText("tools/data/lover_date_spot_level_native.json"));
            for (uint raw = 0; raw < 65536; raw++)
                Require(unchecked((uint)LovePlusMapBackgroundRules.MainMap(raw)) ==
                    unchecked((uint)(long)doc["signed_short_background_spots"][(int)raw]), "820 background mapping " + raw);
            var checks = 0;
            foreach (var row in doc["cases"])
            {
                var game = new ScenarioGameState();
                for (uint index = 0; index < 112; index++)
                    game.WriteNativeValue(0xa5f60100u + index,
                        (uint)row["flags"] | (uint)row["experience"] << 8 | 87u << 16);
                var before = JsonConvert.SerializeObject(game.CaptureSnapshot());
                var arguments = row["vm_push_arguments"].ToObject<uint[]>();
                Require(LovePlusLoverDateSpotLevel.Read(game, arguments, (bool)row["script_present"],
                    (bool)row["scene_present"], (bool)row["holder_present"] && (bool)row["owner_present"],
                    (byte)row["replay"]) == (uint)row["result"], "Original820 owner/guard/level: " + row);
                if ((bool)row["script_present"] && (bool)row["holder_present"] && (bool)row["owner_present"])
                {
                    var commands = LovePlusNativeCommands.CreateDefault(null);
                    var runtime = new ScenarioRuntime(game, commands);
                    runtime.LoverScriptProcess = new LovePlusLoverScriptProcessState((byte)row["replay"]);
                    LovePlusGirlsRoomQueryCommands.Configure(commands, runtime, new LovePlusGirlsRoomQueryCommands.Inputs
                    {
                        SharedMapPresent = (bool)row["scene_present"], SharedMapState = game
                    });
                    Require(Execute(runtime, Call(820, arguments)) == (uint)row["result"], "820 actual VM stack");
                }
                Require(JsonConvert.SerializeObject(game.CaptureSnapshot()) == before, "820 changed persistent state");
                checks++;
            }
            Debug.Log("LOVEPLUS_LOVER_DATE_SPOT_LEVEL_OK: signed16 domain + " + checks + " original dispatcher cases");
        }

        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
