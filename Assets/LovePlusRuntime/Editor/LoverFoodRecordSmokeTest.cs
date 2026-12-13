using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverFoodRecordSmokeTest
    {
        private sealed class Fixture { public Row[] rows; }
        private sealed class Row
        {
            public uint first, second;
            public Dictionary<uint, uint> initial, bytes;
            public uint[] bits;
            public uint[][] time;
        }
        public static void RunFromCommandLine()
        {
            var path = Path.Combine(Application.dataPath, "../tools/data/lover_food_record_native.json");
            var fixture = JsonConvert.DeserializeObject<Fixture>(File.ReadAllText(path));
            foreach (var row in fixture.rows)
            {
                var state = new ScenarioGameState();
                var snapshot = state.CaptureSnapshot(); snapshot.random_state_words = new uint[] { 1, 2, 3, 4 };
                state.RestoreSnapshot(snapshot);
                foreach (var pair in row.initial) state.WriteU8Flag(pair.Key, pair.Value);
                var vmState = ScenarioGameState.FromSnapshot(state.CaptureSnapshot());
                LovePlusLoverFoodRecord.Record(state, row.first, row.second, 10, 16, 302, 9785);
                for (var flag = 0x04000000u; flag < 0x04000700u; flag++)
                {
                    row.bytes.TryGetValue(flag, out var expected);
                    Require(state.ReadU8Flag(flag) == expected, "Native meal byte differs: " + flag.ToString("x"));
                    Require(state.ReadBitFlag(flag) == (row.bits.Contains(flag) ? 1 : 0), "Native meal bit differs.");
                }
                if (row.time.Length != 0)
                {
                    var time = row.time[0];
                    Require(LovePlusFriendTimeFlags.IsEnabled(state, time[0], time[2], (int)time[3], (byte)time[1]), "Food deadline missing.");
                    Require(!LovePlusFriendTimeFlags.IsEnabled(state, time[0], time[2], (int)time[3] + 1, (byte)time[1]), "Food deadline hour differs.");
                }
                var restored = ScenarioGameState.FromSnapshot(state.CaptureSnapshot());
                Require(JsonConvert.SerializeObject(restored.CaptureSnapshot()) == JsonConvert.SerializeObject(state.CaptureSnapshot()),
                    "Food record did not survive scenario snapshot.");
                var commands = LovePlusNativeCommands.CreateDefault(null);
                LovePlusLoverFoodSession.Register(commands);
                var runtime = new ScenarioRuntime(vmState, commands);
                runtime.BindScriptClock(new DateTime(2026, 10, 16));
                LovePlusSharedFlagCommands.Bind(runtime, new LovePlusSharedFlagCommands.Inputs
                {
                    BitOwnerPresent = true, U8OwnerPresent = true, TimeOwnerPresent = true,
                    BitState = vmState, U8State = vmState, TimeState = vmState,
                    PlayerPresent = true, PlayerDayCounter = () => 9785u, ContextMode = 0
                });
                var currentBackground = -1;
                LovePlusLoverFoodSession.Attach(runtime, new LovePlusLoverFoodSession(
                    new DateTime(2026, 10, 16), 9785, () => currentBackground));
                currentBackground = 302; //The script changes its background after the host is bound.
                LovePlusReviewedStateQueryCommands.ObserveBackground(runtime, 999, currentBackground);
                LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(879, row.second, row.first));
                Require(JsonConvert.SerializeObject(vmState.CaptureSnapshot()) == JsonConvert.SerializeObject(state.CaptureSnapshot()),
                    "Actual meal VM lost its original argument order, stage date, elapsed-day owner or current background.");
            }
            Debug.Log("LOVEPLUS_LOVER_FOOD_RECORD_OK records=" + fixture.rows.Length);
        }
        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
