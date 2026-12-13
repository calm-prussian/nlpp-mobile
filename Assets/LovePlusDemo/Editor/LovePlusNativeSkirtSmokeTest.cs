using System;
using System.IO;
using System.Linq;
using LovePlus.Models;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusNativeSkirtSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var fixtures = JObject.Parse(File.ReadAllText("build/native-motion/skirt-fixtures.json"));
            var table = JObject.Parse(LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/NativeMotionRegions").text);
            var keys = table["regions"][1].Select(row => row.Type == JTokenType.Null ? null : (string)row["animation"]).ToArray();
            var body = new LovePlusNativeMotionRegionState.Descriptor
            {
                First = new LovePlusNativeMotionRegionState.Clock
                { Resource = LovePlusNativeSkirtState.Animation(0xa710001), Frame = 5.75f },
                Second = new LovePlusNativeMotionRegionState.Clock
                { Resource = LovePlusNativeSkirtState.Animation(0xa720001), Frame = 3.75f },
                Weight = .4f
            };
            var count = 0;
            foreach (var sequence in fixtures["sequences"])
            {
                var lower = new LovePlusNativeMotionRegionState(keys, key => 10);
                var skirt = new LovePlusNativeSkirtState(key => 10);
                for (var index = 0; index < 12; index++)
                {
                    if (index == 0 || index == 6)
                        lower.Select(index == 0 ? (int)sequence["lower"] : 0,
                            (int)sequence["blend"], body.First.Resource, body.First.Frame);
                    lower.Tick(25, body.First.Resource, body.First.Frame, false);
                    skirt.Tick(lower, body, 1, true);
                    var expected = sequence["steps"][index];
                    Require(skirt.AnimationDriven == (bool)expected["animation_driven"], "physics ownership");
                    CheckDescriptor(skirt.Descriptor, expected["descriptor"]);
                    count++;
                }
            }
            foreach (var fixture in JArray.Parse(File.ReadAllText("build/native-motion/release-fixtures.json")))
            {
                var region = (int)fixture["region"];
                var resources = table["regions"][region].Select(row => row.Type == JTokenType.Null ? null : (string)row["animation"]).ToArray();
                var state = new LovePlusNativeMotionRegionState(resources, key => 10);
                // Release oracle deliberately includes even low resource IDs,
                // including synthetic resources absent from the PACK catalog.
                var baseId = (uint)fixture["body"];
                var baseResource = "native:" + baseId;
                state.Select(1, 0, baseResource, 3.75f);
                state.Tick(25, baseResource, 3.75f, false);
                state.Select((int)fixture["selector"], 100, baseResource, 3.75f);
                state.Tick(25, baseResource, 3.75f, false);
                uint ResourceId(string key) => key == baseResource ? baseId : LovePlusNativeSkirtState.ResourceId(key);
                state.ReleaseResourceGroup((uint)fixture["group"], ResourceId);
                var expected = fixture["expected"];
                Require(state.Transitioning == (bool)expected["transitioning"], "release transition");
                for (var index = 0; index < 3; index++) CheckDescriptor(state.Descriptors[index], expected["descriptors"][index], ResourceId);
                count++;
            }
            Debug.Log("LOVEPLUS_NATIVE_SKIRT_AND_RELEASE_OK: " + count);
        }

        private static void CheckDescriptor(LovePlusNativeMotionRegionState.Descriptor actual, JToken expected,
            Func<string, uint> resourceId = null)
        {
            Require((actual == null) == (expected.Type == JTokenType.Null), "descriptor presence");
            if (actual == null) return;
            Require(Math.Abs(actual.Weight - (float)expected["weight"]) < .00001f, "weight");
            void Clock(LovePlusNativeMotionRegionState.Clock value, JToken source)
            {
                Require((resourceId ?? LovePlusNativeSkirtState.ResourceId)(value.Resource) == (uint)source["resource"] &&
                    Math.Abs(value.Frame - (float)source["frame"]) < .00001f &&
                    value.Flags == (uint)source["flags"], "clock " + source);
            }
            Clock(actual.First, expected["first"]);
            Clock(actual.Second, expected["second"]);
        }

        private static void Require(bool value, string reason)
        {
            if (!value) throw new InvalidOperationException("Native skirt mismatch: " + reason);
        }
    }
}
