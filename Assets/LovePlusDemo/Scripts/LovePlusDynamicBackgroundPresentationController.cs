using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using GLTFast;
using LovePlus.Content;
using LovePlus.Models;
using LovePlus.Scenario;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LovePlus.Demo
{
    /// <summary>
    /// Runs recovered moving backgrounds from the original resource contract. Three adjacent
    /// environment sections move past the original camera and wrap as a ring;
    /// the distant background remains stationary.
    /// </summary>
    public sealed partial class LovePlusDynamicBackgroundPresentationController : MonoBehaviour,
        IScenarioTicketCompletionSource
    {
        private const float DynamicFarClipPlane = 200f;

        private sealed class LoadedPart : IDisposable
        {
            private readonly GltfImport importer;
            private readonly bool ownsImporter;
            private readonly List<Material> ownedMaterials;
            private readonly List<Texture2D> ownedTextures;
            private readonly List<Mesh> ownedMeshes;
            private readonly List<IDisposable> textureLeases;
            private readonly Dictionary<int, Material> animationMaterials = new Dictionary<int, Material>();
            private bool hasUploadedInitialManm;
            public LovePlusNativeManmPlayer Animation { get; private set; }
            public int NativeSlot { get; }

            public LoadedPart(
                string component,
                GltfImport gltfImporter,
                bool ownsImporter,
                GameObject container,
                List<Material> materials,
                List<Texture2D> textures,
                List<Mesh> meshes,
                List<IDisposable> textureLeases,
                string model,
                int nativeSlot)
            {
                Component = component;
                importer = gltfImporter;
                this.ownsImporter = ownsImporter;
                Container = container;
                ownedMaterials = materials;
                ownedTextures = textures;
                ownedMeshes = meshes;
                this.textureLeases = textureLeases;
                NativeSlot = nativeSlot;
                var animation = LovePlusNativeNonHeadData.Database.animations.FirstOrDefault(row => row.owner?.model == model);
                if (animation != null)
                {
                    var colors = new Dictionary<int, Vector4[]>();
                    foreach (var binding in animation.bindings)
                    {
                        var material = materials.Single(value => value.GetTag("LovePlusComplexSlot", false, "") == binding.slot.ToString());
                        animationMaterials.Add(binding.symbol, material);
                        colors.Add(binding.symbol, binding.colors.Select(color => new Vector4(color[0], color[1], color[2], color[3]) / 255f).ToArray());
                    }
                    Animation = new LovePlusNativeManmPlayer(animation.clip, colors);
                    StepMaterials(0);
                }
            }

            public string Component { get; }
            public GameObject Container { get; }
            public float MovementOffset { get; set; }

            public void SetPalette(int palette)
            {
                foreach (var material in ownedMaterials)
                    LovePlusRoomAuxiliaryPresentation.ApplyMaterialPalette(material, palette);
            }

            public void ApplyBackgroundFade(Color color, float amount)
            {
                foreach (var material in ownedMaterials)
                {
                    if (material == null) continue;
                    material.SetColor("_FadeColor", color);
                    material.SetFloat("_FadeAmount", amount);
                }
            }

            public void TrackAttachmentResources(
                List<Material> materials,
                List<Texture2D> textures,
                List<IDisposable> leases)
            {
                if (materials != null) ownedMaterials.AddRange(materials);
                if (textures != null) ownedTextures.AddRange(textures);
                if (leases != null) textureLeases?.AddRange(leases);
            }

            public void StepMaterials(float frames)
            {
                if (Animation == null) return;
                if (frames == 0f && hasUploadedInitialManm) return;
                hasUploadedInitialManm = true;
                Animation.StepFrames(frames);
                foreach (var pair in Animation.Targets)
                {
                    var target = pair.Value;
                    var material = animationMaterials[pair.Key];
                    material.SetVectorArray("_NativeManmUvRows", target.UvRows);
                    material.SetVector("_NativeManmUvEnabled", new Vector4(target.UvWritten[0] ? 1 : 0,
                        target.UvWritten[1] ? 1 : 0, target.UvWritten[2] ? 1 : 0, 0));
                }
            }

            public void Dispose()
            {
                if (Container != null)
                {
                    Container.SetActive(false);
                    DestroyObject(Container);
                }
                foreach (var material in ownedMaterials)
                {
                    DestroyObject(material);
                }
                foreach (var texture in ownedTextures) DestroyObject(texture);
                if (ownedMeshes != null)
                {
                    foreach (var mesh in ownedMeshes) DestroyObject(mesh);
                    ownedMeshes.Clear();
                }
                if (textureLeases != null)
                {
                    foreach (var lease in textureLeases) lease?.Dispose();
                    textureLeases.Clear();
                }
                animationMaterials.Clear();
                Animation = null;
                if (ownsImporter) importer?.Dispose();
            }
        }

        private const int MaxCachedBackgroundTemplates = 14;
        private const long BackgroundTextureCacheByteBudget = 64L * 1024L * 1024L;
        private readonly Dictionary<string, (GltfImport importer, LinkedListNode<string> node)> modelTemplateCache =
            new Dictionary<string, (GltfImport importer, LinkedListNode<string> node)>(StringComparer.Ordinal);
        private readonly LinkedList<string> modelTemplateLru = new LinkedList<string>();
        private readonly Dictionary<(string model, int slot), Mesh> patchedSecondaryUvMeshCache =
            new Dictionary<(string, int), Mesh>();
        private readonly LovePlusOriginalTextureCache originalTextureCache =
            new LovePlusOriginalTextureCache(BackgroundTextureCacheByteBudget);

        private Camera worldCamera;
        private Transform coordinateRoot;
        private Transform presentationRoot;
        private LovePlusContentScanResult injectedScan;
        private LovePlusContentScanResult resolvedScan;
        private LovePlusModelDebugLibrary modelLibrary;
        private LovePlusFashionTextureLibrary textureLibrary;
        private Task resourcePreparation;
        private LovePlusNativeBackgroundMotionState motion;
        private IDeferAgent deferAgent;
        private readonly List<LoadedPart> loadedParts = new List<LoadedPart>();
        private readonly Dictionary<long, uint> waitGenerations =
            new Dictionary<long, uint>();
        private CancellationTokenSource loadCancellation;
        private uint generation;
        private float originalFarClipPlane;
        private bool initialized;
        private bool loading;
        private bool presentationVisible = true;
        private bool movementEnabled = true;
        private Color backgroundFadeColor = Color.black;
        private float backgroundFadeAmount;
        private Transform previousPresentationRoot;
        private readonly List<LoadedPart> previousParts = new List<LoadedPart>();

        public LovePlusDynamicBackgroundScene CurrentScene { get; private set; }
        public bool IsMovingScene => CurrentScene?.Native.scene_type is >= 300 and <= 321;
        public bool IsStationaryRoomScene => CurrentScene?.Native.scene_type is >= 0 and < 9;
        public bool IsStationarySchoolScene => CurrentScene?.Native.scene_type == 200;
        public bool IsScene9MovingScene => CurrentScene?.Native.scene_type == 314;
        public bool ReflectNativeCameraX =>
            CurrentScene == null || IsMovingScene || IsStationaryRoomScene || IsStationarySchoolScene;
        public Task ActiveLoad { get; private set; } = Task.CompletedTask;
        public string LastError { get; private set; }
        public bool IsLoading => loading;
        public bool PresentationVisible => presentationVisible;
        public bool MovementEnabled => movementEnabled;
        public bool IsReady =>
            CurrentScene != null && !loading && LastError == null &&
            loadedParts.Count == CurrentScene.Native.models.Count(model => !string.IsNullOrEmpty(model));
        public bool HasPublishedScene => IsReady || previousPresentationRoot != null;
        public int LoadedPartCount => loadedParts.Count;
        public int MaterialAnimationCount => loadedParts.Count(part => part.Animation != null);
        public float NativeTargetSpeed => CurrentScene != null ? motion?.TargetSpeed ?? 0f : 0f;
        public float NativeCurrentSpeed => CurrentScene != null ? motion?.Speed ?? 0f : 0f;
        public float[] MaterialAnimationFrames => loadedParts.Where(part => part.Animation != null).Select(part => part.Animation.Frame).ToArray();
        public int LoadedRendererCount
        {
            get
            {
                var count = 0;
                foreach (var part in loadedParts)
                {
                    if (part?.Container != null)
                    {
                        count += part.Container.GetComponentsInChildren<Renderer>(true).Length;
                    }
                }
                return count;
            }
        }
        public int CameraVisibleRendererCount
        {
            get
            {
                if (worldCamera == null)
                {
                    return 0;
                }
                var planes = GeometryUtility.CalculateFrustumPlanes(worldCamera);
                var count = 0;
                foreach (var part in loadedParts)
                {
                    if (part?.Container == null)
                    {
                        continue;
                    }
                    foreach (var renderer in part.Container.GetComponentsInChildren<Renderer>(true))
                    {
                        if (renderer.enabled &&
                            GeometryUtility.TestPlanesAABB(planes, renderer.bounds))
                        {
                            count++;
                        }
                    }
                }
                return count;
            }
        }
        public int CameraFramedRendererCenterCount
        {
            get
            {
                if (worldCamera == null)
                {
                    return 0;
                }
                var count = 0;
                foreach (var part in loadedParts)
                {
                    if (part?.Container == null)
                    {
                        continue;
                    }
                    foreach (var renderer in part.Container.GetComponentsInChildren<Renderer>(true))
                    {
                        var viewport = worldCamera.WorldToViewportPoint(renderer.bounds.center);
                        if (renderer.enabled && viewport.z > worldCamera.nearClipPlane &&
                            viewport.x >= 0f && viewport.x <= 1f &&
                            viewport.y >= 0f && viewport.y <= 1f)
                        {
                            count++;
                        }
                    }
                }
                return count;
            }
        }
        public float MovingDistance
        {
            get
            {
                var distance = 0f;
                foreach (var part in loadedParts)
                {
                    if (part != null && part.NativeSlot >= 0)
                    {
                        distance += Mathf.Abs(part.MovementOffset);
                    }
                }
                return distance;
            }
        }

        public void SetMovementEnabled(bool enabled)
        {
            movementEnabled = enabled;
            if (CurrentScene != null) motion?.SetEnabled(enabled);
        }

        public void SetMovementSpeed(int request)
        {
            if (CurrentScene != null) motion?.SetSpeed(request);
        }

        public void SetVisible(bool visible)
        {
            presentationVisible = visible;
            if (presentationRoot == null)
            {
                return;
            }
            presentationRoot.gameObject.SetActive(visible && IsReady);
            roomAuxiliary?.SetPresentationVisible(visible && IsReady);
            if (previousPresentationRoot != null)
                previousPresentationRoot.gameObject.SetActive(visible);
        }

        public void SetBackgroundFade(Color color, float amount)
        {
            backgroundFadeColor = color;
            backgroundFadeAmount = Mathf.Clamp01(amount);
            foreach (var part in loadedParts)
                part?.ApplyBackgroundFade(backgroundFadeColor, backgroundFadeAmount);
            foreach (var part in previousParts)
                part?.ApplyBackgroundFade(backgroundFadeColor, backgroundFadeAmount);
        }

        public void Initialize(
            Camera camera,
            Transform originalCoordinateRoot,
            LovePlusContentScanResult contentScan = null,
            IDeferAgent modelDeferAgent = null)
        {
            worldCamera = camera != null
                ? camera
                : throw new ArgumentNullException(nameof(camera));
            coordinateRoot = originalCoordinateRoot != null
                ? originalCoordinateRoot
                : throw new ArgumentNullException(nameof(originalCoordinateRoot));
            injectedScan = contentScan;
            deferAgent = modelDeferAgent;
            originalFarClipPlane = worldCamera.farClipPlane;

            var rootObject = new GameObject("Recovered LovePlus Dynamic Background");
            presentationRoot = rootObject.transform;
            presentationRoot.gameObject.SetActive(false);
            initialized = true;
        }

        // Prepare only immutable catalogs; do not create or display a scene.
        public Task PrepareResourcesAsync(bool synchronous = false)
        {
            RequireInitialized();
            if (resourcePreparation == null)
            {
                var root = injectedScan?.RootPath ?? LovePlusExternalContentRoot.DefaultPath;
                if (synchronous)
                {
                    resolvedScan = injectedScan ?? LovePlusExternalContentScanner.ScanFast(root);
                    textureLibrary = LovePlusFashionTextureLibrary.AcquireShared(resolvedScan.RootPath);
                    resourcePreparation = Task.CompletedTask;
                }
                else
                {
                    resourcePreparation = PrepareResourceCatalogsAsync(root);
                }
            }
            return resourcePreparation;
        }

        private async Task PrepareResourceCatalogsAsync(string root)
        {
            resolvedScan = injectedScan ?? await Task.Run(() =>
                LovePlusExternalContentScanner.ScanFast(root)).ConfigureAwait(false);
            textureLibrary = await Task.Run(() =>
                LovePlusFashionTextureLibrary.AcquireShared(resolvedScan.RootPath)).ConfigureAwait(false);
        }

        public bool Present(uint backgroundId, uint contextMask, int previousWeather = 0,
            bool retainPublishedScene = false, DateTime? roomClock = null)
        {
            RequireInitialized();
            if (!LovePlusDynamicBackgroundResolver.TryResolve(
                    backgroundId, contextMask, out var scene))
            {
                Clear();
                return false;
            }

            // 0x1cfaf4 compares native package identity, not command identity.
            // Keep an in-flight request as well as a ready instance; repeating
            // setBackGround must not cancel/recreate the same MANM owner.
            if (CurrentScene?.Package == scene.Package && (loading || IsReady))
            {
                CurrentScene = scene;
                movementEnabled = true;
                if (scene.Native.scene_type >= 300) motion.RestartScene();
                return true;
            }

            BeginGeneration(retainPublishedScene);
            movementEnabled = true;
            CurrentScene = scene;
            if (motion == null)
                motion = new LovePlusNativeBackgroundMotionState(scene.Native, LovePlusNativeNonHeadData.Database.background_clock);
            else
                motion.SelectScene(scene.Native);
            if (scene.Native.scene_type >= 300) motion.RestartScene();
            LastError = null;
            loading = true;
            AlignWithOriginalCoordinateSpace();
            presentationRoot.gameObject.SetActive(false);
            worldCamera.farClipPlane = Mathf.Max(
                worldCamera.farClipPlane, DynamicFarClipPlane);
            var activeGeneration = generation;
            var token = loadCancellation.Token;
            // 1d0e78 uses the selected clock and previous owner weather for both
            // moving scenes (300..321, except scene 314 which takes the Scene9
            // un-tinted path at 1d0efc..1d0fd8) and stationary heroine rooms (0..8).
            var effectiveClock = roomClock ?? LovePlusRoomAttachmentData.FallbackClock(contextMask);
            var weather = (uint)Mathf.Max(0, previousWeather);
            int? palette = IsMovingScene && !IsScene9MovingScene
                ? MovingScenePalette(contextMask, previousWeather)
                : IsStationaryRoomScene
                    ? LovePlusRoomAuxiliaryData.Palette(effectiveClock, weather)
                    : (int?)null;
            ActiveLoad = LoadSceneAsync(scene, palette, effectiveClock, weather, activeGeneration, token);
            return true;
        }

        internal static int MovingScenePalette(uint contextMask, int previousWeather)
        {
            if ((contextMask & 0x40) != 0) return 2;
            if (previousWeather != 0) return 5;
            return (contextMask & 0x20) != 0 ? 1 : 0;
        }

        public void Clear()
        {
            if (!initialized)
            {
                return;
            }
            BeginGeneration();
            CurrentScene = null;
            // The native manager releases model/MANM resources here, but its
            // moving-background speed fields survive until the manager dies.
            LastError = null;
            loading = false;
            movementEnabled = true;
            presentationRoot.gameObject.SetActive(false);
            worldCamera.farClipPlane = originalFarClipPlane;
            ActiveLoad = Task.CompletedTask;
        }

        public ScenarioAsyncTicket CreateWaitTicket()
        {
            if (!loading)
            {
                return null;
            }
            var ticket = new ScenarioAsyncTicket(
                ScenarioTicketKind.AllPresentation,
                generation,
                "dynamicBackground");
            waitGenerations.Add(ticket.Id, generation);
            return ticket;
        }

        public bool IsComplete(ScenarioAsyncTicket ticket)
        {
            if (ticket == null ||
                ticket.Kind != ScenarioTicketKind.AllPresentation ||
                !waitGenerations.TryGetValue(ticket.Id, out var ticketGeneration))
            {
                return false;
            }
            var complete = ticketGeneration != generation || !loading;
            if (complete)
            {
                waitGenerations.Remove(ticket.Id);
            }
            return complete;
        }

        private async Task LoadSceneAsync(
            LovePlusDynamicBackgroundScene scene, int? palette,
            DateTime roomClock, uint roomWeather,
            uint activeGeneration,
            CancellationToken cancellationToken)
        {
            var staged = new List<LoadedPart>();
            try
            {
                await PrepareResourcesAsync();
                cancellationToken.ThrowIfCancellationRequested();
                var scan = resolvedScan;
                var prefetchedBytes = await BeginModelBytePrefetchAsync(scene, roomClock, scan, cancellationToken);

                for (var index = 0; index < scene.Native.models.Length; index++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var model = scene.Native.models[index];
                    // Original slot0 is absent in scene307; keep index-1 for
                    // the three moving slots instead of compacting the array.
                    if (string.IsNullOrEmpty(model)) continue;
                    var component = model.Substring(model.LastIndexOf('_') + 1);
                    var importer = await AcquireTemplateImporterAsync(
                        scene, component, model, scan, cancellationToken, prefetchedBytes);
                    var part = await InstantiatePartFromTemplateAsync(
                        component, model, index - 1, importer, presentationRoot, gameObject.layer,
                        cancellationToken, textureLibrary, originalTextureCache,
                        patchedSecondaryUvMeshCache,
                        scene9: scene.Native.scene_type == 314);
                    // Original1d08cc adds -10 native units to the stationary room model,
                    // then attaches seasonal bedding and (at night) closed curtains via 1ceea0.
                    if (scene.Native.scene_type >= 0 && scene.Native.scene_type < 9)
                    {
                        part.Container.transform.localPosition = new Vector3(0, 0, scene.Native.translation_z * .01f);
                        await LoadRoomScene8AttachmentsAsync(
                            scene, part, roomClock, scan, cancellationToken, prefetchedBytes);
                    }
                    staged.Add(part);
                    if (palette.HasValue) part.SetPalette(palette.Value);
                    if (backgroundFadeAmount > 0f)
                        part.ApplyBackgroundFade(backgroundFadeColor, backgroundFadeAmount);
                }

                cancellationToken.ThrowIfCancellationRequested();
                var stagedRenderers = staged.SelectMany(part => part.Container.GetComponentsInChildren<Renderer>(true)).ToArray();
                await LovePlusNativeShaderPreparation.PrepareAsync(stagedRenderers, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                if (activeGeneration != generation)
                {
                    DisposeParts(staged);
                    return;
                }
                LovePlusNativeShaderPreparation.WarmupOffscreenRender(stagedRenderers);
                loadedParts.AddRange(staged);
                staged.Clear();
                if (scene.Native.scene_type >= 0 && scene.Native.scene_type < 9)
                {
                    var appliedSelector = ApplyRoomCameraPlacementAfterLoad(allowDuringLoad: true);
                    await LoadDefaultRoomAuxiliaryAsync(roomClock, roomWeather, cancellationToken);
                    cancellationToken.ThrowIfCancellationRequested();
                    if (activeGeneration != generation) return;
                    if (roomCameraSelector.HasValue && roomCameraSelector != appliedSelector)
                        ApplyRoomCameraMode(roomCameraSelector.Value);
                }
                ReleasePreviousScene();
                loading = false;
                ApplyRoomCameraPlacementAfterLoad();
                presentationRoot.gameObject.SetActive(presentationVisible);
                roomAuxiliary?.SetPresentationVisible(presentationVisible);
                Debug.Log(
                    "LOVEPLUS_DYNAMIC_BACKGROUND_READY: " +
                    $"backgroundId={scene.BackgroundId}, context=0x{scene.ContextMask:x}, " +
                    $"variant={scene.VariantIndex}, package={scene.Package}, " +
                    $"parts={loadedParts.Count}, palette={palette}, MANM={MaterialAnimationCount}, nativeSpeed={motion.TargetSpeed}",
                    this);
            }
            catch (OperationCanceledException)
            {
                DisposeParts(staged);
            }
            catch (Exception exception)
            {
                DisposeParts(staged);
                if (activeGeneration != generation)
                {
                    return;
                }
                LastError = exception.Message;
                loading = false;
                presentationRoot.gameObject.SetActive(false);
                roomAuxiliary?.SetPresentationVisible(false);
                Debug.LogError(
                    "LOVEPLUS_DYNAMIC_BACKGROUND_FAILED: " + exception, this);
            }
        }

        private async Task LoadRoomScene8AttachmentsAsync(
            LovePlusDynamicBackgroundScene scene,
            LoadedPart mainPart,
            DateTime roomClock,
            LovePlusContentScanResult scan,
            CancellationToken cancellationToken,
            IReadOnlyDictionary<string, Task<byte[]>> prefetchedBytes = null)
        {
            var sceneType = scene.Native.scene_type;
            var bedding = LovePlusRoomAttachmentData.SeasonalBeddingModel(sceneType, roomClock.Month);
            var curtain = LovePlusRoomAttachmentData.NightCurtainModel(sceneType, roomClock);
            foreach (var attachmentModel in new[] { bedding, curtain })
            {
                if (string.IsNullOrEmpty(attachmentModel)) continue;
                cancellationToken.ThrowIfCancellationRequested();
                var attachmentName = attachmentModel.Substring(attachmentModel.LastIndexOf('/') + 1);
                var importer = await AcquireTemplateImporterAsync(
                    scene, attachmentName, attachmentModel, scan, cancellationToken, prefetchedBytes);
                var container = new GameObject("Room Attachment - " + attachmentName);
                container.layer = gameObject.layer;
                container.transform.SetParent(mainPart.Container.transform, false);
                var ownedMaterials = new List<Material>();
                var ownedTextures = new List<Texture2D>();
                var textureLeases = new List<IDisposable>();
                try
                {
                    var instantiator = new GameObjectInstantiator(
                        importer,
                        container.transform,
                        settings: new InstantiationSettings
                        {
                            Layer = gameObject.layer,
                            SkinUpdateWhenOffscreen = true,
                            SceneObjectCreation = SceneObjectCreation.Always,
                        });
                    if (!await importer.InstantiateMainSceneAsync(instantiator, cancellationToken))
                        throw new InvalidDataException("glTFast could not instantiate " + attachmentModel + ".");
                    cancellationToken.ThrowIfCancellationRequested();
                    ApplyEnvironmentUnlitMaterials(container, ownedMaterials, attachmentModel);
                    await LovePlusNativeMaterialState.LoadComplexTexturesAsync(
                        container, ownedTextures, cancellationToken, textureLibrary, importer.DeferAgent,
                        originalTextureCache, textureLeases);
                    mainPart.TrackAttachmentResources(ownedMaterials, ownedTextures, textureLeases);
                }
                catch
                {
                    foreach (var material in ownedMaterials) DestroyObject(material);
                    foreach (var texture in ownedTextures) DestroyObject(texture);
                    foreach (var lease in textureLeases) lease?.Dispose();
                    container.SetActive(false);
                    DestroyObject(container);
                    throw;
                }
            }
        }

        private async Task<Dictionary<string, Task<byte[]>>> BeginModelBytePrefetchAsync(
            LovePlusDynamicBackgroundScene scene,
            DateTime roomClock,
            LovePlusContentScanResult scan,
            CancellationToken cancellationToken)
        {
            var requested = new List<(string model, string component)>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var model in scene.Native.models)
            {
                if (string.IsNullOrEmpty(model) || modelTemplateCache.ContainsKey(model) || !seen.Add(model))
                    continue;
                requested.Add((model, model.Substring(model.LastIndexOf('_') + 1)));
            }
            if (scene.Native.scene_type >= 0 && scene.Native.scene_type < 9)
            {
                var bedding = LovePlusRoomAttachmentData.SeasonalBeddingModel(scene.Native.scene_type, roomClock.Month);
                var curtain = LovePlusRoomAttachmentData.NightCurtainModel(scene.Native.scene_type, roomClock);
                foreach (var attachment in new[] { bedding, curtain })
                {
                    if (string.IsNullOrEmpty(attachment) || modelTemplateCache.ContainsKey(attachment) || !seen.Add(attachment))
                        continue;
                    requested.Add((attachment, attachment.Substring(attachment.LastIndexOf('/') + 1)));
                }
            }
            if (requested.Count <= 1) return null;

            var needsModelLib = false;
            for (var i = 0; i < requested.Count; i++)
            {
                var file = scan.FindFile(LovePlusDynamicBackgroundResolver.ContentPackageId, scene.ContentFileId(requested[i].component));
                if (file == null || file.Status != LovePlusContentFileStatus.Available)
                {
                    needsModelLib = true;
                    break;
                }
            }
            if (needsModelLib && modelLibrary == null)
            {
                var (acquired, error) = await Task.Run(() =>
                {
                    var ok = LovePlusModelDebugLibrary.TryAcquireShared(scan, out var lib, out var err);
                    return (ok ? lib : null, err);
                }, cancellationToken);
                if (acquired == null) throw new InvalidDataException(error);
                modelLibrary = acquired;
            }

            var tasks = new Dictionary<string, Task<byte[]>>(requested.Count, StringComparer.Ordinal);
            var libRef = modelLibrary;
            for (var i = 0; i < requested.Count; i++)
            {
                var (model, component) = requested[i];
                var file = scan.FindFile(LovePlusDynamicBackgroundResolver.ContentPackageId, scene.ContentFileId(component));
                if (file != null && file.Status == LovePlusContentFileStatus.Available)
                {
                    var fullPath = file.FullPath;
                    tasks[model] = Task.Run(() => File.ReadAllBytes(fullPath), cancellationToken);
                }
                else
                {
                    var asset = libRef?.Find(model);
                    if (asset != null)
                        tasks[model] = Task.Run(asset.ReadModelBytes, cancellationToken);
                }
            }
            return tasks;
        }

        private static bool AllModelDrawsUseComplexTextures(string model)
        {
            var draws = LovePlusNativeLighting.ResolveCompositeDrawOrder(new[] { model });
            if (draws == null || draws.Count == 0) return false;
            return LovePlusNativeMaterialState.AllSlotsUseComplexTextures(
                model, draws.Select(draw => draw.MaterialSlot));
        }

        private void EvictPatchedMeshesForModel(string model)
        {
            if (patchedSecondaryUvMeshCache.Count == 0 || string.IsNullOrEmpty(model)) return;
            List<(string model, int slot)> toRemove = null;
            foreach (var key in patchedSecondaryUvMeshCache.Keys)
            {
                if (string.Equals(key.model, model, StringComparison.Ordinal))
                {
                    toRemove ??= new List<(string, int)>();
                    toRemove.Add(key);
                }
            }
            if (toRemove == null) return;
            for (var i = 0; i < toRemove.Count; i++)
            {
                var key = toRemove[i];
                if (patchedSecondaryUvMeshCache.TryGetValue(key, out var mesh))
                    DestroyObject(mesh);
                patchedSecondaryUvMeshCache.Remove(key);
            }
        }

        private async Task<GltfImport> AcquireTemplateImporterAsync(
            LovePlusDynamicBackgroundScene scene,
            string component,
            string model,
            LovePlusContentScanResult scan,
            CancellationToken cancellationToken,
            IReadOnlyDictionary<string, Task<byte[]>> prefetchedBytes = null)
        {
            if (modelTemplateCache.TryGetValue(model, out var cached))
            {
                modelTemplateLru.Remove(cached.node);
                modelTemplateLru.AddLast(cached.node);
                return cached.importer;
            }
            byte[] bytes;
            if (prefetchedBytes != null && prefetchedBytes.TryGetValue(model, out var prefetchedTask))
            {
                bytes = await prefetchedTask;
            }
            else
            {
                var file = scan.FindFile(
                    LovePlusDynamicBackgroundResolver.ContentPackageId,
                    scene.ContentFileId(component));
                if (file != null && file.Status == LovePlusContentFileStatus.Available)
                    bytes = await Task.Run(() => File.ReadAllBytes(file.FullPath), cancellationToken);
                else
                {
                    if (modelLibrary == null)
                    {
                        var (acquired, error) = await Task.Run(() =>
                        {
                            var ok = LovePlusModelDebugLibrary.TryAcquireShared(scan, out var lib, out var err);
                            return (ok ? lib : null, err);
                        }, cancellationToken);
                        if (acquired == null) throw new InvalidDataException(error);
                        modelLibrary = acquired;
                    }
                    var asset = modelLibrary.Find(model);
                    if (asset == null) throw new InvalidDataException("Missing dynamic model: " + model);
                    bytes = await Task.Run(asset.ReadModelBytes, cancellationToken);
                }
            }
            var importer = new GltfImport(
                deferAgent: deferAgent,
                materialGenerator: new LovePlusModelMaterialGenerator());
            try
            {
                var needGltfMips = Application.isMobilePlatform && !Application.isEditor &&
                                   !AllModelDrawsUseComplexTextures(model);
                var settings = new ImportSettings
                {
                    AnimationMethod = AnimationMethod.None,
                    GenerateMipMaps = needGltfMips,
                    AnisotropicFilterLevel = 1,
                    NodeNameMethod = NameImportMethod.Original,
                };
                if (!await importer.LoadGltfBinary(bytes, null, settings, cancellationToken))
                {
                    throw new InvalidDataException("glTFast could not decode " + model + ".");
                }
                cancellationToken.ThrowIfCancellationRequested();
                if (modelTemplateCache.TryGetValue(model, out var existing))
                {
                    importer.Dispose();
                    modelTemplateLru.Remove(existing.node);
                    modelTemplateLru.AddLast(existing.node);
                    return existing.importer;
                }
                var node = modelTemplateLru.AddLast(model);
                modelTemplateCache.Add(model, (importer, node));
                while (modelTemplateCache.Count > MaxCachedBackgroundTemplates)
                {
                    var oldestKey = modelTemplateLru.First.Value;
                    // Never evict a template belonging to the active scene being staged.
                    if (scene.Native.models.Contains(oldestKey)) break;
                    modelTemplateLru.RemoveFirst();
                    if (modelTemplateCache.TryGetValue(oldestKey, out var evicted))
                    {
                        modelTemplateCache.Remove(oldestKey);
                        EvictPatchedMeshesForModel(oldestKey);
                        evicted.importer.Dispose();
                    }
                }
                return importer;
            }
            catch
            {
                importer.Dispose();
                throw;
            }
        }

        private static async Task<LoadedPart> InstantiatePartFromTemplateAsync(
            string component,
            string model,
            int nativeSlot,
            GltfImport importer,
            Transform parent,
            int layer,
            CancellationToken cancellationToken,
            LovePlusFashionTextureLibrary textures,
            LovePlusOriginalTextureCache textureCache,
            IDictionary<(string model, int slot), Mesh> patchedMeshCache,
            bool scene9 = false)
        {
            var container = new GameObject("Dynamic Background - " + component);
            container.layer = layer;
            container.transform.SetParent(parent, false);
            var ownedMaterials = new List<Material>();
            var ownedTextures = new List<Texture2D>();
            var ownedMeshes = new List<Mesh>();
            var textureLeases = new List<IDisposable>();
            try
            {
                var instantiator = new GameObjectInstantiator(
                    importer,
                    container.transform,
                    settings: new InstantiationSettings
                    {
                        Layer = layer,
                        SkinUpdateWhenOffscreen = true,
                        SceneObjectCreation = SceneObjectCreation.Always,
                    });
                if (!await importer.InstantiateMainSceneAsync(
                        instantiator, cancellationToken))
                {
                    throw new InvalidDataException(
                        "glTFast could not instantiate " + model + ".");
                }
                cancellationToken.ThrowIfCancellationRequested();
                PatchMissingRoomSecondaryUvs(container, model, ownedMeshes, patchedMeshCache);
                ApplyEnvironmentUnlitMaterials(container, ownedMaterials, model, scene9);
                await LovePlusNativeMaterialState.LoadComplexTexturesAsync(
                    container, ownedTextures, cancellationToken, textures, importer.DeferAgent, textureCache, textureLeases);
                return new LoadedPart(component, importer, ownsImporter: false, container, ownedMaterials, ownedTextures, ownedMeshes, textureLeases, model, nativeSlot);
            }
            catch
            {
                foreach (var material in ownedMaterials)
                {
                    DestroyObject(material);
                }
                foreach (var texture in ownedTextures) DestroyObject(texture);
                foreach (var mesh in ownedMeshes) DestroyObject(mesh);
                foreach (var lease in textureLeases) lease?.Dispose();
                container.SetActive(false);
                DestroyObject(container);
                throw;
            }
        }

        public void ReleasePreparedResources()
        {
            var activeModels = new HashSet<string>(
                CurrentScene?.Native?.models?.Where(value => !string.IsNullOrEmpty(value)) ?? Array.Empty<string>(),
                StringComparer.Ordinal);
            var keys = modelTemplateCache.Keys.ToArray();
            foreach (var key in keys)
            {
                if (activeModels.Contains(key)) continue;
                if (modelTemplateCache.TryGetValue(key, out var entry))
                {
                    modelTemplateCache.Remove(key);
                    modelTemplateLru.Remove(entry.node);
                    EvictPatchedMeshesForModel(key);
                    entry.importer.Dispose();
                }
            }
            originalTextureCache.Clear();
        }

        private static void PatchMissingRoomSecondaryUvs(
            GameObject root,
            string model,
            ICollection<Mesh> ownedMeshes,
            IDictionary<(string model, int slot), Mesh> patchedMeshCache = null)
        {
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                var skinned = renderer as SkinnedMeshRenderer;
                var filter = skinned == null ? renderer.GetComponent<MeshFilter>() : null;
                var sourceMesh = skinned != null ? skinned.sharedMesh : filter?.sharedMesh;
                if (sourceMesh == null || sourceMesh.subMeshCount != 1) continue;
                if (sourceMesh.uv2 != null && sourceMesh.uv2.Length == sourceMesh.vertexCount) continue;
                var materials = renderer.sharedMaterials;
                if (materials == null || materials.Length != 1 || materials[0] == null) continue;
                var match = Regex.Match(materials[0].name, @"(?:^|::)material_(\d+)");
                if (!match.Success) continue;
                var slot = int.Parse(match.Groups[1].Value);
                var cacheKey = (model, slot);
                if (patchedMeshCache != null &&
                    patchedMeshCache.TryGetValue(cacheKey, out var cachedPatchedMesh) &&
                    cachedPatchedMesh != null)
                {
                    if (skinned != null) skinned.sharedMesh = cachedPatchedMesh;
                    else if (filter != null) filter.sharedMesh = cachedPatchedMesh;
                    continue;
                }
                if (!LovePlusRoomSecondaryUvData.TryGet(model, slot, out var uvData)) continue;
                var sourceIndices = sourceMesh.triangles;
                if (sourceIndices.Length != uvData.CornerUvIndices.Length) continue;

                var srcVertices = sourceMesh.vertices;
                var srcNormals = sourceMesh.normals;
                var srcUv0 = sourceMesh.uv;
                var srcTangents = sourceMesh.tangents;
                var srcColors = sourceMesh.colors32;
                var srcWeights = sourceMesh.boneWeights;
                var hasNormals = srcNormals != null && srcNormals.Length == srcVertices.Length;
                var hasUv0 = srcUv0 != null && srcUv0.Length == srcVertices.Length;
                var hasTangents = srcTangents != null && srcTangents.Length == srcVertices.Length;
                var hasColors = srcColors != null && srcColors.Length == srcVertices.Length;
                var hasWeights = srcWeights != null && srcWeights.Length == srcVertices.Length;

                var newVertices = new List<Vector3>(srcVertices.Length);
                var newNormals = hasNormals ? new List<Vector3>(srcVertices.Length) : null;
                var newUv0 = hasUv0 ? new List<Vector2>(srcVertices.Length) : null;
                var newUv1 = new List<Vector2>(srcVertices.Length);
                var newTangents = hasTangents ? new List<Vector4>(srcVertices.Length) : null;
                var newColors = hasColors ? new List<Color32>(srcVertices.Length) : null;
                var newWeights = hasWeights ? new List<BoneWeight>(srcVertices.Length) : null;
                var newIndices = new int[sourceIndices.Length];
                var vertexMap = new Dictionary<(int vertex, ushort uvIndex), int>(srcVertices.Length);

                for (var corner = 0; corner < sourceIndices.Length; corner++)
                {
                    var oldVertex = sourceIndices[corner];
                    var uvIndex = uvData.CornerUvIndices[corner];
                    var key = (oldVertex, uvIndex);
                    if (!vertexMap.TryGetValue(key, out var mapped))
                    {
                        mapped = newVertices.Count;
                        vertexMap.Add(key, mapped);
                        newVertices.Add(srcVertices[oldVertex]);
                        newNormals?.Add(srcNormals[oldVertex]);
                        newUv0?.Add(srcUv0[oldVertex]);
                        newUv1.Add(uvData.UniqueUvs[uvIndex]);
                        newTangents?.Add(srcTangents[oldVertex]);
                        newColors?.Add(srcColors[oldVertex]);
                        newWeights?.Add(srcWeights[oldVertex]);
                    }
                    newIndices[corner] = mapped;
                }

                var patched = new Mesh { name = sourceMesh.name + " [smes uv1]" };
                if (newVertices.Count > ushort.MaxValue)
                    patched.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                patched.SetVertices(newVertices);
                if (newNormals != null) patched.SetNormals(newNormals);
                if (newUv0 != null) patched.SetUVs(0, newUv0);
                patched.SetUVs(1, newUv1);
                if (newTangents != null) patched.SetTangents(newTangents);
                if (newColors != null) patched.SetColors(newColors);
                if (newWeights != null)
                {
                    patched.boneWeights = newWeights.ToArray();
                    patched.bindposes = sourceMesh.bindposes;
                }
                patched.SetTriangles(newIndices, 0, calculateBounds: true);
                if (patchedMeshCache != null)
                    patchedMeshCache[cacheKey] = patched;
                else
                    ownedMeshes.Add(patched);
                if (skinned != null) skinned.sharedMesh = patched;
                else if (filter != null) filter.sharedMesh = patched;
            }
        }

        private static void ApplyEnvironmentUnlitMaterials(
            GameObject root,
            ICollection<Material> ownedMaterials,
            string model,
            bool scene9 = false)
        {
            var shader = LovePlus.Content.LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/CharacterUnlit");
            if (shader == null)
            {
                throw new InvalidDataException(
                    "The recovered LovePlus unlit shader is unavailable.");
            }
            var converted = new Dictionary<Material, Material>();
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                var mesh = renderer is SkinnedMeshRenderer skinned
                    ? skinned.sharedMesh
                    : renderer.GetComponent<MeshFilter>()?.sharedMesh;
                var uvSetCount = mesh != null && mesh.uv2 != null &&
                    mesh.uv2.Length == mesh.vertexCount ? 2 : 1;
                var source = renderer.sharedMaterials;
                var replacement = new Material[source.Length];
                for (var index = 0; index < source.Length; index++)
                {
                    var material = source[index];
                    if (material == null)
                    {
                        continue;
                    }
                    if (!converted.TryGetValue(material, out var unlit))
                    {
                        unlit = new Material(shader)
                        {
                            name = material.name + " [dynamic background unlit]",
                            mainTexture = material.mainTexture,
                            color = Color.white,
                        };
                        unlit.SetFloat("_Cutoff", 0.02f);
                        converted.Add(material, unlit);
                        ownedMaterials.Add(unlit);
                        var match = Regex.Match(material.name, @"(?:^|::)material_(\d+)");
                        if (!match.Success) throw new InvalidDataException("Dynamic model lost its original material slot: " + material.name);
                        var slot = int.Parse(match.Groups[1].Value);
                        LovePlusNativeMaterialState.ConfigureComplexProgram(unlit, model, slot);
                        LovePlusNativeMaterialState.ConfigureRenderState(unlit, model, slot);
                        LovePlusNativeLighting.Configure(unlit, model, slot);
                        // Scene 314 (bg_move14 staff-roll backdrop) is registered in native
                        // Scene9 (code.bin 0x1d0f44: mov r2, #9), sharing depth with the
                        // character after BeforeForwardAlpha clears Scene8 depth.
                        // All other dynamic/room/school environment models belong to Scene8:
                        // keep any ZWrite=0 (alpha-blended) Scene8 material at or below
                        // GeometryLast (2500) so it draws strictly BEFORE depth clear.
                        if (scene9)
                        {
                            unlit.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
                            unlit.DisableKeyword("_NATIVE_NO_CLIP");
                        }
                        else
                        {
                            if (unlit.renderQueue > (int)UnityEngine.Rendering.RenderQueue.GeometryLast)
                            {
                                unlit.renderQueue = Scene8TransparentRenderQueue(model, slot);
                            }
                            if (unlit.GetFloat("_NativeAlphaTest") == 0f)
                                unlit.EnableKeyword("_NATIVE_NO_CLIP");
                            else
                                unlit.DisableKeyword("_NATIVE_NO_CLIP");
                        }
                        unlit.SetInt("_NativeUvSetCount", uvSetCount);
                    }
                    else if (unlit.GetInt("_NativeUvSetCount") != uvSetCount)
                    {
                        throw new InvalidDataException(
                            $"Dynamic material {material.name} is shared by meshes with different SMES UV counts.");
                    }
                    replacement[index] = unlit;
                }
                renderer.sharedMaterials = replacement;
            }
        }

        private void Update()
        {
            Advance(Time.deltaTime);
        }

        public void Advance(float deltaTime)
        {
            if (!IsReady || !float.IsFinite(deltaTime) || deltaTime < 0f)
            {
                return;
            }
            motion.Advance((int)(deltaTime * 1000f));
            foreach (var part in loadedParts)
            {
                part.StepMaterials(motion.MaterialFrameStep);
                if (part.NativeSlot < 0) continue;
                part.MovementOffset = motion.Positions[part.NativeSlot] * .01f;
                part.Container.transform.localPosition =
                    new Vector3(0f, 0f, part.MovementOffset);
            }
        }

        public void ResetPhotographyPositions()
        {
            if (CurrentScene == null || CurrentScene.Native.scene_type < 300 || CurrentScene.Native.scene_type > 321)
                return;
            if (motion != null) Array.Clear(motion.Positions, 0, motion.Positions.Length);
            foreach (var part in loadedParts)
            {
                if (part.NativeSlot < 0) continue; //Stationary +ac..b8 models are not among +bc..e8.
                part.MovementOffset = 0;
                var position = part.Container.transform.localPosition;
                position.z = 0;
                part.Container.transform.localPosition = position;
            }
        }

        private static int Scene8TransparentRenderQueue(string model, int slot)
        {
            const int baseQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest + 10;
            const int maxQueue = (int)UnityEngine.Rendering.RenderQueue.GeometryLast;
            var draws = LovePlusNativeLighting.ResolveCompositeDrawOrder(new[] { model });
            if (draws != null)
            {
                for (var index = 0; index < draws.Count; index++)
                {
                    if (draws[index].MaterialSlot == slot)
                        return Mathf.Min(maxQueue, baseQueue + index);
                }
            }
            return maxQueue;
        }

        private void AlignWithOriginalCoordinateSpace()
        {
            // Stationary rooms, moving scenery, photography, and the actor all
            // share the same glTFast reflected-X native model coordinates.
            presentationRoot.SetPositionAndRotation(
                coordinateRoot.position,
                coordinateRoot.rotation);
            presentationRoot.localScale = coordinateRoot.lossyScale;
        }

        private void BeginGeneration(bool retainPublishedScene = false)
        {
            generation++;
            loadCancellation?.Cancel();
            loadCancellation?.Dispose();
            loadCancellation = new CancellationTokenSource();
            if (!retainPublishedScene) ReleasePreviousScene();
            else if (IsReady)
            {
                ReleasePreviousScene();
                previousPresentationRoot = presentationRoot;
                previousParts.AddRange(loadedParts);
                loadedParts.Clear();
                presentationRoot = new GameObject("Recovered LovePlus Dynamic Background").transform;
            }
            DisposeLoadedParts();
        }

        private void ReleasePreviousScene()
        {
            if (previousPresentationRoot == null) return;
            previousPresentationRoot.gameObject.SetActive(false);
            DisposeParts(previousParts);
            previousParts.Clear();
            DestroyObject(previousPresentationRoot.gameObject);
            previousPresentationRoot = null;
        }

        private void DisposeLoadedParts()
        {
            EndPhotographyPlacement();
            EndNativePhotographyCoordinates();
            ClearRoomAuxiliary();
            DisposeParts(loadedParts);
            loadedParts.Clear();
        }

        private static void DisposeParts(IEnumerable<LoadedPart> parts)
        {
            foreach (var part in parts)
            {
                part?.Dispose();
            }
        }

        private void OnDestroy()
        {
            loadCancellation?.Cancel();
            loadCancellation?.Dispose();
            ReleasePreviousScene();
            DisposeLoadedParts();
            foreach (var entry in modelTemplateCache.Values) entry.importer?.Dispose();
            modelTemplateCache.Clear();
            modelTemplateLru.Clear();
            foreach (var mesh in patchedSecondaryUvMeshCache.Values) DestroyObject(mesh);
            patchedSecondaryUvMeshCache.Clear();
            originalTextureCache.Dispose();
            if (presentationRoot != null)
            {
                DestroyObject(presentationRoot.gameObject);
            }
        }

        private void RequireInitialized()
        {
            if (!initialized)
            {
                throw new InvalidOperationException(
                    "LovePlus dynamic background controller is not initialized.");
            }
        }

        private static void DestroyObject(Object value)
        {
            if (value == null) return;
            if (Application.isPlaying) Destroy(value);
            else DestroyImmediate(value);
        }
    }
}
