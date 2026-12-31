using System;
using System.IO;
using System.Linq;
using System.Threading;
using LovePlus.Content;
using LovePlus.Models;
using LovePlus.Scenario;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusModelReuseSmokeTest
    {
        private static JToken nativePrograms;
        public static async void RunFromCommandLine()
        {
            var root = new GameObject("Model reuse smoke");
            using var cache = new LovePlusPerformanceModelCache();
            var deferAgent = new GLTFast.UninterruptedDeferAgent();
            GLTFast.GltfImport.SetDefaultDeferAgent(deferAgent);
            var mountedRom = false;
            try
            {
                var contentRoot = LovePlusExternalContentRoot.DefaultPath;
                if (!LovePlusResources.HasRomStore && File.Exists(Path.Combine(contentRoot, "rom/rom-index.json")))
                {
                    var mount = LovePlusResources.Mount(contentRoot);
                    while (mount.MoveNext())
                    {
                        if (mount.Current is AsyncOperation op)
                            while (!op.isDone) await System.Threading.Tasks.Task.Yield();
                        else
                            await System.Threading.Tasks.Task.Yield();
                    }
                    mountedRom = true;
                }
                LovePlusPerformanceLibrary.PreloadBuiltInCatalogs();
                var scanRoot = !string.IsNullOrEmpty(LovePlusResources.RomRoot)
                    ? LovePlusResources.RomRoot
                    : contentRoot;
                var scan = LovePlusExternalContentScanner.ScanPackagesFast(scanRoot,
                    new[] { LovePlusPerformanceLibrary.PackageId, LovePlusModelDebugLibrary.PackageId });
                if (!LovePlusPerformanceLibrary.TryCreate(scan, out var library, out var error))
                    throw new InvalidDataException(error);
                foreach (var character in library.Characters)
                {
                    var asset = library.CreateAsset(character.id);
                    Mesh mesh;
                    using (var first = await LovePlusLoadedPerformanceModel.LoadAsync(asset, library.Presentation,
                        root.transform, 0, false, CancellationToken.None, deferAgent, activateWhenReady: false, modelCache: cache))
                    {
                        mesh = first.Container.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                            .First(value => value.sharedMesh != null).sharedMesh;
                        first.Presentation.transform.localPosition = Vector3.one;
                        var materials = first.Container.GetComponentsInChildren<Renderer>(true)
                            .SelectMany(value => value.sharedMaterials).Where(value => value != null).Distinct().ToArray();
                        var skinDefaults = materials.Where(value => value.HasProperty("_NativeConstant0"))
                            .ToDictionary(value => value.name, value => value.GetColor("_NativeConstant0"));
                        LovePlusDemoBootstrap.ApplyFashionMaterialState(first.Container, new uint[] { 150, 10, 20 }, 1, 3);
                        first.SetRoleVisible("body", false);
                        using (var concurrent = await LovePlusLoadedPerformanceModel.LoadAsync(asset, library.Presentation,
                            root.transform, 0, false, CancellationToken.None, deferAgent, activateWhenReady: false, modelCache: cache))
                        {
                            var otherMaterials = concurrent.Container.GetComponentsInChildren<Renderer>(true)
                                .SelectMany(value => value.sharedMaterials).Where(value => value != null).Distinct().ToArray();
                            if (otherMaterials.Intersect(materials).Any() || concurrent.HiddenRoles.Contains("body"))
                                throw new InvalidOperationException(character.id + ": cached instances share mutable materials or clothing visibility.");
                            foreach (var material in otherMaterials.Where(value => value.HasProperty("_NativeConstant0")))
                                if (material.GetColor("_NativeConstant0") != skinDefaults[material.name])
                                    throw new InvalidOperationException(character.id + ": cached source inherited the previous skin state.");
                            LovePlusDemoBootstrap.ApplyFashionMaterialState(concurrent.Container, new uint[] { 10, 110, 30 }, 0, 0);
                            var expected = LovePlusNativeMaterialState.Constant0(character.story_girl_axis, 1, 3);
                            if (materials.Where(value => value.HasProperty("_NativeConstant0") && value.GetTag("LovePlusConstant0Usage", false) != "0")
                                .Any(value => value.GetColor("_NativeConstant0") != expected))
                                throw new InvalidOperationException(character.id + ": the second instance changed the first instance's skin state.");
                        }
                    }
                    var unused = Resources.UnloadUnusedAssets();
                    while (!unused.isDone) await System.Threading.Tasks.Task.Yield();
                    if (mesh == null)
                        throw new InvalidOperationException("Unused-assets collection destroyed a decoded model still owned by the cache.");
                    using (var second = await LovePlusLoadedPerformanceModel.LoadAsync(asset, library.Presentation,
                        root.transform, 0, false, CancellationToken.None, deferAgent, activateWhenReady: false, modelCache: cache))
                    {
                        var reused = second.Container.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                            .First(value => value.sharedMesh != null).sharedMesh;
                        if (!ReferenceEquals(mesh, reused) || reused == null)
                            throw new InvalidOperationException(character.id + ": a scene transition decoded the same model again.");
                        if (second.Container.activeInHierarchy || second.Container.transform.localPosition != Vector3.zero)
                            throw new InvalidOperationException("A reused model inherited presentation state or became visible early.");
                    }
                }
                var modelPath = library.CreateAsset(library.Characters[0].id).ModelFile.FullPath;
                using (var session = new LovePlusExternalModelCommandSession(root.transform,
                    root.AddComponent<LovePlusCharacterAvatarController>(),
                    preparedPerformance: library,
                    preparedStartupScan: scan))
                {
                    await session.PrepareResourcesAsync();
                    await session.ActivateAsync(2);
                    await session.ApplyAppearanceStateAsync(new LovePlusFashionAppearanceState(
                        0, null, new uint[] { 120, 40, 20 }, 1, 2));
                    if (!session.CurrentVariantId.StartsWith("manaka", StringComparison.Ordinal))
                        throw new InvalidOperationException("A partial appearance request applied Manaka's state to the loaded Nene model.");
                    await session.ApplyAppearanceStateAsync(new LovePlusFashionAppearanceState(
                        1, null, new uint[] { 32, 24, 20 }, 0, 0));
                    if (!session.CurrentVariantId.StartsWith("rinko", StringComparison.Ordinal))
                        throw new InvalidOperationException("A cached partial appearance request retained another heroine's assembly.");
                    var fashion = root.AddComponent<LovePlusFashionPresentationController>();
                    fashion.Initialize(library.Fashion);
                    var registry = LovePlusNativeCommands.CreateDefault(null, fashion: fashion);
                    var saved = new ScenarioGameState();
                    var runtime = new ScenarioRuntime(saved, registry);
                    LovePlusFashionAppearanceState requested = null;
                    fashion.AppearanceChanged += value => requested = value;
                    for (var round = 0; round < 2; round++)
                    {
                        foreach (uint girl in new uint[] { 0, 2, 1 })
                        {
                            library.Fashion.TryGetFashionHairDefault(girl, out var defaults);
                            saved.WriteSavedAppearance(girl, new LovePlusSavedAppearance
                            {
                                hair_field02 = (sbyte)defaults.hair_lookup_field_02,
                                hair_field04 = (sbyte)defaults.hair_lookup_field_04
                            });
                            foreach (var arguments in new[] { new uint[] { 6, girl }, new uint[] { girl } })
                            {
                                requested = null;
                                LovePlusSavedHairSmokeTest.Execute(registry, runtime, arguments);
                                if (requested?.HairResolution == null)
                                    throw new InvalidOperationException("Native hair command did not publish a resolved appearance");
                                await session.ApplyAppearanceStateAsync(requested);
                                AssertNativeHairTextures(root);
                                library.Fashion.TryGetVisibleHairAssembly(girl, out var face);
                                var expected = requested.HairResolution.Resource.model_components.Concat(face.model_components)
                                    .Select(path => Path.GetFileName(Path.GetDirectoryName(path)) + "/" + Path.GetFileNameWithoutExtension(path))
                                    .Distinct().OrderBy(value => value).ToArray();
                                if (!session.ActiveFashionComponentIds.OrderBy(value => value).SequenceEqual(expected))
                                    throw new InvalidOperationException($"Saved hair assembly leaked across a cached transition: girl={girl}, round={round}, " +
                                        $"expected={string.Join(",", expected)}, actual={string.Join(",", session.ActiveFashionComponentIds)}");
                                if (arguments.Length == 1 && requested.HairResolution.Selector != defaults.hair_selector)
                                    throw new InvalidOperationException("Returning from temporary hair did not restore the saved selector");
                            }
                        }
                    }
                    LovePlusCommittedFashionState committed = null;
                    fashion.FashionCommitted += value => committed = value;
                    fashion.SetCoordinateEnvironment(new LovePlusFashionCoordinateEnvironment
                    {
                        CurrentDate = () => new LovePlusOriginalCalendarDate(2026, 7, 15, "model-coordinate-regression"),
                        CurrentState = () => saved,
                        CurrentLoverGirl = () => -1,
                        CurrentCharacterType = LovePlusFriendModeNativeRules.NaturalCharacterType,
                        CurrentBackground = () => 175,
                        CurrentHour = () => 12
                    });
                    for (var round = 0; round < 2; round++)
                    foreach (uint girl in new uint[] { 2, 0, 1 })
                    {
                        var previousHair = Array.Empty<string>();
                        foreach (uint context in new uint[] { 0, 1, 24, 1 })
                        {
                            committed = null;
                            fashion.Coordinate(context, girl);
                            fashion.Commit(girl);
                            if (committed?.HairResolution == null)
                                throw new InvalidOperationException("Coordinate did not publish native clothing and hair together");
                            await session.ApplyFashionStateAsync(committed);
                            AssertNativeHairTextures(root);
                            library.Fashion.TryGetVisibleHairAssembly(girl, out var face);
                            var expectedHair = committed.HairResolution.Resource.model_components.Concat(face.model_components)
                                .Select(path => Path.GetFileName(Path.GetDirectoryName(path)) + "/" + Path.GetFileNameWithoutExtension(path))
                                .Distinct().ToArray();
                            if (expectedHair.Except(session.ActiveFashionComponentIds).Any() ||
                                previousHair.Except(expectedHair).Intersect(session.ActiveFashionComponentIds).Any())
                                throw new InvalidOperationException("Special-location to school transition retained the preceding hair assembly");
                            if (context == 1)
                            {
                                library.Fashion.TryGetFashionHairDefault(girl, out var defaults);
                                if (committed.HairResolution.Selector != defaults.hair_selector)
                                    throw new InvalidOperationException("School coordinate did not restore native Friend hair");
                            }
                            previousHair = expectedHair;
                        }
                    }
                }
                var pendingFirst = cache.AcquireAsync(modelPath, CancellationToken.None, deferAgent);
                var pendingSecond = cache.AcquireAsync(modelPath, CancellationToken.None, deferAgent);
                using (var first = await pendingFirst)
                using (var second = await pendingSecond)
                {
                    if (!ReferenceEquals(first.Importer, second.Importer))
                        throw new InvalidOperationException("Concurrent consumers decoded the same model twice.");
                    cache.Clear();
                    if (first.Importer.GetAnimationClips().Any(clip => clip == null))
                        throw new InvalidOperationException("Eviction destroyed a leased model's animation resources.");
                }
                var temporary = Path.Combine(Path.GetTempPath(), "loveplus-cache-" + Guid.NewGuid() + ".glb");
                try
                {
                    File.Copy(modelPath, temporary);
                    using var first = await cache.AcquireAsync(temporary, CancellationToken.None, deferAgent);
                    File.SetLastWriteTimeUtc(temporary, File.GetLastWriteTimeUtc(temporary).AddSeconds(2));
                    using var changed = await cache.AcquireAsync(temporary, CancellationToken.None, deferAgent);
                    if (ReferenceEquals(first.Importer, changed.Importer))
                        throw new InvalidOperationException("Editing a model did not invalidate its decoded cache.");
                }
                finally { File.Delete(temporary); }
                if (!LovePlusAnimationPackLibrary.TryCreate(scan, out var animations, out error))
                    throw new InvalidDataException(error);
                var entry = animations.Entries.First(value => value.status == "valid" && value.format == "MOT" && value.duration_frames > 1);
                await animations.PrepareAsync(new[] { entry });
                using (var first = animations.CreatePlayer(entry))
                using (var second = animations.CreatePlayer(entry))
                {
                    var data = typeof(LovePlusAnimationRuntimePlayer).GetField("mot",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                    if (!ReferenceEquals(data.GetValue(first), data.GetValue(second)))
                        throw new InvalidOperationException("Prepared motion curves were parsed again.");
                    first.SeekNormalized(.5f);
                    if (second.CurrentFrame != 0 || first.CurrentFrame == 0)
                        throw new InvalidOperationException("Motion instances shared playback state.");
                    animations.ClearPreparedContent();
                    first.SeekNormalized(.75f);
                }
                Debug.Log("LOVEPLUS_MODEL_REUSE_OK: three characters, twelve native temporary/saved hair assemblies, twenty-four location/special-costume/school assemblies with native TEXU bindings, unused-asset collection, fresh state, leases, invalidation and independent cached motions");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
            finally
            {
                if (mountedRom) LovePlusResources.UnmountForTests();
                GLTFast.GltfImport.UnsetDefaultDeferAgent(deferAgent);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static void AssertNativeHairTextures(GameObject root)
        {
            nativePrograms ??= JObject.Parse(LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/NativeMaterialState").text)["complex_programs"];
            var hairMaterials = root.GetComponentsInChildren<Renderer>(true)
                .SelectMany(renderer => renderer.sharedMaterials)
                .Where(material => material != null && material.shader.name == "LovePlus/Character Unlit Hair")
                .Distinct().ToArray();
            if (hairMaterials.Length == 0)
                throw new InvalidOperationException("Hair regression did not inspect a native hair material");
            foreach (var material in hairMaterials)
            {
                var model = material.GetTag("LovePlusComplexModel", false, "");
                var slot = material.GetTag("LovePlusComplexSlot", false, "");
                var program = nativePrograms[model]?[slot];
                var textures = program?["textures"] as JArray;
                if (textures == null || material.GetInt("_NativeTevCount") != ((JArray)program["stages"]).Count ||
                    material.GetInt("_NativeSamplerCount") != textures.Count)
                    throw new InvalidOperationException("Hair material did not select its original SMAT/TEXU program: " + material.name);
                for (var unit = 0; unit < textures.Count; unit++)
                {
                    var texture = material.GetTexture("_NativeTex" + unit);
                    if (texture == null || texture.name != (string)textures[unit]["name"])
                        throw new InvalidOperationException($"Native hair texture missing or stale: {model}/{slot}, unit {unit}");
                    if (unit == 0 && !ReferenceEquals(texture, material.mainTexture))
                        throw new InvalidOperationException("Native hair base texture and TEXU unit zero diverged");
                }
            }
        }
    }
}
