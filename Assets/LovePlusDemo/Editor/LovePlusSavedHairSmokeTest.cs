using System;
using System.IO;
using System.Reflection;
using LovePlus.Scenario;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusSavedHairSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var fixtures = JObject.Parse(File.ReadAllText("build/fashion-rules-20260930/native-hair.json"));
            var database = LovePlusFashionDocument.FromJson(File.ReadAllText(
                "build/LovePlusContentFull/v1/performance/unity_fashion_v1.json"));
            var host = new GameObject("Native saved hair regression");
            try
            {
                var fashion = host.AddComponent<LovePlusFashionPresentationController>();
                fashion.Initialize(database);
                var registry = LovePlusNativeCommands.CreateDefault(null, fashion: fashion);
                var state = new ScenarioGameState();
                var count = 0;
                foreach (var row in fixtures["cases"])
                {
                    var girl = (uint)row["girl"];
                    var saved = row["saved"].Type == JTokenType.Null ? null :
                        JsonConvert.DeserializeObject<LovePlusSavedAppearance>(new JObject
                        {
                            ["hair_field02"] = row["saved"][0], ["hair_field04"] = row["saved"][1]
                        }.ToString());
                    state.WriteSavedAppearance(girl, saved);
                    // Each execution starts with an unrelated display tuple. Exercise
                    // the actual command boundary, not just a pure lookup function.
                    fashion.SetHair(1, 0, girl);
                    var restored = ScenarioGameState.FromSnapshot(JsonConvert.DeserializeObject<ScenarioGameStateSnapshot>(
                        JsonConvert.SerializeObject(state.CaptureSnapshot())));
                    var before = JsonConvert.SerializeObject(restored.CaptureSnapshot());
                    var arguments = row["arguments"].ToObject<uint[]>();
                    Execute(registry, new ScenarioRuntime(restored, registry), arguments);
                    var actual = fashion.TryGetHairSelector(girl, out var selector) ? (int)selector : -1;
                    Require(actual == (int)row["expected"], $"Native saved hair mismatch: {row}; actual={actual}");
                    var mirror = new LovePlusOriginalFashionState(database, restored);
                    mirror.Execute(40, arguments);
                    Require((mirror.Capture(girl).HairSelector ?? -1) == actual, "Debug hair mirror differs from presentation");
                    Require(before == JsonConvert.SerializeObject(restored.CaptureSnapshot()), "Display hair mutated the saved girl record");
                    count++;
                }
                // Old portable saves omitted hair fields; their defaults come from
                // the verified native table, independently for each girl.
                var legacy = new ScenarioGameState();
                foreach (uint girl in new uint[] { 0, 1, 2 })
                {
                    fashion.SetHair(6, 0, girl);
                    Execute(registry, new ScenarioRuntime(legacy, registry), new[] { girl });
                    database.TryGetFashionHairDefault(girl, out var defaults);
                    database.TryResolveHair(LovePlusCharacterAxes.PresentationAxisFromStoryGirl(girl),
                        (uint)defaults.hair_lookup_field_02, (uint)defaults.hair_lookup_field_04, out var expected);
                    Require(fashion.TryGetHairSelector(girl, out var selector) && selector == expected.Selector,
                        "Legacy save inherited a preceding scene's hairstyle");
                }
                Debug.Log($"LOVEPLUS_SAVED_HAIR_OK: {count} native command fixtures, reload, legacy defaults and display isolation");
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }

        internal static void Execute(NativeCommandRegistry registry, ScenarioRuntime runtime, uint[] arguments)
        {
            registry.Execute((NativeCommandContext)Activator.CreateInstance(typeof(NativeCommandContext),
                BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { runtime, new ScenarioOperation
                { op = "call_native", function_id = 40, function = "fashionSetHair", argument_count = arguments.Length }, arguments }, null));
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
