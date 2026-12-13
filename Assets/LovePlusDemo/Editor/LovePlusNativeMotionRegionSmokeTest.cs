using System;
using System.IO;
using System.Linq;
using LovePlus.Models;
using LovePlus.Scenario;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusNativeMotionRegionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var calls = LovePlusNativeCommandTextParser.ParseMany(
                "motionUpper(delay: 100, blend: 200, selector: 1)\n" +
                "motionLower(delay: 0, blend: 200, selector: 0)");
            Require(calls.Select(call => call.FunctionId).SequenceEqual(new uint[] { 594, 595 }) &&
                calls[0].Arguments.SequenceEqual(new uint[] { 100, 200, 1 }) &&
                calls[1].Arguments.SequenceEqual(new uint[] { 0, 200, 0 }), "debug text entry point");
            CheckRegionCommandBoundaries();
            CheckPoseCoverage();
            var data = JObject.Parse(File.ReadAllText("Assets/LovePlusContent/LovePlusDemo/NativeMotionRegions.json"));
            var fixtures = JArray.Parse(File.ReadAllText("build/native-motion/region-fixtures.json"));
            var checkedSteps = 0;
            foreach (var fixture in fixtures)
            {
                var table = data["regions"][(int)fixture["region"]]
                    .Select(row => row.Type == JTokenType.Null ? null : ((uint)row["resource"]).ToString()).ToArray();
                var state = new LovePlusNativeMotionRegionState(table, resource => 10);
                foreach (var step in fixture["steps"])
                {
                    var frame = (float)step["base_frame"];
                    var selector = step["selector"];
                    if (selector.Type != JTokenType.Null)
                        state.Select((int)selector, (float)fixture["duration"], "305397761", frame);
                    state.Tick(25, "305397761", frame, (bool)step["body_blending"]);
                    var expected = step["expected"];
                    Require(state.Selector == (int)expected["selector"] &&
                        state.Pending == (bool)expected["pending"] &&
                        state.Transitioning == (bool)expected["transitioning"] &&
                        Math.Abs(state.ElapsedMilliseconds - (float)expected["elapsed"]) < .00001f,
                        "state " + checkedSteps);
                    for (var index = 0; index < 3; index++)
                    {
                        var actual = state.Descriptors[index];
                        var source = expected["descriptors"][index];
                        Require((actual == null) == (source.Type == JTokenType.Null), "descriptor " + checkedSteps);
                        if (actual == null) continue;
                        CheckClock(actual.First, source["first"]);
                        CheckClock(actual.Second, source["second"]);
                        Require(Math.Abs(actual.Weight - (float)source["weight"]) < .00001f, "weight " + checkedSteps);
                    }
                    checkedSteps++;
                }
            }
            Debug.Log("LOVEPLUS_NATIVE_MOTION_REGIONS_OK: " + checkedSteps);
        }

        private static void CheckRegionCommandBoundaries()
        {
            var root = new GameObject("Original region command boundaries");
            try
            {
                var presentation = root.AddComponent<UnityScenarioPresentationSink>();
                var requests = new System.Collections.Generic.List<(ScenarioMotionRegion Region, uint[] Arguments)>();
                presentation.MotionRegionControlRequested += (region, arguments) => requests.Add((region, arguments.ToArray()));
                var state = new ScenarioGameState();
                var before = JObject.FromObject(state.CaptureSnapshot());
                var runtime = new ScenarioRuntime(state, LovePlusNativeCommands.CreateDefault(presentation))
                    { RejectGenericPortableCommands = true };
                Require(Execute(runtime, Call(594)) == 0 && Execute(runtime, Call(595)) == 0 && requests.Count == 0,
                    "zero arity cannot create a region request");
                Require(Execute(runtime, Call(594, 777, 11, 200, 1)) == 4 &&
                    Execute(runtime, Call(595, 555, 0, uint.MaxValue, 0xffffffffu)) == 4 &&
                    requests.Count == 2 && requests[0].Region == ScenarioMotionRegion.Upper &&
                    requests[0].Arguments.SequenceEqual(new uint[] { 11, 200, 1 }) &&
                    requests[1].Region == ScenarioMotionRegion.Lower &&
                    requests[1].Arguments.SequenceEqual(new uint[] { 0, uint.MaxValue, uint.MaxValue }),
                    "region commands retain file arity, read the last three pushes, and keep the full selector width");
                Require(JToken.DeepEquals(before, JObject.FromObject(state.CaptureSnapshot())),
                    "region presentation must not save a generic parameter shadow");
                LovePlusReviewedStateQueryCommands.Bind(runtime, new LovePlusReviewedStateQueryCommands.Inputs { ProcessPresent = false });
                Require(Execute(runtime, Call(594, 1)) == 1 && Execute(runtime, Call(595, 1)) == 1 && requests.Count == 2,
                    "a missing ScriptProcess cannot touch the region surface");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        private static void CheckPoseCoverage()
        {
            // Deliberately overlapping synthetic BONE sets test 0x6a1524's
            // intersection and 0x221b3c's descriptor ordering independently
            // of the character art. These numbers are test data, not mappings.
            var data = JObject.Parse(LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/NativeMotionRegions").text);
            var first = (string)data["regions"][0][1]["animation"];
            var second = (string)data["regions"][0][2]["animation"];
            var lower = (string)data["regions"][1][1]["animation"];
            var root = new GameObject("Region pose coverage fixture");
            var bones = Enumerable.Range(0, 3).Select(index =>
            {
                var bone = new GameObject("bone_" + index).transform;
                bone.SetParent(root.transform, false);
                bone.localPosition = new Vector3(0, index + 1, 0);
                return bone;
            }).ToArray();
            using (var regions = new LovePlusNativeMotionRegionPlayer())
            {
                try
                {
                    Func<string, LovePlusAnimationRuntimePlayer> factory = key =>
                    {
                        foreach (var bone in bones) bone.localPosition = Vector3.zero;
                        var ids = key == first ? new[] { 101, 202 } : key == second ? new[] { 202, 303 } :
                            key == lower ? new[] { 202 } : new[] { 101, 202, 303 };
                        var values = key == first ? new[] { 10f, 20f } : key == second ? new[] { 40f, 60f } :
                            key == lower ? new[] { 70f } : new[] { 100f, 200f, 300f };
                        var player = LovePlusAnimationRuntimePlayer.Create(
                            new LovePlusAnimationPackEntry { format = "MOT", id = key }, ConstantMot(ids, values));
                        player.Bind(root, new[] { 101, 202, 303 });
                        return player;
                    };
                    regions.Bind(root, factory);
                    void Request(ScenarioMotionRegion region, params uint[] arguments) =>
                        regions.RequestRegion(region, arguments, "test:body", 0);
                    void Tick(float delta)
                    {
                        regions.RestoreBasePose();
                        regions.Tick(delta, "test:body", 0, false);
                    }
                    void Check(float a, float b, float c)
                    {
                        var expected = new[] { a, b, c };
                        Require(bones.Select((bone, index) =>
                            Mathf.Abs(bone.localPosition.y - expected[index])).Max() < .00001f,
                            "pose coverage/order: " + string.Join(",", bones.Select(bone => bone.localPosition.y)));
                    }
                    Request(ScenarioMotionRegion.Upper, 50, 200, 2);
                    Require(regions.HasPendingRequest && regions.States[0].Selector == 0, "positive native delay");
                    Request(ScenarioMotionRegion.Upper, 999, 0, 0, 1);
                    Require(!regions.HasPendingRequest && regions.States[0].Selector == 1 && regions.States[0].Pending,
                        "zero-delay region command must replace the timer and reach the model in the same frame");
                    Request(ScenarioMotionRegion.Upper, 0, 0, uint.MaxValue);
                    Require(regions.States[0].Selector == 1, "out-of-range region selector changed an active model");
                    Tick(0);
                    Check(.1f, .2f, 3);
                    Request(ScenarioMotionRegion.Upper, 0, 100, 2);
                    Tick(.05f);
                    Check(.55f, .3f, 1.8f);
                    Tick(.05f);
                    Check(1, .4f, .6f);
                    Request(ScenarioMotionRegion.Upper, 0, 100, 0);
                    Require(regions.States[0].Selector == 0 && regions.States[0].Transitioning &&
                        regions.States[0].Descriptors[2].First.Resource == "test:body",
                        "synchronous clear must capture the actual current body for the outgoing blend");
                    Tick(.05f);
                    Check(1, 1.2f, 1.8f);
                    Tick(.05f);
                    Check(1, 2, 3);
                    Request(ScenarioMotionRegion.Upper, 0, 0, 1);
                    Request(ScenarioMotionRegion.Lower, 0, 0, 1);
                    Tick(0);
                    Check(.1f, .7f, 3);
                    regions.ApplyFashionItems(0, new uint[] { 109 });
                    Tick(.025f);
                    Check(.1f, .4f, .6f);
                    Require(regions.States[0].Selector == 1 && regions.States[1].Selector == 1,
                        "automatic overlay replaced script region state");
                    var frame = regions.AutomaticUpper.Descriptor.First.Frame;
                    regions.Unbind();
                    Check(1, 2, 3);
                    Request(ScenarioMotionRegion.Upper, 0, 0, 0);
                    Require(regions.States[0].Selector == 1 && !regions.HasPendingRequest,
                        "an absent model cannot retain an immediate region request");
                    regions.Bind(root, factory);
                    Tick(0);
                    Check(.1f, .4f, .6f);
                    Require(regions.AutomaticUpper.Descriptor.First.Frame == frame, "automatic overlay rebind clock");
                    regions.ApplyFashionItems(0, Array.Empty<uint>());
                    Tick(0);
                    Check(.1f, .4f, .6f);
                    regions.RetireItemPoses();
                    regions.ApplyFashionItems(0, Array.Empty<uint>());
                    Tick(0);
                    Check(.1f, .7f, 3);
                    Require(regions.HandDescriptor == null && regions.AutomaticUpper.Resource == null,
                        "A new actor without an item inherited a retired actor's grip or shoulder pose.");
                    var lowerDescriptor = regions.States[1].Descriptors[2];
                    Request(ScenarioMotionRegion.Lower, 0, 100, uint.MaxValue);
                    Require(regions.States[1].Selector == -1 && regions.States[1].DurationMilliseconds == 100 &&
                        !regions.States[1].Pending && ReferenceEquals(regions.States[1].Descriptors[2], lowerDescriptor),
                        "the lower table miss writes its raw state without allocating a new MOT");
                    regions.Unbind();
                    Check(1, 2, 3);
                    Debug.Log("LOVEPLUS_NATIVE_AUTO_UPPER_POSE_OK: after-script ordering, rebind, zero-request, restoration");
                    Debug.Log("LOVEPLUS_NATIVE_MOTION_REGION_POSE_OK: coverage, ordering, blend, clear, unbind");
                }
                finally { UnityEngine.Object.DestroyImmediate(root); }
            }
        }

        private static byte[] ConstantMot(int[] ids, float[] values)
        {
            var linearOffset = 28 + ids.Length * 16;
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write(new byte[] { 77, 79, 84, 32 });
                writer.Write(0);
                writer.Write(ids.Length);
                writer.Write(linearOffset + ids.Length * 4);
                writer.Write(10);
                writer.Write(0);
                writer.Write(linearOffset);
                for (var index = 0; index < ids.Length; index++) writer.Write(28 + ids.Length * 4 + index * 12);
                for (var index = 0; index < ids.Length; index++)
                {
                    writer.Write((ushort)1);
                    writer.Write((ushort)0x80);
                    writer.Write(0);
                    writer.Write(0x80000000u | (uint)index);
                }
                foreach (var value in values) writer.Write(value);
                foreach (var id in ids) writer.Write(id);
                return stream.ToArray();
            }
        }

        private static void CheckClock(LovePlusNativeMotionRegionState.Clock actual, JToken expected)
        {
            var resource = (uint)expected["resource"];
            Require(actual.Resource == (resource == 0 ? null : resource.ToString()) &&
                Math.Abs(actual.Frame - (float)expected["frame"]) < .00001f &&
                actual.Flags == (uint)expected["flags"], "clock " + expected);
        }

        private static void Require(bool value, string message)
        {
            if (!value) throw new InvalidOperationException("Original region mismatch: " + message);
        }
    }
}
