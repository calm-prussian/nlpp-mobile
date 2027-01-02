using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using LovePlus.Content;
using LovePlus.Models;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private bool vrCameraActive;
        private bool vrCameraReturnToSkip;
        private int vrCameraSessionGeneration;
        private int vrCameraPoseGeneration;
        private int vrCameraGirlId;

        private LovePlusVrCameraBackdrop vrCameraBackdrop;
        private LovePlusVrCameraUi vrCameraUi;
        private LovePlusVrCameraPoseCatalog vrCameraPoseCatalog;

        // Exact last L+ Mode published visible appearance (clothes, hair, hair color, accessories)
        private string vrLastLplusAppearanceSlot;
        private int vrLastLplusAppearanceGirl = -1;
        private DateTime vrLastLplusAppearanceDate;
        private sbyte vrLastLplusAppearanceActivity = -1;
        private bool vrLastLplusAppearanceHasActivity;
        private LovePlusCoordinateAppearance vrLastLplusAppearance;

        private WebCamTexture vrWebCam;
        private RenderTexture vrWebCamBlitRt;
        private bool vrWebCamHasBlittedFirstFrame;
        private Coroutine vrWebCamStartCoroutine;
        private bool vrCameraPermissionRequestInFlight;
        private float vrWebCamStartedAtRealtime;
        private bool vrWebCamRetriedDefaultResolution;
        private int vrSelectedWebCamIndex;
        private bool vrWebCamIndexInitialized;
        private bool vrWebCamIsFrontFacing;
        private int vrLastCamW;
        private int vrLastCamH;
        private int vrLastCamAngle = -1;
        private bool vrLastCamMirrored;
        private volatile bool vrPendingLaunchAfterPermission;
        private volatile string vrPendingPermissionError;

        private bool vrFlashEnabled;
        private bool vrHardwareTorchActive;
        private string vrLastSavedSystemGalleryUri;

        private byte vrCurrentGuideId = 1;
        private byte vrCurrentPoseIndex;
        private bool vrAppearanceReady;
        private bool vrCaptureInProgress;

        private Coroutine vrFaceTimelineCoroutine;
        private Coroutine vrCaptureCoroutine;

        // Saved world state restored on exit
        private bool vrSavedCameraOrtho;
        private float vrSavedCameraOrthoSize;
        private float vrSavedCameraFov;
        private CameraClearFlags vrSavedCameraClearFlags;
        private Color vrSavedCameraBgColor;
        private Rect vrSavedCameraRect;
        private float vrSavedCameraNear;
        private float vrSavedCameraFar;
        private Vector3 vrSavedCameraPos;
        private Quaternion vrSavedCameraRot;
        private int vrSavedLightingPreset;
        private bool vrSavedBackgroundVisible;
        private bool vrSavedFullBleedVisible;
        private bool vrSavedCharCoordValid;
        private Vector3 vrSavedCharCoordPos;
        private Quaternion vrSavedCharCoordRot;
        private Vector3 vrSavedCharCoordScale;

        // Base camera pose from LovePlusCameraPresentationController + independent pan / model scale / camera focal zoom
        private bool vrHasBaseCameraPose;
        private Vector3 vrBaseCameraPos;
        private Quaternion vrBaseCameraRot = Quaternion.identity;
        private float vrBaseCameraFov = 28f;
        private float vrPanX;
        private float vrPanY;
        private float vrModelScale = 1f;
        private float vrCameraFocalZoom = 1f;
        private bool vrApplyingUserFraming;

        internal bool IsVrCameraActive => vrCameraActive;

        internal void CacheLastLplusAppearanceForVrCamera(
            int girlId,
            DateTime activityDate,
            sbyte activity,
            LovePlusCoordinateAppearance visible,
            string slotOverride = null)
        {
            if (visible == null) return;
            vrLastLplusAppearanceSlot = slotOverride ?? (persistentSession?.SlotName ?? string.Empty);
            vrLastLplusAppearanceGirl = girlId;
            vrLastLplusAppearanceDate = activityDate.Date;
            vrLastLplusAppearanceActivity = activity;
            vrLastLplusAppearanceHasActivity = true;
            vrLastLplusAppearance = visible.Copy();
        }

        internal void CacheLastLplusAppearanceForVrCamera(int girlId, LovePlusCoordinateAppearance visible)
        {
            if (visible == null) return;
            vrLastLplusAppearanceSlot = persistentSession?.SlotName ?? string.Empty;
            vrLastLplusAppearanceGirl = girlId;
            vrLastLplusAppearanceDate = default;
            vrLastLplusAppearanceActivity = -1;
            vrLastLplusAppearanceHasActivity = false;
            vrLastLplusAppearance = visible.Copy();
        }

        internal void ClearVrCameraCachedLplusAppearance()
        {
            vrLastLplusAppearance = null;
            vrLastLplusAppearanceGirl = -1;
            vrLastLplusAppearanceSlot = null;
            vrLastLplusAppearanceDate = default;
            vrLastLplusAppearanceActivity = -1;
            vrLastLplusAppearanceHasActivity = false;
        }

        internal void OpenLoverVrCamera()
        {
            if (vrCameraActive) return;
            var lover = ResolveActiveLoverModeForVrCamera();
            if (!IsExperimentalVrCameraEnabled || lover == null)
            {
                Debug.LogWarning("LOVEPLUS_VR_CAMERA_BLOCKED: requires Lover Mode and Experimental VR Camera toggle.");
                return;
            }

            vrCameraReturnToSkip = loverSettingsFromSkip;
            vrCameraGirlId = Math.Clamp(lover.GirlId, 0, 2);
            vrCameraActive = true;
            vrAppearanceReady = false;
            vrCaptureInProgress = false;
            vrCurrentGuideId = 1;
            vrCurrentPoseIndex = 0;
            vrPanX = 0f;
            vrPanY = 0f;
            vrModelScale = 1f;
            vrCameraFocalZoom = 1f;
            vrFlashEnabled = false;
            vrHardwareTorchActive = false;
            vrWebCamRetriedDefaultResolution = false;
            vrCameraPermissionRequestInFlight = false;
            vrLastSavedSystemGalleryUri = null;
            vrHasBaseCameraPose = false;
            var generation = ++vrCameraSessionGeneration;

            StopLoverInventoryUi();
            if (loverRoomShellRoot != null) loverRoomShellRoot.SetActive(false);
            if (loverHomeRoot != null) loverHomeRoot.SetActive(false);
            if (skipRoot != null) skipRoot.SetActive(false);

            vrSavedFullBleedVisible = fullBleedBackdrop != null && fullBleedBackdrop.activeSelf;
            if (fullBleedBackdrop != null) fullBleedBackdrop.SetActive(false);

            vrSavedBackgroundVisible = backgroundPresentation != null && backgroundPresentation.BackgroundVisible;
            backgroundPresentation?.SetBackgroundVisible(false);

            vrSavedLightingPreset = LovePlusNativeLighting.ScenePreset;
            LovePlusNativeLighting.SetScenePreset(0);

            if (worldCamera != null)
            {
                vrSavedCameraOrtho = worldCamera.orthographic;
                vrSavedCameraOrthoSize = worldCamera.orthographicSize;
                vrSavedCameraFov = worldCamera.fieldOfView;
                vrSavedCameraClearFlags = worldCamera.clearFlags;
                vrSavedCameraBgColor = worldCamera.backgroundColor;
                vrSavedCameraRect = worldCamera.rect;
                vrSavedCameraNear = worldCamera.nearClipPlane;
                vrSavedCameraFar = worldCamera.farClipPlane;
                vrSavedCameraPos = worldCamera.transform.position;
                vrSavedCameraRot = worldCamera.transform.rotation;

                worldCamera.orthographic = false;
                worldCamera.clearFlags = CameraClearFlags.SolidColor;
                worldCamera.backgroundColor = new Color(0.08f, 0.09f, 0.11f, 1f);
                worldCamera.rect = new Rect(0f, 0f, 1f, 1f);
                worldCamera.nearClipPlane = Mathf.Min(0.05f, worldCamera.nearClipPlane);
                worldCamera.farClipPlane = Mathf.Max(25f, worldCamera.farClipPlane);
            }

            if (originalCharacterCoordinateRoot != null)
            {
                vrSavedCharCoordValid = true;
                vrSavedCharCoordPos = originalCharacterCoordinateRoot.localPosition;
                vrSavedCharCoordRot = originalCharacterCoordinateRoot.localRotation;
                vrSavedCharCoordScale = originalCharacterCoordinateRoot.localScale;
                if (characterRoot != null)
                {
                    characterRoot.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                    characterRoot.transform.localScale = Vector3.one;
                }
                originalCharacterCoordinateRoot.localPosition = new Vector3(0f, -1.26f, 0f);
                originalCharacterCoordinateRoot.localRotation = Quaternion.Euler(0f, 180f, 0f);
                originalCharacterCoordinateRoot.localScale = Vector3.one * 1.55f;
            }

            if (cameraPresentation != null)
            {
                var axis = LovePlusCharacterAxes.PresentationAxisFromStoryGirl((uint)vrCameraGirlId);
                cameraPresentation.CharacterAxis = axis;
                cameraPresentation.PoseRendered += HandleVrCameraPoseRendered;
            }

            if (worldCamera != null)
            {
                vrCameraBackdrop = new LovePlusVrCameraBackdrop(worldCamera);
                vrCameraBackdrop.SetVisible(true);
            }

            var uiParent = canvas != null ? canvas.transform : safeAreaRoot;
            vrCameraUi = LovePlusVrCameraUi.Create(
                uiParent,
                uiFont,
                onClose: CloseLoverVrCamera,
                onCapture: CaptureVrCameraPhoto,
                onSwitchLens: SwitchVrWebCamFacing,
                onToggleFlash: ToggleVrCameraFlash,
                onOpenLastPhoto: OpenLastVrPhotoInGallery,
                onRetryCamera: TryEnsureVrWebCamStarted,
                onSelectPose: SelectVrCameraPose,
                onPanDelta: ApplyVrCameraPanDelta,
                onFocalZoomFactor: ApplyVrCameraFocalZoomFactor,
                onModelScaleChanged: ApplyVrCameraModelScale,
                onResetFraming: ResetVrCameraUserFraming,
                playSoundEffect: PlayUiSoundEffect);
            vrCameraUi.transform.SetAsLastSibling();
            vrCameraUi.SetSelectedPose(vrCurrentGuideId, vrCurrentPoseIndex);
            vrCameraUi.SetModelScale(vrModelScale);
            vrCameraUi.SetFlashAvailable(true);
            vrCameraUi.SetFlashEnabled(false);
            vrCameraUi.SetLoadingVisible(true);
            RefreshVrCameraSwitchButtonVisibility();

            TryEnsureVrWebCamStarted();
            _ = PrepareVrCameraHeroineAndPosesAsync(lover, generation);
            Debug.Log($"LOVEPLUS_VR_CAMERA_OPENED: girl={vrCameraGirlId}");
        }

        internal void CloseLoverVrCamera()
        {
            if (!vrCameraActive) return;
            var returnSkip = vrCameraReturnToSkip;
            CleanupVrCameraImmediate();
            if (loverRoomShellRoot != null) loverRoomShellRoot.SetActive(true);
            if (fullBleedBackdrop != null) fullBleedBackdrop.SetActive(true);
            ShowLoverSettingsMenu(returnSkip);
            Debug.Log("LOVEPLUS_VR_CAMERA_CLOSED");
        }

        private void CleanupVrCameraImmediate()
        {
            if (!vrCameraActive && vrCameraUi == null && vrCameraBackdrop == null && vrWebCam == null)
                return;

            DisableVrCameraHardwareTorch();
            vrFlashEnabled = false;
            vrCameraActive = false;
            vrAppearanceReady = false;
            vrCaptureInProgress = false;
            vrCameraSessionGeneration++;
            vrCameraPoseGeneration++;
            vrHasBaseCameraPose = false;
            vrCameraPermissionRequestInFlight = false;
            vrPendingLaunchAfterPermission = false;
            vrPendingPermissionError = null;
            vrWebCamRetriedDefaultResolution = false;

            if (vrFaceTimelineCoroutine != null)
            {
                StopCoroutine(vrFaceTimelineCoroutine);
                vrFaceTimelineCoroutine = null;
            }
            if (vrCaptureCoroutine != null)
            {
                StopCoroutine(vrCaptureCoroutine);
                vrCaptureCoroutine = null;
            }

            if (cameraPresentation != null)
                cameraPresentation.PoseRendered -= HandleVrCameraPoseRendered;

            StopVrWebCam();

            vrCameraBackdrop?.Dispose();
            vrCameraBackdrop = null;

            if (vrCameraUi != null)
            {
                if (Application.isPlaying) Destroy(vrCameraUi.gameObject);
                else DestroyImmediate(vrCameraUi.gameObject);
                vrCameraUi = null;
            }

            scenarioFashionSession?.Deactivate();
            if (vrSavedCharCoordValid && originalCharacterCoordinateRoot != null)
            {
                originalCharacterCoordinateRoot.localPosition = vrSavedCharCoordPos;
                originalCharacterCoordinateRoot.localRotation = vrSavedCharCoordRot;
                originalCharacterCoordinateRoot.localScale = vrSavedCharCoordScale;
                vrSavedCharCoordValid = false;
            }
            if (characterRoot != null)
                characterRoot.SetActive(false);

            LovePlusNativeLighting.SetScenePreset(vrSavedLightingPreset);

            if (worldCamera != null)
            {
                worldCamera.orthographic = vrSavedCameraOrtho;
                worldCamera.orthographicSize = vrSavedCameraOrthoSize;
                worldCamera.fieldOfView = vrSavedCameraFov;
                worldCamera.clearFlags = vrSavedCameraClearFlags;
                worldCamera.backgroundColor = vrSavedCameraBgColor;
                worldCamera.rect = vrSavedCameraRect;
                worldCamera.nearClipPlane = vrSavedCameraNear;
                worldCamera.farClipPlane = vrSavedCameraFar;
                worldCamera.transform.SetPositionAndRotation(vrSavedCameraPos, vrSavedCameraRot);
                worldCamera.ResetAspect();
            }

            if (fullBleedBackdrop != null)
                fullBleedBackdrop.SetActive(vrSavedFullBleedVisible);
            if (backgroundPresentation != null && vrSavedBackgroundVisible)
                backgroundPresentation.SetBackgroundVisible(true);
        }

        private bool HandleVrCameraBackPressed()
        {
            if (!vrCameraActive) return false;
            if (vrCameraUi != null && vrCameraUi.HandleBackAction())
                return true;
            PlayUiSoundEffect(0x0100031bu);
            CloseLoverVrCamera();
            return true;
        }

        private void UpdateVrCamera()
        {
            if (!vrCameraActive) return;

            var permErr = vrPendingPermissionError;
            if (permErr != null)
            {
                vrPendingPermissionError = null;
                vrCameraUi?.ShowToast(permErr, durationSeconds: 0f, showRetryCamera: true);
            }

            if (vrPendingLaunchAfterPermission)
            {
                vrPendingLaunchAfterPermission = false;
                vrWebCamRetriedDefaultResolution = false;
                ScheduleVrWebCamStart(delaySeconds: 0.35f, useDefaultResolution: false);
            }

            if (vrWebCam != null && vrWebCam.isPlaying)
            {
                var w = vrWebCam.width;
                var h = vrWebCam.height;
                var angle = LovePlusVrCameraBackdrop.NormalizeRotationAngle(vrWebCam.videoRotationAngle);
                var mirrored = vrWebCam.videoVerticallyMirrored;
                if (w > 16 && h > 16)
                {
                    var rtRecreated = EnsureVrWebCamBlitRt(w, h);
                    if (vrWebCam.didUpdateThisFrame || !vrWebCamHasBlittedFirstFrame || rtRecreated)
                    {
                        var prevActive = RenderTexture.active;
                        try
                        {
                            Graphics.Blit(vrWebCam, vrWebCamBlitRt);
                        }
                        finally
                        {
                            RenderTexture.active = prevActive;
                        }
                        vrWebCamHasBlittedFirstFrame = true;
                    }

                    if (rtRecreated || w != vrLastCamW || h != vrLastCamH || angle != vrLastCamAngle || mirrored != vrLastCamMirrored)
                    {
                        vrLastCamW = w;
                        vrLastCamH = h;
                        vrLastCamAngle = angle;
                        vrLastCamMirrored = mirrored;
                        vrCameraBackdrop?.SetCameraFeed(vrWebCamBlitRt, angle, mirrored, vrWebCamIsFrontFacing);
                        vrCameraBackdrop?.SetCameraFocalZoom(vrCameraFocalZoom);
                        Debug.Log($"LOVEPLUS_VR_CAMERA_FEED: device={vrWebCam.deviceName}, size={w}x{h}, angle={angle}, mirrored={mirrored}, front={vrWebCamIsFrontFacing}, gfx={SystemInfo.graphicsDeviceType}");
                    }
                }
                else if (!vrWebCamHasBlittedFirstFrame &&
                         !vrWebCamRetriedDefaultResolution &&
                         vrWebCamStartedAtRealtime > 0f &&
                         (Time.realtimeSinceStartup - vrWebCamStartedAtRealtime) >= 3.0f)
                {
                    vrWebCamRetriedDefaultResolution = true;
                    Debug.LogWarning("LOVEPLUS_VR_CAMERA_WATCHDOG: WebCamTexture stalled at <=16px, retrying with default resolution.");
                    ScheduleVrWebCamStart(delaySeconds: 0.25f, useDefaultResolution: true);
                }
            }
        }

        private async Task PrepareVrCameraHeroineAndPosesAsync(LovePlusLoverModeState lover, int generation)
        {
            try
            {
                await Task.Yield();
                if (!IsVrCameraSessionCurrent(generation)) return;

                if (scenarioFashionSession == null)
                {
                    vrCameraUi?.SetLoadingVisible(false);
                    vrCameraUi?.ShowToast("角色渲染会话尚未初始化。", 3.2f);
                    return;
                }

                // 1. Load [tka]963 pose catalog in parallel / background so switching any of the 46 poses is instant.
                var girl = vrCameraGirlId;
                var catalogTask = EnsureVrCameraPoseCatalogAsync(girl);

                // 2. Dress the girlfriend using her EXACT current L+ Mode model, clothes, hairstyle & accessories.
                if (!IsSkipHome && skipSession == null && storyModeSession != null)
                {
                    try { ObserveLoverHomeClock(); }
                    catch (Exception clockError)
                    {
                        Debug.LogWarning("LOVEPLUS_VR_CAMERA_CLOCK_SYNC_SKIPPED: " + clockError.Message);
                    }
                }
                lover = ResolveActiveLoverModeForVrCamera() ?? lover;
                var lplusVisible = ResolveCurrentLplusAppearanceForVrCamera(lover, girl);
                var personality = lover.CharacterType ?? 0;
                var outfit = fashionPresentation?.BuildIsolatedLoverOutfit(
                    (uint)girl,
                    lover.Appearance,
                    lplusVisible,
                    personality);

                if (characterRoot != null)
                    characterRoot.SetActive(true);

                if (outfit != null)
                    await scenarioFashionSession.ApplyFashionStateAsync(outfit);
                else
                    await scenarioFashionSession.ActivateAsync(girl);

                if (!IsVrCameraSessionCurrent(generation)) return;

                await catalogTask;
                if (!IsVrCameraSessionCurrent(generation)) return;

                vrAppearanceReady = true;
                scenarioFashionSession.SetVisible(true);
                scenarioFashionSession.SetFaceTowardCamera(true, 0);
                scenarioFashionSession.SetEyesTowardCamera(true, 0);
                scenarioFashionSession.UnlockFaceColor();

                ApplyVrCameraPose(vrCurrentGuideId, vrCurrentPoseIndex, resetFraming: true);
                vrCameraUi?.SetLoadingVisible(false);
            }
            catch (Exception error)
            {
                Debug.LogWarning("LOVEPLUS_VR_CAMERA_PREPARE_FAILED: " + error);
                if (!IsVrCameraSessionCurrent(generation)) return;
                vrCameraUi?.SetLoadingVisible(false);
                vrCameraUi?.ShowToast("准备女友模型失败：" + error.Message, 3.6f);
            }
        }

        /// <summary>
        /// Resolves the girlfriend's exact current L+ Mode appearance (clothes, hairstyle,
        /// hair color, suntan, accessories) without mutating save state or live fashion state:
        /// 1) Reuses the exact appearance published by L+ Mode while still in the same date &amp; timetable activity.
        /// 2) Otherwise evaluates L+ Mode's current real-time timetable activity &amp; 0x41d7ac(bg=487, mode=1)
        ///    visible projection on isolated clones (using persistentSession.ScenarioState / skipSession.State
        ///    when activeScenarioState is null in Lover Settings) so cold-boot VR Camera matches L+ Mode identically.
        /// </summary>
        private LovePlusCoordinateAppearance ResolveCurrentLplusAppearanceForVrCamera(
            LovePlusLoverModeState lover,
            int girlId)
        {
            var isSkip = IsSkipHome && skipSession?.Progression?.LoverMode?.IsActive == true;
            var activeSlot = isSkip
                ? "skip:" + (persistentSession?.SlotName ?? string.Empty)
                : (persistentSession?.SlotName ?? string.Empty);

            if (vrLastLplusAppearance != null &&
                vrLastLplusAppearanceGirl == girlId &&
                string.Equals(vrLastLplusAppearanceSlot, activeSlot, StringComparison.Ordinal) &&
                !vrLastLplusAppearanceHasActivity)
            {
                return vrLastLplusAppearance.Copy();
            }

            try
            {
                var scenarioState = isSkip
                    ? skipSession.State
                    : (activeScenarioState ?? persistentSession?.ScenarioState);
                var progression = isSkip
                    ? skipSession.Progression
                    : persistentSession?.Progression;
                var profile = isSkip
                    ? (skipSession.Story?.Profile ?? persistentSession?.StoryMode?.Profile)
                    : persistentSession?.StoryMode?.Profile;
                var currentDay = isSkip
                    ? skipSession.Story?.LoverCurrentDay
                    : (storyModeSession?.LoverCurrentDay ?? persistentSession?.StoryMode?.LoverCurrentDay);

                var clock = ReadLplusClock();

                if (lover == null || !lover.CharacterType.HasValue || !lover.Feeling.HasValue ||
                    lover.Appearance == null || lover.FashionRelationship == null ||
                    scenarioState == null || fashionPresentation == null || profile == null)
                {
                    if (vrLastLplusAppearance != null &&
                        vrLastLplusAppearanceGirl == girlId &&
                        string.Equals(vrLastLplusAppearanceSlot, activeSlot, StringComparison.Ordinal) &&
                        vrLastLplusAppearanceDate == clock.Date)
                    {
                        return vrLastLplusAppearance.Copy();
                    }
                    return null;
                }

                var confessionDate = progression?.ProfileConfessionDate ?? lover.RelationshipStartedDate;
                var calendar = lplusCalendar ?? new LovePlusLoverCalendar(profile, confessionDate, girlId);
                bool Day(int query) => calendar.TryIsDay(clock, query, out var val) && val;
                var school = false;
                if (currentDay != null && currentDay.Date == clock.Date)
                {
                    for (var slot = 0; slot < 4; slot++)
                        school |= currentDay.Category(slot) == 12 + girlId;
                }
                var dayKind = LovePlusLplusTimetable.ResolveDayKind(clock, Day, school);
                var timetable = new LovePlusLplusTimetable(
                    girlId,
                    clock,
                    dayKind,
                    time =>
                    {
                        var snowDay = calendar.TryIsDay(time, 59, out var snow) && snow;
                        return LovePlusLoverWeatherResolver.TryResolve(time, snowDay, out var weather, out _)
                            ? weather.Weather
                            : (byte)0;
                    });
                var activity = timetable.ActivityAt(clock);

                if (vrLastLplusAppearance != null &&
                    vrLastLplusAppearanceGirl == girlId &&
                    string.Equals(vrLastLplusAppearanceSlot, activeSlot, StringComparison.Ordinal) &&
                    vrLastLplusAppearanceHasActivity &&
                    vrLastLplusAppearanceDate == clock.Date &&
                    vrLastLplusAppearanceActivity == activity)
                {
                    return vrLastLplusAppearance.Copy();
                }

                var holiday = false;
                foreach (var query in new[] { 115, 121, 127, 111 })
                {
                    if (calendar.TryIsDay(clock, query, out var h))
                        holiday |= h;
                }

                byte itemMask = 0;
                if (!isSkip)
                {
                    var homeMask = LovePlusFashionDisplayCommands.ItemMaskForManager(
                        EnsureHomeScenePresentation().FashionManagerOwner);
                    if (homeMask != null)
                        itemMask = homeMask.Read((uint)girlId);
                }

                var resolved = fashionPresentation.EvaluateIsolatedLplusVisibleAppearance(
                    (uint)girlId,
                    clock,
                    activity,
                    holiday,
                    LovePlusOriginalSchoolHolidayResolver.IsSchoolHoliday(clock),
                    lover,
                    scenarioState,
                    titleSystemState.SpecialClothesAvailable(girlId),
                    itemMask);
                if (resolved != null)
                {
                    CacheLastLplusAppearanceForVrCamera(girlId, clock.Date, activity, resolved, activeSlot);
                }
                return resolved?.Copy();
            }
            catch (Exception error)
            {
                Debug.LogWarning("LOVEPLUS_VR_CAMERA_LPLUS_OUTFIT_FALLBACK: " + error.Message);
                if (vrLastLplusAppearance != null &&
                    vrLastLplusAppearanceGirl == girlId &&
                    string.Equals(vrLastLplusAppearanceSlot, activeSlot, StringComparison.Ordinal))
                {
                    return vrLastLplusAppearance.Copy();
                }
                return null;
            }
        }

        private async Task EnsureVrCameraPoseCatalogAsync(int girlId)
        {
            if (vrCameraPoseCatalog != null && vrCameraPoseCatalog.GirlId == girlId && vrCameraPoseCatalog.LoadedObjectCount > 0)
                return;

            if (!EnsureScriptBankCatalogLoaded())
                return;

            var scan = scriptBankScan;
            var catalog = scriptBankCatalog;
            var openingToken = LovePlusDokodemoDatePlaySession.ResolveOpeningToken(girlId);
            LovePlusFriendConditionDatabase condDb = null;
            try { condDb = LovePlusFriendConditionDatabase.LoadFromResources(); }
            catch { condDb = null; }

            var built = await Task.Run(() =>
            {
                try
                {
                    var loaded = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, openingToken);
                    return new LovePlusVrCameraPoseCatalog(girlId, loaded?.Document, condDb);
                }
                catch (Exception error)
                {
                    Debug.LogWarning("LOVEPLUS_VR_CAMERA_POSE_CATALOG_LOAD_FAILED: " + error.Message);
                    return null;
                }
            });

            if (built != null)
                vrCameraPoseCatalog = built;
        }

        private void SelectVrCameraPose(byte guideId, byte poseIndex)
        {
            if (!vrCameraActive) return;
            vrCurrentGuideId = guideId;
            vrCurrentPoseIndex = poseIndex;
            ApplyVrCameraPose(guideId, poseIndex, resetFraming: false);
        }

        private void ApplyVrCameraPose(byte guideId, byte poseIndex, bool resetFraming)
        {
            if (!vrCameraActive) return;
            var def = LovePlusDokodemoDatePlaySession.GetGuide(guideId);
            vrCurrentGuideId = def.GuideId;
            vrCurrentPoseIndex = (byte)Math.Clamp((int)poseIndex, 0, Math.Max(0, def.PoseCount - 1));
            vrCameraUi?.SetSelectedPose(vrCurrentGuideId, vrCurrentPoseIndex);

            if (resetFraming)
            {
                vrPanX = 0f;
                vrPanY = 0f;
                vrModelScale = 1f;
                vrCameraFocalZoom = 1f;
                vrCameraBackdrop?.SetCameraFocalZoom(1f);
                vrCameraUi?.SetModelScale(1f);
                vrCameraUi?.SetResetFramingVisible(false);
            }

            var poseGen = ++vrCameraPoseGeneration;
            if (vrFaceTimelineCoroutine != null)
            {
                StopCoroutine(vrFaceTimelineCoroutine);
                vrFaceTimelineCoroutine = null;
            }

            if (vrCameraPoseCatalog != null &&
                vrCameraPoseCatalog.GirlId == vrCameraGirlId &&
                vrCameraPoseCatalog.TryResolve(vrCurrentGuideId, vrCurrentPoseIndex, out var recipe))
            {
                _ = ApplyVrCameraPoseRecipeAsync(recipe, vrCameraSessionGeneration, poseGen);
                return;
            }

            if (cameraPresentation != null)
                cameraPresentation.SetPhotographyCamera(0u);
        }

        private async Task ApplyVrCameraPoseRecipeAsync(
            LovePlusVrCameraPoseRecipe recipe,
            int sessionGen,
            int poseGen)
        {
            try
            {
                if (!vrAppearanceReady || scenarioFashionSession == null) return;

                var selectors = recipe.QueuedMotionSelector.HasValue
                    ? new[] { recipe.PrimaryMotionSelector, recipe.QueuedMotionSelector.Value }
                    : new[] { recipe.PrimaryMotionSelector };
                await scenarioFashionSession.PrepareMotionSelectorsAsync(selectors);

                if (!IsVrCameraSessionCurrent(sessionGen) || poseGen != vrCameraPoseGeneration)
                    return;

                if (cameraPresentation != null)
                    cameraPresentation.SetPhotographyCamera(recipe.CameraSelector);

                scenarioFashionSession.SetFaceTowardCamera(true, 0);
                scenarioFashionSession.SetEyesTowardCamera(true, 0);
                scenarioFashionSession.PlayMotion(recipe.PrimaryMotionSelector, queued: false);
                if (recipe.QueuedMotionSelector.HasValue)
                    scenarioFashionSession.PlayMotion(recipe.QueuedMotionSelector.Value, queued: true);

                if (recipe.FaceSteps != null && recipe.FaceSteps.Count > 0)
                {
                    if (vrFaceTimelineCoroutine != null)
                        StopCoroutine(vrFaceTimelineCoroutine);
                    vrFaceTimelineCoroutine = StartCoroutine(
                        RunVrCameraFaceTimeline(recipe.FaceSteps, sessionGen, poseGen));
                }
            }
            catch (Exception error)
            {
                Debug.LogWarning($"LOVEPLUS_VR_CAMERA_POSE_APPLY_FAILED: guide={recipe.GuideId}, pose={recipe.PoseIndex}, err={error.Message}");
            }
        }

        private IEnumerator RunVrCameraFaceTimeline(
            IReadOnlyList<LovePlusVrCameraFaceStep> steps,
            int sessionGen,
            int poseGen)
        {
            for (var i = 0; i < steps.Count; i++)
            {
                var step = steps[i];
                if (step.DelayMilliseconds > 0u)
                {
                    var waitUntil = Time.unscaledTime + step.DelayMilliseconds * 0.001f;
                    while (Time.unscaledTime < waitUntil)
                    {
                        if (!IsVrCameraSessionCurrent(sessionGen) || poseGen != vrCameraPoseGeneration)
                            yield break;
                        yield return null;
                    }
                }
                if (!IsVrCameraSessionCurrent(sessionGen) || poseGen != vrCameraPoseGeneration)
                    yield break;
                scenarioFashionSession?.ApplyFace(step.FaceSelector, queued: false);
            }
            vrFaceTimelineCoroutine = null;
        }

        private void HandleVrCameraPoseRendered()
        {
            if (!vrCameraActive || worldCamera == null || vrApplyingUserFraming)
                return;

            vrBaseCameraPos = worldCamera.transform.position;
            vrBaseCameraRot = worldCamera.transform.rotation;
            vrBaseCameraFov = worldCamera.fieldOfView;
            vrHasBaseCameraPose = true;
            ApplyVrCameraUserFraming();
        }

        private void ApplyVrCameraPanDelta(Vector2 normalizedDelta)
        {
            if (!vrCameraActive) return;
            vrPanX = Mathf.Clamp(vrPanX + normalizedDelta.x, -0.55f, 0.55f);
            vrPanY = Mathf.Clamp(vrPanY + normalizedDelta.y, -0.45f, 0.45f);
            ApplyVrCameraUserFraming();
            UpdateVrCameraResetChip();
        }

        // Two-finger pinch controls ONLY real-world camera focal zoom (1.0x .. 5.0x), leaving heroine size untouched!
        private void ApplyVrCameraFocalZoomFactor(float factor)
        {
            if (!vrCameraActive || factor <= 0f) return;
            vrCameraFocalZoom = Mathf.Clamp(vrCameraFocalZoom * factor, 1.0f, 5.0f);
            vrCameraBackdrop?.SetCameraFocalZoom(vrCameraFocalZoom);
            vrCameraUi?.ShowFocalZoomReadout(vrCameraFocalZoom);
            UpdateVrCameraResetChip();
        }

        // Horizontal scale bar controls ONLY the 3D girlfriend scale (0.5x .. 1.6x)!
        private void ApplyVrCameraModelScale(float scale)
        {
            if (!vrCameraActive) return;
            vrModelScale = Mathf.Clamp(scale, LovePlusVrCameraUi.MinModelScale, LovePlusVrCameraUi.MaxModelScale);
            ApplyVrCameraUserFraming();
            UpdateVrCameraResetChip();
        }

        private void ResetVrCameraUserFraming()
        {
            if (!vrCameraActive) return;
            vrPanX = 0f;
            vrPanY = 0f;
            vrModelScale = 1f;
            vrCameraFocalZoom = 1f;
            vrCameraBackdrop?.SetCameraFocalZoom(1f);
            vrCameraUi?.SetModelScale(1f);
            ApplyVrCameraUserFraming();
            UpdateVrCameraResetChip();
        }

        private void UpdateVrCameraResetChip()
        {
            var modified = Mathf.Abs(vrPanX) > 0.01f ||
                           Mathf.Abs(vrPanY) > 0.01f ||
                           Mathf.Abs(vrModelScale - 1f) > 0.02f ||
                           Mathf.Abs(vrCameraFocalZoom - 1f) > 0.03f;
            vrCameraUi?.SetResetFramingVisible(modified);
        }

        private void ApplyVrCameraUserFraming()
        {
            if (!vrCameraActive || !vrHasBaseCameraPose || worldCamera == null)
                return;

            vrApplyingUserFraming = true;
            try
            {
                var forward = vrBaseCameraRot * Vector3.forward;
                var right = vrBaseCameraRot * Vector3.right;
                var up = vrBaseCameraRot * Vector3.up;

                var subjectPoint = originalCharacterCoordinateRoot != null
                    ? originalCharacterCoordinateRoot.TransformPoint(new Vector3(0f, 1.15f, 0f))
                    : vrBaseCameraPos + forward * 2.2f;
                var baseDist = Mathf.Max(0.4f, Vector3.Dot(subjectPoint - vrBaseCameraPos, forward));
                var scaledDist = baseDist / Mathf.Max(0.35f, vrModelScale);
                var dollyDelta = forward * (baseDist - scaledDist);

                var viewHeight = 2f * scaledDist * Mathf.Tan(Mathf.Clamp(vrBaseCameraFov, 5f, 140f) * 0.5f * Mathf.Deg2Rad);
                var aspect = worldCamera.aspect > 1e-4f ? worldCamera.aspect : (9f / 16f);
                var viewWidth = viewHeight * aspect;

                // Moving the camera left shifts the girlfriend right on screen; moving camera down shifts her up.
                var panOffset = right * (-vrPanX * viewWidth) + up * (-vrPanY * viewHeight);
                worldCamera.transform.SetPositionAndRotation(vrBaseCameraPos + dollyDelta + panOffset, vrBaseCameraRot);
                worldCamera.fieldOfView = vrBaseCameraFov;
            }
            finally
            {
                vrApplyingUserFraming = false;
            }
        }

        // ---- Flash / Torch Control ----

#if UNITY_IOS && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")]
        private static extern int LovePlusVrCameraHasTorch();

        [System.Runtime.InteropServices.DllImport("__Internal")]
        private static extern int LovePlusVrCameraSetTorch(int enabled);

        [System.Runtime.InteropServices.DllImport("__Internal")]
        private static extern int LovePlusOpenIosPhotosApp();
#endif

        private void ToggleVrCameraFlash()
        {
            if (!vrCameraActive) return;
            var next = !vrFlashEnabled;
            vrFlashEnabled = next;
            vrCameraUi?.SetFlashEnabled(next);

            if (!next)
            {
                DisableVrCameraHardwareTorch();
                vrCameraUi?.ShowToast("闪光灯已关闭", 1.4f);
                return;
            }

            if (vrWebCamIsFrontFacing)
            {
                DisableVrCameraHardwareTorch();
                vrCameraUi?.ShowToast("前摄补光灯已开启（拍照时自动补光）", 1.8f);
                return;
            }

            var status = TrySetHardwareTorch(true);
            if (status == "ok")
            {
                vrHardwareTorchActive = true;
                vrCameraUi?.ShowToast("闪光灯已开启", 1.4f);
            }
            else if (status == "in_use")
            {
                vrHardwareTorchActive = false;
                vrCameraUi?.ShowToast("已开启补光模式（当前设备预览占用闪光灯）", 2.0f);
            }
            else
            {
                vrHardwareTorchActive = false;
#if UNITY_EDITOR
                vrCameraUi?.ShowToast("闪光灯已开启（真机生效）", 1.6f);
#else
                vrCameraUi?.ShowToast("当前镜头不支持硬件闪光灯，将使用屏幕补光", 2.0f);
#endif
            }
        }

        private void DisableVrCameraHardwareTorch()
        {
            if (!vrHardwareTorchActive) return;
            vrHardwareTorchActive = false;
            TrySetHardwareTorch(false);
        }

        private static string TrySetHardwareTorch(bool enabled)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var hw = new AndroidJavaClass("dev.loveplus.content.VrCameraHardware");
                return hw.CallStatic<string>("setTorchEnabled", enabled) ?? "unavailable";
            }
            catch (Exception error)
            {
                return "error:" + error.Message;
            }
#elif UNITY_IOS && !UNITY_EDITOR
            try
            {
                var res = LovePlusVrCameraSetTorch(enabled ? 1 : 0);
                return res == 1 ? "ok" : "unavailable";
            }
            catch (Exception error)
            {
                return "error:" + error.Message;
            }
#else
            return "editor";
#endif
        }

        // ---- Open Last Photo in System Gallery (Back returns to game!) ----

        private void OpenLastVrPhotoInGallery()
        {
            if (!vrCameraActive) return;
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!string.IsNullOrEmpty(vrLastSavedSystemGalleryUri))
            {
                try
                {
                    using var gallery = new AndroidJavaClass("dev.loveplus.content.PhotoGallery");
                    if (gallery.CallStatic<bool>("openInGallery", vrLastSavedSystemGalleryUri))
                        return;
                }
                catch (Exception error)
                {
                    Debug.LogWarning("LOVEPLUS_VR_CAMERA_OPEN_GALLERY_FAILED: " + error.Message);
                }
            }
#elif UNITY_IOS && !UNITY_EDITOR
            if (!string.IsNullOrEmpty(vrLastSavedSystemGalleryUri))
            {
                try
                {
                    if (LovePlusOpenIosPhotosApp() == 1)
                        return;
                }
                catch (Exception error)
                {
                    Debug.LogWarning("LOVEPLUS_VR_CAMERA_OPEN_IOS_PHOTOS_FAILED: " + error.Message);
                }
            }
#endif
            vrCameraUi?.OpenPreviewModal();
        }

        // ---- Live Camera (WebCamTexture) Management ----

        private void TryEnsureVrWebCamStarted()
        {
            if (!vrCameraActive) return;
            if (vrWebCamStartCoroutine != null) return;
            if (vrWebCam != null && vrWebCam.isPlaying) return;
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Camera))
            {
                vrCameraPermissionRequestInFlight = true;
                var callbacks = new UnityEngine.Android.PermissionCallbacks();
                callbacks.PermissionGranted += _ =>
                {
                    vrCameraPermissionRequestInFlight = false;
                    vrPendingLaunchAfterPermission = true;
                };
                callbacks.PermissionDenied += _ =>
                {
                    vrCameraPermissionRequestInFlight = false;
                    vrPendingPermissionError = "未授予相机权限，点右侧重试";
                };
                callbacks.PermissionDeniedAndDontAskAgain += _ =>
                {
                    vrCameraPermissionRequestInFlight = false;
                    vrPendingPermissionError = "请在系统设置中开启相机权限";
                };
                vrCameraUi?.ShowToast("正在请求相机权限…", durationSeconds: 0f);
                UnityEngine.Android.Permission.RequestUserPermission(UnityEngine.Android.Permission.Camera, callbacks);
                return;
            }
#endif
            ScheduleVrWebCamStart(delaySeconds: 0f, useDefaultResolution: false);
        }

        private void ScheduleVrWebCamStart(float delaySeconds, bool useDefaultResolution)
        {
            if (!vrCameraActive) return;
            if (vrWebCamStartCoroutine != null)
            {
                StopCoroutine(vrWebCamStartCoroutine);
                vrWebCamStartCoroutine = null;
            }
            StopVrWebCam();
            if (delaySeconds <= 0f)
            {
                StartVrWebCamNow(useDefaultResolution);
                return;
            }
            vrWebCamStartCoroutine = StartCoroutine(
                StartVrWebCamDelayedRoutine(vrCameraSessionGeneration, delaySeconds, useDefaultResolution));
        }

        private IEnumerator StartVrWebCamDelayedRoutine(int sessionGen, float delaySeconds, bool useDefaultResolution)
        {
            try
            {
                yield return new WaitForSecondsRealtime(delaySeconds);
                if (!IsVrCameraSessionCurrent(sessionGen)) yield break;
#if UNITY_ANDROID && !UNITY_EDITOR
                if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Camera))
                {
                    vrWebCamStartCoroutine = null;
                    TryEnsureVrWebCamStarted();
                    yield break;
                }
#endif
                StartVrWebCamNow(useDefaultResolution);
            }
            finally
            {
                if (IsVrCameraSessionCurrent(sessionGen))
                    vrWebCamStartCoroutine = null;
            }
        }

        private bool EnsureVrWebCamBlitRt(int width, int height)
        {
            if (vrWebCamBlitRt != null &&
                vrWebCamBlitRt.width == width &&
                vrWebCamBlitRt.height == height &&
                vrWebCamBlitRt.IsCreated())
            {
                return false;
            }
            ReleaseVrWebCamBlitRt();
            vrWebCamBlitRt = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default)
            {
                name = "LovePlus VR WebCam Blit",
                antiAliasing = 1,
                useMipMap = false,
                autoGenerateMips = false,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };
            vrWebCamBlitRt.Create();
            return true;
        }

        private void ReleaseVrWebCamBlitRt()
        {
            if (vrWebCamBlitRt == null) return;
            vrWebCamBlitRt.Release();
            if (Application.isPlaying) Destroy(vrWebCamBlitRt);
            else DestroyImmediate(vrWebCamBlitRt);
            vrWebCamBlitRt = null;
        }

        private void StartVrWebCamNow(bool useDefaultResolution = false)
        {
            if (!vrCameraActive) return;
            try
            {
                var devices = WebCamTexture.devices;
                RefreshVrCameraSwitchButtonVisibility();
                if (devices == null || devices.Length == 0)
                {
                    vrCameraBackdrop?.ClearCameraFeed();
                    vrCameraUi?.ShowToast("未检测到可用摄像头（仍可调整姿势拍照）", durationSeconds: 3.2f);
                    return;
                }

                if (!vrWebCamIndexInitialized)
                {
                    vrSelectedWebCamIndex = SelectDefaultRearWebCamIndex(devices);
                    vrWebCamIndexInitialized = true;
                }
                vrSelectedWebCamIndex = Math.Clamp(vrSelectedWebCamIndex, 0, devices.Length - 1);
                var chosen = devices[vrSelectedWebCamIndex];
                vrWebCamIsFrontFacing = chosen.isFrontFacing;
                if (vrWebCamIsFrontFacing)
                    DisableVrCameraHardwareTorch();

                StopVrWebCam();
                vrWebCam = useDefaultResolution
                    ? new WebCamTexture(chosen.name)
                    : new WebCamTexture(chosen.name, 1280, 720, 30);
                vrWebCam.Play();
                vrWebCamStartedAtRealtime = Time.realtimeSinceStartup;
                vrWebCamHasBlittedFirstFrame = false;
                vrLastCamW = 0;
                vrLastCamH = 0;
                vrLastCamAngle = -1;
                vrLastCamMirrored = false;
                vrCameraUi?.HideToast();

                if (!vrWebCamIsFrontFacing && vrFlashEnabled)
                {
                    if (TrySetHardwareTorch(true) == "ok")
                        vrHardwareTorchActive = true;
                }
            }
            catch (Exception error)
            {
                StopVrWebCam();
                vrCameraBackdrop?.ClearCameraFeed();
                vrCameraUi?.ShowToast("摄像头启动失败：" + error.Message, durationSeconds: 3.6f, showRetryCamera: true);
            }
        }

        private void SwitchVrWebCamFacing()
        {
            if (!vrCameraActive) return;
            var devices = WebCamTexture.devices;
            if (devices == null || devices.Length <= 1) return;
            DisableVrCameraHardwareTorch();
            vrSelectedWebCamIndex = (vrSelectedWebCamIndex + 1) % devices.Length;
            vrWebCamIndexInitialized = true;
            vrWebCamRetriedDefaultResolution = false;
            vrCameraFocalZoom = 1f;
            vrCameraBackdrop?.SetCameraFocalZoom(1f);
            ScheduleVrWebCamStart(delaySeconds: 0.25f, useDefaultResolution: false);
            UpdateVrCameraResetChip();
        }

        private void RefreshVrCameraSwitchButtonVisibility()
        {
            var devices = WebCamTexture.devices;
            vrCameraUi?.SetMultipleCamerasAvailable(devices != null && devices.Length > 1);
        }

        private static int SelectDefaultRearWebCamIndex(WebCamDevice[] devices)
        {
            if (devices == null || devices.Length == 0) return 0;
            for (var i = 0; i < devices.Length; i++)
                if (!devices[i].isFrontFacing && devices[i].kind == WebCamKind.WideAngle) return i;
            for (var i = 0; i < devices.Length; i++)
                if (!devices[i].isFrontFacing) return i;
            return 0;
        }

        private void StopVrWebCam()
        {
            if (vrWebCamStartCoroutine != null)
            {
                StopCoroutine(vrWebCamStartCoroutine);
                vrWebCamStartCoroutine = null;
            }
            vrLastCamW = 0;
            vrLastCamH = 0;
            vrLastCamAngle = -1;
            vrLastCamMirrored = false;
            vrWebCamHasBlittedFirstFrame = false;
            vrWebCamStartedAtRealtime = 0f;
            vrCameraBackdrop?.ClearCameraFeed();
            if (vrWebCam != null)
            {
                if (vrWebCam.isPlaying) vrWebCam.Stop();
                if (Application.isPlaying) Destroy(vrWebCam);
                else DestroyImmediate(vrWebCam);
                vrWebCam = null;
            }
            ReleaseVrWebCamBlitRt();
        }

        private void SetVrCameraApplicationPaused(bool paused)
        {
            if (!vrCameraActive) return;
            if (paused)
            {
                DisableVrCameraHardwareTorch();
                StopVrWebCam();
            }
            else
            {
                if (vrCameraPermissionRequestInFlight)
                    return;
                vrWebCamRetriedDefaultResolution = false;
                ScheduleVrWebCamStart(delaySeconds: 0.35f, useDefaultResolution: false);
            }
        }

        // ---- Composite Photo Capture & Save (Game Photo Album + Device System Gallery) ----

        internal void CaptureVrCameraPhoto()
        {
            if (!vrCameraActive || vrCaptureInProgress || worldCamera == null)
                return;
            vrCaptureInProgress = true;
            vrCameraUi?.SetCaptureBusy(true);
            vrCaptureCoroutine = StartCoroutine(CaptureVrCameraPhotoRoutine(vrCameraSessionGeneration));
        }

        private IEnumerator CaptureVrCameraPhotoRoutine(int generation)
        {
            try
            {
                // When flash is ON but hardware rear LED is not active (front selfie or HAL-locked),
                // briefly pulse a full-brightness screen fill-light flash right before capture.
                var useScreenFillFlash = vrFlashEnabled && !vrHardwareTorchActive;
                if (useScreenFillFlash)
                {
                    vrCameraUi?.TriggerShutterFlash(1.0f);
                    yield return new WaitForSecondsRealtime(0.12f);
                    if (!IsVrCameraSessionCurrent(generation) || worldCamera == null)
                        yield break;
                }

                audioPresentation?.PlayFrameSynchronizedEffect(0x010005f4u);
                vrCameraUi?.TriggerShutterFlash(0.86f);

                yield return new WaitForEndOfFrame();
                if (!IsVrCameraSessionCurrent(generation) || worldCamera == null)
                    yield break;

                if (!TryRenderVrCompositePixels(
                    out var rawBytes,
                    out var graphicsFormat,
                    out var width,
                    out var height,
                    out var previewTexture))
                {
                    vrCameraUi?.ShowToast("拍照失败，请稍后重试。", 2.8f);
                    yield break;
                }

                vrCameraUi?.SetLastCapturedPhoto(previewTexture, "正在保存照片…");
                var takenAt = LoverLocalNow;
                var girl = vrCameraGirlId;
                var album = PhotoAlbum;

                var encodeTask = Task.Run(() => EncodeCapturedPhotographPng(
                    rawBytes, graphicsFormat, width, height, alphaAlreadyOpaque: true));
                while (!encodeTask.IsCompleted)
                {
                    if (!IsVrCameraSessionCurrent(generation)) yield break;
                    yield return null;
                }

                byte[] pngBytes;
                try
                {
                    pngBytes = encodeTask.GetAwaiter().GetResult();
                }
                catch (Exception error)
                {
                    Debug.LogWarning("LOVEPLUS_VR_CAMERA_ENCODE_FAILED: " + error);
                    vrCameraUi?.ShowToast("照片编码失败：" + error.Message, 3.2f);
                    yield break;
                }

                // 1. Save to active Lover slot's in-game Photo Album (unless full).
                var savedToGameAlbum = false;
                string savedGamePhotoPath = null;
                var saveAlbumTask = Task.Run(() =>
                {
                    if (album.CountCameraPhotographs() >= LovePlusPhotoAlbum.MaxCameraPhotographs)
                        return (LovePlusPhotoRecord)null;
                    return album.Save(pngBytes, takenAt, girl, width, height, source: "vr-camera");
                });
                while (!saveAlbumTask.IsCompleted)
                {
                    if (!IsVrCameraSessionCurrent(generation)) yield break;
                    yield return null;
                }
                try
                {
                    var rec = saveAlbumTask.GetAwaiter().GetResult();
                    if (rec != null)
                    {
                        savedToGameAlbum = true;
                        var found = album.Read();
                        for (var i = 0; i < found.Count; i++)
                        {
                            if (found[i].Record != null && string.Equals(found[i].Record.id, rec.id, StringComparison.Ordinal))
                            {
                                savedGamePhotoPath = found[i].ImagePath;
                                break;
                            }
                        }
                    }
                }
                catch (Exception error)
                {
                    Debug.LogWarning("LOVEPLUS_VR_CAMERA_ALBUM_SAVE_FAILED: " + error.Message);
                }

                // 2. Export directly to the device's system photo gallery and keep the URI so tapping
                //    the circular photo thumbnail opens that photo directly in the phone's Gallery!
                var exportStatus = string.Empty;
                var exportedToSystemGallery = false;
                string exportedGalleryUri = null;
                string tempExportPath = null;
                try
                {
                    var sourceFileForExport = savedGamePhotoPath;
                    if (string.IsNullOrEmpty(sourceFileForExport) || !File.Exists(sourceFileForExport))
                    {
                        tempExportPath = Path.Combine(
                            Application.temporaryCachePath,
                            $"LovePlus_VR_{takenAt:yyyyMMdd_HHmmss}_{Guid.NewGuid():N}.png");
                        File.WriteAllBytes(tempExportPath, pngBytes);
                        sourceFileForExport = tempExportPath;
                    }

#if UNITY_ANDROID && !UNITY_EDITOR
                    var needsLegacyWritePerm = false;
                    try
                    {
                        using var version = new AndroidJavaClass("android.os.Build$VERSION");
                        needsLegacyWritePerm = version.GetStatic<int>("SDK_INT") < 29 &&
                            !UnityEngine.Android.Permission.HasUserAuthorizedPermission(
                                UnityEngine.Android.Permission.ExternalStorageWrite);
                    }
                    catch { needsLegacyWritePerm = false; }

                    if (needsLegacyWritePerm)
                    {
                        var permDone = false;
                        var permGranted = false;
                        var permCb = new UnityEngine.Android.PermissionCallbacks();
                        permCb.PermissionGranted += _ => { permGranted = true; permDone = true; };
                        permCb.PermissionDenied += _ => { permDone = true; };
                        permCb.PermissionDeniedAndDontAskAgain += _ => { permDone = true; };
                        UnityEngine.Android.Permission.RequestUserPermission(
                            UnityEngine.Android.Permission.ExternalStorageWrite, permCb);
                        var deadline = Time.realtimeSinceStartup + 20f;
                        while (!permDone && Time.realtimeSinceStartup < deadline)
                        {
                            if (!IsVrCameraSessionCurrent(generation)) yield break;
                            yield return null;
                        }
                        if (!permGranted)
                        {
                            exportStatus = "未获得存储权限";
                        }
                        else
                        {
                            exportedToSystemGallery = TryExportVrPhotoAndroid(
                                sourceFileForExport, takenAt, out exportedGalleryUri, out exportStatus);
                        }
                    }
                    else
                    {
                        exportedToSystemGallery = TryExportVrPhotoAndroid(
                            sourceFileForExport, takenAt, out exportedGalleryUri, out exportStatus);
                    }
#elif UNITY_IOS && !UNITY_EDITOR
                    var iosRequestId = 0;
                    try
                    {
                        iosRequestId = LovePlusBeginSaveImageToIosPhotos(sourceFileForExport);
                    }
                    catch (Exception error)
                    {
                        exportStatus = error.Message;
                    }
                    if (iosRequestId > 0)
                    {
                        var iosStatus = 0;
                        while ((iosStatus = LovePlusPollIosPhotoSaveStatus(iosRequestId)) == 0)
                        {
                            if (!IsVrCameraSessionCurrent(generation)) yield break;
                            yield return null;
                        }
                        if (iosStatus == 1)
                        {
                            exportedToSystemGallery = true;
                            exportedGalleryUri = "photos-redirect://";
                        }
                        else if (iosStatus == -1)
                        {
                            exportStatus = "未获得系统相册权限";
                        }
                        else
                        {
                            exportStatus = "系统相册写入失败";
                        }
                    }
                    else if (string.IsNullOrEmpty(exportStatus))
                    {
                        exportStatus = "iOS 相册权限配置缺失";
                    }
#else
                    exportStatus = string.Empty;
#endif
                }
                finally
                {
                    if (!string.IsNullOrEmpty(tempExportPath))
                    {
                        try { if (File.Exists(tempExportPath)) File.Delete(tempExportPath); }
                        catch { }
                    }
                }

                if (!IsVrCameraSessionCurrent(generation)) yield break;
                if (exportedToSystemGallery && !string.IsNullOrEmpty(exportedGalleryUri))
                    vrLastSavedSystemGalleryUri = exportedGalleryUri;

                string feedback;
                if (exportedToSystemGallery && savedToGameAlbum)
                    feedback = "已保存到手机相册与游戏相册";
                else if (exportedToSystemGallery)
                    feedback = "已保存到手机相册（游戏相册已满）";
                else if (savedToGameAlbum && string.IsNullOrEmpty(exportStatus))
                    feedback = "已保存到游戏相册";
                else if (savedToGameAlbum)
                    feedback = $"已保存到游戏相册（手机相册：{exportStatus}）";
                else
                    feedback = string.IsNullOrEmpty(exportStatus) ? "照片未能保存" : "照片保存失败：" + exportStatus;

                vrCameraUi?.UpdateLastSavedStatus(feedback);
                vrCameraUi?.ShowToast(feedback, durationSeconds: 2.6f);
                Debug.Log($"LOVEPLUS_VR_CAMERA_CAPTURED: size={width}x{height}, gameAlbum={savedToGameAlbum}, systemGallery={exportedToSystemGallery}");
            }
            finally
            {
                vrCaptureInProgress = false;
                vrCaptureCoroutine = null;
                if (IsVrCameraSessionCurrent(generation))
                    vrCameraUi?.SetCaptureBusy(false);
            }
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        private static bool TryExportVrPhotoAndroid(
            string sourcePath,
            DateTime takenAt,
            out string contentUri,
            out string error)
        {
            contentUri = null;
            error = string.Empty;
            try
            {
                var displayName = $"LovePlus_VR_{takenAt:yyyyMMdd_HHmmss}_{Guid.NewGuid().ToString("N").Substring(0, 6)}.png";
                using var gallery = new AndroidJavaClass("dev.loveplus.content.PhotoGallery");
                contentUri = gallery.CallStatic<string>("export", sourcePath, displayName);
                return !string.IsNullOrEmpty(contentUri);
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }
#endif

        private bool TryRenderVrCompositePixels(
            out byte[] rawBytes,
            out GraphicsFormat graphicsFormat,
            out int width,
            out int height,
            out Texture2D previewTexture)
        {
            rawBytes = null;
            graphicsFormat = GraphicsFormat.R8G8B8A8_UNorm;
            previewTexture = null;

            var cam = worldCamera;
            var screenW = Math.Max(64, cam.pixelWidth > 0 ? cam.pixelWidth : Screen.width);
            var screenH = Math.Max(64, cam.pixelHeight > 0 ? cam.pixelHeight : Screen.height);
            var longEdge = Math.Max(screenW, screenH);
            var scale = longEdge > 1920 ? 1920f / longEdge : 1f;
            width = Math.Max(16, Mathf.RoundToInt(screenW * scale) & ~3);
            height = Math.Max(16, Mathf.RoundToInt(screenH * scale) & ~3);

            RenderTexture target = null;
            Texture2D readback = null;
            var oldTarget = cam.targetTexture;
            var oldActive = RenderTexture.active;
            try
            {
                target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
                cam.targetTexture = target;
                cam.Render();

                RenderTexture.active = target;
                readback = new Texture2D(width, height, TextureFormat.RGBA32, false);
                graphicsFormat = readback.graphicsFormat;
                readback.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                rawBytes = readback.GetRawTextureData<byte>().ToArray();
                ForceOpaqueAlphaInPlace(rawBytes);
                previewTexture = CreateGpuDownsampledPreviewTexture(target, width, height);
                return true;
            }
            catch (Exception error)
            {
                Debug.LogWarning("LOVEPLUS_VR_CAMERA_RENDER_CAPTURE_FAILED: " + error);
                if (previewTexture != null)
                {
                    Destroy(previewTexture);
                    previewTexture = null;
                }
                return false;
            }
            finally
            {
                if (cam != null)
                {
                    cam.targetTexture = oldTarget;
                    cam.ResetAspect();
                }
                RenderTexture.active = oldActive;
                if (target != null) RenderTexture.ReleaseTemporary(target);
                if (readback != null) Destroy(readback);
            }
        }

        private bool IsVrCameraSessionCurrent(int generation) =>
            vrCameraActive && generation == vrCameraSessionGeneration;
    }
}
