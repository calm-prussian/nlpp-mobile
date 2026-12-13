using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GLTFast;
using LovePlus.Content;
using LovePlus.Models;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusTexturePreparationSmokeTest
    {
        private sealed class Gate : IDeferAgent
        {
            public readonly TaskCompletionSource<bool> Entered = new TaskCompletionSource<bool>();
            public readonly TaskCompletionSource<bool> Resume = new TaskCompletionSource<bool>();
            public int Count;
            public int StopOn = 1;
            public bool ShouldDefer() => true;
            public bool ShouldDefer(float duration) => true;
            public Task BreakPoint(float duration) => BreakPoint();
            public Task BreakPoint()
            {
                Count++;
                if (Count != StopOn) return Task.CompletedTask;
                Entered.TrySetResult(true);
                return Resume.Task;
            }
        }

        public static async void RunFromCommandLine()
        {
            try
            {
                var programs = (JObject)JObject.Parse(LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/NativeMaterialState").text)["complex_programs"];
                var library = new LovePlusFashionTextureLibrary(LovePlusExternalContentRoot.DefaultPath);
                var selected = programs.Properties().SelectMany(model => ((JObject)model.Value).Properties()
                    .Select(slot => (model: model.Name, slot: int.Parse(slot.Name), program: slot.Value)))
                    .Where(row => row.program["textures"].Select(t => (string)t["path"]).Distinct().Count() >= 2)
                    .Take(3).ToArray();
                Require(selected.Length == 3, "Need real multi-texture programs");
                foreach (var row in selected)
                {
                    await Verify(row.model, row.slot, row.program, library, false);
                    await Verify(row.model, row.slot, row.program, library, true);
                    await Verify(row.model, row.slot, row.program, library, true, 2);
                    await Verify(row.model, row.slot, row.program, library, false, 2, true);
                }
                var empty = programs.Properties().SelectMany(model => ((JObject)model.Value).Properties()
                    .Select(slot => (model: model.Name, slot: int.Parse(slot.Name), program: slot.Value)))
                    .First(row => !row.program["textures"].Any());
                await VerifyEmptyProgram(empty.model, empty.slot);
                Debug.Log("LOVEPLUS_TEXTURE_PREPARATION_OK: budget admission/cancel, forced unused-asset collection, original mip pixels, duplicate bindings");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        private static async Task Verify(string model, int slot, JToken program,
            LovePlusFashionTextureLibrary library, bool cancel, int stopOn = 1, bool collectUnused = false)
        {
            var root = new GameObject("Texture preparation fixture");
            root.SetActive(false);
            var material = new Material(Shader.Find("LovePlus/Character Unlit Cutout"));
            var duplicate = new Material(material);
            var owned = new List<Texture2D>();
            var gate = new Gate { StopOn = stopOn };
            using var cancellation = new CancellationTokenSource();
            Task pending = null;
            try
            {
                root.AddComponent<MeshRenderer>().sharedMaterials = new[] { material, duplicate };
                LovePlusNativeMaterialState.ConfigureComplexProgram(material, model, slot);
                LovePlusNativeMaterialState.ConfigureComplexProgram(duplicate, model, slot);
                pending = LovePlusNativeMaterialState.LoadComplexTexturesAsync(
                    root, owned, cancellation.Token, library, gate);
                Require(await Task.WhenAny(gate.Entered.Task, pending, Task.Delay(10000)) == gate.Entered.Task,
                    "Texture loading bypassed the caller's frame budget");
                Require(owned.Count == stopOn - 1 && !root.activeSelf, "Texture upload crossed a blocked admission gate");
                if (collectUnused)
                {
                    // Already decoded textures are still only held by the
                    // async owner until all TEXU bindings can be published.
                    var unload = Resources.UnloadUnusedAssets();
                    while (!unload.isDone) await Task.Yield();
                    Require(owned.All(texture => texture != null), "Unbound texture was collected during asynchronous preparation");
                }
                if (cancel) cancellation.Cancel();
                gate.Resume.TrySetResult(true);
                if (cancel)
                {
                    try { await pending; throw new InvalidOperationException("Canceled upload completed"); }
                    catch (OperationCanceledException) { }
                    Require(owned.Count == stopOn - 1, "Canceled preparation created textures");
                    return;
                }
                await pending;
                var sources = program["textures"].ToArray();
                var unique = sources.Select(s => (string)s["path"]).Distinct().Count();
                Require(owned.Count == unique && gate.Count == unique, "Duplicate material bindings loaded extra chains");
                for (var unit = 0; unit < sources.Length; unit++)
                {
                    var texture = (Texture2D)material.GetTexture("_NativeTex" + unit);
                    Require(texture == duplicate.GetTexture("_NativeTex" + unit), "Shared source was not reused");
                    var paths = new[] { (string)sources[unit]["path"] }
                        .Concat(sources[unit]["mips"].Select(path => (string)path)).ToArray();
                    Require(texture.mipmapCount == paths.Length, "Authored mip count changed");
                    for (var mip = 0; mip < paths.Length; mip++)
                    {
                        var reference = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
                        try
                        {
                            var bytes = library.Read(new LovePlus.Scenario.LovePlusFashionTextureOverrideData { path = paths[mip] });
                            Require(reference.LoadImage(bytes, false), "Invalid reference PNG");
                            Require(reference.GetPixels32().SequenceEqual(texture.GetPixels32(mip)), "Authored mip pixels changed");
                        }
                        finally { UnityEngine.Object.DestroyImmediate(reference); }
                    }
                }
                Require(!root.activeSelf, "Preparation published the hidden owner");
            }
            finally
            {
                gate.Resume.TrySetResult(true);
                if (pending != null) { try { await pending; } catch { } }
                foreach (var texture in owned) UnityEngine.Object.DestroyImmediate(texture);
                UnityEngine.Object.DestroyImmediate(material);
                UnityEngine.Object.DestroyImmediate(duplicate);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private static async Task VerifyEmptyProgram(string model, int slot)
        {
            var root = new GameObject("Zero-texture native program");
            var material = new Material(Shader.Find("LovePlus/Character Unlit Cutout"));
            var owned = new List<Texture2D>();
            try
            {
                root.AddComponent<MeshRenderer>().sharedMaterial = material;
                LovePlusNativeMaterialState.ConfigureComplexProgram(material, model, slot);
                material.SetInt("_NativeSamplerCount", 3);
                await LovePlusNativeMaterialState.LoadComplexTexturesAsync(root, owned, CancellationToken.None);
                Require(material.GetInt("_NativeSamplerCount") == 0 && owned.Count == 0,
                    "Zero-texture program retained old sampler state");
            }
            finally
            {
                foreach (var texture in owned) UnityEngine.Object.DestroyImmediate(texture);
                UnityEngine.Object.DestroyImmediate(material);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }
    }
}
