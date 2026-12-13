using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class LovePlusBackgroundOffsetSmokeTest
    {
        public static int Verify(string root)
        {
            var doc = JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/background_offset_native.json")));
            var count = 0;
            foreach (var row in doc["cases"])
            {
                var owner = new LovePlusBackgroundOffsetState((byte)row["old_mode"], 77, 1000, (float)row["value"], .2f);
                owner.Set((byte)row["mode"], (uint)row["duration"]);
                foreach (var step in row["steps"])
                {
                    if ((ulong)step["nanoseconds"] != 0) owner.Advance((ulong)step["nanoseconds"]);
                    var expected = step["state"];
                    if (owner.Mode != (byte)expected["mode"] || owner.Elapsed != (uint)expected["elapsed"] ||
                        owner.Duration != (uint)expected["duration"] || Math.Abs(owner.Value - (float)expected["value"]) > 1e-7f ||
                        Math.Abs(owner.Start - (float)expected["start"]) > 1e-7f)
                        throw new InvalidOperationException("Original background offset differs: " + row + " actual=" + owner.Value);
                    count++;
                }
            }
            foreach (var row in doc["dispatch"])
            {
                var sink = new Sink();
                var commands = LovePlusNativeCommands.CreateDefault(null, background: sink);
                var runtime = new ScenarioRuntime(new ScenarioGameState(), commands);
                var actual = LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(1160, row["arguments"].ToObject<uint[]>()));
                if (actual != (uint)row["result"] || sink.Offset.Mode != (byte)row["mode"] || sink.Offset.Duration != (uint)row["duration"])
                    throw new InvalidOperationException("Native1160 argument/result frame differs: " + row);
                count++;
            }
            var missing = new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(null));
            if (LoverDateScriptSmokeTest.Execute(missing, LoverDateScriptSmokeTest.Call(1160, 700, 2)) != 2)
                throw new InvalidOperationException("Native1160 did not preserve arity without a background manager.");
            var dormantSink = new Sink();
            var dormant = new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(null, background: dormantSink));
            LovePlusReviewedStateQueryCommands.Bind(dormant, new LovePlusReviewedStateQueryCommands.Inputs { ProcessPresent = false });
            if (LoverDateScriptSmokeTest.Execute(dormant, LoverDateScriptSmokeTest.Call(1160, 700, 2)) != 2 ||
                dormantSink.Offset.Mode != 0)
                throw new InvalidOperationException("Native1160 affected a background for an absent Process.");
            return count + 2;
        }
        private sealed class Sink : IScenarioBackgroundSink, IScenarioBackgroundOffsetSink
        {
            public readonly LovePlusBackgroundOffsetState Offset = new LovePlusBackgroundOffsetState();
            public void SetBackground(uint selector, uint first, uint second) { }
            public void SetBackgroundOffset(byte mode, uint duration) => Offset.Set(mode, duration);
        }
        public static void RunFromCommandLine() => Debug.Log("BACKGROUND_OFFSET_SMOKE_PASS checks=" + Verify(Directory.GetCurrentDirectory()));
    }
}
