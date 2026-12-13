using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using GLTFast;
using LovePlus.Content;
using LovePlus.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusGltfAnimationBudgetSmokeTest
    {
        private sealed class DeferCounter : IDeferAgent
        {
            public bool HoldPendingJobs;
            public int HeldUpdates;
            public int Count;
            public bool ShouldDefer() => false;
            public bool ShouldDefer(float duration) => false;
            public Task BreakPoint(float duration) => BreakPoint();
            public async Task BreakPoint()
            {
                Count++;
                if (HoldPendingJobs)
                {
                    HoldPendingJobs = false;
                    var resume = new TaskCompletionSource<bool>();
                    void Updated()
                    {
                        if (++HeldUpdates >= 8) resume.TrySetResult(true);
                    }
                    EditorApplication.update += Updated;
                    try
                    {
                        if (await Task.WhenAny(resume.Task, Task.Delay(10000)) != resume.Task)
                            throw new TimeoutException("Deferred job fixture did not advance eight editor updates.");
                        await resume.Task;
                    }
                    finally { EditorApplication.update -= Updated; }
                }
                if (Count % 32 == 0) await Task.Yield();
            }
        }

        public static async void RunFromCommandLine()
        {
            await Run(false);
        }

        public static async void RunDeferredJobsFromCommandLine()
        {
            await Run(true);
        }

        private static async Task Run(bool holdPendingJobs)
        {
            try
            {
                await Verify(holdPendingJobs);
                Debug.Log("LOVEPLUS_GLTF_ANIMATION_BUDGET_OK");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        private static async Task Verify(bool holdPendingJobs)
        {
            var scan = LovePlusExternalContentScanner.ScanPackagesFast(LovePlusExternalContentRoot.DefaultPath,
                new[] { LovePlusPerformanceLibrary.PackageId, LovePlusModelDebugLibrary.PackageId });
            if (!LovePlusPerformanceLibrary.TryCreate(scan, out var library, out var error))
                throw new InvalidDataException(error);
            var results = new Dictionary<string, string>();
            var failures = new List<string>();
            foreach (var character in library.Characters)
            {
                var asset = library.CreateAsset(character.id);
                JObject document;
                using (var input = File.OpenRead(asset.ModelFile.FullPath))
                    document = LovePlusModelIdentity.ReadDocument(input, false);
                var channels = document["animations"].Sum(clip => clip["channels"].Count());
                var withoutAnimation = new DeferCounter();
                using (var importer = new GltfImport(deferAgent: withoutAnimation,
                    materialGenerator: new LovePlusModelMaterialGenerator()))
                {
                    if (holdPendingJobs)
                        importer.LoadAccessorDataEvent += () => withoutAnimation.HoldPendingJobs = true;
                    if (!await importer.LoadFile(asset.ModelFile.FullPath, null, Settings(AnimationMethod.None)))
                        throw new InvalidDataException("Could not import geometry: " + character.id);
                }
                var withAnimation = new DeferCounter();
                using (var importer = new GltfImport(deferAgent: withAnimation,
                    materialGenerator: new LovePlusModelMaterialGenerator()))
                {
                    if (holdPendingJobs)
                        importer.LoadAccessorDataEvent += () => withAnimation.HoldPendingJobs = true;
                    if (!await importer.LoadFile(asset.ModelFile.FullPath, null, Settings(AnimationMethod.Legacy)))
                        throw new InvalidDataException("Could not import animations: " + character.id);
                    results.Add(character.id, Fingerprint(importer.GetAnimationClips()));
                }
                var extra = withAnimation.Count - withoutAnimation.Count;
                // LoadAccessorData's first budget checkpoint is after vertex
                // jobs are scheduled and before the combined handle completes.
                if (holdPendingJobs && (withoutAnimation.HeldUpdates < 8 || withAnimation.HeldUpdates < 8))
                    failures.Add(character.id + ": pending jobs were not held across eight editor updates");
                if (holdPendingJobs)
                    Debug.Log($"LOVEPLUS_GLTF_DEFERRED_JOBS: {character.id}, geometryUpdates={withoutAnimation.HeldUpdates}, animationUpdates={withAnimation.HeldUpdates}");
                Debug.Log($"LOVEPLUS_GLTF_ANIMATION_BUDGET: {character.id}, channels={channels}, additionalBreakPoints={extra}");
                if (extra < channels) failures.Add(character.id + ": animation channels lack frame-budget checkpoints");
            }
            const string baselinePath = "build/native-motion/gltf-animation-curve-baseline.json";
            if (Environment.GetEnvironmentVariable("LOVEPLUS_EXPORT_GLTF_CURVE_BASELINE") == "1")
            {
                Directory.CreateDirectory(Path.GetDirectoryName(baselinePath));
                File.WriteAllText(baselinePath, JsonConvert.SerializeObject(results, Formatting.Indented));
            }
            else
            {
                var baseline = JsonConvert.DeserializeObject<Dictionary<string, string>>(File.ReadAllText(baselinePath));
                foreach (var result in results)
                    if (!baseline.TryGetValue(result.Key, out var expected) || result.Value != expected)
                        failures.Add(result.Key + ": imported curves differ from the unmodified dependency");
            }
            if (failures.Count != 0) throw new InvalidOperationException(string.Join("; ", failures));
        }

        private static ImportSettings Settings(AnimationMethod method) => new ImportSettings
        {
            AnimationMethod = method, GenerateMipMaps = false,
            AnisotropicFilterLevel = 1, NodeNameMethod = NameImportMethod.Original
        };

        private static string Fingerprint(AnimationClip[] clips)
        {
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                foreach (var clip in clips.OrderBy(value => value.name, StringComparer.Ordinal))
                {
                    writer.Write(clip.name);
                    writer.Write(clip.length);
                    writer.Write(clip.frameRate);
                    writer.Write(clip.legacy);
                    writer.Write((int)clip.wrapMode);
                    foreach (var binding in AnimationUtility.GetCurveBindings(clip)
                        .OrderBy(value => value.path, StringComparer.Ordinal)
                        .ThenBy(value => value.type.FullName, StringComparer.Ordinal)
                        .ThenBy(value => value.propertyName, StringComparer.Ordinal))
                    {
                        writer.Write(binding.path);
                        writer.Write(binding.type.FullName);
                        writer.Write(binding.propertyName);
                        var curve = AnimationUtility.GetEditorCurve(clip, binding);
                        writer.Write((int)curve.preWrapMode);
                        writer.Write((int)curve.postWrapMode);
                        writer.Write(curve.length);
                        foreach (var key in curve.keys)
                        {
                            writer.Write(key.time); writer.Write(key.value);
                            writer.Write(key.inTangent); writer.Write(key.outTangent);
                            writer.Write(key.inWeight); writer.Write(key.outWeight);
                            writer.Write((int)key.weightedMode);
                        }
                    }
                }
                writer.Flush();
                using (var hash = SHA256.Create())
                    return BitConverter.ToString(hash.ComputeHash(stream.ToArray())).Replace("-", "");
            }
        }
    }
}
