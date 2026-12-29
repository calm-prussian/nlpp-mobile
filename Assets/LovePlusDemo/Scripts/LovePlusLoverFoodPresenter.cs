using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using GLTFast;
using LovePlus.Content;
using LovePlus.Models;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    /// <summary>Actual food model ownership. Readiness follows completed loads,
    /// named texture replacement and original META portion visibility.</summary>
    public sealed partial class LovePlusLoverFoodPresenter : IDisposable
    {
        private sealed class PresentedPart
        {
            public LovePlusLoverFoodManagerData.Dish Dish;
            public LovePlusLoverFoodManagerData.Part Part;
            public LovePlusLoadedDebugModel Model;
        }

        private readonly Transform parent;
        private readonly LovePlusContentScanResult scan;
        private readonly IDeferAgent defer;
        private readonly List<LovePlusLoadedDebugModel> initialModels = new List<LovePlusLoadedDebugModel>();
        private readonly List<PresentedPart> parts = new List<PresentedPart>();
        private CancellationTokenSource cancellation = new CancellationTokenSource();
        private LovePlusModelDebugLibrary models;
        private LovePlusFashionTextureLibrary textures;
        private LovePlusLoverFoodManagerState owner;
        private bool disposed;
        private readonly Func<IDisposable> acquireLunchBoxFraming;
        private IDisposable lunchBoxFraming;
        private IDisposable foodSubmissionLease;
        public int PresentedPartCount => parts.Count;

        public async Task<Texture2D> LoadPointerTextureAsync(uint resource)
        {
            var token = cancellation.Token;
            await EnsureLibraries(token);
            var entry = LovePlusFoodPresentationResources.Get(resource);
            var bytes = await Task.Run(() => textures.ReadMipChain(Texture(entry)), token);
            token.ThrowIfCancellationRequested();
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!texture.LoadImage(bytes[0]))
            {
                UnityEngine.Object.Destroy(texture);
                throw new InvalidDataException("Original food pointer texture could not decode.");
            }
            texture.name = entry.Path;
            texture.wrapMode = TextureWrapMode.Clamp;
            return texture;
        }

        public LovePlusLoverFoodPresenter(Transform parent, LovePlusContentScanResult scan, IDeferAgent defer,
            Func<IDisposable> acquireLunchBoxFraming = null,
            Func<Action<List<LovePlusCharacterDrawSubmission.FoodDrawGroup>>, IDisposable> registerFoodSubmission = null)
        {
            this.parent = parent ?? throw new ArgumentNullException(nameof(parent));
            this.scan = scan;
            this.defer = defer;
            this.acquireLunchBoxFraming = acquireLunchBoxFraming;
            foodSubmissionLease = registerFoodSubmission?.Invoke(CollectScene9FoodGroups);
        }

        private async Task EnsureLibraries(CancellationToken token)
        {
            if (models != null) return;
            var (loadedModels, loadedTextures, error) = await Task.Run(() =>
            {
                var available = scan ?? LovePlusExternalContentScanner.ScanFast(
                    LovePlusExternalContentRoot.DefaultPath);
                if (!LovePlusModelDebugLibrary.TryAcquireShared(available, out var sharedModels, out var modelError))
                    return ((LovePlusModelDebugLibrary)null, (LovePlusFashionTextureLibrary)null, modelError);
                return (sharedModels, LovePlusFashionTextureLibrary.AcquireShared(available.RootPath), (string)null);
            }, token);
            if (loadedModels == null)
                throw new InvalidDataException(error);
            models = loadedModels;
            textures = loadedTextures;
        }

        private void Bind(LovePlusLoverFoodManagerState value)
        {
            if (disposed) throw new ObjectDisposedException(nameof(LovePlusLoverFoodPresenter));
            if (ReferenceEquals(owner, value)) return;
            if (owner != null)
            {
                Clear();
                owner.TransformsChanged -= ApplyFoodTransforms; owner.PortionsChanged -= ApplyPortions; owner.FoodPartVisibilityChanged -= ApplyFoodPartVisibility; owner.BodyCloneCreated -= CreateBodyClone; owner.BodyCloneReleased -= ReleaseBodyClone; owner.BodyMeshVisibilityChanged -= ApplyBodyMeshVisibility;
                owner.Released -= Clear;
                owner.TemporaryReleased -= ClearTemporary;
                owner.TemporaryChanged -= ApplyTemporaryState;
            }
            owner = value;
            owner.TransformsChanged += ApplyFoodTransforms;
            owner.PortionsChanged += ApplyPortions;
            owner.FoodPartVisibilityChanged += ApplyFoodPartVisibility;
            owner.BodyCloneCreated += CreateBodyClone;
            owner.BodyCloneReleased += ReleaseBodyClone;
            owner.BodyMeshVisibilityChanged += ApplyBodyMeshVisibility;
            owner.Released += Clear;
            owner.TemporaryReleased += ClearTemporary;
            owner.TemporaryChanged += ApplyTemporaryState;
        }

        public async Task InitializeAsync(LovePlusLoverFoodManagerState value, ScenarioAsyncTicket ticket)
        {
            Bind(value);
            Clear();
            var token = cancellation.Token;
            await EnsureLibraries(token);
            foreach (var resource in value.InitialResources)
            {
                token.ThrowIfCancellationRequested();
                var entry = LovePlusFoodPresentationResources.Get(resource);
                if (entry.Kind == "MDL ") initialModels.Add(await LoadModel(resource, token));
                else if (entry.Kind == "TEXI")
                    await Task.Run(() => textures.ReadMipChain(Texture(entry)), token);
                else throw new InvalidDataException("Unexpected original food initialization resource.");
            }
            token.ThrowIfCancellationRequested();
            if (!value.CompleteInitialLoad(ticket)) throw new OperationCanceledException("Food initialization was superseded.");
        }

        public async Task ShowFoodsetAsync(LovePlusLoverFoodManagerState value, ScenarioAsyncTicket ticket)
        {
            Bind(value);
            ClearDishes();
            CreateFoodsetRoot();
            var token = cancellation.Token;
            await EnsureLibraries(token);
            try
            {
                foreach (var dish in value.Dishes)
                foreach (var part in PresentedParts(dish))
                {
                    token.ThrowIfCancellationRequested();
                    var model = await LoadModel(part.ModelId, token, part.TextureId != 0);
                    parts.Add(new PresentedPart { Dish = dish, Part = part, Model = model });
                    if (part.TextureId != 0)
                    {
                        var replacement = Texture(LovePlusFoodPresentationResources.Get(part.TextureId));
                        //265070→263b2c writes MDL.texi[0], regardless of the
                        //replacement TEXI's filename. Resolve that exact slot.
                        replacement.name = LovePlusFoodPresentationResources.Get(part.ModelId).Texture0;
                        var levels = await Task.Run(() => textures.ReadMipChain(replacement), token);
                        token.ThrowIfCancellationRequested();
                        if (model.ApplyNamedTextureOverride(replacement, levels) == 0)
                            throw new InvalidDataException("Original food texture has no matching model binding: " + replacement.name +
                                " in " + model.Asset.Entry.id + "; " + string.Join("; ", System.Linq.Enumerable.Select(model.Renderers,
                                    renderer => model.MaterialDiagnostic(renderer.sharedMaterial != null ? renderer.sharedMaterial.name : ""))));
                        RefreshMaterialTextureSamplers(part.ModelId, model.Renderers);
                    }
                    model.RegisterLogicalMeshAssociations(new HashSet<int>());
                    var transform = model.Container.transform;
                    transform.SetParent(GetDishRoot(dish), false);
                    transform.localPosition = Vector3.zero;
                    transform.localRotation = Quaternion.identity;
                    transform.localScale = Vector3.one;
                }
                token.ThrowIfCancellationRequested();
                if (!value.PrepareFoodsetPresentationCompletion(ticket))
                    throw new OperationCanceledException("Food presentation completion was superseded.");
                if (!value.ObserveFoodsetModelCreated(ticket))
                    throw new OperationCanceledException("Food model creation was superseded.");
                ApplyPortions();
                ApplyFoodTransforms();
                token.ThrowIfCancellationRequested();
                foreach (var part in parts) part.Model.Container.SetActive(true);
                ApplyFoodPartVisibility();
                if (!value.CompleteFoodsetPresentation(ticket)) throw new OperationCanceledException("Food presentation was superseded.");
                RefreshLunchBoxFraming();
            }
            catch
            {
                // An old cancelled load must not clear a newly bound owner's models or framing.
                if (!disposed && !token.IsCancellationRequested && ReferenceEquals(owner, value) && token == cancellation.Token) ClearDishes();
                throw;
            }
        }

        // 0x2654f4/0x265504 -> 0x264d28 -> 0x264d94 (ldrd r0, r1, [r4, #4]; b 0x265070):
        // each Foodset/LunchBox dish instantiates only items[0] of its edible collection (*_00)
        // and items[0] of its body collection; items[1] (*_10) is reserved for TemporaryFood (0x266fa4).
        internal static IEnumerable<LovePlusLoverFoodManagerData.Part> PresentedParts(LovePlusLoverFoodManagerData.Dish dish)
        {
            if (dish?.Parts == null) yield break;
            var ediblePresented = false;
            var bodyPresented = false;
            foreach (var part in dish.Parts)
            {
                if (part.IsBody)
                {
                    if (bodyPresented) continue;
                    bodyPresented = true;
                }
                else
                {
                    if (ediblePresented) continue;
                    ediblePresented = true;
                }
                yield return part;
            }
        }

        private async Task<LovePlusLoadedDebugModel> LoadModel(uint resource, CancellationToken token, bool usesTextureOverride = false)
        {
            var entry = LovePlusFoodPresentationResources.Get(resource);
            if (entry.Kind != "MDL ") throw new InvalidDataException("Food model resource is not MDL.");
            var asset = models.Find(entry.Path);
            if (asset?.IsAvailable != true) throw new InvalidDataException("Missing original food model: " + entry.Path);
            // ApplyNamedTextureOverride writes into pbrMaterials, which are shared across
            // cached GltfImport instances; bypass the shared model cache when replacing textures.
            var model = await LovePlusLoadedDebugModel.LoadAsync(asset, parent, parent.gameObject.layer,
                token, defer, textures, false,
                modelCache: usesTextureOverride ? null : LovePlusLplusSceneObjectPresenter.SharedModelCacheInstance,
                textureCache: LovePlusLplusSceneObjectPresenter.SharedTextureCacheInstance,
                productionMode: true);
            if (token.IsCancellationRequested) { model.Dispose(); token.ThrowIfCancellationRequested(); }
            try { ConfigureMaterialStates(resource, model.Renderers); }
            catch { model.Dispose(); throw; }
            return model;
        }

        private static LovePlusFashionTextureOverrideData Texture(LovePlusFoodPresentationResources.Entry entry)
        {
            if (entry.Kind != "TEXI") throw new InvalidDataException("Food texture resource is not TEXI.");
            var name = Path.GetFileName(entry.Path);
            var marker = name.IndexOf("__Textures__", StringComparison.Ordinal);
            if (marker >= 0) name = name.Substring(marker + "__Textures__".Length);
            return new LovePlusFashionTextureOverrideData { name = name, path = entry.Path + ".png", mip_paths = entry.Mips };
        }

        private void ApplyPortions()
        {
            ApplyTemporaryPortions();
            foreach (var part in parts)
            {
                if (part.Part.MetadataId == 0) continue;
                var groups = LovePlusFoodPresentationResources.Get(part.Part.MetadataId).MeshGroups;
                if (groups == null) throw new InvalidDataException("Food portion metadata is not META.");
                for (var i = 0; i < part.Dish.Nodes.Count; i++)
                {
                    if (!groups.TryGetValue(part.Dish.Nodes[i], out var meshes)) continue;
                    foreach (var mesh in meshes)
                        if (part.Model.SetLogicalMeshVisible(mesh, part.Dish.Consumed <= i) == 0)
                            throw new InvalidDataException("Original food META mesh is absent: " + mesh);
                }
            }
        }

        private void ApplyFoodPartVisibility()
        {
            if (owner == null) return;
            foreach (var part in parts)
                if (!part.Part.IsBody)
                    part.Model.Container.SetActive(owner.AreFoodPartsVisible(part.Dish));
        }

        public IReadOnlyList<Renderer> ActiveRenderers =>
            !disposed && foodsetRoot != null && foodsetRoot.gameObject.activeInHierarchy
                ? foodsetRoot.GetComponentsInChildren<Renderer>(false)
                : Array.Empty<Renderer>();

        public void CollectScene9FoodGroups(List<LovePlusCharacterDrawSubmission.FoodDrawGroup> groups)
        {
            if (disposed || groups == null) return;
            if (foodsetRoot != null && foodsetRoot.gameObject.activeInHierarchy)
            {
                for (var i = 0; i < parts.Count; i++)
                {
                    var model = parts[i].Model;
                    if (model?.Container != null && model.Container.activeInHierarchy)
                        groups.Add(new LovePlusCharacterDrawSubmission.FoodDrawGroup(
                            model.Container.transform.position, model.Renderers));
                }
                foreach (var clone in bodyClones.Values)
                {
                    if (clone?.Root != null && clone.Root.activeInHierarchy)
                        groups.Add(new LovePlusCharacterDrawSubmission.FoodDrawGroup(
                            clone.Root.transform.position, clone.Renderers));
                }
            }
            var temp = temporaryPresentation;
            if (temp != null && !temp.Cleared)
            {
                for (var i = 0; i < temp.Models.Count; i++)
                {
                    var model = temp.Models[i];
                    if (model?.Container != null && model.Container.activeInHierarchy)
                        groups.Add(new LovePlusCharacterDrawSubmission.FoodDrawGroup(
                            model.Container.transform.position, model.Renderers));
                }
                if (temp.Piece?.Container != null && temp.Piece.Container.activeInHierarchy)
                    groups.Add(new LovePlusCharacterDrawSubmission.FoodDrawGroup(
                        temp.Piece.Container.transform.position, temp.Piece.Renderers));
            }
        }

        private void ClearDishes()
        { ReleaseLunchBoxFraming(); ClearBodyClones(); foreach (var part in parts) part.Model.Dispose(); parts.Clear(); ClearDishRoots(); ClearFoodsetRoot(); }

        private void RefreshLunchBoxFraming()
        {
            var visible = !disposed && owner != null && owner.IsLunchBox && owner.FoodsetVisible &&
                owner.FoodsetPresentationReady && foodsetRoot != null && foodsetRoot.gameObject.activeInHierarchy && parts.Count > 0;
            if (!visible) ReleaseLunchBoxFraming();
            else if (lunchBoxFraming == null && acquireLunchBoxFraming != null) lunchBoxFraming = acquireLunchBoxFraming();
        }

        private void ReleaseLunchBoxFraming()
        {
            var lease = lunchBoxFraming;
            lunchBoxFraming = null;
            lease?.Dispose();
        }

        public void Clear()
        {
            cancellation.Cancel(); cancellation.Dispose(); cancellation = new CancellationTokenSource();
            ClearTemporary();
            ClearDishes();
            foreach (var model in initialModels) model.Dispose();
            initialModels.Clear();
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            foodSubmissionLease?.Dispose();
            foodSubmissionLease = null;
            if (owner != null) { owner.TransformsChanged -= ApplyFoodTransforms; owner.PortionsChanged -= ApplyPortions; owner.FoodPartVisibilityChanged -= ApplyFoodPartVisibility; owner.BodyCloneCreated -= CreateBodyClone; owner.BodyCloneReleased -= ReleaseBodyClone; owner.BodyMeshVisibilityChanged -= ApplyBodyMeshVisibility; owner.Released -= Clear; owner.TemporaryReleased -= ClearTemporary; owner.TemporaryChanged -= ApplyTemporaryState; }
            Clear(); cancellation.Dispose();
        }
    }
}
