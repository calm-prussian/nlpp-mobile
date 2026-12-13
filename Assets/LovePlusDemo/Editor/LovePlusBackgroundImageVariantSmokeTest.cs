using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Content;
using LovePlus.Scenario;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusBackgroundImageVariantSmokeTest
    {
        public static void RunFromCommandLine()
        {
            try { Run(); LovePlusBackgroundMotionCommandSmokeTest.Run(); EditorApplication.Exit(0); }
            catch (Exception exception) { Debug.LogException(exception); EditorApplication.Exit(1); }
        }

        public static void RunRestaurantArtFromCommandLine()
        {
            var root = new GameObject("Dixie's approved HD regression", typeof(Camera));
            var target = new RenderTexture(768, 1376, 24);
            var pixels = new Texture2D(768, 1376, TextureFormat.RGBA32, false);
            var previous = RenderTexture.active;
            try
            {
                var camera = root.GetComponent<Camera>();
                camera.targetTexture = target;
                camera.aspect = 768f / 1376f;
                var background = root.AddComponent<LovePlusBackgroundPresentationController>();
                background.Initialize(camera, LovePlusBackgroundDocument.FromJson(File.ReadAllText(
                    "resource/animations/runtime/unity_backgrounds_v1.json")));
                background.SetUseHighDefinitionAssets(true);
                background.SetBackground(10171, 0, 0);
                var renderer = root.GetComponentInChildren<SpriteRenderer>();
                Need(background.Current.Resource.asset == "bs_0021_99_01.jpg" && background.IsUsingHighDefinitionAsset,
                    "The original 10171 image identity must resolve to the selected HD replacement.");
                Need(renderer.sprite.texture.width == 768 && renderer.sprite.texture.height == 1376 &&
                    AssetDatabase.GetAssetPath(renderer.sprite.texture).EndsWith("/HighDefinition/Backgrounds/bs_0021_99_01.jpg"),
                    "The controller loaded a stale or unrelated restaurant texture.");
                background.SetUseHighDefinitionAssets(false);
                Need(!background.IsUsingHighDefinitionAsset && background.Current.Resource.background_id == 10171,
                    "Original quality must retain the same image identity.");
                background.SetUseHighDefinitionAssets(true);
                Need(background.IsUsingHighDefinitionAsset, "HD did not restore after the quality toggle.");
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 768, 1376), 0, 0);
                pixels.Apply();
                const string output = "build/bug21-restaurant-20261126";
                Directory.CreateDirectory(output);
                File.WriteAllBytes(Path.Combine(output, "restaurant-corrected.png"), pixels.EncodeToPNG());
                Debug.Log("LOVEPLUS_RESTAURANT_HD_OK id=10171 texture=768x1376 original/HD toggle, actual controller render");
                EditorApplication.Exit(0);
            }
            catch (Exception exception) { Debug.LogException(exception); EditorApplication.Exit(1); }
            finally
            {
                RenderTexture.active = previous;
                root.GetComponent<Camera>().targetTexture = null;
                UnityEngine.Object.DestroyImmediate(pixels);
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        public static void Run()
        {
            var root = new GameObject("Static image variant regression");
            try
            {
                var background = root.AddComponent<LovePlusBackgroundPresentationController>();
                var key = typeof(LovePlusBackgroundPresentationController).GetField("imageVariantKey",
                    BindingFlags.NonPublic | BindingFlags.Instance);
                Need((uint)key.GetValue(background) == 1, "Original static owner must initialize its image key to1.");
                var database = LovePlusBackgroundDocument.FromJson(File.ReadAllText(
                    "resource/animations/runtime/unity_backgrounds_v1.json"));
                background.Initialize(root.AddComponent<Camera>(), database);
                var scan = LovePlusExternalContentScanner.ScanFast(LovePlusExternalContentRoot.DefaultPath);
                Need(LovePlusBackgroundContentLibrary.TryCreate(scan, out var library, out var error), error);
                background.ConfigureExternalContent(library);
                var fixture = JObject.Parse(File.ReadAllText("tools/data/background_image_variant_native.json"));
                foreach (var row in fixture["images"])
                {
                    var id = (uint)row["background"];
                    background.SetBackground(id, 0, 0);
                    background.ConfigureImageVariantKey((uint)row["key"]);
                    Need(background.Current.Resource.image_resource_id == (uint)row["image"],
                        "Image variant did not refresh the current background: " + row);
                    background.SetUseHighDefinitionAssets(true);
                    Need(background.Current.Resource.image_resource_id == (uint)row["image"], "HD changed the original image identity.");
                    background.SetUseHighDefinitionAssets(false);
                }
                foreach (var row in fixture["setter_rows"].Where(row => (int)row["mode"] == -1))
                {
                    background.ConfigureImageVariantKey((uint)row["key"]);
                    Need((uint)key.GetValue(background) == (uint)row["stored"], "Static key clamp differs from ARM.");
                }
                background.ConfigureImageVariantKey(0);
                background.SetBackground(uint.MaxValue, 0, 0);
                background.SetBackground(10554, 0, 0);
                Need(background.Current.Resource.image_resource_id == 0x202a4, "Clearing the image reset the retained owner key.");
                var home = new object();
                var gallery = new object();
                background.BindImageVariantOwner(home);
                background.ConfigureImageVariantKey(0);
                background.BindImageVariantOwner(home);
                Need((uint)key.GetValue(background) == 0, "Another root reset the same B5 owner's key.");
                background.BindImageVariantOwner(gallery);
                background.SetBackground(10554, 0, 0);
                Need(background.Current.Resource.image_resource_id == 0x202a5, "A new B5 owner inherited the prior owner's empty image.");
                background.BindImageVariantOwner(home);
                background.SetBackground(10554, 0, 0);
                Need(background.Current.Resource.image_resource_id == 0x202a4, "Returning to the original owner lost its key.");
                UnityEngine.Object.DestroyImmediate(root);
                root = new GameObject("New static background owner");
                background = root.AddComponent<LovePlusBackgroundPresentationController>();
                Need((uint)key.GetValue(background) == 1, "A new owner borrowed the previous scene's key.");
                VerifyCommands(fixture);
                Debug.Log("LOVEPLUS_BACKGROUND_IMAGE_VARIANT_OK: native fixtures, current reload, HD, retained/new owners and native55 gates");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        private static void VerifyCommands(JObject fixture)
        {
            foreach (var row in fixture["command_rows"])
            {
                var sink = new RecordingBackground();
                var registry = LovePlusNativeCommands.CreateDefault(null, background: sink);
                var runtime = new ScenarioRuntime(new ScenarioGameState(), registry)
                    { LoverScriptProcess = new LovePlusLoverScriptProcessState((byte)row["replay"]) };
                var reads = 0;
                LovePlusReviewedStateQueryCommands.Bind(runtime, new LovePlusReviewedStateQueryCommands.Inputs
                {
                    Replay = (byte)row["replay"], PlayerPresent = (bool)row["player"],
                    BackgroundImageCategory = root => { reads++; Need(root == 6, "Wrong35ed94 root."); return (int)row["category"]; }
                });
                Need(Call(runtime, 99, 88, 4, 16, 36) == 5 && sink.Loads == 1 && sink.Options == (16u, 4u),
                    "Native55 lost its argc, last-three argument order or background write.");
                var expected = row["keys"].Select(value => (uint)value).ToArray();
                Need(sink.Keys.SequenceEqual(expected) && reads == expected.Length, "Native55 variant gate/category differs from ARM: " + row);
                Need(Call(runtime) == 0 && sink.Loads == 1 && reads == expected.Length, "Zero-argument native55 changed the owner.");
            }
        }

        private static uint Call(ScenarioRuntime runtime, params uint[] values)
        {
            var operation = new ScenarioOperation
            {
                op = "call_native", function_id = 55, function = "setBackGround", argument_count = values.Length,
                source_offsets = new[] { 55 },
                arguments = values.Select((value, index) => new ScenarioArgument
                {
                    push_index = index, value = new ScenarioExpression { kind = "constant", value = new JValue(value) }
                }).ToArray()
            };
            var result = runtime.Start(new ScenarioObjectIr
            {
                index = 0, entry_points = new[] { new ScenarioEntryPoint { index = 0, selector = 0, target = "L_0000" } },
                blocks = new[] { new ScenarioBasicBlock
                {
                    label = "L_0000", operations = new[] { operation },
                    state_out = new ScenarioBlockState
                    {
                        accumulator = new ScenarioExpression { kind = "constant", value = new JValue(0) },
                        condition_flag = new ScenarioExpression { kind = "constant", value = new JValue(0) }
                    },
                    terminator = new ScenarioTerminator { op = "return", value = new ScenarioExpression
                        { kind = "operation_result", operation = "dispatch_id", source_offset = 55 } }
                } }
            }, 0);
            Need(result == ScenarioRuntimeStatus.Completed, runtime.Error?.ToString());
            return runtime.ReturnValue;
        }

        private sealed class RecordingBackground : IScenarioBackgroundSink, IScenarioBackgroundImageVariantSink,
            IScenarioOriginalBackgroundIdentitySource
        {
            public int Loads;
            public (uint, uint) Options;
            public List<uint> Keys = new List<uint>();
            public int CurrentRawBackground => 36;
            public int CurrentBackgroundOverride => 36;
            public void SetBackground(uint selector, uint first, uint second)
            { Need(selector == 36, "Wrong native55 selector."); Loads++; Options = (first, second); }
            public void ConfigureImageVariantKey(uint key) => Keys.Add(key);
        }

        private static void Need(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
