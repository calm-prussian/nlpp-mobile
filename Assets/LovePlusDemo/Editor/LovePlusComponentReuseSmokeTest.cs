using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using LovePlus.Content;
using LovePlus.Models;
using LovePlus.Scenario;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusComponentReuseSmokeTest
    {
        public static async void RunFromCommandLine()
        {
            var root = new GameObject("Component reuse regression");
            var defer = new GLTFast.UninterruptedDeferAgent();
            GLTFast.GltfImport.SetDefaultDeferAgent(defer);
            try
            {
                LovePlusCatalogJsonGenerator.VerifyFromCommandLine();
                LovePlusScenarioReuseSmokeTest.RunFromCommandLine();
                LovePlusVisibleFashionSmokeTest.RunFromCommandLine();
                await VerifyTextureOwnershipAsync();
                var scan = LovePlusExternalContentScanner.ScanPackagesFast(LovePlusExternalContentRoot.DefaultPath,
                    new[] { LovePlusPerformanceLibrary.PackageId, LovePlusModelDebugLibrary.PackageId });
                if (!LovePlusPerformanceLibrary.TryCreate(scan, out var library, out var error))
                    throw new InvalidDataException(error);
                using var session = new LovePlusExternalModelCommandSession(root.transform,
                    root.AddComponent<LovePlusCharacterAvatarController>(), preparedPerformance: library);
                await session.PrepareResourcesAsync();
                var prepared = VerifyPreparedBaselineResources(session, library);
                await session.PrepareResourcesAsync();
                var repeated = VerifyPreparedBaselineResources(session, library);
                if (!prepared.SequenceEqual(repeated))
                    throw new InvalidOperationException("Repeated startup preparation replaced already warmed resources");
                var componentsField = typeof(LovePlusExternalModelCommandSession).GetField("fashionComponents",
                    BindingFlags.NonPublic | BindingFlags.Instance);
                var importerField = typeof(LovePlusLoadedDebugModel).GetField("importer",
                    BindingFlags.NonPublic | BindingFlags.Instance);
                foreach (uint girl in new uint[] { 0, 1, 2 })
                {
                    library.Fashion.TryGetFashionHairDefault(girl, out var defaults);
                    library.Fashion.TryResolveHair(LovePlusCharacterAxes.PresentationAxisFromStoryGirl(girl),
                        checked((uint)defaults.hair_lookup_field_02), checked((uint)defaults.hair_lookup_field_04), out var hair);
                    var state = new LovePlusFashionAppearanceState(girl, hair, new uint[] { 38, 38, 41 }, 0, 0);
                    await session.ApplyAppearanceStateAsync(state);
                    var first = ((IEnumerable<LovePlusLoadedDebugModel>)componentsField.GetValue(session)).ToArray();
                    if (first.Length < 2) throw new InvalidOperationException("Hair/face assembly was not exercised");
                    var imports = first.ToDictionary(value => value.Asset.Entry.id, value => importerField.GetValue(value));
                    var leasesField = typeof(LovePlusLoadedDebugModel).GetField("textureLeases",
                        BindingFlags.NonPublic | BindingFlags.Instance);
                    Texture[] Textures(LovePlusLoadedDebugModel[] models) => models
                        .SelectMany(value => (IEnumerable<IDisposable>)leasesField.GetValue(value))
                        .Cast<LovePlusOriginalTextureCache.Lease>().Select(value => (Texture)value.Texture).ToArray();
                    var textures = Textures(first);
                    session.Deactivate();
                    var unused = Resources.UnloadUnusedAssets();
                    while (!unused.isDone) await Task.Yield();
                    await session.ApplyAppearanceStateAsync(state);
                    var second = ((IEnumerable<LovePlusLoadedDebugModel>)componentsField.GetValue(session)).ToArray();
                    foreach (var component in second)
                        if (!ReferenceEquals(imports[component.Asset.Entry.id], importerField.GetValue(component)))
                            throw new InvalidOperationException("Scene transition decoded the same packed component again: " + component.Asset.Entry.id);
                    var reusedTextures = Textures(second);
                    if (textures.Length == 0 || textures.Any(value => value == null) ||
                        textures.Except(reusedTextures).Any())
                        throw new InvalidOperationException("Scene transition decoded immutable original textures again");
                    session.Deactivate();
                }
                await VerifyFailedPreparationAsync(root.transform, library);
                Debug.Log("LOVEPLUS_COMPONENT_REUSE_OK: three real session transitions, packed decodes and original textures reused across unused-asset collection");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
            finally
            {
                GLTFast.GltfImport.UnsetDefaultDeferAgent(defer);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static object[] VerifyPreparedBaselineResources(LovePlusExternalModelCommandSession session,
            LovePlusPerformanceLibrary library)
        {
            const BindingFlags fields = BindingFlags.NonPublic | BindingFlags.Instance;
            object SessionField(string name) => typeof(LovePlusExternalModelCommandSession).GetField(name, fields).GetValue(session);
            object[] Entries(string name) => ((System.Collections.IEnumerable)typeof(LovePlusPerformanceModelCache)
                .GetField("entries", fields).GetValue(SessionField(name))).Cast<object>().ToArray();
            T EntryField<T>(object entry, string name) => (T)entry.GetType().GetField(name).GetValue(entry);
            var models = Entries("modelCache");
            var components = Entries("componentCache");
            var modelLibrary = (LovePlusModelDebugLibrary)SessionField("modelLibrary");
            foreach (var character in library.Characters)
            {
                var path = library.CreateAsset(character.id).ModelFile.FullPath;
                var entry = models.SingleOrDefault(value => EntryField<string>(value, "Path") == path);
                if (entry == null || !EntryField<Task>(entry, "Loading").IsCompletedSuccessfully)
                    throw new InvalidOperationException("Startup returned before preparing baseline " + character.id);
                var identity = EntryField<Newtonsoft.Json.Linq.JObject>(entry, "Identity");
                foreach (var source in identity["extras"]["components"])
                {
                    var sourceBone = ((string)source["sourceBone"]).Replace('\\', '/');
                    var id = Path.GetFileName(Path.GetDirectoryName(sourceBone)) + "/" + Path.GetFileNameWithoutExtension(sourceBone);
                    var component = modelLibrary.Find(id);
                    if (component?.IsAvailable != true) continue;
                    var key = $"component:{component.Entry.id}:{component.Entry.store_offset}:{component.Entry.store_length}";
                    if (!components.Any(value => EntryField<string>(value, "Key") == key &&
                        EntryField<Task>(value, "Loading").IsCompletedSuccessfully))
                        throw new InvalidOperationException("Startup left a baseline component cold: " + id);
                }
            }
            var textureEntries = ((System.Collections.IEnumerable)typeof(LovePlusOriginalTextureCache)
                .GetField("entries", fields).GetValue(SessionField("originalTextureCache"))).Cast<object>().ToArray();
            if (textureEntries.Length == 0 || textureEntries.Any(entry =>
                    !EntryField<Task>(entry, "Loading").IsCompletedSuccessfully ||
                    EntryField<Texture2D>(entry, "Texture") == null))
                throw new InvalidOperationException("Startup returned with unfinished original textures");
            if (models.Concat(components).Concat(textureEntries).Any(entry => EntryField<int>(entry, "Users") != 0))
                throw new InvalidOperationException("Completed startup preparation retained an active resource lease");
            if (session.IsActive || session.HasLoadedExternalModel)
                throw new InvalidOperationException("Immutable startup preparation published a character instance");
            Debug.Log($"LOVEPLUS_STARTUP_RESOURCE_CLOSURE_OK: characters={models.Length}, components={components.Length}, textures={textureEntries.Length}, no pending work or leases, no published model");
            return models.Concat(components).Select(entry => (object)EntryField<GLTFast.GltfImport>(entry, "Importer"))
                .Concat(textureEntries.Select(entry => (object)EntryField<Texture2D>(entry, "Texture"))).ToArray();
        }

        private static async Task VerifyFailedPreparationAsync(Transform parent, LovePlusPerformanceLibrary library)
        {
            var host = new GameObject("Prewarm dependency failure");
            host.transform.SetParent(parent, false);
            try
            {
                using var session = new LovePlusExternalModelCommandSession(host.transform,
                    host.AddComponent<LovePlusCharacterAvatarController>(), library);
                const BindingFlags fields = BindingFlags.NonPublic | BindingFlags.Instance;
                object Cache(string name) => typeof(LovePlusExternalModelCommandSession).GetField(name, fields).GetValue(session);
                // An unavailable importer must not let sibling uploads escape
                // the preparation lifetime or leave the baseline lease held.
                ((LovePlusPerformanceModelCache)Cache("componentCache")).Dispose();
                try
                {
                    await session.PrepareResourcesAsync();
                    throw new InvalidOperationException("Failed component cache was silently accepted");
                }
                catch (ObjectDisposedException) { }
                foreach (var name in new[] { "modelCache", "originalTextureCache" })
                {
                    var cache = Cache(name);
                    var entries = ((System.Collections.IEnumerable)cache.GetType()
                        .GetField("entries", fields).GetValue(cache)).Cast<object>().ToArray();
                    if (entries.Length == 0 || entries.Any(entry =>
                        !((Task)entry.GetType().GetField("Loading").GetValue(entry)).IsCompletedSuccessfully ||
                        (int)entry.GetType().GetField("Users").GetValue(entry) != 0))
                        throw new InvalidOperationException("Failed prewarm left pending work or leases: " + name);
                }
                if (session.IsActive || session.HasLoadedExternalModel)
                    throw new InvalidOperationException("Failed prewarm published a model");
                Debug.Log("LOVEPLUS_PREWARM_FAILURE_JOIN_OK: sibling uploads finished, leases released, no published model");
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }

        private static async Task VerifyTextureOwnershipAsync()
        {
            Texture2D Create()
            {
                var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                texture.SetPixels32(Enumerable.Repeat(new Color32(17, 38, 76, 255), 4).ToArray());
                texture.Apply(false, false);
                return texture;
            }
            var cache = new LovePlusOriginalTextureCache(32);
            var pending = new TaskCompletionSource<Texture2D>();
            using var cancellation = new CancellationTokenSource();
            var first = cache.AcquireAsync("shared", () => pending.Task, CancellationToken.None);
            var cancelled = cache.AcquireAsync("shared", () => throw new Exception("Duplicate upload"), cancellation.Token);
            cancellation.Cancel();
            var original = Create();
            pending.SetResult(original);
            using var lease = await first;
            try { using var unexpected = await cancelled; throw new Exception("Cancellation was ignored"); }
            catch (OperationCanceledException) { }
            using (var shared = await cache.AcquireAsync("shared", () => throw new Exception("Cancellation evicted shared data"), CancellationToken.None))
                if (shared.Texture != original) throw new Exception("Concurrent upload was not shared");
            using (var other = await cache.AcquireAsync("other", () => Task.FromResult(Create()), CancellationToken.None))
            {
                if (cache.RetainedBytes > 32 || cache.Count > 1 || original == null)
                    throw new Exception("Texture budget/active lease protection failed");
                cache.Clear();
                if (other.Texture == null || original == null) throw new Exception("Clear destroyed a leased texture");
            }
            cache.Dispose();
            if (original == null || original.GetPixels32().Any(value => value.r != 17 || value.b != 76))
                throw new Exception("Disposal changed active mip pixels");
            lease.Dispose();
            if (original != null) throw new Exception("Last retired texture lease leaked");
            Debug.Log("LOVEPLUS_TEXTURE_CACHE_LIFETIME_OK: concurrent upload, cancellation, budget, clear, active leases and pixel preservation");
        }
    }
}
