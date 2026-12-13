using System;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateCafeSpotSmokeTest
    {
        public static void RunFromCommandLine() => Debug.Log("LOVEPLUS_DATE_CAFE_SPOT_OK: " + Verify(Directory.GetCurrentDirectory()));

        public static int Verify(string root)
        {
            var doc = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_date_cafe_spot_native.json")));
            var checks = 0;
            foreach (var row in doc["cases"])
            {
                var game = new ScenarioGameState();
                var date = (bool)row["owner_present"] ? new LovePlusLoverDateScriptState() : null;
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var runtime = new ScenarioRuntime(game, commands);
                LovePlusLoverDateCafeSpot.Configure(commands, date);
                // A different main destination must never stand in for+0a.
                date?.SetRainyMap(201);
                Execute(runtime, Call(841, new uint[] { unchecked((uint)(int)row["dining_map"]) }));
                var before = JsonConvert.SerializeObject(game.CaptureSnapshot());
                var dateBefore = JsonConvert.SerializeObject(date?.CaptureSnapshot());
                var actual = Execute(runtime, Call(169, row["arguments"].ToObject<uint[]>()));
                if (actual != (uint)row["expected"])
                    throw new InvalidOperationException("Native169 differs: " + row + " actual=" + actual);
                if (before != JsonConvert.SerializeObject(game.CaptureSnapshot()) ||
                    dateBefore != JsonConvert.SerializeObject(date?.CaptureSnapshot()))
                    throw new InvalidOperationException("Native169 changed game/date state.");
                checks++;
            }
            foreach (var row in doc["setters"])
            {
                var snapshot = new LovePlusLoverDateScriptState().CaptureSnapshot();
                snapshot.main_map = 201; snapshot.dining_map = 313; snapshot.extra_map = 601;
                var date = (bool)row["owner_present"] ? LovePlusLoverDateScriptState.Restore(snapshot) : null;
                var commands = new NativeCommandRegistry();
                LovePlusLoverDateCafeSpot.Configure(commands, date);
                var result = Execute(new ScenarioRuntime(new ScenarioGameState(), commands),
                    Call(841, row["arguments"].ToObject<uint[]>()));
                if (result != (uint)row["expected"] || date != null &&
                    (date.MainMap != 201 || date.DiningMap != (int)row["dining_map"] || date.CaptureSnapshot().extra_map != 601))
                    throw new InvalidOperationException("Native841 changed the wrong Date map or result: " + row);
                checks++;
            }
            var fresh = new LovePlusLoverDateScriptState();
            fresh.InitializeEntryLocationAndHunger(201, new DateTime(2012, 4, 15, 12, 0, 0));
            if (fresh.DiningMap != -1 || LovePlusLoverDateCafeSpot.Resolve(fresh.DiningMap, false) != 5)
                throw new InvalidOperationException("An unselected dining map must use the original cafe fallback.");
            fresh.SetDiningMap(10801);
            var restored = LovePlusLoverDateScriptState.Restore(fresh.CaptureSnapshot());
            if (restored.DiningMap != 10801 || restored.MainMap != 201)
                throw new InvalidOperationException("Dining map did not survive the Date snapshot independently.");
            return checks;
        }
    }
}
