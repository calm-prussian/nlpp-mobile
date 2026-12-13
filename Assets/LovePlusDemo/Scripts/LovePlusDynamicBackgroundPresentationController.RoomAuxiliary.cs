using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using LovePlus.Models;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDynamicBackgroundPresentationController
    {
        private LovePlusRoomAuxiliaryPresentation roomAuxiliary;
        private Task roomAuxiliaryLoad;
        private uint? roomAuxiliaryGeneration;
        private uint? roomCameraPlacementGeneration;
        private short? roomCameraSelector;
        private Func<short?> currentCameraSelector;
        private bool roomAuxiliaryModeAfterMainLoad;
        private bool photographyAuxiliaryActive;
        public LovePlusRoomAuxiliaryState RoomAuxiliaryOwner { get; } = new LovePlusRoomAuxiliaryState();
        public bool RoomAuxiliaryReady => roomAuxiliary?.IsReady == true;
        public bool HasVisibleRoomAuxiliary => roomAuxiliary?.IsReady == true && RoomAuxiliaryOwner.IsVisible(0);

        public void BindCurrentCameraSelector(Func<short?> selector) => currentCameraSelector = selector;

        // Original 1d08cc completes the main model, applies current22d8f4 mode,
        // then the asynchronous auxiliary resource callback creates its clones.
        // Call before photography1cf1ac moves the stationary main model.
        public Task PrepareRoomAuxiliaryAsync(DateTime originalClock, uint originalWeather,
            short nativeCameraSelector, int scene9Layer)
        {
            if (!IsReady) throw new InvalidOperationException("Original room main model is not ready.");
            if ((uint)CurrentScene.Native.scene_type >= 9)
            {
                ClearRoomAuxiliary();
                return Task.CompletedTask;
            }
            if (roomAuxiliaryGeneration == generation && roomAuxiliaryLoad != null &&
                roomAuxiliary != null && roomAuxiliary.Route1Layer == scene9Layer)
                return roomAuxiliaryLoad;
            // A direct 22d7a4 publication changes the current camera, but an
            // already constructed room retains its last 1cfea8 mode.
            roomCameraSelector = nativeCameraSelector;
            ApplyRoomCameraPlacementAfterLoad();
            roomAuxiliary?.Dispose();
            roomAuxiliary = new LovePlusRoomAuxiliaryPresentation(RoomAuxiliaryOwner,
                presentationRoot, scene9Layer, resolvedScan, deferAgent,
                route0Layer: gameObject.layer, route0Scene9Queue: true);
            roomAuxiliary.SetNormalRouteSuppressed(photographyAuxiliaryActive);
            roomAuxiliary.SetPresentationVisible(presentationVisible);
            var first = loadedParts.FirstOrDefault(part => part.NativeSlot < 0)?.Container.transform;
            if (first == null) throw new InvalidOperationException("Original room +ac..b8 main transform is missing.");
            roomAuxiliaryGeneration = generation;
            roomAuxiliaryLoad = LoadRoomAuxiliaryAsync(roomAuxiliary, generation, first, originalClock, originalWeather);
            return roomAuxiliaryLoad;
        }

        private Task LoadDefaultRoomAuxiliaryAsync(DateTime originalClock, uint originalWeather,
            System.Threading.CancellationToken cancellationToken)
        {
            if (CurrentScene == null || (uint)CurrentScene.Native.scene_type >= 9)
                return Task.CompletedTask;
            if (roomAuxiliaryGeneration == generation && roomAuxiliaryLoad != null)
                return roomAuxiliaryLoad;
            var first = loadedParts.FirstOrDefault(part => part.NativeSlot < 0)?.Container.transform;
            if (first == null) return Task.CompletedTask;
            cancellationToken.ThrowIfCancellationRequested();
            roomAuxiliary?.Dispose();
            roomAuxiliary = new LovePlusRoomAuxiliaryPresentation(RoomAuxiliaryOwner,
                presentationRoot, LovePlusBackgroundPresentationController.PhotographyAuxiliaryLayer,
                resolvedScan, deferAgent, route0Layer: gameObject.layer, route0Scene9Queue: true);
            roomAuxiliary.SetNormalRouteSuppressed(photographyAuxiliaryActive);
            roomAuxiliary.SetPresentationVisible(false);
            roomAuxiliaryGeneration = generation;
            roomAuxiliaryLoad = LoadRoomAuxiliaryAsync(roomAuxiliary, generation, first, originalClock, originalWeather);
            return roomAuxiliaryLoad;
        }

        private async Task LoadRoomAuxiliaryAsync(LovePlusRoomAuxiliaryPresentation target, uint expectedGeneration,
            Transform first, DateTime clock, uint weather)
        {
            await target.LoadAsync(CurrentScene.Native.scene_type, first, LovePlusRoomAuxiliaryData.Palette(clock, weather));
            if(expectedGeneration==generation && ReferenceEquals(target,roomAuxiliary) && roomAuxiliaryModeAfterMainLoad)
                target.ApplyCurrentModeTransform();
        }

        // Narrow hook at successful LoadSceneAsync completion, after loadedParts
        // are published. The cached selector is from a real camera publication.
        private short? ApplyRoomCameraPlacementAfterLoad(bool allowDuringLoad = false)
        {
            if ((!allowDuringLoad && !IsReady) || CurrentScene == null || (uint)CurrentScene.Native.scene_type >= 9 ||
                roomCameraPlacementGeneration == generation) return null;
            if (!roomCameraSelector.HasValue && currentCameraSelector != null)
                roomCameraSelector = currentCameraSelector();
            if (!roomCameraSelector.HasValue) return null;
            RoomAuxiliaryOwner.Select(CurrentScene.Native.scene_type);
            ApplyRoomCameraMode(roomCameraSelector.Value);
            roomCameraPlacementGeneration = generation;
            return roomCameraSelector;
        }

        public void ObserveDirectRoomCamera(short nativeCameraSelector)
        {
            // If a room is still loading, its 1d08cc constructor will consume
            // the then-current camera. An existing room receives no mode write.
            roomCameraSelector = nativeCameraSelector;
        }

        public void SetRoomAuxiliaryCamera(short nativeCameraSelector)
        {
            roomCameraSelector = nativeCameraSelector;
            if (!IsReady || CurrentScene == null || (uint)CurrentScene.Native.scene_type >= 9) return;
            roomAuxiliaryModeAfterMainLoad = roomCameraPlacementGeneration == generation;
            RoomAuxiliaryOwner.Select(CurrentScene.Native.scene_type);
            ApplyRoomCameraMode(nativeCameraSelector);
            roomCameraPlacementGeneration = generation;
        }

        private void ApplyRoomCameraMode(short selector)
        {
            // SetMode publishes the independent auxiliary rotation/translation matrix;
            // main models additionally receive the native Y rotation field.
            RoomAuxiliaryOwner.SetCameraMode(LovePlusRoomAuxiliaryData.CameraMode(selector));
            if (!LovePlusRoomCameraPlacementData.TryGet(CurrentScene.Native.scene_type,
                RoomAuxiliaryOwner.Mode, out var position, out var yaw)) return;
            foreach (var part in loadedParts)
            {
                if (part.NativeSlot >= 0) continue;
                part.Container.transform.localPosition = new Vector3(-position[0], position[1], position[2]) * .01f;
                part.Container.transform.localRotation = Quaternion.Euler(0, -yaw * Mathf.Rad2Deg, 0);
            }
        }

        public void SetRoomAuxiliaryBackgroundVisible(bool enabled) =>
            RoomAuxiliaryOwner.SetBackgroundVisible(enabled ? 1u : 0u);
        public void SetRoomAuxiliaryScreen(uint route, bool enabled)
        {
            RoomAuxiliaryOwner.SetScreenVisible(route, enabled ? 1u : 0u);
            if (route == 1)
            {
                photographyAuxiliaryActive = enabled;
                roomAuxiliary?.SetNormalRouteSuppressed(enabled);
            }
        }
        public IReadOnlyList<Renderer> GetRoomAuxiliaryDraws(int route) =>
            roomAuxiliary?.OrderedDraws(route) ?? Array.Empty<Renderer>();
        public Transform GetRoomAuxiliaryTransform(int route) => roomAuxiliary?.OwnerTransform(route);
        private void ClearRoomAuxiliary()
        {
            roomAuxiliary?.Dispose();
            roomAuxiliary = null;
            roomAuxiliaryLoad = null;
            roomAuxiliaryGeneration = roomCameraPlacementGeneration = null;
            roomAuxiliaryModeAfterMainLoad = false;
            photographyAuxiliaryActive = false;
            RoomAuxiliaryOwner.Release();
        }
    }
}
