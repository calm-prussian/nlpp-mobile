using System;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusNativeItemSlotsSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var fixture = JObject.Parse(File.ReadAllText("build/native-draw-order/item-slots.json"));
            if ((string)fixture["code_sha256"] != "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c")
                throw new InvalidDataException("Unverified original item fixture.");
            var database = LovePlusFashionDocument.FromJson(File.ReadAllText(
                "build/LovePlusContentFull/v1/performance/unity_fashion_v1.json"));
            var root = new GameObject("Original item slot regression");
            try
            {
                var controller = root.AddComponent<LovePlusFashionPresentationController>();
                controller.Initialize(database);
                // Seed the seven-slot boundary without mutating unrelated
                // clothing state; exercise the public command sink afterwards.
                var states = (Array)typeof(LovePlusFashionPresentationController).GetField("states",
                    BindingFlags.Instance | BindingFlags.NonPublic).GetValue(controller);
                var state = states.GetValue(0);
                var slots = (uint?[])state.GetType().GetField("ItemSlots").GetValue(state);
                var count = 0;
                foreach (var row in fixture["cases"])
                {
                    if ((int)row["selector"] < 0) continue; // Public sink rejects invalid selectors.
                    var input = row["slots"].ToObject<int[]>();
                    for (var index = 0; index < slots.Length; index++)
                        slots[index] = input[index] < 0 ? (uint?)null : (uint)input[index];
                    controller.AddItem((uint)row["selector"], 0);
                    var actual = controller.CaptureItemVisualState(0).ItemSlots.Select(value => value.HasValue ? (int)value.Value : -1);
                    if (!actual.SequenceEqual(row["expected"].ToObject<int[]>()))
                        throw new InvalidOperationException("Public item insertion differs from ARM: " + row);
                    count++;
                }
                Debug.Log($"LOVEPLUS_NATIVE_ITEM_SLOTS_OK: public_command_cases={count}");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }
    }
}
