using System;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusFriendCoordinateSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var fixture = JObject.Parse(File.ReadAllText("build/appearance-regression-20260930/native-school-coordinate.json"));
            var database = LovePlusFashionDocument.FromJson(File.ReadAllText(
                "build/LovePlusContentFull/v1/performance/unity_fashion_v1.json"));
            var root = new GameObject("Original Friend coordinate regression");
            try
            {
                var controller = root.AddComponent<LovePlusFashionPresentationController>();
                controller.Initialize(database);
                var count = 0;
                foreach (var row in fixture["cases"])
                {
                    var girl = (uint)row["girl"];
                    controller.ResetCharacter(girl);
                    controller.SetCoordinateEnvironment(new LovePlusFashionCoordinateEnvironment
                    { FriendMonth = (int)row["month"], FriendStoryStage = _ => (int)row["stage"] });
                    controller.SetMp3Equip((uint)row["equip"], girl);
                    controller.Coordinate(1, girl);
                    var states = (Array)typeof(LovePlusFashionPresentationController).GetField("states",
                        BindingFlags.Instance | BindingFlags.NonPublic).GetValue(controller);
                    var state = states.GetValue((int)girl);
                    var selectors = (uint?[])state.GetType().GetField("ClothSlotSelectors").GetValue(state);
                    var variants = (uint[])state.GetType().GetField("ClothSlotVariants").GetValue(state);
                    var expected = row["expected"];
                    for (var slot = 0; slot < 4; slot++)
                        if ((selectors[slot].HasValue ? (int)selectors[slot].Value : -1) != (int)expected["cloth"][slot][0] ||
                            variants[slot] != (uint)expected["cloth"][slot][1])
                            throw new InvalidOperationException($"Native coordinate slot mismatch: {row}; slot={slot}");
                    var actualItems = controller.CaptureItemVisualState(girl).ItemSlots.Select(value => value.HasValue ? (int)value.Value : -1);
                    if (!actualItems.SequenceEqual(expected["items"].ToObject<int[]>()))
                        throw new InvalidOperationException("Native coordinate items mismatch: " + row);
                    count++;
                }
                controller.ResetCharacter(0);
                LovePlusFashionAppearanceState appearance = null;
                controller.AppearanceChanged += value => appearance = value;
                controller.Commit(0);
                database.TryGetInitialAppearance(0, out var initial);
                if (appearance == null || !appearance.HairColor.SequenceEqual(initial.hair_color_rgb.Select(value => (uint)value)))
                    throw new InvalidOperationException("on without cloth did not publish initial hair and skin state.");
                controller.SetHairColor(120, 40, 20, 0);
                controller.SetSuntan(1, 2, 0);
                controller.Commit(0);
                if (!appearance.HairColor.SequenceEqual(new uint[] { 120, 40, 20 }) || appearance.SuntanStrength != 2)
                    throw new InvalidOperationException("on replaced explicit script appearance with initial defaults.");
                var resolver = new LovePlusFashionCoordinateResolver(database);
                var environment = new LovePlusFashionCoordinateEnvironment { FriendMonth = 10 };
                if (!resolver.Resolve(2, 1, 1, environment).Locked || resolver.Resolve(2, 1, 0).Resolved)
                    throw new InvalidOperationException("Coordinate ignored lock or invented a missing calendar.");
                Debug.Log("LOVEPLUS_FRIEND_COORDINATE_OK: " + count + " ARM owner fixtures, on appearance, lock and absent calendar");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }
    }
}
