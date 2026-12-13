using System;
using System.IO;
using System.Linq;
using LovePlus.Models;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusNativeAutoUpperSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var data = JObject.Parse(File.ReadAllText("Assets/LovePlusContent/LovePlusDemo/NativeAutoUpper.json"));
            var regions = JObject.Parse(File.ReadAllText("Assets/LovePlusContent/LovePlusDemo/NativeMotionRegions.json"));
            var fixtures = JArray.Parse(File.ReadAllText("build/native-motion/auto-upper-fixtures.json"));
            var checks = 0;
            foreach (var fixture in fixtures)
            {
                var state = new LovePlusNativeAutoUpperState(key => 10, (auto, body) =>
                    data["excluded"].First(row => ((uint)row["resource"]).ToString() == auto)["bodies"]
                        .Any(value => ((uint)value).ToString() == body));
                state.Select(((uint)regions["regions"][0][(int)fixture["selector"]]["resource"]).ToString());
                foreach (var step in fixture["steps"])
                {
                    if ((bool)step["reselect"])
                        state.Select(((uint)regions["regions"][0][(int)fixture["selector"]]["resource"]).ToString());
                    if (step["change"].Type != JTokenType.Null)
                        state.ChangeBody(((uint)step["change"]).ToString(), (float)fixture["blend"],
                            "169082883", 2.75f, 6.25f);
                    if (step["release"].Type != JTokenType.Null)
                        state.ReleaseResourceGroup((uint)step["release"], uint.Parse);
                    state.Tick(25);
                    var expected = step["expected"];
                    Require(state.Pending == (bool)expected["pending"] && state.Ready == (bool)expected["ready"] &&
                        state.Inactive == (bool)expected["inactive"] && state.Transitioning == (bool)expected["transitioning"],
                        "owner flags at step " + checks);
                    Require(Math.Abs(state.DurationMilliseconds - (float)expected["duration"]) < .00001f &&
                        Math.Abs(state.ElapsedMilliseconds - (float)expected["elapsed"]) < .00001f, "blend clock " + checks);
                    CheckDescriptor(state.Descriptor, expected["descriptor"], checks);
                    checks++;
                }
            }
            var selections = JArray.Parse(File.ReadAllText("build/native-motion/auto-upper-selection-fixtures.json"));
            foreach (var row in selections)
            {
                var method = typeof(LovePlusNativeAutoUpperPolicy).GetMethod("SelectHandSlots");
                Require(method != null, "independent native hand policy has no runtime path");
                var hand = (string)method.Invoke(null, new object[] { row["descriptors"].Values<uint>() });
                var expectedHand = row["hand"].Type == JTokenType.Null ? null :
                    (string)data["hand"].First(value => (int)value["selector"] == (int)row["hand"][0])["animation"];
                Require(hand == expectedHand, "native hand slot order");
                Require(LovePlusNativeAutoUpperPolicy.SelectSlots(row["descriptors"].Values<uint>(),
                    row["accessories"].Values<uint>()) == (int)row["expected"], "slot policy");
                if (row["item"] != null)
                    Require(LovePlusNativeAutoUpperPolicy.SelectItems((int)row["girl"], new[] { (uint)row["item"] }) ==
                        (int)row["expected"], "item policy " + row["item"] + "/" + row["girl"]);
            }
            Debug.Log("LOVEPLUS_NATIVE_AUTO_UPPER_SELECTION_OK: " + selections.Count);
            Debug.Log("LOVEPLUS_NATIVE_AUTO_UPPER_OK: " + checks);
        }

        private static void CheckDescriptor(LovePlusNativeMotionRegionState.Descriptor actual, JToken expected, int index)
        {
            Require((actual == null) == (expected.Type == JTokenType.Null), "descriptor presence " + index);
            if (actual == null) return;
            var clocks = new[] { actual.First, actual.Second };
            for (var slot = 0; slot < 2; slot++)
            {
                var value = expected[slot == 0 ? "first" : "second"];
                Require((clocks[slot].Resource ?? "0") == ((uint)value["resource"]).ToString() &&
                    Math.Abs(clocks[slot].Frame - (float)value["frame"]) < .00001f &&
                    clocks[slot].Flags == (uint)value["flags"], "clock " + index + "/" + slot);
            }
            Require(Math.Abs(actual.Weight - (float)expected["weight"]) < .00001f, "weight " + index);
        }

        private static void Require(bool condition, string context)
        { if (!condition) throw new InvalidOperationException("Automatic clothing overlay: " + context); }
    }
}
