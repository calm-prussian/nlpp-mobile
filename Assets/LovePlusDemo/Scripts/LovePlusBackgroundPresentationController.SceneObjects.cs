using System;
using System.Threading.Tasks;
using GLTFast;
using LovePlus.Content;
using LovePlus.Models;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusBackgroundPresentationController
    {
        private Transform sceneObjectCoordinates;
        private Transform sceneObjectRoot;
        private LovePlusLplusSceneObjectPresenter sceneObject;
        private LovePlusSceneWeatherEffects sceneWeatherEffects;
        private Task sceneObjectLoad;
        private string sceneObjectModel;
        private int sceneObjectGirl = -1;
        private bool adjustMemoryDeskHeight;
        private Vector3 sceneObjectPosition = Vector3.down * 10f;

        internal void BindSceneObjects(Transform coordinates, LovePlusContentScanResult scan, IDeferAgent deferAgent,
            Func<GameObject, IDisposable> registerSurface = null)
        {
            sceneObjectCoordinates = coordinates;
            sceneObjectRoot = new GameObject("Original background model").transform;
            sceneObjectRoot.gameObject.layer = coordinates.gameObject.layer;
            sceneObject = new LovePlusLplusSceneObjectPresenter(sceneObjectRoot, scan, deferAgent, registerSurface);
            sceneWeatherEffects = new LovePlusSceneWeatherEffects(coordinates, worldCamera);
        }

        internal void SetSceneObjectGirl(int girl, bool memoryReplay = false)
        {
            sceneObjectGirl = girl;
            adjustMemoryDeskHeight = girl == 1;
            sceneObjectPosition = SceneObjectPosition();
            UpdateSceneObject();
        }

        private Vector3 SceneObjectPosition()
        {
            // 14d1fc selects the game's shared three-girl furniture transform.
            if (sceneObjectGirl < 0) return Vector3.down * 10f;
            var position = LovePlusLplusSceneObjects.PositionCentimeters(sceneObjectGirl);
            // The library desk's planar top is at mesh Y=0. In portrait
            // Rinko's seated palm is fully visible, about 5.5 cm above the
            // shared 99.5 cm furniture height. Fit this prop to the contact.
            if (adjustMemoryDeskHeight && sceneObjectModel == "Package_02514/table_009__table_009_00")
                position[1] = 105f;
            return LovePlusLplusSceneObjectPresenter.NativePosition(position);
        }

        private void SelectSceneObject(uint backgroundId)
        {
            if (sceneObject == null) return;
            var model = LovePlusNativeSceneObjects.BackgroundModel(backgroundId);
            if (model == sceneObjectModel) return;
            sceneObjectModel = model;
            sceneObjectPosition = SceneObjectPosition();
            sceneObjectLoad = sceneObject.PrepareModelAsync(model, () => sceneObjectPosition,
                configure: LovePlusNativeSceneObjects.ConfigureMaterials, visible: () => SceneObjectVisible);
            ObserveSceneObjectLoad(sceneObjectLoad);
        }

        private async void ObserveSceneObjectLoad(Task request)
        {
            try { await request; }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                if (this != null && ReferenceEquals(request, sceneObjectLoad))
                {
                    sceneObjectModel = null;
                    Debug.LogException(error, this);
                }
            }
        }

        private bool SceneObjectVisible => backgroundVisible &&
            (!HasStaticBackgroundFadePlane || !IsBackgroundFading && backgroundFadeAmount == 0f);

        internal bool IsSceneObjectLoading => sceneObjectLoad != null && !sceneObjectLoad.IsCompleted;

        internal bool HasVisibleSceneObject => sceneObject?.VisibleObject != null &&
            sceneObject.VisibleObject.activeInHierarchy;

        internal System.Collections.Generic.IReadOnlyList<Renderer> SceneObjectRenderers =>
            HasVisibleSceneObject
                ? sceneObject.VisibleObject.GetComponentsInChildren<Renderer>(false)
                : Array.Empty<Renderer>();

        // The flat school desk meshes start at the edge nearest the actor.
        internal Vector3 SceneObjectRearEdge => sceneObjectCoordinates.TransformPoint(sceneObjectPosition);

        // Conservative front coverage point across the portrait viewport width.
        internal Vector3 SceneObjectFrontEdge => sceneObjectCoordinates.TransformPoint(
            sceneObjectPosition + new Vector3(0f, 0f, LovePlusNativeSceneObjects.FrontCoverageDepthMeters(sceneObjectModel)));

        private void UpdateSceneObject()
        {
            var model = sceneObject?.VisibleObject;
            if (model == null) return;
            sceneObjectRoot.SetPositionAndRotation(sceneObjectCoordinates.position, sceneObjectCoordinates.rotation);
            sceneObjectRoot.localScale = sceneObjectCoordinates.lossyScale;
            model.transform.localPosition = sceneObjectPosition;
            model.SetActive(SceneObjectVisible);
        }
    }
}
