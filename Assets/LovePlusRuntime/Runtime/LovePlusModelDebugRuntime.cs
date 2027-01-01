using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GLTFast;
using GLTFast.Materials;
using GLTFast.Schema;
using LovePlus.Content;
using UnityEngine;
using Animation = UnityEngine.Animation;
using Material = UnityEngine.Material;
using Mesh = UnityEngine.Mesh;
using Texture = UnityEngine.Texture;

namespace LovePlus.Models
{
    public enum LovePlusModelMaterialMode
    {
        GltfLit,
        OriginalUnlit
    }

    public sealed class LovePlusLogicalMeshAssociationResult
    {
        public int RegisteredCount { get; internal set; }
        public int AssociationZeroCount { get; internal set; }
        public int UnmappedRendererCount { get; internal set; }
        public int[] RegisteredIds { get; internal set; } = Array.Empty<int>();
        public int[] AssociationZeroIds { get; internal set; } = Array.Empty<int>();
    }

    public sealed class LovePlusModelMaterialGenerator : MaterialGenerator
    {
        private static readonly int MainTexture = Shader.PropertyToID("_MainTex");
        private static readonly int MainTextureTransform = Shader.PropertyToID("_MainTex_ST");
        private static readonly int TextureRotation = Shader.PropertyToID("_TextureRotation");
        private static readonly int TextureCoordinate = Shader.PropertyToID("_TexCoord");
        private static readonly int ColorProperty = Shader.PropertyToID("_Color");
        private static readonly int CutoffProperty = Shader.PropertyToID("_Cutoff");
        private static readonly int AlphaClipProperty = Shader.PropertyToID("_AlphaClip");

        private Shader shader;

        protected override Material GenerateDefaultMaterial(bool pointsSupport = false)
        {
            var material = CreateMaterial();
            material.name = DefaultMaterialName;
            return material;
        }

        public override Material GenerateMaterial(
            MaterialBase gltfMaterial,
            IGltfReadable gltf,
            bool pointsSupport = false)
        {
            var material = CreateMaterial();
            material.name = string.IsNullOrEmpty(gltfMaterial.name)
                ? DefaultMaterialName
                : gltfMaterial.name;
            var pbr = gltfMaterial.PbrMetallicRoughness;
            material.SetColor(ColorProperty, pbr?.BaseColor ?? Color.white);
            TrySetTexture(
                pbr?.BaseColorTexture,
                material,
                gltf,
                MainTexture,
                MainTextureTransform,
                TextureRotation,
                TextureCoordinate);

            switch (gltfMaterial.GetAlphaMode())
            {
                case MaterialBase.AlphaMode.Mask:
                    material.SetFloat(AlphaClipProperty, 1f);
                    material.SetFloat(CutoffProperty, gltfMaterial.alphaCutoff);
                    material.SetFloat(SrcBlendProperty, (float)UnityEngine.Rendering.BlendMode.One);
                    material.SetFloat(DstBlendProperty, (float)UnityEngine.Rendering.BlendMode.Zero);
                    material.SetFloat(ZWriteProperty, 1f);
                    material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
                    material.SetOverrideTag(RenderTypeTag, TransparentCutoutRenderType);
                    break;
                case MaterialBase.AlphaMode.Blend:
                    material.SetFloat(AlphaClipProperty, 0f);
                    material.SetFloat(SrcBlendProperty, (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                    material.SetFloat(DstBlendProperty, (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                    material.SetFloat(ZWriteProperty, 0f);
                    material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
                    material.SetOverrideTag(RenderTypeTag, TransparentRenderType);
                    break;
                default:
                    material.SetFloat(AlphaClipProperty, 0f);
                    material.SetFloat(SrcBlendProperty, (float)UnityEngine.Rendering.BlendMode.One);
                    material.SetFloat(DstBlendProperty, (float)UnityEngine.Rendering.BlendMode.Zero);
                    material.SetFloat(ZWriteProperty, 1f);
                    material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Geometry;
                    material.SetOverrideTag(RenderTypeTag, OpaqueRenderType);
                    break;
            }
            return material;
        }

        private Material CreateMaterial()
        {
            shader = shader ?? LovePlus.Content.LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/ModelDebugLit");
            if (shader == null)
            {
                throw new InvalidDataException("Model debug lit shader is unavailable.");
            }
            return new Material(shader);
        }
    }

    public sealed class LovePlusLoadedDebugModel : IDisposable
    {
        private readonly GltfImport importer;
        private readonly IDisposable importedResources;
        private readonly Renderer[] renderers;
        private readonly Dictionary<Renderer, Material[]> pbrMaterials;
        private readonly Dictionary<Renderer, Material[]> unlitMaterials;
        private readonly Dictionary<Transform, LocalPose> bindPose;
        private readonly HashSet<string> hiddenRoles = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> hiddenRenderers = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> hiddenMaterials = new HashSet<string>(StringComparer.Ordinal);
        private readonly List<Material> ownedMaterials = new List<Material>();
        private readonly List<Texture2D> ownedTextures = new List<Texture2D>();
        private readonly List<IDisposable> textureLeases = new List<IDisposable>();
        private readonly List<UnityEngine.Object> debugObjects = new List<UnityEngine.Object>();
        private Material hiddenMaterial;
        private GameObject skeletonVisual;
        private GameObject boundsVisual;
        private bool disposed;

        private static readonly Dictionary<string, Texture2D> SharedFaceLayerCache =
            new Dictionary<string, Texture2D>(StringComparer.Ordinal);
        private readonly bool productionMode;

        public static void ClearFaceLayerCache()
        {
            foreach (var texture in SharedFaceLayerCache.Values)
            {
                if (texture != null) DestroyObject(texture);
            }
            SharedFaceLayerCache.Clear();
        }

        private LovePlusLoadedDebugModel(
            LovePlusModelDebugAsset asset,
            GltfImport importer,
            GameObject container, IDisposable importedResources,
            bool productionMode = false)
        {
            Asset = asset;
            this.importer = importer;
            this.importedResources = importedResources;
            this.productionMode = productionMode;
            Container = container;
            Animation = container.GetComponentInChildren<Animation>(true);
            renderers = container.GetComponentsInChildren<Renderer>(true)
                .Where(renderer => LovePlusModelDiagnosticsBuilder.MeshFor(renderer) != null)
                .OrderBy(RendererKey, StringComparer.Ordinal)
                .ToArray();
            pbrMaterials = renderers.ToDictionary(
                renderer => renderer,
                renderer => renderer.sharedMaterials.ToArray());
            bindPose = container.GetComponentsInChildren<Transform>(true)
                .ToDictionary(
                    transform => transform,
                    transform => new LocalPose(
                        transform.localPosition,
                        transform.localRotation,
                        transform.localScale));
            LoadFaceLayers();
            unlitMaterials = BuildUnlitMaterials();
            if (!productionMode)
            {
                BaselineDiagnostics = LovePlusModelDiagnosticsBuilder.Analyze(
                    asset.Entry.id,
                    container,
                    asset.Entry.expected);
            }
            SetMaterialMode(LovePlusModelMaterialMode.OriginalUnlit);
            var storyGirl = Asset.Entry.character == "manaka" ? 0 : Asset.Entry.character == "rinko" ? 1 : 2;
            LovePlusNativeMaterialState.Configure(Container, storyGirl);
            ApplyReferencePose(true);
            if (!productionMode)
            {
                BuildDebugVisuals();
            }
        }

        public LovePlusModelDebugAsset Asset { get; }
        public GameObject Container { get; }
        public Animation Animation { get; }
        public LovePlusModelDiagnostics BaselineDiagnostics { get; }
        public LovePlusModelMaterialMode MaterialMode { get; private set; }
        public bool UsesBodyReferencePose { get; private set; }
        public IReadOnlyList<Renderer> Renderers => renderers;
        public IReadOnlyCollection<string> HiddenRoles => hiddenRoles;
        public IReadOnlyCollection<string> HiddenRenderers => hiddenRenderers;
        public IReadOnlyCollection<string> HiddenMaterials => hiddenMaterials;

        public static async Task<LovePlusLoadedDebugModel> LoadAsync(
            LovePlusModelDebugAsset asset,
            Transform parent,
            int layer,
            CancellationToken cancellationToken,
            IDeferAgent deferAgent = null,
            LovePlusFashionTextureLibrary textureLibrary = null,
            bool activateWhenReady = true,
            byte[] preparedModelBytes = null,
            LovePlusPerformanceModelCache modelCache = null,
            LovePlusOriginalTextureCache textureCache = null,
            bool productionMode = false)
        {
            if (asset == null || !asset.IsAvailable)
            {
                throw new InvalidDataException("Verified model content is required.");
            }
            var container = new GameObject("Loaded Model - " + asset.Entry.id);
            container.SetActive(false);
            LovePlusModelSkinning.PrepareImport();
            container.layer = layer;
            container.transform.SetParent(parent, false);
            using var transientCache = modelCache == null ? new LovePlusPerformanceModelCache(0) : null;
            LovePlusPerformanceModelCache.Lease importedResources = null;
            LovePlusLoadedDebugModel loaded = null;
            try
            {
                var timing = LovePlusModelLoadTiming.Start();
                importedResources = await (modelCache ?? transientCache).AcquireAsync(
                    asset, cancellationToken, deferAgent, preparedModelBytes);
                var importer = importedResources.Importer;
                cancellationToken.ThrowIfCancellationRequested();
                container.AddComponent<LovePlusModelIdentity>().InitializeDocument(importedResources.Identity);
                LovePlusModelLoadTiming.Mark(timing, asset.Entry.id + "/identity-and-gltf-decode");
                var instantiator = new GameObjectInstantiator(
                    importer,
                    container.transform,
                    settings: new InstantiationSettings
                    {
                        Layer = layer,
                        SkinUpdateWhenOffscreen = true,
                        SceneObjectCreation = SceneObjectCreation.Always
                    });
                if (!await importer.InstantiateMainSceneAsync(instantiator, cancellationToken))
                {
                    throw new InvalidDataException("glTFast could not instantiate " + asset.Entry.id + ".");
                }
                cancellationToken.ThrowIfCancellationRequested();
                LovePlusModelLoadTiming.Mark(timing, asset.Entry.id + "/instantiate");
                LovePlusModelSkinning.Configure(container);
                loaded = new LovePlusLoadedDebugModel(asset, importer, container, importedResources, productionMode);
                LovePlusModelLoadTiming.Mark(timing, asset.Entry.id + "/materials-diagnostics");
                await LovePlusNativeMaterialState.LoadComplexTexturesAsync(container, loaded.ownedTextures, cancellationToken, textureLibrary, importer.DeferAgent, textureCache, loaded.textureLeases);
                LovePlusModelLoadTiming.Mark(timing, asset.Entry.id + "/original-textures");
                container.SetActive(activateWhenReady);
                return loaded;
            }
            catch
            {
                if (loaded != null) loaded.Dispose();
                else
                {
                    DestroyObject(container);
                    importedResources?.Dispose();
                }
                throw;
            }
        }

        public void ApplyReferencePose(bool useBodyPose)
        {
            ThrowIfDisposed();
            foreach (var pair in bindPose)
            {
                if (pair.Key == null)
                {
                    continue;
                }
                pair.Key.localPosition = pair.Value.Position;
                pair.Key.localRotation = pair.Value.Rotation;
                pair.Key.localScale = pair.Value.Scale;
            }
            DisableAnimationStates();
            if (useBodyPose && !string.IsNullOrWhiteSpace(Asset.Entry.body_pose))
            {
                SampleClip(Asset.Entry.body_pose, Asset.Entry.body_pose_time);
            }
            if (!string.IsNullOrWhiteSpace(Asset.Entry.eye_pose))
            {
                SampleClip(Asset.Entry.eye_pose, 0f);
            }
            UsesBodyReferencePose =
                useBodyPose && !string.IsNullOrWhiteSpace(Asset.Entry.body_pose);
            RebuildDebugMeshes();
        }

        internal (Vector3 Position, Quaternion Rotation, Vector3 Scale) ControllerReference(Transform bone)
        {
            var pose = bindPose[bone];
            return (pose.Position, pose.Rotation, pose.Scale);
        }

        public void SetMaterialMode(LovePlusModelMaterialMode mode)
        {
            ThrowIfDisposed();
            MaterialMode = mode;
            ApplyMaterialVisibility();
        }

        public void SetRoleVisible(string role, bool visible)
        {
            SetHidden(hiddenRoles, role, visible);
            ApplyRendererVisibility();
        }

        public void SetRendererVisible(Renderer renderer, bool visible)
        {
            SetHidden(hiddenRenderers, RendererKey(renderer), visible);
            ApplyRendererVisibility();
        }

        public void SetMaterialVisible(string materialName, bool visible)
        {
            SetHidden(hiddenMaterials, materialName, visible);
            ApplyMaterialVisibility();
        }

        public bool IsRoleVisible(string role) => !hiddenRoles.Contains(role);

        public int SetLogicalMeshVisible(int logicalMeshId, bool visible)
        {
            ThrowIfDisposed();
            var ids = Asset.Entry.logical_mesh_ids ?? Array.Empty<int>();
            var changed = 0;
            foreach (var renderer in renderers)
            {
                if (!TryResolveSourcePrimitiveIndex(renderer, out var index) ||
                    index < 0 || index >= ids.Length || ids[index] != logicalMeshId) continue;
                SetRendererVisible(renderer, visible);
                changed++;
            }
            return changed;
        }

        public bool IsRendererVisible(Renderer renderer) => !hiddenRenderers.Contains(RendererKey(renderer));
        public bool IsMaterialVisible(string materialName) => !hiddenMaterials.Contains(materialName);

        public LovePlusLogicalMeshAssociationResult RegisterLogicalMeshAssociations(
            ISet<int> claimedLogicalMeshIds)
        {
            ThrowIfDisposed();
            if (claimedLogicalMeshIds == null)
            {
                throw new ArgumentNullException(nameof(claimedLogicalMeshIds));
            }
            var logicalMeshIds = Asset.Entry.logical_mesh_ids ?? Array.Empty<int>();
            if (logicalMeshIds.Length == 0)
            {
                throw new InvalidDataException(
                    "Original logical mesh metadata is unavailable: " + Asset.Entry.id);
            }

            var renderersByPrimitive = new Dictionary<int, List<Renderer>>();
            var unmappedRendererCount = 0;
            foreach (var renderer in renderers)
            {
                if (!TryResolveSourcePrimitiveIndex(renderer, out var primitiveIndex) ||
                    primitiveIndex < 0 ||
                    primitiveIndex >= logicalMeshIds.Length)
                {
                    unmappedRendererCount++;
                    continue;
                }
                if (!renderersByPrimitive.TryGetValue(primitiveIndex, out var rows))
                {
                    rows = new List<Renderer>();
                    renderersByPrimitive.Add(primitiveIndex, rows);
                }
                rows.Add(renderer);
            }
            if (unmappedRendererCount > 0 ||
                renderersByPrimitive.Count != logicalMeshIds.Length)
            {
                throw new InvalidDataException(
                    $"Original logical mesh mapping is incomplete for {Asset.Entry.id}: " +
                    $"metadata={logicalMeshIds.Length} mapped={renderersByPrimitive.Count} " +
                    $"unmappedRenderers={unmappedRendererCount}");
            }

            var registered = new List<int>();
            var associationZero = new List<int>();
            for (var primitiveIndex = 0;
                 primitiveIndex < logicalMeshIds.Length;
                 primitiveIndex++)
            {
                var logicalMeshId = logicalMeshIds[primitiveIndex];
                if (claimedLogicalMeshIds.Add(logicalMeshId))
                {
                    registered.Add(logicalMeshId);
                    continue;
                }
                associationZero.Add(logicalMeshId);
            }
            return new LovePlusLogicalMeshAssociationResult
            {
                RegisteredCount = registered.Count,
                AssociationZeroCount = associationZero.Count,
                UnmappedRendererCount = unmappedRendererCount,
                RegisteredIds = registered.ToArray(),
                AssociationZeroIds = associationZero.ToArray()
            };
        }

        public static bool TryParseSourcePrimitiveIndex(
            string name,
            out int primitiveIndex)
        {
            primitiveIndex = -1;
            if (string.IsNullOrEmpty(name))
            {
                return false;
            }
            const string marker = "mesh_";
            var markerIndex = name.IndexOf(marker, StringComparison.Ordinal);
            if (markerIndex < 0)
            {
                return false;
            }
            var cursor = markerIndex + marker.Length;
            var start = cursor;
            while (cursor < name.Length && char.IsDigit(name[cursor]))
            {
                cursor++;
            }
            return cursor > start &&
                int.TryParse(name.Substring(start, cursor - start), out primitiveIndex);
        }

        public void ShowAll()
        {
            hiddenRoles.Clear();
            hiddenRenderers.Clear();
            hiddenMaterials.Clear();
            ApplyRendererVisibility();
            ApplyMaterialVisibility();
        }

        private bool TryResolveSourcePrimitiveIndex(
            Renderer renderer,
            out int primitiveIndex)
        {
            for (var current = renderer?.transform;
                 current != null && current != Container.transform;
                 current = current.parent)
            {
                if (TryParseSourcePrimitiveIndex(current.name, out primitiveIndex))
                {
                    return true;
                }
            }
            primitiveIndex = -1;
            return false;
        }

        public void SetSkeletonVisible(bool visible)
        {
            if (skeletonVisual != null) skeletonVisual.SetActive(visible);
        }

        public void SetBoundsVisible(bool visible)
        {
            if (boundsVisual != null) boundsVisual.SetActive(visible);
        }

        public string RendererKey(Renderer renderer) =>
            renderer != null ? PathOf(Container.transform, renderer.transform) : string.Empty;

        public string MaterialDiagnostic(string materialName)
        {
            if (BaselineDiagnostics == null)
            {
                return materialName + "\nPRODUCTION MODE";
            }
            var row = BaselineDiagnostics.material_rows.FirstOrDefault(value => value.name == materialName);
            if (row == null)
            {
                return materialName + "\nNO DIAGNOSTIC ROW";
            }
            var textures = row.textures.Length == 0
                ? "none"
                : string.Join(", ", row.textures.Select(texture =>
                    $"{texture.property}={texture.name} {texture.width}x{texture.height} {texture.format}"));
            return
                $"{row.name}\nshader={row.shader} queue={row.render_queue} " +
                $"cutoff={Value(row.cutoff)} zwrite={Value(row.zwrite)} cull={Value(row.cull)}\n" +
                $"keywords={(row.keywords.Length == 0 ? "none" : string.Join(",", row.keywords))}\n" +
                "textures=" + textures;
        }

        public string MeshDiagnostic(Renderer renderer)
        {
            var key = RendererKey(renderer);
            var row = BaselineDiagnostics.mesh_rows.FirstOrDefault(value => value.renderer_path == key);
            if (row == null)
            {
                return key + "\nNO DIAGNOSTIC ROW";
            }
            return
                $"{row.role} / {row.mesh_name}\n{row.vertices} vertices  {row.triangles} triangles  " +
                $"{row.sub_meshes} submeshes\nnormal={row.has_normals} tangent={row.has_tangents} " +
                $"uv={row.has_uv}\nbounds={Format(row.bounds_center)} size={Format(row.bounds_size)}\n" +
                "materials=" + string.Join(", ", row.materials);
        }

        public bool HasTexture(string name) => TextureMaterials(name).Any();

        public bool HasTexture(LovePlus.Scenario.LovePlusFashionTextureOverrideData change) =>
            (change.target_package == 0 || Asset.Entry.package == $"Package_{change.target_package:00000}") &&
            HasTexture(change.name);

        public int ApplyNamedTextureOverride(LovePlus.Scenario.LovePlusFashionTextureOverrideData change, byte[] png) =>
            HasTexture(change) ? ApplyNamedTextureOverride(change.name, png) : 0;

        public int ApplyNamedTextureOverride(LovePlus.Scenario.LovePlusFashionTextureOverrideData change, byte[][] levels) =>
            HasTexture(change) ? ApplyNamedTextureOverride(change.name, levels) : 0;

        private IEnumerable<(Material Material, string Property, Texture Texture)> TextureBindings(string name) =>
            pbrMaterials.Values.Concat(unlitMaterials.Values)
                .SelectMany(value => value).Where(value => value != null).Distinct()
                .SelectMany(material => material.GetTexturePropertyNames().Select(property =>
                    (Material: material, Property: property, Texture: material.GetTexture(property))))
                .Where(binding => binding.Texture != null &&
                    LovePlusFashionTextureLibrary.NormalizeName(binding.Texture.name) ==
                    LovePlusFashionTextureLibrary.NormalizeName(name));

        private IEnumerable<Material> TextureMaterials(string name) =>
            TextureBindings(name).Select(value => value.Material).Distinct();

        public int ApplyNamedTextureOverride(string name, byte[] png) => ApplyNamedTextureOverride(name, new[] { png });

        private int ApplyNamedTextureOverride(string name, byte[][] levels)
        {
            var bindings = TextureBindings(name).ToArray();
            return LovePlusOriginalTexture.Replace(bindings, name, levels, ownedTextures);
        }

        public string ApplyMainTextureOverrideFrom(
            LovePlusLoadedDebugModel source,
            string label)
        {
            if (source == null)
            {
                throw new ArgumentNullException(nameof(source));
            }
            var sourceTexture = source.pbrMaterials.Values
                .SelectMany(value => value)
                .Where(value => value != null)
                .Select(FindTexture)
                .OfType<Texture2D>()
                .FirstOrDefault(value => value != Texture2D.whiteTexture);
            if (sourceTexture == null)
            {
                throw new InvalidDataException(
                    $"Texture override source has no base texture: {source.Asset.Entry.id}");
            }
            var previous = RenderTexture.active;
            var temporary = RenderTexture.GetTemporary(
                sourceTexture.width,
                sourceTexture.height,
                0,
                RenderTextureFormat.ARGB32,
                RenderTextureReadWrite.Default);
            Texture2D texture;
            try
            {
                Graphics.Blit(sourceTexture, temporary);
                RenderTexture.active = temporary;
                texture = new Texture2D(
                    sourceTexture.width,
                    sourceTexture.height,
                    TextureFormat.RGBA32,
                    false,
                    false);
                texture.ReadPixels(
                    new Rect(
                        0f,
                        0f,
                        sourceTexture.width,
                        sourceTexture.height),
                    0,
                    0,
                    false);
                texture.Apply(false, false);
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(temporary);
            }
            texture.name = string.IsNullOrWhiteSpace(label)
                ? sourceTexture.name + " [override]"
                : label;
            ownedTextures.Add(texture);
            foreach (var material in pbrMaterials.Values
                         .Concat(unlitMaterials.Values)
                         .SelectMany(value => value)
                         .Where(value => value != null)
                         .Distinct())
            {
                foreach (var property in new[]
                         {
                             "_BaseColorTexture",
                             "baseColorTexture",
                             "_BaseMap",
                             "_MainTex"
                         })
                {
                    if (material.HasProperty(property))
                    {
                        material.SetTexture(property, texture);
                    }
                }
            }
            ApplyMaterialVisibility();
            return texture.name;
        }

        public void Dispose()
        {
            if (disposed)
            {
                return;
            }
            disposed = true;
            if (Container != null)
            {
                // An attached item's host can already have destroyed this
                // Unity object while retiring the previous composite. C# ?.
                // does not respect Unity's destroyed-object null semantics.
                // Still release the item's importer/material leases below.
                Container.GetComponent<LovePlusNativeFaceColorController>()?.Release();
                Container.SetActive(false);
                DestroyObject(Container);
            }
            foreach (var value in ownedMaterials) DestroyObject(value);
            foreach (var value in ownedTextures) DestroyObject(value);
            foreach (var value in debugObjects) DestroyObject(value);
            foreach (var lease in textureLeases) lease.Dispose();
            importedResources.Dispose();
        }

        private void LoadFaceLayers()
        {
            EyeWetTexture = LoadOptionalTexture(Asset.EyeWetFile, Asset.Entry.id + " eye wet");
            EyeLightTexture = LoadOptionalTexture(Asset.EyeLightFile, Asset.Entry.id + " eye light");
            FaceOverlayTexture = LoadOptionalTexture(
                Asset.FaceOverlayFile, Asset.Entry.id + " face overlay");
        }

        private Texture2D EyeWetTexture { get; set; }
        private Texture2D EyeLightTexture { get; set; }
        private Texture2D FaceOverlayTexture { get; set; }

        private Texture2D LoadOptionalTexture(
            LovePlusContentFileResult file,
            string name) =>
            file == null ? null : LoadTexture(file.FullPath, Path.GetFileNameWithoutExtension(file.FullPath));

        private Texture2D LoadTexture(string path, string name)
        {
            if (SharedFaceLayerCache.TryGetValue(path, out var cached) && cached != null)
            {
                return cached;
            }
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false, false)
            {
                name = name,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Repeat
            };
            if (!texture.LoadImage(File.ReadAllBytes(path), false))
            {
                DestroyObject(texture);
                throw new InvalidDataException("Could not decode face layer: " + path);
            }
            SharedFaceLayerCache[path] = texture;
            return texture;
        }

        private Dictionary<Renderer, Material[]> BuildUnlitMaterials()
        {
            var baseShader = LovePlus.Content.LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/CharacterUnlit");
            var eyeShader = LovePlus.Content.LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/CharacterUnlitEye");
            var overlayShader = LovePlus.Content.LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/CharacterUnlitFaceOverlay");
            var hairShader = LovePlus.Content.LovePlusResources.Load<Shader>(
                "LovePlusDemo/Shaders/CharacterUnlitHair");
            if (baseShader == null || eyeShader == null ||
                overlayShader == null || hairShader == null)
            {
                throw new InvalidDataException("LovePlus character debug shaders are unavailable.");
            }
            var converted = new Dictionary<int, Material>();
            Material Convert(Material source)
            {
                if (source == null)
                {
                    return null;
                }
                if (converted.TryGetValue(source.GetInstanceID(), out var existing))
                {
                    return existing;
                }
                var texture = FindTexture(source);
                var isEye = texture != null &&
                    texture.name.EndsWith("_eye", StringComparison.Ordinal) &&
                    EyeWetTexture != null && EyeLightTexture != null;
                var isOverlay = ShouldUseFaceOverlayShader(
                    Asset.Entry.id,
                    source.name,
                    texture,
                    FaceOverlayTexture,
                    out var requireOverlayArchive);
                var isHair = texture != null &&
                    LovePlusOriginalMaterialConfiguration.IsOriginalHairBaseTextureName(
                        texture.name);
                Material material;
                if (isEye)
                {
                    material = new Material(eyeShader)
                    {
                        name = source.name + " [original eye]",
                        mainTexture = texture,
                        color = Color.white
                    };
                    material.SetTexture("_EyeWetTex", EyeWetTexture);
                    material.SetTexture("_EyeLightTex", EyeLightTexture);
                }
                else if (isOverlay)
                {
                    material = new Material(overlayShader)
                    {
                        name = source.name + " [original face overlay]",
                        color = Color.white
                    };
                    LovePlusOriginalMaterialConfiguration.ConfigureOriginalFaceOverlayMaterial(
                        material,
                        texture,
                        FaceOverlayTexture,
                        LovePlusOriginalMaterialConfiguration.OriginalCharacterPrefix(
                            Asset.Entry.character),
                        requireOverlayArchive);
                }
                else if (isHair)
                {
                    material = new Material(hairShader)
                    {
                        name = source.name + " [original hair]"
                    };
                    LovePlusOriginalMaterialConfiguration.ConfigureOriginalHairMaterial(
                        material,
                        texture,
                        requireOriginalTextureArchive: true);
                }
                else
                {
                    material = new Material(baseShader)
                    {
                        name = source.name + " [original unlit]"
                    };
                    LovePlusOriginalMaterialConfiguration.ConfigureOriginalBaseMaterial(
                        material,
                        source.name,
                        texture);
                }
                converted.Add(source.GetInstanceID(), material);
                ownedMaterials.Add(material);
                return material;
            }
            return pbrMaterials.ToDictionary(
                pair => pair.Key,
                pair => pair.Value.Select(Convert).ToArray());
        }

        private void ApplyRendererVisibility()
        {
            foreach (var renderer in renderers)
            {
                renderer.enabled =
                    !hiddenRoles.Contains(LovePlusModelDiagnosticsBuilder.RoleFor(renderer.transform)) &&
                    !hiddenRenderers.Contains(RendererKey(renderer));
            }
        }

        private void ApplyMaterialVisibility()
        {
            var source = MaterialMode == LovePlusModelMaterialMode.GltfLit
                ? pbrMaterials
                : unlitMaterials;
            foreach (var renderer in renderers)
            {
                var original = pbrMaterials[renderer];
                var selected = source[renderer];
                var values = new Material[selected.Length];
                for (var index = 0; index < values.Length; index++)
                {
                    values[index] = index < original.Length && original[index] != null &&
                        hiddenMaterials.Contains(original[index].name)
                        ? HiddenMaterial
                        : selected[index];
                }
                renderer.sharedMaterials = values;
            }
        }

        private Material HiddenMaterial
        {
            get
            {
                if (hiddenMaterial != null)
                {
                    return hiddenMaterial;
                }
                var shader = LovePlus.Content.LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/HiddenGeometry");
                if (shader == null)
                {
                    throw new InvalidDataException("Hidden geometry shader is unavailable.");
                }
                hiddenMaterial = new Material(shader) { name = "M6 hidden material slot" };
                ownedMaterials.Add(hiddenMaterial);
                return hiddenMaterial;
            }
        }

        private void SampleClip(string name, float time)
        {
            if (Animation == null || string.IsNullOrEmpty(name))
            {
                throw new InvalidDataException("Model animation component is unavailable.");
            }
            var state = Animation[name];
            if (state == null)
            {
                throw new InvalidDataException("Required model pose is missing: " + name);
            }
            state.enabled = true;
            state.weight = 1f;
            state.time = Mathf.Clamp(time, 0f, Mathf.Max(0f, state.length));
            Animation.Sample();
            state.enabled = false;
        }

        private void DisableAnimationStates()
        {
            if (Animation == null)
            {
                return;
            }
            foreach (AnimationState state in Animation)
            {
                state.enabled = false;
                state.weight = 0f;
            }
        }

        private void BuildDebugVisuals()
        {
            var shader = LovePlus.Content.LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/ModelDebugLine");
            if (shader == null)
            {
                return;
            }
            var layer = Container.layer;
            var bones = renderers.OfType<SkinnedMeshRenderer>()
                .Select(renderer => renderer.bones)
                .OrderByDescending(value => value?.Length ?? 0)
                .FirstOrDefault() ?? Array.Empty<Transform>();
            var boneSet = new HashSet<Transform>(bones.Where(value => value != null));
            var skeletonVertices = new List<Vector3>();
            foreach (var bone in bones)
            {
                if (bone == null || bone.parent == null || !boneSet.Contains(bone.parent))
                {
                    continue;
                }
                skeletonVertices.Add(Container.transform.InverseTransformPoint(bone.parent.position));
                skeletonVertices.Add(Container.transform.InverseTransformPoint(bone.position));
            }
            skeletonVisual = CreateLineObject(
                "Skeleton Lines",
                skeletonVertices,
                new Color(0.16f, 0.9f, 0.58f, 0.82f),
                shader,
                layer);
            boundsVisual = CreateLineObject(
                "Bounds Lines",
                BoundsVertices(CombinedBounds(renderers)),
                new Color(1f, 0.68f, 0.1f, 0.92f),
                shader,
                layer);
            skeletonVisual.SetActive(false);
            boundsVisual.SetActive(false);
        }

        private GameObject CreateLineObject(
            string name,
            IReadOnlyList<Vector3> vertices,
            Color color,
            Shader shader,
            int layer)
        {
            var target = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            target.layer = layer;
            target.transform.SetParent(Container.transform, false);
            var mesh = new Mesh { name = name + " Mesh" };
            mesh.SetVertices(vertices.ToList());
            mesh.SetIndices(Enumerable.Range(0, vertices.Count).ToArray(), MeshTopology.Lines, 0);
            mesh.RecalculateBounds();
            target.GetComponent<MeshFilter>().sharedMesh = mesh;
            var material = new Material(shader) { name = name + " Material", color = color };
            target.GetComponent<MeshRenderer>().sharedMaterial = material;
            debugObjects.Add(mesh);
            ownedMaterials.Add(material);
            return target;
        }

        private void RebuildDebugMeshes()
        {
            if (skeletonVisual == null || boundsVisual == null)
            {
                return;
            }
            var bones = renderers.OfType<SkinnedMeshRenderer>()
                .Select(renderer => renderer.bones)
                .OrderByDescending(value => value?.Length ?? 0)
                .FirstOrDefault() ?? Array.Empty<Transform>();
            var boneSet = new HashSet<Transform>(bones.Where(value => value != null));
            var vertices = new List<Vector3>();
            foreach (var bone in bones)
            {
                if (bone == null || bone.parent == null || !boneSet.Contains(bone.parent)) continue;
                vertices.Add(Container.transform.InverseTransformPoint(bone.parent.position));
                vertices.Add(Container.transform.InverseTransformPoint(bone.position));
            }
            ReplaceLineVertices(skeletonVisual, vertices);
            ReplaceLineVertices(boundsVisual, BoundsVertices(CombinedBounds(renderers)));
        }

        private void ReplaceLineVertices(GameObject target, IReadOnlyList<Vector3> vertices)
        {
            var mesh = target.GetComponent<MeshFilter>().sharedMesh;
            mesh.Clear();
            mesh.SetVertices(vertices.ToList());
            mesh.SetIndices(Enumerable.Range(0, vertices.Count).ToArray(), MeshTopology.Lines, 0);
            mesh.RecalculateBounds();
        }

        private List<Vector3> BoundsVertices(Bounds worldBounds)
        {
            var min = worldBounds.min;
            var max = worldBounds.max;
            var corners = new[]
            {
                new Vector3(min.x, min.y, min.z), new Vector3(max.x, min.y, min.z),
                new Vector3(max.x, max.y, min.z), new Vector3(min.x, max.y, min.z),
                new Vector3(min.x, min.y, max.z), new Vector3(max.x, min.y, max.z),
                new Vector3(max.x, max.y, max.z), new Vector3(min.x, max.y, max.z)
            };
            var edges = new[] { 0,1, 1,2, 2,3, 3,0, 4,5, 5,6, 6,7, 7,4, 0,4, 1,5, 2,6, 3,7 };
            return edges.Select(index => Container.transform.InverseTransformPoint(corners[index])).ToList();
        }

        private static Bounds CombinedBounds(IReadOnlyList<Renderer> values)
        {
            if (values.Count == 0) return new Bounds(Vector3.zero, Vector3.zero);
            var bounds = values[0].bounds;
            for (var index = 1; index < values.Count; index++) bounds.Encapsulate(values[index].bounds);
            return bounds;
        }

        public static bool ShouldUseFaceOverlayShader(
            string modelId,
            string materialName,
            Texture texture,
            Texture faceOverlayTexture,
            out bool requireOverlayArchive)
        {
            var isOverlayTexture = texture != null &&
                LovePlusOriginalMaterialConfiguration.IsOriginalFaceOverlayTextureName(texture.name);
            var isFaceSlot3 = !string.IsNullOrEmpty(materialName) &&
                materialName.StartsWith("face::material_3", StringComparison.Ordinal);
            if (faceOverlayTexture != null)
            {
                requireOverlayArchive = false;
                return isFaceSlot3 || isOverlayTexture;
            }
            requireOverlayArchive = isOverlayTexture &&
                LovePlusNativeMaterialState.AllSlotsUseComplexTextures(
                    modelId, new[] { 3 });
            return requireOverlayArchive;
        }

        private static Texture FindTexture(Material material)
        {
            foreach (var name in new[] { "_BaseColorTexture", "baseColorTexture", "_BaseMap", "_MainTex" })
            {
                if (material.HasProperty(name) && material.GetTexture(name) != null)
                {
                    return material.GetTexture(name);
                }
            }
            return Texture2D.whiteTexture;
        }

        private static void SetHidden(HashSet<string> values, string key, bool visible)
        {
            if (string.IsNullOrEmpty(key)) return;
            if (visible) values.Remove(key); else values.Add(key);
        }

        private static string PathOf(Transform root, Transform value)
        {
            var names = new Stack<string>();
            for (var current = value; current != null && current != root; current = current.parent)
            {
                names.Push(current.name);
            }
            return string.Join("/", names);
        }

        private static string Value(float? value) => value.HasValue ? value.Value.ToString("0.###") : "n/a";
        private static string Format(float[] values) => string.Join(",", values.Select(value => value.ToString("0.###")));

        private static void DestroyObject(UnityEngine.Object value)
        {
            if (value == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(value);
            else UnityEngine.Object.DestroyImmediate(value);
        }

        private void ThrowIfDisposed()
        {
            if (disposed) throw new ObjectDisposedException(nameof(LovePlusLoadedDebugModel));
        }

        private readonly struct LocalPose
        {
            public LocalPose(Vector3 position, Quaternion rotation, Vector3 scale)
            {
                Position = position;
                Rotation = rotation;
                Scale = scale;
            }

            public Vector3 Position { get; }
            public Quaternion Rotation { get; }
            public Vector3 Scale { get; }
        }
    }
}
