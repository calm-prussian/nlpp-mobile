using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GLTFast;
using LovePlus.Content;
using LovePlus.Models;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LovePlus.Demo
{
    // Two native scene9 clones, distinct from the room's scene8 main model.
    // Caller supplies the real background owner's state and main transform;
    // there is no whole-world renderer discovery or silhouette substitution.
    public sealed class LovePlusRoomAuxiliaryPresentation : IDisposable
    {
        private readonly LovePlusRoomAuxiliaryState state;
        private readonly Transform sceneAnchor;
        private readonly Transform nativeCoordinateSpace;
        private readonly Transform[] leftFactors = new Transform[2];
        private readonly Transform[] rightFactors = new Transform[2];
        private readonly LovePlusContentScanResult scan;
        private readonly IDeferAgent defer;
        private readonly int[] routeLayers = new int[2];
        private readonly bool route0Scene9Queue;
        private readonly LovePlusLoadedDebugModel[] clones = new LovePlusLoadedDebugModel[2];
        private readonly Renderer[][] ordered = new Renderer[2][];
        private CancellationTokenSource cancellation = new CancellationTokenSource();
        private LovePlusModelDebugLibrary models;
        private LovePlusFashionTextureLibrary textures;
        private bool disposed;
        private uint generation;
        private bool modeChangedWhileLoading;
        private bool normalRouteSuppressed;
        private bool presentationVisible = true;
        public bool IsReady { get; private set; }
        public int Route1Layer => routeLayers[1];
        public LovePlusRoomAuxiliaryPresentation(LovePlusRoomAuxiliaryState state, Transform parent,
            int scene9Layer, LovePlusContentScanResult scan = null, IDeferAgent defer = null,
            int? route0Layer = null, bool route0Scene9Queue = false)
        {
            this.state=state ?? throw new ArgumentNullException(nameof(state));
            if(parent==null)throw new ArgumentNullException(nameof(parent));
            if((uint)scene9Layer>=32)throw new ArgumentOutOfRangeException(nameof(scene9Layer));
            if(route0Layer.HasValue&&(uint)route0Layer.Value>=32)throw new ArgumentOutOfRangeException(nameof(route0Layer));
            nativeCoordinateSpace=parent;
            state.ModeTransformRequested+=ApplyModeTransforms;
            // Native clones belong to scene9, not the background's scene8
            // hierarchy: their last visibility setter must remain independent.
            sceneAnchor=new GameObject("Recovered room auxiliary scene9").transform;
            var scene=parent.gameObject.scene;
            if(scene.IsValid()&&scene.isLoaded)SceneManager.MoveGameObjectToScene(sceneAnchor.gameObject,scene);
            routeLayers[0]=route0Layer ?? scene9Layer;
            routeLayers[1]=scene9Layer;
            this.route0Scene9Queue=route0Scene9Queue;
            this.scan=scan;this.defer=defer;state.Changed+=UpdateVisibility;
        }
        public void SetNormalRouteSuppressed(bool suppressed)
        {
            if(normalRouteSuppressed==suppressed)return;
            normalRouteSuppressed=suppressed;
            UpdateVisibility();
        }
        public void SetPresentationVisible(bool visible)
        {
            if(presentationVisible==visible)return;
            presentationVisible=visible;
            UpdateVisibility();
        }
        public async Task LoadAsync(int sceneType, Transform firstStationaryModel, int palette)
        {
            if(disposed)throw new ObjectDisposedException(nameof(LovePlusRoomAuxiliaryPresentation));
            if((uint)palette>=7)throw new ArgumentOutOfRangeException(nameof(palette));
            if(firstStationaryModel==null)throw new ArgumentNullException(nameof(firstStationaryModel));
            Clear();state.Select(sceneType);modeChangedWhileLoading=false;
            if((uint)sceneType>=9||state.ModelResource==0)return;
            var token=cancellation.Token;
            var loadGeneration=generation;
            var source=LovePlusRoomAuxiliaryData.Sources[sceneType];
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
            var asset=models.Find(source.Model);
            if(asset?.IsAvailable!=true)throw new InvalidDataException("Missing original room scene9 model: "+source.Model);
            try
            {
                var textureChanges = LovePlusNativeMaterialState.TextureChanges(source.TexturePackage);
                (LovePlusFashionTextureOverrideData Change, byte[][] Bytes)[] prefetchedChanges = null;
                for(var route=0;route<2;route++)
                {
                    leftFactors[route]=new GameObject("Auxiliary affine left " + route).transform;
                    leftFactors[route].SetParent(sceneAnchor,false);
                    rightFactors[route]=new GameObject("Auxiliary affine right " + route).transform;
                    rightFactors[route].SetParent(leftFactors[route],false);
                    var clone=await LovePlusLoadedDebugModel.LoadAsync(asset,rightFactors[route],routeLayers[route],token,defer,textures,false,
                        modelCache: LovePlusLplusSceneObjectPresenter.SharedModelCacheInstance,
                        textureCache: LovePlusLplusSceneObjectPresenter.SharedTextureCacheInstance,
                        productionMode: true);
                    if(token.IsCancellationRequested){clone.Dispose();token.ThrowIfCancellationRequested();}
                    clones[route]=clone;
                    if (prefetchedChanges == null)
                    {
                        var applicable = textureChanges.Where(clone.HasTexture).ToArray();
                        if (applicable.Length == 0)
                        {
                            prefetchedChanges = Array.Empty<(LovePlusFashionTextureOverrideData, byte[][])>();
                        }
                        else
                        {
                            prefetchedChanges = await Task.Run(() =>
                            {
                                var loadedChanges = new (LovePlusFashionTextureOverrideData, byte[][])[applicable.Length];
                                for (var i = 0; i < applicable.Length; i++)
                                {
                                    token.ThrowIfCancellationRequested();
                                    loadedChanges[i] = (applicable[i], textures.ReadMipChain(applicable[i]));
                                }
                                return loadedChanges;
                            }, token);
                        }
                        token.ThrowIfCancellationRequested();
                    }
                    for (var i = 0; i < prefetchedChanges.Length; i++)
                    {
                        var (change, bytes) = prefetchedChanges[i];
                        if (!clone.HasTexture(change)) continue;
                        if (clone.ApplyNamedTextureOverride(change, bytes) == 0)
                            throw new InvalidDataException("Room auxiliary texture binding disappeared.");
                    }
                    ApplyPalette(clone,palette);
                    if(route==0&&route0Scene9Queue)
                    {
                        foreach(var material in clone.Renderers.SelectMany(r=>r.sharedMaterials).Distinct())
                            if(material!=null)material.renderQueue=(int)UnityEngine.Rendering.RenderQueue.Transparent;
                    }
                    ordered[route]=Ordered(clone,source.Model);
                    CopyTransform(firstStationaryModel,route);
                }
                var allRenderers = clones[0].Renderers.Concat(clones[1].Renderers).ToArray();
                await LovePlusNativeShaderPreparation.PrepareAsync(allRenderers, token);
                token.ThrowIfCancellationRequested();
                LovePlusNativeShaderPreparation.WarmupOffscreenRender(allRenderers);
                state.CompleteClone(0);
                state.CompleteClone(1);
                token.ThrowIfCancellationRequested();
                IsReady=true;
                if(modeChangedWhileLoading)ApplyCurrentModeTransform();
            }
            catch { if(loadGeneration==generation)ClearModels();throw; }
        }
        private static Renderer[] Ordered(LovePlusLoadedDebugModel model,string source)
        {
            var byPrimitive=new Dictionary<(int mesh,int material),Renderer>();
            foreach(var renderer in model.Renderers)
            {
                if(renderer.sharedMaterials.Length!=1||!LovePlusLoadedDebugModel.TryParseSourcePrimitiveIndex(renderer.name,out var mesh)||
                    !int.TryParse(renderer.sharedMaterial.GetTag("LovePlusSourceMaterial",false),out var slot))
                    throw new InvalidDataException("Room auxiliary lost native mesh/material identity.");
                byPrimitive.Add((mesh,slot),renderer);
            }
            var result=LovePlusNativeLighting.ResolveCompositeDrawOrder(new[]{source}).Select(draw=>
                byPrimitive.TryGetValue((draw.Mesh,draw.MaterialSlot),out var renderer)?renderer:
                throw new InvalidDataException("Room auxiliary native draw has no renderer.")).ToArray();
            if(result.Length!=byPrimitive.Count||result.Distinct().Count()!=byPrimitive.Count)
                throw new InvalidDataException("Room auxiliary draw multiplicity differs.");
            return result;
        }
        private static void ApplyPalette(LovePlusLoadedDebugModel clone,int palette)
        {
            foreach(var material in clone.Renderers.SelectMany(r=>r.sharedMaterials).Distinct())
                ApplyMaterialPalette(material, palette);
        }

        internal static void ApplyMaterialPalette(Material material, int palette)
        {
            var values = LovePlusRoomAuxiliaryData.Constants[palette];
            var constants = material.GetVectorArray("_NativeTevConstants");
            if (constants.Length != 6) throw new InvalidDataException("Background model lacks original COMB constants.");
            for (var index = 0; index < 3; index++)
                constants[index] = new Vector4(values[index][0], values[index][1], values[index][2], values[index][3]) / 255f;
            material.SetVectorArray("_NativeTevConstants", constants);
            material.SetColor("_NativeConstant0", constants[0]);
        }
        private void CopyTransform(Transform source,int route)
        {
            // 1d0100 copies main+28's complete world matrix into an independent
            // scene9 clone. Factor into two TRS nodes so affine shear, reflection
            // and nonuniform scale are retained without inheriting visibility.
            SetWorldMatrix(route,source.localToWorldMatrix);
        }
        // Coordinate-system conversion only: preserve the independent native
        // clone matrix, including changes made after its initial main copy.
        public void RebaseCoordinateSpace(Matrix4x4 oldToNewWorld)
        {
            for (var route = 0; route < 2; route++)
                if (clones[route] != null)
                    SetWorldMatrix(route, oldToNewWorld * clones[route].Container.transform.localToWorldMatrix);
        }
        public void ApplyCurrentModeTransform() => ApplyModeTransforms(state.Mode);
        private void ApplyModeTransforms(uint mode)
        {
            modeChangedWhileLoading = true;
            if(!LovePlusRoomCameraPlacementData.TryGet(state.SceneType,mode,out _,out _))return;
            var native=LovePlusRoomCameraPlacementData.NativeMatrices[state.SceneType/3*4+(int)mode];
            var local=Matrix4x4.identity;
            // Convert the original row-major affine matrix from centimetres,
            // reflecting native X into Unity. Keep original sine-table values.
            for(var row=0;row<3;row++)
            for(var column=0;column<4;column++)
                local[row,column]=native[row*4+column]*(row==0?-1:1)*
                    (column==0?-1:1)*(column==3?.01f:1f);
            var world=nativeCoordinateSpace.localToWorldMatrix*local;
            for(var route=0;route<2;route++)if(clones[route]!=null)SetWorldMatrix(route,world);
        }
        private void SetWorldMatrix(int route,Matrix4x4 world)
        {
            var local=sceneAnchor.worldToLocalMatrix*world;
            LovePlusNativeBoneMatrices.Factor(local,out var position,out var left,out var scale,out var right);
            leftFactors[route].localPosition=position;
            leftFactors[route].localRotation=left;
            leftFactors[route].localScale=scale;
            rightFactors[route].localPosition=Vector3.zero;
            rightFactors[route].localRotation=right;
            rightFactors[route].localScale=Vector3.one;
            var destination=clones[route].Container.transform;
            destination.localPosition=Vector3.zero;
            destination.localRotation=Quaternion.identity;
            destination.localScale=Vector3.one;
        }
        private void UpdateVisibility()
        {
            for(var route=0;route<2;route++)if(clones[route]!=null)
                clones[route].Container.SetActive(state.IsVisible(route)&&
                    (route!=0||(!normalRouteSuppressed&&presentationVisible)));
        }
        public IReadOnlyList<Renderer> OrderedDraws(int route)
        {
            if((uint)route>=2)throw new ArgumentOutOfRangeException(nameof(route));
            if(!IsReady||!state.IsVisible(route))return Array.Empty<Renderer>();
            return ordered[route];
        }
        public Transform OwnerTransform(int route)
        {
            if((uint)route>=2)throw new ArgumentOutOfRangeException(nameof(route));
            return clones[route]?.Container.transform;
        }
        public void Clear()
        {
            generation++;
            cancellation.Cancel();cancellation.Dispose();cancellation=new CancellationTokenSource();
            ClearModels();state.Release();
        }
        private void ClearModels()
        {
            IsReady=false;
            for(var route=0;route<2;route++)
            {
                clones[route]?.Dispose();clones[route]=null;ordered[route]=null;
                if(leftFactors[route]!=null)DestroyObject(leftFactors[route].gameObject);
                leftFactors[route]=rightFactors[route]=null;
            }
        }
        private static void DestroyObject(GameObject value)
        {
            if(Application.isPlaying)UnityEngine.Object.Destroy(value);
            else UnityEngine.Object.DestroyImmediate(value);
        }
        public void Dispose()
        {
            if(disposed)return;disposed=true;state.Changed-=UpdateVisibility;state.ModeTransformRequested-=ApplyModeTransforms;
            Clear();cancellation.Dispose();
            // Scene unload can destroy the independent anchor before its owner.
            if(sceneAnchor!=null)DestroyObject(sceneAnchor.gameObject);
        }
    }
}
