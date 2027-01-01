using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GLTFast;
using LovePlus.Demo;
using LovePlus.Scenario;
using Newtonsoft.Json.Linq;
using UnityEngine;
using Material = UnityEngine.Material;
using Texture = UnityEngine.Texture;

namespace LovePlus.Models
{
    public sealed class LovePlusLoadedPerformanceModel : IDisposable
    {
        private sealed class ReferencePose
        {
            public Transform Transform;
            public Vector3 Position;
            public Quaternion Rotation;
            public Vector3 Scale;
        }

        private readonly IDisposable importedResources;
        private readonly List<GltfImport> auxiliaryImporters = new List<GltfImport>();
        private readonly List<Material> ownedMaterials = new List<Material>();
        private readonly List<Texture2D> ownedTextures = new List<Texture2D>();
        private readonly List<IDisposable> textureLeases = new List<IDisposable>();
        private readonly HashSet<string> clipNames;
        private readonly Renderer[] renderers;
        private readonly ReferencePose[] referencePoses;
        private readonly Dictionary<Transform, Matrix4x4> controllerBindposes = new Dictionary<Transform, Matrix4x4>();
        private readonly HashSet<string> hiddenRoles =
            new HashSet<string>(StringComparer.Ordinal);
        private LovePlusAnimationPackLibrary facialMotionLibrary;
        private readonly Dictionary<string, LovePlusAnimationRuntimePlayer> facialMotionPlayers =
            new Dictionary<string, LovePlusAnimationRuntimePlayer>(StringComparer.Ordinal);
        private bool disposed;

        private LovePlusLoadedPerformanceModel(
            LovePlusPerformanceModelAsset asset,
            IDisposable importedResources,
            GameObject container,
            AnimationClip[] clips,
            LovePlusPresentationDocument presentation)
        {
            var timing = LovePlusModelLoadTiming.Start();
            Asset = asset;
            LovePlusModelSkinning.Configure(container);
            this.importedResources = importedResources;
            Container = container;
            AnimationClips = clips ?? Array.Empty<AnimationClip>();
            // Original actor model translation/rotation is independent of its bone pose.
            // Restoring a MOT reference pose must not reset 5b8798 model yaw or layout.
            referencePoses = Container.GetComponentsInChildren<Transform>(true)
                .Where(value => value != Container.transform)
                .Select(value => new ReferencePose
                {
                    Transform = value,
                    Position = value.localPosition,
                    Rotation = value.localRotation,
                    Scale = value.localScale
                })
                .ToArray();
            // 0x10bd30 BONI reads both the posed matrix and inverse reference
            // from the mapped controller slot (+18). A donor's BONE reference
            // is not the reference of the controller that animates it.
            foreach (var renderer in Container.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var bones = LovePlusControllerSkinMesh.CaptureSource(renderer).SourceBones;
                var bindposes = renderer.sharedMesh.bindposes;
                if (bones.Length != bindposes.Length)
                    throw new InvalidDataException("Controller skin has an invalid reference palette.");
                var toOwner = renderer.transform.worldToLocalMatrix * Container.transform.localToWorldMatrix;
                for (var i = 0; i < bones.Length; i++)
                    if (bones[i] != null && !controllerBindposes.ContainsKey(bones[i]))
                        controllerBindposes.Add(bones[i], bindposes[i] * toOwner);
            }
            clipNames = new HashSet<string>(
                AnimationClips.Where(value => value != null).Select(value => value.name),
                StringComparer.Ordinal);
            LovePlusModelLoadTiming.Mark(timing, asset.Variant.id + "/presentation-reference-pose");
            LoadFaceLayers();
            LovePlusModelLoadTiming.Mark(timing, asset.Variant.id + "/presentation-face-layers");
            ApplyOriginalUnlitMaterials(Container, true);
            LovePlusModelLoadTiming.Mark(timing, asset.Variant.id + "/presentation-material-conversion");
            LovePlusNativeMaterialState.Configure(Container, asset.Character.story_girl_axis);
            LovePlusModelLoadTiming.Mark(timing, asset.Variant.id + "/presentation-native-materials");
            renderers = Container.GetComponentsInChildren<Renderer>(true);
            var animation = Container.GetComponentInChildren<Animation>(true);
            if (animation == null)
            {
                throw new InvalidDataException("M7 glTF did not instantiate a legacy Animation component.");
            }
            Presentation = Container.AddComponent<LovePlusCharacterPresentationController>();
            Presentation.MotionCharacterAxis = asset.Character.character_axis;
            Presentation.MotionModelVariantAxis = 0;
            var gaze = LovePlusNativeGazeController.Bind(Container, null);
            LovePlusModelLoadTiming.Mark(timing, asset.Variant.id + "/presentation-gaze-bind");
            Presentation.Initialize(animation, AnimationClips);
            LovePlusModelLoadTiming.Mark(timing, asset.Variant.id + "/presentation-animation-bind");
            Presentation.SetDatabase(presentation);
            gaze.UseState(Presentation.GazeState);
            LovePlusModelLoadTiming.Mark(timing, asset.Variant.id + "/presentation-default-face");
        }

        public LovePlusPerformanceModelAsset Asset { get; }
        public GameObject Container { get; }
        public AnimationClip[] AnimationClips { get; }
        public LovePlusCharacterPresentationController Presentation { get; }
        public LovePlusModelDiagnostics Diagnostics { get; private set; }
        public bool AccessoryAttached { get; private set; }
        public string AccessoryHost { get; private set; }
        public IReadOnlyCollection<string> ClipNames => clipNames;
        public IReadOnlyCollection<string> HiddenRoles => hiddenRoles;
        public IReadOnlyDictionary<int, Transform> ActiveControllerBones { get; private set; }
        public string ActiveControllerSourceId { get; private set; }

        public static async Task<LovePlusLoadedPerformanceModel> LoadAsync(
            LovePlusPerformanceModelAsset asset,
            LovePlusPresentationDocument presentation,
            Transform parent,
            int layer,
            bool attachAccessory,
            CancellationToken cancellationToken,
            IDeferAgent deferAgent = null,
            LovePlusFashionTextureLibrary textureLibrary = null,
            bool activateWhenReady = true,
            LovePlusPerformanceModelCache modelCache = null,
            LovePlusOriginalTextureCache textureCache = null,
            bool productionMode = false)
        {
            if (asset == null || !asset.IsAvailable)
            {
                throw new InvalidDataException("Verified M7 model content is required.");
            }
            if (presentation == null)
            {
                throw new ArgumentNullException(nameof(presentation));
            }
            var container = new GameObject("Loaded Performance - " + asset.Variant.id);
            container.SetActive(false);
            LovePlusModelSkinning.PrepareImport();
            container.layer = layer;
            container.transform.SetParent(parent, false);
            // Uncached callers retain the original lifetime: release on model disposal.
            using var transientCache = modelCache == null ? new LovePlusPerformanceModelCache(0) : null;
            LovePlusPerformanceModelCache.Lease importedResources = null;
            LovePlusLoadedPerformanceModel loaded = null;
            try
            {
                var timing = LovePlusModelLoadTiming.Start();
                importedResources = await (modelCache ?? transientCache).AcquireAsync(
                    asset.ModelFile.FullPath, cancellationToken, deferAgent);
                var importer = importedResources.Importer;
                container.AddComponent<LovePlusModelIdentity>().InitializeDocument(importedResources.Identity);
                LovePlusModelLoadTiming.Mark(timing, asset.Variant.id + "/identity-and-gltf-decode");
                var animationClips = importer.GetAnimationClips() ?? Array.Empty<AnimationClip>();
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
                    throw new InvalidDataException(
                        "glTFast could not instantiate performance model " + asset.Variant.id + ".");
                }
                cancellationToken.ThrowIfCancellationRequested();
                LovePlusModelLoadTiming.Mark(timing, asset.Variant.id + "/instantiate");
                loaded = new LovePlusLoadedPerformanceModel(
                    asset,
                    importedResources,
                    container,
                    animationClips,
                    presentation);
                // The imported owner stays inactive across this checkpoint.
                // Diagnostics traverse the complete skeleton/material tree and
                // must not be added to an already spent binding-frame budget.
                cancellationToken.ThrowIfCancellationRequested();
                if (deferAgent != null) await deferAgent.BreakPoint();
                else await Task.Yield();
                cancellationToken.ThrowIfCancellationRequested();
                if (!productionMode)
                {
                    var diagnosticsTiming = LovePlusModelLoadTiming.Start();
                    loaded.Diagnostics = LovePlusModelDiagnosticsBuilder.Analyze(asset.Variant.id, container);
                    LovePlusModelLoadTiming.Mark(diagnosticsTiming, asset.Variant.id + "/presentation-diagnostics");
                }
                LovePlusModelLoadTiming.Mark(timing, asset.Variant.id + "/presentation-materials");
                await LovePlusNativeMaterialState.LoadComplexTexturesAsync(container, loaded.ownedTextures, cancellationToken, textureLibrary, importer.DeferAgent, textureCache, loaded.textureLeases);
                LovePlusModelLoadTiming.Mark(timing, asset.Variant.id + "/original-textures");
                SetLayerRecursively(container, layer);
                if (attachAccessory && !string.IsNullOrEmpty(asset.Variant.accessory_file_id))
                {
                    await loaded.AttachAccessoryAsync(cancellationToken, deferAgent);
                }
                container.SetActive(activateWhenReady);
                return loaded;
            }
            catch
            {
                if (loaded != null)
                {
                    loaded.Dispose();
                }
                else
                {
                    DestroyObject(container);
                    importedResources?.Dispose();
                }
                throw;
            }
        }

        public bool HasClip(string name) =>
            !string.IsNullOrEmpty(name) && clipNames.Contains(name);

        public void SetRoleVisible(string role, bool visible)
        {
            if (string.IsNullOrWhiteSpace(role))
            {
                return;
            }
            if (visible)
            {
                hiddenRoles.Remove(role);
            }
            else
            {
                hiddenRoles.Add(role);
            }
            foreach (var renderer in renderers)
            {
                if (renderer != null &&
                    LovePlusModelDiagnosticsBuilder.RoleFor(renderer.transform) == role)
                {
                    renderer.enabled = visible;
                }
            }
        }

        public bool IsRoleVisible(string role) => !hiddenRoles.Contains(role);

        public void RestoreReferencePose()
        {
            if (disposed)
            {
                throw new ObjectDisposedException(nameof(LovePlusLoadedPerformanceModel));
            }
            foreach (var pose in referencePoses)
            {
                if (pose.Transform == null)
                {
                    continue;
                }
                pose.Transform.localPosition = pose.Position;
                pose.Transform.localRotation = pose.Rotation;
                pose.Transform.localScale = pose.Scale;
            }
        }

        public int BindSkinnedComponent(GameObject component)
        {
            if (disposed)
            {
                throw new ObjectDisposedException(nameof(LovePlusLoadedPerformanceModel));
            }
            if (component == null)
            {
                throw new ArgumentNullException(nameof(component));
            }
            var hostIdentity = Container.GetComponent<LovePlusModelIdentity>();
            if (hostIdentity == null)
                throw new InvalidDataException("Original BONE metadata is required for merged components.");
            var bones = ActiveControllerBones ?? hostIdentity.BoneTransforms();
            var ids = hostIdentity.ControllerBoneIds ?? hostIdentity.BoneIds;
            var bindings = new List<SkinBinding>();
            PrepareSkinBindings(component, bones, ids["bone_0"], controllerBindposes, bindings);
            ApplySkinBindings(bindings);
            SetLayerRecursively(component, Container.layer);
            return bindings.Count;
        }

        // 5bde04 passes the actual slot-0 MDL to 6a65c0. Keep the
        // actor's Unity hierarchy and replace its controller reference by slot.
        public void SetSlotZeroController(LovePlusLoadedDebugModel hair, IEnumerable<GameObject> components,
            JObject baselineHandIdentity = null)
        {
            var identities = new Dictionary<string, IReadOnlyDictionary<string, int>>(StringComparer.Ordinal);
            if (baselineHandIdentity != null)
                identities.Add("hands", LovePlusModelIdentity.ReadBoneIds(baselineHandIdentity));
            SetSlotZeroController(LovePlusControllerReferenceSource.FromModel(hair), components, identities);
        }

        internal void SetSlotZeroController(LovePlusControllerReferenceSource source,
            IEnumerable<GameObject> components,
            IReadOnlyDictionary<string, IReadOnlyDictionary<string, int>> baselineIdentities)
        {
            if (disposed) throw new ObjectDisposedException(nameof(LovePlusLoadedPerformanceModel));
            if (source == null) throw new ArgumentNullException(nameof(source));
            var host = Container.GetComponent<LovePlusModelIdentity>();
            var hostSlots = host.BoneTransforms().Values.ToDictionary(bone => bone.name);
            var bones = new Dictionary<int, Transform>();
            var poses = new Dictionary<Transform, (Vector3 Position, Quaternion Rotation, Vector3 Scale)>();
            var references = new Dictionary<Transform, Matrix4x4>();
            foreach (var bone in source.Bones)
            {
                if (!hostSlots.TryGetValue(bone.Name, out var target))
                    throw new InvalidDataException("Missing slot-0 controller slot: " + bone.Name);
                var parentName = target.parent != null && hostSlots.ContainsKey(target.parent.name) ? target.parent.name : null;
                if (parentName != bone.ParentName)
                    throw new InvalidDataException("Incompatible slot-0 controller hierarchy: " + bone.Name);
                bones.Add(bone.Id, target);
                poses.Add(target, (bone.Position, bone.Rotation, bone.Scale));
                references.Add(target, bone.InverseReference);
            }
            if (poses.Count != hostSlots.Count)
                throw new InvalidDataException("Incomplete slot-0 controller hierarchy.");
            var bindings = new List<SkinBinding>();
            var origin = source.Bones[0].Id;
            PrepareSkinBindings(Container, bones, origin, references, bindings, baselineIdentities);
            foreach (var component in components)
                PrepareSkinBindings(component, bones, origin, references, bindings);
            for (var index = 0; index < referencePoses.Length; index++)
            {
                ref var pose = ref referencePoses[index];
                if (!poses.TryGetValue(pose.Transform, out var replacement)) continue;
                (pose.Position, pose.Rotation, pose.Scale) = replacement;
            }
            host.ControllerBoneIds = source.Bones.ToDictionary(bone => bone.Name, bone => bone.Id, StringComparer.Ordinal);
            ActiveControllerBones = bones;
            ActiveControllerSourceId = source.SourceId;
            controllerBindposes.Clear();
            foreach (var pair in references) controllerBindposes.Add(pair.Key, pair.Value);
            RestoreReferencePose();
            // Unkeyed facial channels inherit the current controller's BONE
            // reference (0x7409d4). Legacy sampling restores this separate cache.
            ClearFacialMotionPlayers();
            Presentation.CaptureLegacyFaceBindPoses();
            ApplySkinBindings(bindings);
            LovePlusNativeGazeController.Bind(Container, Presentation.GazeState);
        }

        public void BindFacialMotionLibrary(LovePlusAnimationPackLibrary library)
        {
            if (disposed) return;
            if (ReferenceEquals(facialMotionLibrary, library) && library != null) return;
            ClearFacialMotionPlayers();
            facialMotionLibrary = library;
            Presentation?.SetExternalFacialPoseSampler(library == null ? (Func<string, bool>)null : TrySampleFacialPose);
        }

        private void ClearFacialMotionPlayers()
        {
            foreach (var player in facialMotionPlayers.Values)
                player?.Dispose(false);
            facialMotionPlayers.Clear();
        }

        public bool TrySampleFacialPose(string clipName)
        {
            if (disposed || facialMotionLibrary == null || string.IsNullOrEmpty(clipName)) return false;
            if (!facialMotionPlayers.TryGetValue(clipName, out var player))
            {
                var entry = facialMotionLibrary.FindFacialMotion(clipName);
                if (entry == null) return false;
                player = facialMotionLibrary.CreatePlayer(entry);
                var snapshot = new (Transform Transform, Vector3 Position, Quaternion Rotation, Vector3 Scale)[referencePoses.Length];
                for (var index = 0; index < referencePoses.Length; index++)
                {
                    var bone = referencePoses[index].Transform;
                    if (bone != null)
                        snapshot[index] = (bone, bone.localPosition, bone.localRotation, bone.localScale);
                }
                try
                {
                    RestoreReferencePose();
                    if (ActiveControllerBones != null)
                    {
                        player.Bind(ActiveControllerBones);
                    }
                    else
                    {
                        var bones = Container.GetComponent<LovePlusModelIdentity>()?.BoneTransforms();
                        if (bones == null || bones.Count == 0)
                        {
                            player.Dispose(false);
                            return false;
                        }
                        player.Bind(bones);
                    }
                }
                finally
                {
                    for (var index = 0; index < snapshot.Length; index++)
                    {
                        var saved = snapshot[index];
                        if (saved.Transform == null) continue;
                        saved.Transform.localPosition = saved.Position;
                        saved.Transform.localRotation = saved.Rotation;
                        saved.Transform.localScale = saved.Scale;
                    }
                }
                facialMotionPlayers.Add(clipName, player);
            }
            player.SampleFrame(0f);
            return true;
        }

        private sealed class SkinBinding
        {
            public SkinnedMeshRenderer Renderer;
            public Transform[] Bones;
            public Transform Root;
            public Matrix4x4[] Bindposes;
        }

        private void PrepareSkinBindings(GameObject component, IReadOnlyDictionary<int, Transform> bones,
            int originId, IReadOnlyDictionary<Transform, Matrix4x4> references, List<SkinBinding> bindings,
            IReadOnlyDictionary<string, IReadOnlyDictionary<string, int>> baselineIdentities = null)
        {
            var sourceIdentity = component.GetComponent<LovePlusModelIdentity>();
            if (sourceIdentity == null)
                throw new InvalidDataException("Original BONE metadata is required for merged components.");
            // 0x6ae780/0x6ae7e8 -> 0x6b0dd0 binds every composite mesh to
            // this controller; 0x68f3b8 maps an absent logical ID to slot 0.
            if (!bones.TryGetValue(originId, out var paletteOrigin))
                throw new InvalidDataException("Original controller palette slot 0 is missing.");
            var renderers = component == Container ? this.renderers.OfType<SkinnedMeshRenderer>().ToArray() :
                component.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            if (renderers.Length == 0)
                throw new InvalidDataException("The selected heroine component contains no skinned renderer.");
            foreach (var renderer in renderers)
            {
                var role = LovePlusModelDiagnosticsBuilder.RoleFor(renderer.transform);
                var ids = baselineIdentities != null && baselineIdentities.TryGetValue(role, out var originalIds)
                    ? originalIds : sourceIdentity.BoneIds;
                var mapped = LovePlusModelIdentity.ResolveSkinBones(renderer, ids, bones, paletteOrigin);
                var toRenderer = Container.transform.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
                var inverse = new Matrix4x4[mapped.Length];
                for (var i = 0; i < mapped.Length; i++)
                {
                    if (!references.TryGetValue(mapped[i], out var reference))
                        throw new InvalidDataException("Mapped controller bone has no inverse reference matrix.");
                    inverse[i] = reference * toRenderer;
                }
                var skin = renderer.GetComponent<LovePlusControllerSkinMesh>();
                var sourceRoot = skin == null ? renderer.rootBone : skin.SourceRoot;
                bindings.Add(new SkinBinding
                {
                    Renderer = renderer, Bones = mapped, Bindposes = inverse,
                    Root = LovePlusModelIdentity.ResolveBone(sourceRoot, ids, bones, paletteOrigin)
                });
            }
        }

        private void ApplySkinBindings(List<SkinBinding> bindings)
        {
            foreach (var binding in bindings)
            {
                var renderer = binding.Renderer;
                LovePlusControllerSkinMesh.Bind(renderer, binding.Bindposes);
                renderer.bones = binding.Bones;
                renderer.rootBone = binding.Root;
                renderer.updateWhenOffscreen = true;
            }
            LovePlusNativeBoneMatrices.Bind(Container).RegisterRenderers(bindings.Select(binding => binding.Renderer));
        }

        public void AttachRigidComponent(
            GameObject component,
            int hostBoneSlot)
        {
            if (disposed)
            {
                throw new ObjectDisposedException(nameof(LovePlusLoadedPerformanceModel));
            }
            if (component == null)
            {
                throw new ArgumentNullException(nameof(component));
            }
            var hostName = $"bone_{hostBoneSlot}";
            var host = Container.GetComponentsInChildren<Transform>(true)
                .FirstOrDefault(value => value.name == hostName);
            if (host == null)
            {
                throw new InvalidDataException(
                    "The active heroine skeleton is missing accessory host bone " +
                    hostBoneSlot + ".");
            }
            component.transform.SetParent(host, false);
            component.transform.localPosition = Vector3.zero;
            component.transform.localRotation = Quaternion.identity;
            component.transform.localScale = Vector3.one;
            foreach (var renderer in
                     component.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                renderer.updateWhenOffscreen = true;
            }
            SetLayerRecursively(component, Container.layer);
        }

        public void Dispose()
        {
            if (disposed)
            {
                return;
            }
            disposed = true;
            ClearFacialMotionPlayers();
            Presentation?.ReleaseResources();
            if (Container != null)
            {
                Container.SetActive(false);
                DestroyObject(Container);
            }
            foreach (var material in ownedMaterials)
            {
                DestroyObject(material);
            }
            foreach (var texture in ownedTextures)
            {
                DestroyObject(texture);
            }
            foreach (var value in auxiliaryImporters)
            {
                value.Dispose();
            }
            foreach (var lease in textureLeases) lease.Dispose();
            importedResources.Dispose();
        }

        private async Task AttachAccessoryAsync(
            CancellationToken cancellationToken,
            IDeferAgent deferAgent)
        {
            var hostName = "bone_" + Asset.Variant.accessory_host_bone_slot;
            var host = Container.GetComponentsInChildren<Transform>(true)
                .FirstOrDefault(value => value.name == hostName);
            if (host == null)
            {
                throw new InvalidDataException("Accessory host bone is missing: " + hostName);
            }
            var accessoryRoot = new GameObject("Accessory - " + Asset.Variant.accessory_file_id);
            accessoryRoot.transform.SetParent(host, false);
            accessoryRoot.layer = Container.layer;
            LovePlusModelSkinning.PrepareImport();
            var accessoryImporter = new GltfImport(
                deferAgent: deferAgent,
                materialGenerator: new LovePlusModelMaterialGenerator());
            auxiliaryImporters.Add(accessoryImporter);
            var settings = new ImportSettings
            {
                AnimationMethod = AnimationMethod.None,
                GenerateMipMaps = false,
                AnisotropicFilterLevel = 1,
                NodeNameMethod = NameImportMethod.Original
            };
            if (!await accessoryImporter.LoadFile(
                    Asset.AccessoryFile.FullPath,
                    null,
                    settings,
                    cancellationToken))
            {
                throw new InvalidDataException("Could not decode accessory " + Asset.Variant.accessory_file_id + ".");
            }
            var instantiator = new GameObjectInstantiator(
                accessoryImporter,
                accessoryRoot.transform,
                settings: new InstantiationSettings
                {
                    Layer = Container.layer,
                    SkinUpdateWhenOffscreen = true,
                    SceneObjectCreation = SceneObjectCreation.Always
                });
            if (!await accessoryImporter.InstantiateMainSceneAsync(instantiator, cancellationToken))
            {
                throw new InvalidDataException(
                    "Could not instantiate accessory " + Asset.Variant.accessory_file_id + ".");
            }
            SetLayerRecursively(accessoryRoot, Container.layer);
            LovePlusModelSkinning.Configure(accessoryRoot);
            ApplyOriginalUnlitMaterials(accessoryRoot, false);
            AccessoryAttached = true;
            AccessoryHost = hostName;
        }

        private static readonly Dictionary<string, (long Length, long Ticks, Texture2D Texture)> SharedFaceLayerCache =
            new Dictionary<string, (long Length, long Ticks, Texture2D Texture)>(StringComparer.Ordinal);

        private void LoadFaceLayers()
        {
            EyeWetTexture = LoadSharedFaceLayerTexture(Asset.EyeWetFile.FullPath);
            EyeLightTexture = LoadSharedFaceLayerTexture(Asset.EyeLightFile.FullPath);
            FaceOverlayTexture = LoadSharedFaceLayerTexture(Asset.FaceOverlayFile.FullPath);
        }

        private static Texture2D LoadSharedFaceLayerTexture(string path)
        {
            var info = new FileInfo(path);
            if (info.Exists && SharedFaceLayerCache.TryGetValue(path, out var hit) &&
                hit.Texture != null && hit.Length == info.Length && hit.Ticks == info.LastWriteTimeUtc.Ticks)
            {
                return hit.Texture;
            }
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false, false)
            {
                name = Path.GetFileNameWithoutExtension(path),
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Repeat
            };
            if (!texture.LoadImage(File.ReadAllBytes(path), false))
            {
                DestroyObject(texture);
                throw new InvalidDataException("Could not decode performance face layer: " + path);
            }
            if (info.Exists)
                SharedFaceLayerCache[path] = (info.Length, info.LastWriteTimeUtc.Ticks, texture);
            return texture;
        }

        private Texture2D EyeWetTexture { get; set; }
        private Texture2D EyeLightTexture { get; set; }
        private Texture2D FaceOverlayTexture { get; set; }

        private IEnumerable<(Material Material, string Property, Texture Texture)> TextureBindings(
            string name, int targetPackage = 0) =>
            ownedMaterials.Where(value => value != null && (targetPackage == 0 ||
                value.GetTag("LovePlusSourcePackage", false) == $"Package_{targetPackage:00000}"))
                .SelectMany(material => material.GetTexturePropertyNames().Select(property =>
                    (Material: material, Property: property, Texture: material.GetTexture(property))))
                .Where(binding => binding.Texture != null &&
                    LovePlusFashionTextureLibrary.NormalizeName(binding.Texture.name) ==
                    LovePlusFashionTextureLibrary.NormalizeName(name));

        public bool HasTexture(string name) => TextureBindings(name).Any();

        public bool HasTexture(LovePlus.Scenario.LovePlusFashionTextureOverrideData change) =>
            TextureBindings(change.name, change.target_package).Any();

        public int ApplyNamedTextureOverride(LovePlus.Scenario.LovePlusFashionTextureOverrideData change, byte[] png) =>
            ApplyNamedTextureOverride(change.name, png, change.target_package);

        public int ApplyNamedTextureOverride(LovePlus.Scenario.LovePlusFashionTextureOverrideData change, byte[][] levels) =>
            ApplyNamedTextureOverride(change.name, levels, change.target_package);

        public int ApplyNamedTextureOverride(string name, byte[] png)
        {
            return ApplyNamedTextureOverride(name, png, 0);
        }

        private int ApplyNamedTextureOverride(string name, byte[] png, int targetPackage) =>
            ApplyNamedTextureOverride(name, new[] { png }, targetPackage);

        private int ApplyNamedTextureOverride(string name, byte[][] levels, int targetPackage)
        {
            var bindings = TextureBindings(name, targetPackage).ToArray();
            return LovePlusOriginalTexture.Replace(bindings, name, levels, ownedTextures);
        }

        private Texture2D LoadTexture(string path, string name)
        {
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false, false)
            {
                name = Path.GetFileNameWithoutExtension(path),
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Repeat
            };
            if (!texture.LoadImage(File.ReadAllBytes(path), false))
            {
                DestroyObject(texture);
                throw new InvalidDataException("Could not decode performance face layer: " + path);
            }
            ownedTextures.Add(texture);
            return texture;
        }

        private void ApplyOriginalUnlitMaterials(GameObject root, bool includeFaceLayers)
        {
            var baseShader = LovePlus.Content.LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/CharacterUnlit");
            var eyeShader = LovePlus.Content.LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/CharacterUnlitEye");
            var overlayShader = LovePlus.Content.LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/CharacterUnlitFaceOverlay");
            var hairShader = LovePlus.Content.LovePlusResources.Load<Shader>(
                "LovePlusDemo/Shaders/CharacterUnlitHair");
            if (baseShader == null || eyeShader == null ||
                overlayShader == null || hairShader == null)
            {
                throw new InvalidDataException("LovePlus performance shaders are unavailable.");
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
                var isEye = includeFaceLayers && texture != null &&
                    texture.name.EndsWith("_eye", StringComparison.Ordinal);
                var isOverlay = includeFaceLayers &&
                    (source.name.StartsWith("face::material_3", StringComparison.Ordinal) ||
                     (texture != null &&
                      LovePlusDemoBootstrap.IsOriginalFaceOverlayTextureName(texture.name)));
                var isHair = texture != null &&
                    LovePlusDemoBootstrap.IsOriginalHairBaseTextureName(
                        texture.name);
                Material material;
                if (isEye)
                {
                    material = new Material(eyeShader)
                    {
                        name = source.name + " [performance eye]",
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
                        name = source.name + " [performance face overlay]",
                        color = Color.white
                    };
                    LovePlusDemoBootstrap.ConfigureOriginalFaceOverlayMaterial(
                        material,
                        texture,
                        FaceOverlayTexture,
                        LovePlusDemoBootstrap.OriginalCharacterPrefix(
                            Asset.Character.id));
                }
                else if (isHair)
                {
                    material = new Material(hairShader)
                    {
                        name = source.name + " [performance hair]"
                    };
                    LovePlusDemoBootstrap.ConfigureOriginalHairMaterial(
                        material,
                        texture,
                        requireOriginalTextureArchive: true);
                }
                else
                {
                    material = new Material(baseShader)
                    {
                        name = source.name + " [performance unlit]"
                    };
                    LovePlusDemoBootstrap.ConfigureOriginalBaseMaterial(
                        material,
                        source.name,
                        texture);
                }
                converted.Add(source.GetInstanceID(), material);
                ownedMaterials.Add(material);
                return material;
            }

            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                renderer.sharedMaterials = renderer.sharedMaterials.Select(Convert).ToArray();
            }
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

        private static void SetLayerRecursively(GameObject value, int layer)
        {
            value.layer = layer;
            foreach (Transform child in value.transform)
            {
                SetLayerRecursively(child.gameObject, layer);
            }
        }

        private static void DestroyObject(UnityEngine.Object value)
        {
            if (value == null)
            {
                return;
            }
            if (Application.isPlaying)
            {
                UnityEngine.Object.Destroy(value);
            }
            else
            {
                UnityEngine.Object.DestroyImmediate(value);
            }
        }
    }
}
