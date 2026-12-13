using System;
using System.Collections.Generic;
using System.Linq;
using LovePlus.Models;
using Unity.Profiling;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusGazeAllocationSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var root = new GameObject("Gaze allocation fixture");
            try
            {
                Transform Bone(string name, Transform parent, Vector3 position)
                {
                    var bone = new GameObject(name).transform;
                    bone.SetParent(parent, false);
                    bone.localPosition = position;
                    return bone;
                }
                var neck = Bone("neck", root.transform, new Vector3(0, 1.4f, 0));
                var head = Bone("head", neck, new Vector3(0, .1f, 0));
                var face = Bone("face", head, new Vector3(0, .05f, .05f));
                var left = Bone("left", face, new Vector3(-.03f, 0, 0));
                Bone("left descendant", left, Vector3.zero);
                Bone("right", face, new Vector3(.03f, 0, 0));
                var state = new LovePlusNativeGazeState();
                state.SetFace(1);
                state.SetEyes(true, 0);
                var driver = LovePlusNativeGazeController.Bind(root, state,
                    new Dictionary<string, int> { ["neck"] = 0x20, ["head"] = 0x21,
                        ["face"] = 0x98, ["left"] = 0x9a, ["right"] = 0x99 });
                driver.TestTargetWorld = new Vector3(.3f, 1.6f, -2);
                for (var warmup = 0; warmup < 32; warmup++) driver.SampleEyes(1f / 60);
                var profiling = UnityEngine.Profiling.Profiler.enabled;
                try
                {
                    UnityEngine.Profiling.Profiler.enabled = true;
                    using var recorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC.Alloc", 4096,
                        ProfilerRecorderOptions.CollectOnlyOnCurrentThread | ProfilerRecorderOptions.StartImmediately |
                        ProfilerRecorderOptions.WrapAroundWhenCapacityReached);
                    GC.KeepAlive(new byte[4096]);
                    if (!recorder.Valid || recorder.Count == 0)
                        throw new InvalidOperationException("Allocation recorder did not detect the positive control");
                    recorder.Reset();
                    recorder.Start();
                    for (var frame = 0; frame < 240; frame++) driver.SampleEyes(1f / 60);
                    recorder.Stop();
                    var samples = recorder.Count;
                    var bytes = recorder.ToArray().Sum(sample => sample.Value);
                    Debug.Log($"LOVEPLUS_GAZE_ALLOCATION_MEASURED: frames=240, samples={samples}, bytes={bytes}");
                    if (samples != 0)
                        throw new InvalidOperationException("Steady eye solver allocates managed memory: " + bytes);
                }
                finally { UnityEngine.Profiling.Profiler.enabled = profiling; }
                LovePlusNativeGazeSmokeTest.RunFromCommandLine();
                Debug.Log("LOVEPLUS_GAZE_ALLOCATION_OK: real bound controller, 240 frames, native numeric fixtures");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }
    }
}
