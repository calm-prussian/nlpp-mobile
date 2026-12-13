using System;
using System.IO;
using System.Reflection;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusSavedAppearanceSmokeTest
    {
        private sealed class Fixture
        {
            public uint flags;
            public int mode, saved_mode, progress;
            public uint? strength;
            public bool exists;
            public int[] expected;
        }

        public static void RunFromCommandLine()
        {
            var fixtures = JsonConvert.DeserializeObject<Fixture[]>(File.ReadAllText("build/saved-appearance/arm-fixtures.json"));
            foreach (var fixture in fixtures)
            {
                var saved = fixture.exists ? new LovePlusSavedAppearance
                {
                    suntan_mode = (sbyte)fixture.saved_mode, suntan_progress = (byte)fixture.progress,
                    appearance_flags = fixture.flags
                } : null;
                LovePlusSavedAppearance.Resolve(unchecked((uint)fixture.mode), fixture.strength, saved,
                    out var mode, out var strength);
                Require(mode == fixture.expected[0] && strength == fixture.expected[1],
                    $"Original suntan mismatch: {JsonConvert.SerializeObject(fixture)} => {mode}/{strength}");
            }
            var host = new GameObject("Saved appearance regression");
            try
            {
                var database = LovePlusFashionDocument.FromJson(File.ReadAllText(
                    "build/LovePlusContentFull/v1/performance/unity_fashion_v1.json"));
                var fashion = host.AddComponent<LovePlusFashionPresentationController>();
                fashion.Initialize(database);
                var registry = LovePlusNativeCommands.CreateDefault(null, fashion: fashion);
                var state = new ScenarioGameState();
                var runtime = new ScenarioRuntime(state, registry);
                fashion.SetSuntan(1, 3, 1);
                Execute(registry, runtime, new uint[] { uint.MaxValue, 1 });
                Require(fashion.CaptureState(1).SuntanMode == 0,
                    "Saved mode -1 incorrectly retained the preceding display-only suntan");
                state.WriteSavedAppearance(1, new LovePlusSavedAppearance { suntan_mode = 2, suntan_progress = 18 });
                var restored = ScenarioGameState.FromSnapshot(JsonConvert.DeserializeObject<ScenarioGameStateSnapshot>(
                    JsonConvert.SerializeObject(state.CaptureSnapshot())));
                var restoredRuntime = new ScenarioRuntime(restored, registry);
                Execute(registry, restoredRuntime, new uint[] { 2, uint.MaxValue, 1 });
                Require(fashion.CaptureState(1).SuntanMode == 2 && fashion.CaptureState(1).SuntanStrength == 2,
                    "Saved suntan mode or explicit command strength was not restored");
                Execute(registry, restoredRuntime, new uint[] { uint.MaxValue, 0 });
                Require(fashion.CaptureState(0).SuntanMode == 0, "Saved appearance leaked between girls");
                var mirror = new LovePlusOriginalFashionState(database, restored);
                mirror.Execute(42, new uint[] { 2, uint.MaxValue, 1 });
                Require(mirror.Capture(1).SuntanMode == 2 && mirror.Capture(1).SuntanLevel == 2,
                    "Debug owner mirror does not use the same saved girl record");
                Require(restored.ReadSavedAppearance(1).suntan_progress == 18,
                    "Display-only command mutated persistent suntan progress");
                Debug.Log($"LOVEPLUS_SAVED_APPEARANCE_OK:{fixtures.Length}");
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }

        private static void Execute(NativeCommandRegistry registry, ScenarioRuntime runtime, uint[] arguments)
        {
            registry.Execute((NativeCommandContext)Activator.CreateInstance(
                typeof(NativeCommandContext), BindingFlags.Instance | BindingFlags.NonPublic,
                null, new object[] { runtime, new ScenarioOperation
                {
                    op = "call_native", function_id = 42, function = "fashionSetSuntan",
                    argument_count = arguments.Length
                }, arguments }, null));
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
