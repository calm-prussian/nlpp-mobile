using System;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateBitFlagSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var doc = JObject.Parse(File.ReadAllText(Path.Combine(Directory.GetCurrentDirectory(),
                "tools/data/lover_date_bit_flag_native.json")));
            var checks = 0;
            foreach (var row in doc["cases"])
            {
                var game = new ScenarioGameState();
                var args = row["arguments"].ToObject<uint[]>();
                if (args.Length > 0 && args[args.Length - 1] >= 0x04000000 && args[args.Length - 1] < 0x040006a1)
                    game.WriteBitFlag(args[args.Length - 1], (uint)row["live"]);
                var snapshot = new LovePlusLoverDateScriptState().CaptureSnapshot();
                for (var i = 24; i < 40; i++) snapshot.flags[i] = (byte)row["recorded"];
                var date = (bool)row["date"] ? LovePlusLoverDateScriptState.Restore(snapshot) : null;
                var commands = LovePlusNativeCommands.CreateDefault(null);
                LovePlusLoverDateBitFlag.Configure(commands, date, (byte)row["replay"],
                    (bool)row["script"], (bool)row["flags"]);
                var before = JsonConvert.SerializeObject(game.CaptureSnapshot());
                var dateBefore = JsonConvert.SerializeObject(date?.CaptureSnapshot());
                var result = Execute(new ScenarioRuntime(game, commands), Call(1174, args));
                if (result != (uint)row["expected"])
                    throw new InvalidOperationException("1174 original result differs: " + row + " actual=" + result);
                if (before != JsonConvert.SerializeObject(game.CaptureSnapshot()) ||
                    dateBefore != JsonConvert.SerializeObject(date?.CaptureSnapshot()))
                    throw new InvalidOperationException("1174 mutated game/date owners.");
                checks++;
            }
            Debug.Log("LOVEPLUS_DATE_BIT_FLAG_OK: " + checks);
        }
    }
}
