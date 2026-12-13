using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Models;
using Newtonsoft.Json.Linq;
using Unity.Profiling;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusNativeNonHeadManmSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var document=JObject.Parse(File.ReadAllText("build/native-nonhead-manm/fixtures.json"));
            var count=0;
            foreach (var animation in document["animations"])
            {
                var bindings=animation["bindings"].ToArray();
                var colors=new Dictionary<int,Vector4[]>();
                foreach (var binding in bindings)
                    colors.Add((int)binding["symbol"], binding["colors"].Select(color =>
                        new Vector4((float)color[0],(float)color[1],(float)color[2],(float)color[3])/255).ToArray());
                var player=new LovePlusNativeManmPlayer(Convert.FromBase64String((string)animation["bytes"]),colors);
                var parsed = LovePlusNativeNonHeadData.Database.animations.Single(row => row.animation == (string)animation["animation"]);
                var runtimePlayer = new LovePlusNativeManmPlayer(parsed.clip, colors);
                foreach (var sample in animation["samples"])
                {
                    Equal(player.Frame,(float)sample["frame"],.00001f,"frame");
                    player.StepFrames((float)sample["delta"]);
                    runtimePlayer.StepFrames((float)sample["delta"]);
                    Equal(runtimePlayer.Frame, player.Frame, 0, "parsed clip frame");
                    for (var index=0; index<bindings.Length; index++)
                    {
                        var target=player.Targets[(int)bindings[index]["symbol"]];
                        var expected=sample["targets"][index];
                        var runtimeTarget = runtimePlayer.Targets[(int)bindings[index]["symbol"]];
                        if (!runtimeTarget.Colors.SequenceEqual(target.Colors) ||
                            !runtimeTarget.UvRows.SequenceEqual(target.UvRows) ||
                            !runtimeTarget.UvWritten.SequenceEqual(target.UvWritten))
                            throw new InvalidOperationException("Parsed runtime MANM differs from the original binary clip");
                        foreach (var color in ((JObject)expected["colors"]).Properties())
                        {
                            var slot=int.Parse(color.Name);
                            var actual=target.Colors[slot<5?slot+6:slot-6];
                            for (var channel=0;channel<4;channel++)
                                Equal(actual[channel],(float)color.Value[channel]/255,.000001f,"MATC "+slot);
                        }
                        foreach (var uv in ((JObject)expected["uv"]).Properties())
                        {
                            var unit=int.Parse(uv.Name);
                            if (!target.UvWritten[unit]) throw new InvalidOperationException("Native UV publication missing");
                            for (var scalar=0;scalar<6;scalar++)
                                Equal(target.UvRows[unit*2+scalar/3][scalar%3],(float)uv.Value[scalar],.00001f,"UV");
                        }
                    }
                    count++;
                }
                VerifyAllocations(player);
            }
            VerifyBackgroundOwner();
            Debug.Log("LOVEPLUS_NATIVE_NONHEAD_MANM_OK: "+count+" multi-target ARM frames");
        }

        private static void VerifyBackgroundOwner()
        {
            var fixtures = JObject.Parse(File.ReadAllText("build/native-nonhead-manm/background-owner-fixtures.json"));
            var count = 0;
            foreach (var fixture in fixtures["fixtures"])
            {
                var sceneType = (int)fixture["scene_type"];
                var state = new LovePlusNativeBackgroundMotionState(new LovePlusNativeNonHeadData.Background
                {
                    scene_type = sceneType, cycle = (float)fixtures["cycles"][sceneType - 300]
                }, LovePlusNativeNonHeadData.Database.background_clock);
                state.SetSpeed((int)fixture["speed_request"]);
                Equal(state.TargetSpeed, (float)fixture["target"], .00001f, "background speed units");
                foreach (var sample in fixture["samples"])
                {
                    state.SetEnabled((bool)sample["enabled"]);
                    state.Advance((int)sample["milliseconds"]);
                    Equal(state.Speed, (float)sample["speed"], .00001f, "background current speed");
                    for (var slot = 0; slot < 3; slot++)
                        Equal(state.Positions[slot], (float)sample["positions"][0][slot], .001f, "background position");
                    foreach (var publication in sample["material_ticks"])
                        Equal(state.MaterialFrameStep, (float)publication[1], .00001f, "independent MANM clock");
                    count++;
                }
            }
            LovePlusNativeBackgroundMotionState history = null;
            foreach (var transition in fixtures["transitions"])
            {
                var type = (int)transition["scene_type"];
                var definition = new LovePlusNativeNonHeadData.Background
                {
                    scene_type = type, cycle = type >= 300 ? (float)fixtures["cycles"][type - 300] : 1f
                };
                if (history == null)
                    history = new LovePlusNativeBackgroundMotionState(definition,
                        LovePlusNativeNonHeadData.Database.background_clock);
                if (transition["request"].Type != JTokenType.Null)
                    history.SetSpeed((int)transition["request"]);
                if (type >= 300)
                {
                    if (transition["requests"].Any()) history.SelectScene(definition);
                    history.RestartScene();
                }
                Equal(history.Speed, (float)transition["speed"], 0, "scene history current speed");
                Equal(history.TargetSpeed, (float)transition["target"], 0, "scene history target speed");
            }
            Debug.Log("LOVEPLUS_NATIVE_BACKGROUND_OWNER_OK: " + count + " ARM steps, speed/stop/clamp/wrap");
        }

        private static void VerifyAllocations(LovePlusNativeManmPlayer player)
        {
            for (var i = 0; i < 8; i++) player.StepFrames(1000);
            var profiling = UnityEngine.Profiling.Profiler.enabled;
            UnityEngine.Profiling.Profiler.enabled = true;
            try
            {
                using (var recorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC.Alloc", 1,
                    ProfilerRecorderOptions.CollectOnlyOnCurrentThread | ProfilerRecorderOptions.StartImmediately |
                    ProfilerRecorderOptions.WrapAroundWhenCapacityReached))
                {
                    GC.KeepAlive(new byte[4096]);
                    if (!recorder.Valid || !recorder.IsRunning || recorder.Count == 0)
                        throw new InvalidOperationException("MANM allocation recorder failed calibration");
                    recorder.Reset();
                    recorder.Start();
                    for (var i = 0; i < 120; i++) player.StepFrames(1000);
                    var samples = recorder.Count;
                    GC.KeepAlive(new byte[4096]);
                    if (recorder.Count == 0) throw new InvalidOperationException("MANM recorder stopped collecting");
                    if (samples != 0) throw new InvalidOperationException("MANM sampling/repeated wrap allocated in 120 frames");
                }
            }
            finally { UnityEngine.Profiling.Profiler.enabled = profiling; }
        }

        private static void Equal(float actual,float expected,float tolerance,string label)
        {
            if (float.IsNaN(actual) || Mathf.Abs(actual-expected)>tolerance)
                throw new InvalidOperationException($"MANM {label}: {actual:R} != {expected:R}");
        }
    }
}
