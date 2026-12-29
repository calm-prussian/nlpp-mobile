using System;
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
    /// <summary>Independent1f6b3c object owner with actual model/texture completion.</summary>
    public sealed class LovePlusLplusSceneObjectPresenter : IDisposable
    {
        private readonly Transform parent;
        private readonly LovePlusContentScanResult scan;
        private readonly IDeferAgent defer;
        private readonly Func<GameObject, IDisposable> registerSurface;
        private IDisposable surfaceSubmission;
        private CancellationTokenSource cancellation;
        private LovePlusLoadedDebugModel loaded;
        private LovePlusModelDebugLibrary models;
        private LovePlusFashionTextureLibrary textures;
        private bool disposed;
        public uint CurrentResource { get; private set; }
        public GameObject VisibleObject => loaded?.Container;

        public LovePlusLplusSceneObjectPresenter(Transform parent, LovePlusContentScanResult scan, IDeferAgent defer,
            Func<GameObject, IDisposable> registerSurface = null)
        { this.parent=parent??throw new ArgumentNullException(nameof(parent)); this.scan=scan; this.defer=defer; this.registerSurface=registerSurface; }

        public Task PrepareAsync(int girl, sbyte activity) =>
            PrepareResourceAsync(girl, LovePlusLplusSceneObjects.Resource(unchecked((uint)activity)));

        public Task PrepareResourceAsync(int girl, uint resource) =>
            PrepareModelAsync(LovePlusLplusSceneObjects.ModelId(resource),
                () => NativePosition(LovePlusLplusSceneObjects.PositionCentimeters(girl)), resource);

        internal static Vector3 NativePosition(float[] position) =>
            new Vector3(-position[0], position[1], position[2]) * .01f;

        internal static LovePlusPerformanceModelCache SharedModelCacheInstance => SharedModelCache;
        internal static LovePlusOriginalTextureCache SharedTextureCacheInstance => SharedTextureCache;
        private const long SharedObjectTextureCacheByteBudget = 32L * 1024L * 1024L;
        private static readonly LovePlusPerformanceModelCache SharedModelCache = new LovePlusPerformanceModelCache(12);
        private static readonly LovePlusOriginalTextureCache SharedTextureCache =
            new LovePlusOriginalTextureCache(SharedObjectTextureCacheByteBudget);

        public static void ReleaseSharedCaches()
        {
            SharedModelCache.Clear();
            SharedTextureCache.Clear();
        }

        internal async Task PrepareModelAsync(string model, Func<Vector3> localPosition, uint resource = 0,
            Action<LovePlusLoadedDebugModel> configure = null, Func<bool> visible = null)
        {
            if(disposed)throw new ObjectDisposedException(nameof(LovePlusLplusSceneObjectPresenter));
            Clear();
            if(model == null)return;
            cancellation=new CancellationTokenSource(); var token=cancellation.Token;
            LovePlusLoadedDebugModel staged=null;
            try
            {
                if(models==null)
                {
                    var (loadedModels, loadedTextures, error) = await Task.Run(() =>
                    {
                        var available = scan ?? LovePlusExternalContentScanner.ScanFast(LovePlusExternalContentRoot.DefaultPath);
                        if (!LovePlusModelDebugLibrary.TryAcquireShared(available, out var sharedModels, out var modelError))
                            return ((LovePlusModelDebugLibrary)null, (LovePlusFashionTextureLibrary)null, modelError);
                        return (sharedModels, LovePlusFashionTextureLibrary.AcquireShared(available.RootPath), (string)null);
                    }, token);
                    if (loadedModels == null) throw new InvalidDataException(error);
                    models = loadedModels;
                    textures = loadedTextures;
                }
                token.ThrowIfCancellationRequested();
                var asset=models.Find(model);
                if(asset?.IsAvailable!=true)throw new InvalidDataException("Original scene object is unavailable: "+model);
                staged=await LovePlusLoadedDebugModel.LoadAsync(
                    asset,parent,parent.gameObject.layer,token,defer,textures,false,
                    modelCache: SharedModelCache, textureCache: SharedTextureCache, productionMode: true);
                token.ThrowIfCancellationRequested();
                configure?.Invoke(staged);
                staged.Container.transform.localPosition=localPosition();
                staged.Container.transform.localRotation=Quaternion.identity;
                staged.Container.transform.localScale=Vector3.one;
                await LovePlusNativeShaderPreparation.PrepareAsync(staged.Renderers, token);
                token.ThrowIfCancellationRequested();
                LovePlusNativeShaderPreparation.WarmupOffscreenRender(staged.Renderers);
                surfaceSubmission=registerSurface?.Invoke(staged.Container);
                loaded=staged;staged=null;CurrentResource=resource;loaded.Container.SetActive(visible?.Invoke() ?? true);
            }
            finally { staged?.Dispose(); }
        }
        public void Clear()
        {
            cancellation?.Cancel();cancellation?.Dispose();cancellation=null;
            surfaceSubmission?.Dispose();surfaceSubmission=null;
            loaded?.Dispose();loaded=null;CurrentResource=0;
        }
        public void Dispose() { if(disposed)return;disposed=true;Clear(); }
    }
}
