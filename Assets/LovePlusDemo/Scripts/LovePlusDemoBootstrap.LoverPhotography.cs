using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusPhotographySession loverPhotography;
        private Button loverPhotographyFinishControl;
        private void RefreshLoverPhotographyFinishControl()
        {
            if (loverPhotographyFinishControl != null)
                loverPhotographyFinishControl.gameObject.SetActive(loverPhotography != null && !loverPhotography.ExitControlRestricted);
        }
        private void RequestLoverPhotographyFinish()
        {
            if (loverPhotography == null || loverPhotography.ExitControlRestricted) return;
            FinishLoverPhotography();
        }
        private LovePlusPhotographyPreview loverPhotographyPreview;
        private Task loverPhotographyAuxiliaryLoading;
        private bool loverPhotographyAuxiliaryEntered;
        private LovePlusPhotographyStudio loverPhotographyStudio;
        private void ApplyLoverPhotographyStudio(LovePlusPhotographyStudio owner)
        {
            loverPhotographyStudio=owner;
            var visual=scenarioFashionSession?.ActiveVisual;
            if(visual==null)return;
            //The Android renderer has one monocular model. Both original outputs
            //and the flat substitute map to it; ordinary on/off remains separate.
            var visible=owner.PrimaryVisible||owner.SecondaryVisible;
            foreach(var renderer in visual.GetComponentsInChildren<Renderer>(true))
                renderer.forceRenderingOff=!visible;
        }
        private Transform loverPhotographyActor;
        private Vector3 loverPhotographyActorPosition;
        private Quaternion loverPhotographyActorRotation;
        private bool loverPhotographyPoseApplied;
        private GameObject loverPhotographyRoot;
        private Text loverPhotographyStatus;
        private Text loverPhotographyCountdown;
        private Coroutine loverPhotographyLoading;
        private Coroutine loverPhotographyTimer;
        private Texture2D loverPhotoPreview;
        private Action loverPhotographyDone;
        private long loverPhotographyPresentationGeneration;
        private LovePlusPhotoAlbum PhotoAlbum
        {
            get
            {
                var sharedLegacy = Path.Combine(gallerySaveRoot, "photographs");
                var isDokodemo = activePlayMode == DemoPlayMode.DokodemoDate && dokodemoDateSession != null;
                if (!isDokodemo && (persistentSession == null || string.IsNullOrWhiteSpace(persistentSession.SlotName)))
                    return new LovePlusPhotoAlbum(sharedLegacy);
                var slot = isDokodemo ? dokodemoDateSession.LoverSaveSlotId : persistentSession.SlotName;
                var activeProgression = isDokodemo ? dokodemoDateSession.Progression : persistentSession.Progression;
                var slotPhotos = Path.Combine(sharedLegacy, slot);
                var imported3dsDir = Path.Combine(gallerySaveRoot, slot + ".3ds");
                var imported3dsPhotos = Path.Combine(imported3dsDir, "photographs");
                var is3dsImported = Directory.Exists(imported3dsDir);
                var loverActive = activeProgression.LoverMode.IsActive;
                // Align with retail LP_PHOTO/NLPPARC_02_02_00..02 per-slot isolation:
                // 3DS-imported slots never mix legacy shared Unity photos; legacy non-3DS
                // slots keep reading their own heroine's pre-isolation photos.
                return LovePlusPhotoAlbum.ForSlot(
                    slotPhotos,
                    is3dsImported ? imported3dsPhotos : null,
                    !is3dsImported && loverActive ? sharedLegacy : null,
                    loverActive ? (int?)activeProgression.LoverMode.GirlId : null);
            }
        }

        /// <summary>
        /// Resolves the in-game capture timestamp per 0x172f28 (+0x4c..0x51):
        /// uses the active Skip / Skip-Date clock in Skip Mode, and LoverLocalNow
        /// (honoring LovePlusLoverClockSynchronizationState offset) in Real-Time Mode.
        /// </summary>
        internal DateTime ResolvePhotographyCaptureClock()
        {
            if (activePlayMode == DemoPlayMode.Skip)
                return CurrentLoverScriptTime ?? skipSession?.ActionClock ?? LoverLocalNow;
            if (activePlayMode == DemoPlayMode.LoverDate && loverDateSession?.Entry.IsSkip == true)
                return CurrentLoverScriptTime ?? LovePlusRenewalDateContext.Clock(loverDateSession);
            return LoverLocalNow;
        }

        private Func<bool> CaptureLoverPhotographyValidity()
        {
            var owner = loverPhotography;
            var runtime = scenarioDriver?.Runtime;
            var generation = loverPhotographyPresentationGeneration;
            return () => owner != null && runtime != null && runtime.Status != ScenarioRuntimeStatus.Faulted &&
                generation == loverPhotographyPresentationGeneration && ReferenceEquals(owner, loverPhotography) &&
                ReferenceEquals(runtime, scenarioDriver?.Runtime);
        }

        private Action GuardLoverPhotographyAction(Action action)
        {
            var current = CaptureLoverPhotographyValidity();
            var runtime = scenarioDriver?.Runtime;
            return () => InvokeLoverPhotographyCallback(current, runtime, action);
        }

        private Action<T> GuardLoverPhotographyCallback<T>(Action<T> action)
        {
            var current = CaptureLoverPhotographyValidity();
            var runtime = scenarioDriver?.Runtime;
            return value => InvokeLoverPhotographyCallback(current, runtime, () => action(value));
        }

        private void InvokeLoverPhotographyCallback(Func<bool> current, ScenarioRuntime runtime, Action action)
        {
            if (!current()) return;
            try { action(); }
            catch (Exception error) { if (current()) ReportLoverPhotographyFailure(runtime, error); }
        }

        private void ReportLoverPhotographyFailure(ScenarioRuntime runtime, Exception error)
        {
            runtime?.ReportExternalFailure(error);
            if (scenarioSessionActive && runtime != null && ReferenceEquals(scenarioDriver?.Runtime, runtime))
            {
                StopLoverPhotography();
                OnScenarioFaulted(error);
            }
        }

        private void PrepareLoverPhotography(LovePlusPhotographySession owner)
        {
            StopLoverPhotography();
            loverPhotography = owner;
            owner.PresentationControlsChanged += RefreshLoverPhotographyFinishControl;
            owner.BindRegisteredWait(CreateRegisteredPhotographyWait);
            loverPhotographyRoot = CreateRectObject("Lover Photography", safeAreaRoot);
            Stretch((RectTransform)loverPhotographyRoot.transform);
            LovePlusUiOverlayLayer.Apply(loverPhotographyRoot, canvas);
            var feedbackPanel = CreateRectObject("Photography Feedback", loverPhotographyRoot.transform);
            var feedbackRect = (RectTransform)feedbackPanel.transform;
            feedbackRect.anchorMin = feedbackRect.anchorMax = new Vector2(.5f, .5f);
            feedbackRect.anchoredPosition = new Vector2(0, -116);
            feedbackRect.sizeDelta = new Vector2(240, 72);
            var feedbackBackground = feedbackPanel.AddComponent<Image>();
            feedbackBackground.color = new Color(1f, .985f, .96f, .82f);
            feedbackBackground.raycastTarget = false;
            loverPhotographyStatus = AddText("Status", loverPhotographyRoot.transform, "准备拍摄", 12, Ink,
                new Vector2(0, -130), new Vector2(240, 42), TextAnchor.MiddleCenter);
            feedbackPanel.SetActive(false);
            storyPhotographyHeader = (RectTransform)CreateRectObject("Camera Top Buttons", loverPhotographyRoot.transform).transform;
            storyPhotographyHeader.anchorMin = new Vector2(0, 1);
            storyPhotographyHeader.anchorMax = Vector2.one;
            storyPhotographyHeader.sizeDelta = Vector2.zero;
            PlaceStoryPhotographyHeader();
            storyPhotographyShutter = CreateStoryCameraButton(storyPhotographyHeader, "Photography Shutter", true,
                "Btn_R_a", "Btn_R_b", "拍照", GuardLoverPhotographyAction(CaptureLoverPhotograph), "Btn_R_c");
            storyPhotographyShutter.interactable = false;
            loverPhotographyFinishControl = CreateStoryCameraButton(storyPhotographyHeader, "Photography Finish", false,
                "Btn_simau_a", "Btn_simau_b", "收起", GuardLoverPhotographyAction(RequestLoverPhotographyFinish));
            RefreshLoverPhotographyFinishControl();
            loverPhotographyCountdown = AddText("Countdown", loverPhotographyRoot.transform, "", 12, Ink,
                new Vector2(0, -98), new Vector2(240, 28), TextAnchor.MiddleCenter);
            loverPhotographyRoot.SetActive(false);
        }
        private ScenarioCommandResult WaitForLoverPhotographyReady(LovePlusPhotographySession owner)
        {
            if (!ReferenceEquals(owner, loverPhotography)) throw new InvalidOperationException("摄影宿主已被替换。");
            var ticket = new ScenarioAsyncTicket(ScenarioTicketKind.Platform, 949, "lover-photography-ready");
            StartPhotographyReadinessWait(owner, ticket, resumeDirectly: true);
            return ScenarioCommandResult.Suspended(ticket);
        }

        private ScenarioAsyncTicket CreateRegisteredPhotographyWait(LovePlusPhotographySession owner, uint native)
        {
            if (!ReferenceEquals(owner, loverPhotography)) throw new InvalidOperationException("摄影宿主已被替换。");
            var ticket = CreateRegisteredPresentationWait(null, null, photography: owner);
            if (ticket == null || !scenarioDriver.Runtime.RegisteredAsyncCommands.Contains(native)) return ticket;
            if (native == 949 && !owner.IsReady)
                StartPhotographyReadinessWait(owner, ticket, resumeDirectly: false);
            else if (native == 950 && !owner.IsEnded)
                StartPhotographyInteractionWait(owner, ticket, resumeDirectly: false);
            return ticket;
        }

        private void StartPhotographyReadinessWait(LovePlusPhotographySession owner, ScenarioAsyncTicket ticket, bool resumeDirectly)
        {
            loverPhotographyLoading = StartCoroutine(WaitLoverPhotographyPresentation(owner, scenarioDriver.Runtime,
                ticket, owner.ResumeValue, CaptureLoverPhotographyValidity(), resumeDirectly));
        }

        private IEnumerator WaitLoverPhotographyPresentation(LovePlusPhotographySession owner,
            ScenarioRuntime runtime, ScenarioAsyncTicket ticket, uint resumeValue, Func<bool> current, bool resumeDirectly)
        {
            //The native caller installs its returned ticket after this callback.
            yield return null;
            while (current() && ReferenceEquals(runtime.PendingTicket, ticket))
            {
                var prepared = false;
                Exception failure = null;
                try { prepared = TryPrepareLoverPhotographyPresentation(owner); }
                catch (Exception error) { failure = error; }
                if (failure != null)
                {
                    if (current()) ReportLoverPhotographyFailure(runtime, failure);
                    yield break;
                }
                if (!current()) yield break;
                if (prepared)
                {
                    loverPhotographyLoading = null;
                    if (resumeDirectly) scenarioDriver.ResumePending(resumeValue);
                    yield break;
                }
                yield return null;
            }
            if (current() && ReferenceEquals(runtime.PendingTicket, ticket)) loverPhotographyLoading = null;
        }

        private bool TryPrepareLoverPhotographyPresentation(LovePlusPhotographySession owner)
        {
            if (worldCamera == null || characterRoot == null || !characterRoot.activeInHierarchy ||
                scenarioFashionSession == null || scenarioFashionSession.IsAppearanceLoading ||
                scenarioFashionSession.IsMotionStartPending || !scenarioFashionSession.HasVisiblePublishedAppearance ||
                backgroundPresentation?.IsLoading == true || cameraPresentation?.IsTransitioning == true) return false;
            cameraPresentation.BeginPhotographyCoordinates();
            backgroundPresentation.BeginNativePhotographyCoordinates();
            if (loverPhotographyAuxiliaryLoading == null)
                loverPhotographyAuxiliaryLoading = backgroundPresentation.PreparePhotographyAuxiliaryAsync(
                    unchecked((short)cameraPresentation.CurrentSelector));
            if (!loverPhotographyAuxiliaryLoading.IsCompleted) return false;
            if (loverPhotographyAuxiliaryLoading.IsFaulted || loverPhotographyAuxiliaryLoading.IsCanceled)
                throw (Exception)loverPhotographyAuxiliaryLoading.Exception ??
                    new OperationCanceledException("Photography room loading was cancelled.");
            if (!loverPhotographyAuxiliaryEntered)
            {
                if (!owner.IsStoryView) backgroundPresentation.BeginPhotographyBackgroundState();
                backgroundPresentation.SetPhotographyAuxiliaryScreen(true);
                loverPhotographyAuxiliaryEntered = true;
            }
            if (owner.Framing != null && !loverPhotographyPoseApplied)
            {
                loverPhotographyActor = scenarioFashionSession.ActiveVisual.transform;
                loverPhotographyActorPosition = loverPhotographyActor.localPosition;
                loverPhotographyActorRotation = loverPhotographyActor.localRotation;
                //1843f0 targets BackgroundModelManager+5c, not the actor.
                backgroundPresentation.BeginPhotographyPlacement(owner.Framing.BackgroundOffset);
                loverPhotographyActor.localRotation = loverPhotographyActorRotation *
                    Quaternion.AngleAxis(-owner.Framing.ActorYawRadians * Mathf.Rad2Deg, Vector3.up);
                cameraPresentation.BeginPhotographyPose(owner.Framing,
                    cameraPresentation.PhotographyNativeOrigin(loverPhotographyActor.position));
                scenarioFashionSession.PlayMotion(owner.InitialMotion, false);
                loverPhotographyPoseApplied = true;
                return false;
            }
            if (loverPhotographyStudio != null) ApplyLoverPhotographyStudio(loverPhotographyStudio);
            if (!owner.IsStoryView && InitializeLoverPhotographyFeedback(owner)) return false;
            BeginLoverPhotographyLens(owner);
            if (!owner.IsStoryView && !IsTravelGalleryPlaying)
            {
                storyPhotographyAlbumCount = PhotoAlbum.CountCameraPhotographs();
                owner.StorageUnavailable = storyPhotographyAlbumCount >= LovePlusPhotoAlbum.MaxCameraPhotographs;
            }
            if (!owner.IsStoryView) ConfigureScriptedPhotographyHud(owner);
            owner.MarkPresentationReady();
            if (!owner.IsStoryView) storyPhotographyShutter.interactable = true;
            var runtime = scenarioDriver.Runtime;
            var current = CaptureLoverPhotographyValidity();
            loverPhotographyPreview = new LovePlusPhotographyPreview(worldCamera, CaptureLoverPhotographyFrameSource(),
                error =>
                {
                    if (!current()) return;
                    if (owner.IsStoryView) FailStoryPhotography(error);
                    else ReportLoverPhotographyFailure(runtime, error);
                }, useViewportOutline: true,
                maxViewportOutlineLongEdge: LovePlusPhotographyPreview.DefaultLiveViewportOutlineMaxLongEdge,
                enableOutline: gameSettings?.EnableCharacterOutline == true);
            loverPhotographyStatus.text = string.Empty;
            return true;
        }
        private Func<LovePlusPhotographyPreview.Frame> CaptureLoverPhotographyFrameSource()
        {
            var fashion = scenarioFashionSession;
            var background = backgroundPresentation;
            return () =>
            {
                // Acquire at the same onPreCull point for live and shutter.
                // PhotographyDraws restores the ordinary character pass state.
                var draws = fashion.PhotographyDraws(out var range, out var plane,
                    background.PhotographyAuxiliaryTransform, background.PhotographyAuxiliaryDraws);
                var sceneObjects = background.SceneObjectRenderers;
                var dateFood = loverDateFoodPresenter?.ActiveRenderers;
                var travelFood = travelFoodPresenter?.ActiveRenderers;
                var lplusObject = lplusSceneObjects?.VisibleObject != null && lplusSceneObjects.VisibleObject.activeInHierarchy
                    ? lplusSceneObjects.VisibleObject.GetComponentsInChildren<Renderer>(false)
                    : Array.Empty<Renderer>();
                var standaloneTable = standaloneLplusTablePresenter?.VisibleObject != null &&
                    standaloneLplusTablePresenter.VisibleObject.activeInHierarchy
                    ? standaloneLplusTablePresenter.VisibleObject.GetComponentsInChildren<Renderer>(false)
                    : Array.Empty<Renderer>();
                var extraCount = (dateFood?.Count ?? 0) + (travelFood?.Count ?? 0) + lplusObject.Length + standaloneTable.Length;
                System.Collections.Generic.IReadOnlyList<Renderer> foreground = sceneObjects;
                if (extraCount > 0)
                {
                    var merged = new System.Collections.Generic.List<Renderer>(sceneObjects.Count + extraCount);
                    if (lplusObject.Length > 0) merged.AddRange(lplusObject);
                    if (standaloneTable.Length > 0) merged.AddRange(standaloneTable);
                    merged.AddRange(sceneObjects);
                    if (dateFood != null && dateFood.Count > 0) merged.AddRange(dateFood);
                    if (travelFood != null && travelFood.Count > 0) merged.AddRange(travelFood);
                    foreground = merged;
                }
                return new LovePlusPhotographyPreview.Frame(draws,
                    LovePlusPhotographySceneDepth.Pass.Perspective(plane, range.x, range.y, 0),
                    foreground);
            };
        }
        private ScenarioCommandResult WaitForLoverPhotography(LovePlusPhotographySession owner)
        {
            if (!ReferenceEquals(owner, loverPhotography)) throw new InvalidOperationException("摄影宿主已被替换。");
            var ticket = new ScenarioAsyncTicket(ScenarioTicketKind.Platform, 950, "lover-photography");
            StartPhotographyInteractionWait(owner, ticket, resumeDirectly: true);
            return ScenarioCommandResult.Suspended(ticket);
        }

        private void StartPhotographyInteractionWait(LovePlusPhotographySession owner, ScenarioAsyncTicket ticket, bool resumeDirectly)
        {
            var runtime = scenarioDriver.Runtime;
            var current = CaptureLoverPhotographyValidity();
            loverPhotographyDone = () =>
            {
                if (resumeDirectly && current() && ReferenceEquals(runtime.PendingTicket, ticket))
                    scenarioDriver.ResumePending(owner.ResumeValue);
            };
            loverPhotographyRoot.SetActive(true);
            loverPhotographyTimer = StartCoroutine(RunLoverPhotography(owner, runtime, current));
        }
        private IEnumerator RunLoverPhotography(LovePlusPhotographySession owner, ScenarioRuntime runtime, Func<bool> current)
        {
            if (loverPhotographyFeedback != null)
            {
                yield return RunLoverPhotographyFeedback(owner, runtime, current);
                yield break;
            }
            var start = Time.realtimeSinceStartupAsDouble;
            // The VM installs native950's returned ticket after this callback.
            // Even a zero-duration task must not finish before that boundary.
            yield return null;
            while (current() && !owner.IsFinished)
            {
                var remaining = Math.Max(0, owner.DurationSeconds - (Time.realtimeSinceStartupAsDouble - start));
                loverPhotographyCountdown.text = $"{Math.Ceiling(remaining)} 秒";
                if (remaining <= 0) { FinishLoverPhotography(); yield break; }
                yield return null;
            }
        }
        private void CaptureLoverPhotograph()
        {
            if (loverPhotography == null || loverPhotographyDone == null) return;
            var owner = loverPhotography;
            var current = CaptureLoverPhotographyValidity();
            if (!current() || !owner.IsReady || owner.IsFinished || loverPhotographyLifecycle?.IsFinishing == true) return;
            if (owner.IsStoryView)
            {
                BeginStoryShutter(owner);
                return;
            }
            var runtime = scenarioDriver.Runtime;
            owner.AcceptPhotographyShutter();
            if (owner.Remaining == 0 || (owner.StorageUnavailable && !IsTravelGalleryPlaying && !owner.HasEventPhotographView))
            {
                loverPhotographyStatus.text = "当前无法继续拍摄。";
                audioPresentation?.PlayFrameSynchronizedEffect(0x0100031d);
                return;
            }
            byte[] rawPixels;
            UnityEngine.Experimental.Rendering.GraphicsFormat rawFormat;
            bool alphaAlreadyOpaque;
            Texture2D thumbnailTexture = null;
            int width, height;
            try
            {
                rawPixels = CaptureLoverPhotographRaw(out width, out height, out rawFormat,
                    retainPreviewTexture: true, out thumbnailTexture,
                    deferOpaqueAlphaFixup: true, out alphaAlreadyOpaque);
            }
            catch (Exception error)
            {
                if (thumbnailTexture != null) Destroy(thumbnailTexture);
                if (current()) ReportLoverPhotographyFailure(runtime, error);
                return;
            }
            //Rendering invokes callbacks. A retired frame cannot publish a
            //file or apply its result to another stage of the same session.
            if (!current())
            {
                if (thumbnailTexture != null) Destroy(thumbnailTexture);
                return;
            }
            try
            {
                loverPhotographyShutterObserved = true;
                PlayStoryPhotographyShutterFeedback();
                ShowStoryPhotographyThumbnail(thumbnailTexture);
                thumbnailTexture = null;
                if (IsTravelGalleryPlaying)
                {
                    if (owner.HasEventPhotographView)
                    {
                        var pngTask = Task.Run(() => EncodeCapturedPhotographPng(
                            rawPixels, rawFormat, width, height, alphaAlreadyOpaque));
                        owner.CaptureEventPhotographAsync(pngTask);
                        if (current())
                        {
                            loverPhotographyStatus.text = "拍摄完成。";
                            RefreshStoryPhotographyFilm(owner);
                            if (storyPhotographyShutter != null) storyPhotographyShutter.interactable = false;
                            FinishLoverPhotography();
                        }
                    }
                    return;
                }
                if (owner.HasEventPhotographView)
                {
                    var pngTask = Task.Run(() => EncodeCapturedPhotographPng(
                        rawPixels, rawFormat, width, height, alphaAlreadyOpaque));
                    // 0x172f28 + 0x170464: buffer frame for 1109:showPhoto AND persist to PhotoAlbum unless album is full (+0xa5 != 0).
                    if (owner.StorageUnavailable)
                    {
                        owner.CaptureEventPhotographAsync(pngTask);
                    }
                    else
                    {
                        owner.BufferEventPhotographPreviewAsync(pngTask);
                        owner.BeginAsyncCapture(out var eventSource, out var eventGirl, out var eventFilter, out var eventBgId);
                        var eventAlbum = PhotoAlbum;
                        var eventClock = ResolvePhotographyCaptureClock();
                        owner.StorageUnavailable = ++storyPhotographyAlbumCount >= LovePlusPhotoAlbum.MaxCameraPhotographs;
                        _ = eventAlbum.EnqueueSave(
                                () => pngTask.GetAwaiter().GetResult(),
                                eventClock, eventGirl, width, height, eventSource, eventFilter, eventBgId)
                            .ContinueWith(task =>
                            {
                                if (task.IsFaulted)
                                    Debug.LogWarning("LOVEPLUS_PHOTOGRAPH_FAILED: " +
                                        (task.Exception?.GetBaseException().Message ?? "async save failed"));
                            });
                    }
                    if (current())
                    {
                        loverPhotographyStatus.text = owner.StorageUnavailable ? "拍摄完成。" : "照片已保存。";
                        RefreshStoryPhotographyFilm(owner);
                        if (storyPhotographyShutter != null) storyPhotographyShutter.interactable = false;
                        FinishLoverPhotography();
                    }
                    return;
                }
                owner.BeginAsyncCapture(out var source, out var girl, out var filterItem, out var backgroundId);
                var album = PhotoAlbum;
                var clock = ResolvePhotographyCaptureClock();
                owner.StorageUnavailable = ++storyPhotographyAlbumCount >= LovePlusPhotoAlbum.MaxCameraPhotographs;
                _ = album.EnqueueSave(
                        () => EncodeCapturedPhotographPng(rawPixels, rawFormat, width, height, alphaAlreadyOpaque),
                        clock, girl, width, height, source, filterItem, backgroundId)
                    .ContinueWith(task =>
                    {
                        if (task.IsFaulted)
                            Debug.LogWarning("LOVEPLUS_PHOTOGRAPH_FAILED: " +
                                (task.Exception?.GetBaseException().Message ?? "async save failed"));
                    });
                if (current())
                {
                    loverPhotographyStatus.text = "照片已保存。";
                    RefreshStoryPhotographyFilm(owner);
                }
            }
            catch (Exception error)
            {
                if (thumbnailTexture != null) Destroy(thumbnailTexture);
                ClearStoryPhotographyThumbnail();
                if (!current()) return;
                Debug.LogWarning("LOVEPLUS_PHOTOGRAPH_FAILED: " + error.Message);
                loverPhotographyStatus.text = "拍摄未完成：" + error.Message;
            }
        }
        private void FinishLoverPhotography()
        {
            if (loverPhotography == null || loverPhotographyDone == null || loverPhotography.IsFinished) return;
            if (!CaptureLoverPhotographyValidity()()) return;
            if (loverPhotography.IsStoryView)
            {
                RequestCloseStoryPhotography();
                return;
            }
            if (loverPhotographyFeedback != null && !loverPhotographyLifecycle.IsCompleted)
            { loverPhotographyLifecycle.RequestFinish(); return; }
            loverPhotography.Finish();
            loverPhotographyRoot.SetActive(false);
            var done = loverPhotographyDone;
            loverPhotographyDone = null;
            done();
        }
        private void StopLoverPhotography()
        {
            if (loverPhotography != null) loverPhotography.PresentationControlsChanged -= RefreshLoverPhotographyFinishControl;
            loverPhotographyFinishControl = null;
            //Invalidate before any resource/event teardown can re-enter UI.
            loverPhotographyPresentationGeneration++;
            if (loverPhotographyRoot != null) loverPhotographyRoot.SetActive(false);
            loverPhotographyPreview?.Dispose();
            loverPhotographyPreview = null;
            backgroundPresentation?.SetPhotographyAuxiliaryScreen(false);
            loverPhotographyAuxiliaryLoading = null;
            loverPhotographyAuxiliaryEntered = false;
            ReleaseLoverPhotographyFeedback();
            EndLoverPhotographyLens();
            cameraPresentation?.EndPhotographyPose();
            if(loverPhotographyActor!=null)
            {
                loverPhotographyActor.localPosition=loverPhotographyActorPosition;
                loverPhotographyActor.localRotation=loverPhotographyActorRotation;
            }
            backgroundPresentation?.EndPhotographyPlacement();
            backgroundPresentation?.EndNativePhotographyCoordinates();
            cameraPresentation?.EndPhotographyCoordinates();
            cameraPresentation?.RefreshViewport();
            loverPhotographyActor=null;loverPhotographyPoseApplied=false;
            if (loverPhotographyLoading != null) { StopCoroutine(loverPhotographyLoading); loverPhotographyLoading = null; }
            if (loverPhotographyTimer != null) { StopCoroutine(loverPhotographyTimer); loverPhotographyTimer = null; }
            if (loverPhotographyRoot != null)
            {
                if (Application.isPlaying) Destroy(loverPhotographyRoot);
                else DestroyImmediate(loverPhotographyRoot);
                loverPhotographyRoot = null;
            }
            scenarioFashionSession?.SetSpecialPhotographyPropsVisible(false);
            ClearStoryPhotographyThumbnail();
            ClearStoryPhotographyHud();
            storyPhotographyShutter = null;
            storyHardwarePressed = false;
            storyHardwareSeconds = 0;
            loverPhotography = null;
            loverPhotographyDone = null;
        }
        private void ClearLoverPhotoPreview()
        {
            ClearAlbumThumbnails();
            if (loverPhotoPreview != null) { Destroy(loverPhotoPreview); loverPhotoPreview = null; }
        }
    }
}
