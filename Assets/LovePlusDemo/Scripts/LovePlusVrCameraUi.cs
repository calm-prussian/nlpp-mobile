using System;
using System.Collections.Generic;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>
    /// Modern smartphone camera-style overlay for Experimental VR Photography (Lover Mode only).
    /// All circles, rings, pills, and icons are rendered with analytical SDF / supersampled
    /// anti-aliased textures so edges stay razor-smooth at high mobile DPI without polygon jaggies.
    /// </summary>
    public sealed class LovePlusVrCameraUi : MonoBehaviour
    {
        public static readonly float[] ModelScalePresets = { 0.5f, 0.8f, 1.0f, 1.3f, 1.6f };
        public const float MinModelScale = 0.5f;
        public const float MaxModelScale = 1.6f;

        private static readonly Color32 TopChromeBg = new Color32(0, 0, 0, 36);
        private static readonly Color32 TopChromeFlashOnBg = new Color32(22, 18, 6, 78);
        private static readonly Color32 ScaleBarBg = new Color32(0, 0, 0, 46);
        private static readonly Color32 ScaleActiveChipBg = new Color32(18, 20, 26, 118);
        private static readonly Color32 BottomSideBtnBg = new Color32(16, 18, 24, 72);
        private static readonly Color32 SheetBackgroundColor = new Color32(10, 13, 20, 98);
        private static readonly Color32 SheetHeaderDivider = new Color32(255, 255, 255, 34);
        private static readonly Color32 TileNormalBg = new Color32(255, 255, 255, 22);
        private static readonly Color32 TileSelectedBg = new Color32(119, 242, 246, 52);
        private static readonly Color32 AccentGold = new Color32(255, 216, 77, 255);
        private static readonly Color32 AccentCyan = new Color32(119, 242, 246, 255);
        private static readonly Color32 AccentDarkInk = new Color32(14, 30, 34, 255);

        private static readonly int CircleBorderColorId = Shader.PropertyToID("_BorderColor");
        private static readonly int CircleBorderWidthId = Shader.PropertyToID("_BorderWidth");
        private static readonly int CircleUvScaleOffsetId = Shader.PropertyToID("_UvScaleOffset");

        private Font uiFont;
        private Action onClose;
        private Action onCapture;
        private Action onSwitchLens;
        private Action onToggleFlash;
        private Action onOpenLastPhoto;
        private Action onRetryCamera;
        private Action<byte, byte> onSelectPose;
        private Action<Vector2> onPanDelta;
        private Action<float> onFocalZoomFactor;
        private Action<float> onModelScaleChanged;
        private Action onResetFraming;
        private Action<uint> playSoundEffect;

        private UiSpriteAtlas sprites;
        private Material circlePhotoMaterial;

        private RectTransform safeArea;
        private GameObject gestureLayer;
        private GameObject bottomBarRoot;
        private GameObject modelScaleBarRoot;
        private Button backButton;
        private Button flashButton;
        private Image flashButtonBg;
        private Image flashIconImage;
        private Button switchLensButton;
        private Button resetFramingButton;
        private GameObject focalZoomBadgeRoot;
        private Text focalZoomBadgeLabel;
        private float focalZoomBadgeHideAt;

        private Button shutterButton;
        private RectTransform shutterInnerDisc;
        private Image shutterInnerImage;
        private Button lastPhotoButton;
        private RawImage lastPhotoThumbImage;
        private GameObject lastPhotoEmptyIcon;
        private Button poseTriggerButton;

        // Horizontal girlfriend model scale bar (0.5 / 0.8 / 1 / 1.3 / 1.6)
        private RectTransform scaleBarTrackRect;
        private RectTransform scaleActiveChipRect;
        private Text scaleActiveChipLabel;
        private readonly List<Button> scalePresetButtons = new List<Button>(5);
        private readonly List<Text> scalePresetLabels = new List<Text>(5);
        private float currentModelScale = 1.0f;

        private GameObject poseSheetRoot;
        private Text poseSheetCurrentLabel;
        private RectTransform variantRowRect;
        private RectTransform poseGridViewport;
        private ScrollRect poseGridScroll;
        private readonly List<PoseTileView> poseTiles = new List<PoseTileView>(46);
        private readonly List<Button> variantButtons = new List<Button>(4);
        private readonly List<Image> variantBgs = new List<Image>(4);
        private readonly List<Text> variantLabels = new List<Text>(4);

        private GameObject previewModalRoot;
        private RawImage previewModalImage;
        private AspectRatioFitter previewModalFitter;
        private Text previewModalCaption;

        private Image shutterFlashImage;
        private float flashAlpha;

        private GameObject toastRoot;
        private Text toastLabel;
        private Button toastRetryButton;
        private float toastHideAt;
        private bool toastPersistent;

        private GameObject loadingSpinnerRoot;

        private byte selectedGuideId = 1;
        private byte selectedPoseIndex;
        private bool poseSheetOpen;
        private bool captureBusy;
        private bool flashEnabled;
        private bool multipleCamerasAvailable;
        private Texture2D lastCapturedPreviewTexture;
        private string lastSavedStatusText = string.Empty;

        // Multi-touch pinch state on viewfinder (controls real camera focal zoom).
        private bool pinchActive;
        private float lastPinchDistance;

        private sealed class PoseTileView
        {
            public byte GuideId;
            public Button Button;
            public Image CardBg;
            public Image CardBorder;
            public RawImage Icon;
            public Text NameLabel;
        }

        public bool IsPoseSheetOpen => poseSheetOpen && poseSheetRoot != null && poseSheetRoot.activeSelf;
        public bool IsPreviewModalOpen => previewModalRoot != null && previewModalRoot.activeSelf;
        public byte SelectedGuideId => selectedGuideId;
        public byte SelectedPoseIndex => selectedPoseIndex;
        public bool IsFlashEnabled => flashEnabled;
        public float CurrentModelScale => currentModelScale;

        public static LovePlusVrCameraUi Create(
            Transform parent,
            Font font,
            Action onClose,
            Action onCapture,
            Action onSwitchLens,
            Action onToggleFlash,
            Action onOpenLastPhoto,
            Action onRetryCamera,
            Action<byte, byte> onSelectPose,
            Action<Vector2> onPanDelta,
            Action<float> onFocalZoomFactor,
            Action<float> onModelScaleChanged,
            Action onResetFraming,
            Action<uint> playSoundEffect = null)
        {
            var root = new GameObject("VR Camera UI", typeof(RectTransform));
            root.transform.SetParent(parent, false);
            Stretch((RectTransform)root.transform);

            var ui = root.AddComponent<LovePlusVrCameraUi>();
            ui.uiFont = font;
            ui.onClose = onClose;
            ui.onCapture = onCapture;
            ui.onSwitchLens = onSwitchLens;
            ui.onToggleFlash = onToggleFlash;
            ui.onOpenLastPhoto = onOpenLastPhoto;
            ui.onRetryCamera = onRetryCamera;
            ui.onSelectPose = onSelectPose;
            ui.onPanDelta = onPanDelta;
            ui.onFocalZoomFactor = onFocalZoomFactor;
            ui.onModelScaleChanged = onModelScaleChanged;
            ui.onResetFraming = onResetFraming;
            ui.playSoundEffect = playSoundEffect;
            ui.sprites = UiSpriteAtlas.Create();
            ui.BuildLayout();
            return ui;
        }

        public void SetSelectedPose(byte guideId, byte poseIndex)
        {
            var def = LovePlusDokodemoDatePlaySession.GetGuide(guideId);
            selectedGuideId = def.GuideId;
            selectedPoseIndex = (byte)Math.Clamp((int)poseIndex, 0, Math.Max(0, def.PoseCount - 1));
            RefreshPoseDisplay();
        }

        public void SetMultipleCamerasAvailable(bool available)
        {
            multipleCamerasAvailable = available;
            if (switchLensButton != null)
                switchLensButton.gameObject.SetActive(available);
            UpdateTopRightIconLayout();
        }

        public void SetFlashAvailable(bool available)
        {
            if (flashButton != null)
                flashButton.gameObject.SetActive(available);
            UpdateTopRightIconLayout();
        }

        public void SetFlashEnabled(bool enabled)
        {
            flashEnabled = enabled;
            if (flashButtonBg != null)
                flashButtonBg.color = enabled ? TopChromeFlashOnBg : TopChromeBg;
            if (flashIconImage != null && sprites != null)
            {
                flashIconImage.sprite = enabled ? sprites.FlashOnIcon : sprites.FlashOffIcon;
                flashIconImage.color = enabled ? AccentGold : Color.white;
            }
        }

        public void SetModelScale(float scale)
        {
            currentModelScale = Mathf.Clamp(scale, MinModelScale, MaxModelScale);
            RefreshModelScaleBarVisuals();
        }

        public void ShowFocalZoomReadout(float focalZoom, float durationSeconds = 1.4f)
        {
            if (focalZoomBadgeRoot == null || focalZoomBadgeLabel == null) return;
            focalZoomBadgeLabel.text = $"焦距 {focalZoom:0.0}×";
            focalZoomBadgeRoot.SetActive(true);
            focalZoomBadgeHideAt = Time.unscaledTime + durationSeconds;
            PositionSecondaryTopBadges();
        }

        public void SetResetFramingVisible(bool visible)
        {
            if (resetFramingButton != null)
                resetFramingButton.gameObject.SetActive(visible);
            PositionSecondaryTopBadges();
        }

        public void SetLoadingVisible(bool visible)
        {
            if (loadingSpinnerRoot != null)
                loadingSpinnerRoot.SetActive(visible);
        }

        public void SetCaptureBusy(bool busy)
        {
            captureBusy = busy;
            if (shutterButton != null)
                shutterButton.interactable = !busy;
            if (shutterInnerImage != null)
                shutterInnerImage.color = busy ? new Color32(205, 224, 228, 255) : Color.white;
        }

        public void TriggerShutterFlash(float peakAlpha = 0.86f)
        {
            flashAlpha = Mathf.Clamp01(peakAlpha);
            if (shutterFlashImage != null)
            {
                shutterFlashImage.color = new Color(1f, 1f, 1f, flashAlpha);
                shutterFlashImage.gameObject.SetActive(true);
            }
        }

        public void ShowToast(string message, float durationSeconds = 2.6f, bool showRetryCamera = false)
        {
            if (toastRoot == null || toastLabel == null) return;
            if (string.IsNullOrWhiteSpace(message))
            {
                HideToast();
                return;
            }
            toastLabel.text = message;
            if (toastLabel.transform.parent is RectTransform lblParentRect)
                lblParentRect.offsetMax = new Vector2(showRetryCamera ? -50f : -10f, -2f);
            if (toastRetryButton != null)
                toastRetryButton.gameObject.SetActive(showRetryCamera);
            toastPersistent = durationSeconds <= 0f;
            toastHideAt = toastPersistent ? float.PositiveInfinity : Time.unscaledTime + durationSeconds;
            toastRoot.SetActive(true);
        }

        public void HideToast()
        {
            if (toastRoot != null) toastRoot.SetActive(false);
            toastPersistent = false;
        }

        public void SetLastCapturedPhoto(Texture2D previewTexture, string saveStatusText)
        {
            if (lastCapturedPreviewTexture != null && !ReferenceEquals(lastCapturedPreviewTexture, previewTexture))
            {
                if (Application.isPlaying) Destroy(lastCapturedPreviewTexture);
                else DestroyImmediate(lastCapturedPreviewTexture);
            }
            lastCapturedPreviewTexture = previewTexture;
            lastSavedStatusText = saveStatusText ?? string.Empty;

            var hasPhoto = lastCapturedPreviewTexture != null;
            if (lastPhotoThumbImage != null)
            {
                lastPhotoThumbImage.texture = lastCapturedPreviewTexture;
                lastPhotoThumbImage.gameObject.SetActive(hasPhoto);
                if (hasPhoto && circlePhotoMaterial != null && lastCapturedPreviewTexture.height > 0)
                {
                    var aspect = (float)lastCapturedPreviewTexture.width / lastCapturedPreviewTexture.height;
                    Vector4 crop;
                    if (aspect >= 1f)
                    {
                        var sx = 1f / aspect;
                        crop = new Vector4(sx, 1f, (1f - sx) * 0.5f, 0f);
                    }
                    else
                    {
                        var sy = aspect;
                        crop = new Vector4(1f, sy, 0f, (1f - sy) * 0.5f);
                    }
                    circlePhotoMaterial.SetVector(CircleUvScaleOffsetId, crop);
                }
            }
            if (lastPhotoEmptyIcon != null)
                lastPhotoEmptyIcon.SetActive(!hasPhoto);

            if (previewModalImage != null)
                previewModalImage.texture = lastCapturedPreviewTexture;
            if (previewModalFitter != null && hasPhoto && lastCapturedPreviewTexture.height > 0)
            {
                previewModalFitter.aspectRatio =
                    (float)lastCapturedPreviewTexture.width / lastCapturedPreviewTexture.height;
            }
            if (previewModalCaption != null)
                previewModalCaption.text = lastSavedStatusText;
        }

        public void UpdateLastSavedStatus(string saveStatusText)
        {
            lastSavedStatusText = saveStatusText ?? string.Empty;
            if (previewModalCaption != null)
                previewModalCaption.text = lastSavedStatusText;
        }

        public void OpenPreviewModal()
        {
            if (previewModalRoot == null || lastCapturedPreviewTexture == null) return;
            previewModalRoot.SetActive(true);
            previewModalRoot.transform.SetAsLastSibling();
        }

        public void ClosePreviewModal()
        {
            if (previewModalRoot == null) return;
            playSoundEffect?.Invoke(0x0100031bu);
            previewModalRoot.SetActive(false);
        }

        public void SetPoseSheetOpen(bool open)
        {
            poseSheetOpen = open;
            if (poseSheetRoot != null)
                poseSheetRoot.SetActive(open);
            if (bottomBarRoot != null)
                bottomBarRoot.SetActive(!open);
            if (modelScaleBarRoot != null)
                modelScaleBarRoot.SetActive(!open);
            if (open && focalZoomBadgeRoot != null)
                focalZoomBadgeRoot.SetActive(false);
            if (open)
                RefreshPoseDisplay();
        }

        public bool HandleBackAction()
        {
            if (IsPreviewModalOpen)
            {
                ClosePreviewModal();
                return true;
            }
            if (IsPoseSheetOpen)
            {
                playSoundEffect?.Invoke(0x0100031bu);
                SetPoseSheetOpen(false);
                return true;
            }
            return false;
        }

        private void Update()
        {
            if (flashAlpha > 0f && shutterFlashImage != null)
            {
                flashAlpha = Mathf.MoveTowards(flashAlpha, 0f, Time.unscaledDeltaTime * 4.2f);
                shutterFlashImage.color = new Color(1f, 1f, 1f, flashAlpha);
                if (flashAlpha <= 0.001f)
                    shutterFlashImage.gameObject.SetActive(false);
            }

            if (toastRoot != null && toastRoot.activeSelf && !toastPersistent && Time.unscaledTime >= toastHideAt)
                toastRoot.SetActive(false);

            if (focalZoomBadgeRoot != null && focalZoomBadgeRoot.activeSelf && Time.unscaledTime >= focalZoomBadgeHideAt)
                focalZoomBadgeRoot.SetActive(false);

            TickViewfinderFocalPinchAndWheel();
        }

        private void TickViewfinderFocalPinchAndWheel()
        {
            if (IsPreviewModalOpen || IsPoseSheetOpen)
            {
                pinchActive = false;
                return;
            }

            if (Input.touchCount >= 2)
            {
                var t0 = Input.GetTouch(0);
                var t1 = Input.GetTouch(1);
                var dist = Vector2.Distance(t0.position, t1.position);
                if (t0.phase == TouchPhase.Began || t1.phase == TouchPhase.Began || !pinchActive)
                {
                    pinchActive = true;
                    lastPinchDistance = Mathf.Max(1f, dist);
                }
                else if (dist > 1f && lastPinchDistance > 1f)
                {
                    var factor = dist / lastPinchDistance;
                    lastPinchDistance = dist;
                    if (Mathf.Abs(factor - 1f) > 0.001f)
                        onFocalZoomFactor?.Invoke(factor);
                }
            }
            else
            {
                pinchActive = false;
            }

            var wheel = Input.mouseScrollDelta.y;
            if (Mathf.Abs(wheel) > 0.01f)
                onFocalZoomFactor?.Invoke(1f + wheel * 0.08f);
        }

        private void OnDestroy()
        {
            if (lastCapturedPreviewTexture != null)
            {
                if (Application.isPlaying) Destroy(lastCapturedPreviewTexture);
                else DestroyImmediate(lastCapturedPreviewTexture);
                lastCapturedPreviewTexture = null;
            }
            if (circlePhotoMaterial != null)
            {
                if (Application.isPlaying) Destroy(circlePhotoMaterial);
                else DestroyImmediate(circlePhotoMaterial);
                circlePhotoMaterial = null;
            }
            sprites?.Dispose();
            sprites = null;
        }

        private void BuildLayout()
        {
            // 1. Full-screen transparent gesture layer behind HUD chrome (drag to position heroine, tap to dismiss sheet).
            gestureLayer = CreateRectObject("VR Camera Gesture Surface", transform);
            Stretch((RectTransform)gestureLayer.transform);
            var gestureHit = gestureLayer.AddComponent<Image>();
            gestureHit.color = Color.clear;
            gestureHit.raycastTarget = true;
            var relay = gestureLayer.AddComponent<ViewfinderGestureRelay>();
            relay.Initialize(
                onTap: () =>
                {
                    if (IsPoseSheetOpen)
                    {
                        playSoundEffect?.Invoke(0x0100031bu);
                        SetPoseSheetOpen(false);
                    }
                },
                onDrag: deltaPixels =>
                {
                    if (pinchActive || Input.touchCount >= 2) return;
                    var w = Mathf.Max(1f, Screen.width);
                    var h = Mathf.Max(1f, Screen.height);
                    onPanDelta?.Invoke(new Vector2(deltaPixels.x / w, deltaPixels.y / h));
                });

            // 2. SafeArea chrome host (NO bottom gray backdrop — full-bleed camera feed edge-to-edge!)
            var safeObj = CreateRectObject("VR Camera Safe Area", transform);
            safeArea = (RectTransform)safeObj.transform;
            Stretch(safeArea);
            safeObj.AddComponent<LovePlusSafeArea>();

            BuildTopBar(safeArea);
            BuildModelScaleBar(safeArea);
            BuildBottomCameraBar(safeArea);
            BuildPosePickerSheet(transform);
            BuildToast(safeArea);
            BuildLoadingSpinner(safeArea);
            BuildShutterFlash(transform);
            BuildPreviewModal(transform);

            SetFlashEnabled(false);
            SetModelScale(1.0f);
            SetPoseSheetOpen(false);
            RefreshPoseDisplay();
        }

        private void BuildTopBar(Transform parent)
        {
            var topBar = CreateRectObject("VR Camera Top Bar", parent);
            var topRect = (RectTransform)topBar.transform;
            topRect.anchorMin = new Vector2(0f, 1f);
            topRect.anchorMax = new Vector2(1f, 1f);
            topRect.pivot = new Vector2(0.5f, 1f);
            topRect.anchoredPosition = new Vector2(0f, -4f);
            topRect.sizeDelta = new Vector2(0f, 26f);

            // Top-left circular Close (×) button tight to top-left corner with light translucent backdrop
            backButton = CreateSmoothCircleIconButton(
                topBar.transform, "VR Camera Back Button",
                new Vector2(14f, 0f), new Vector2(0f, 0.5f), 22f,
                TopChromeBg, sprites.CloseIcon, 10f, Color.white,
                out _, out _,
                () =>
                {
                    playSoundEffect?.Invoke(0x0100031bu);
                    onClose?.Invoke();
                });

            // Top-right Flash toggle icon button (⚡)
            flashButton = CreateSmoothCircleIconButton(
                topBar.transform, "VR Camera Flash Button",
                new Vector2(-40f, 0f), new Vector2(1f, 0.5f), 22f,
                TopChromeBg, sprites.FlashOffIcon, 11.5f, Color.white,
                out flashButtonBg, out flashIconImage,
                () =>
                {
                    playSoundEffect?.Invoke(0x01000319u);
                    onToggleFlash?.Invoke();
                });

            // Top-right Camera Flip icon button (↻, pure icon, zero text)
            switchLensButton = CreateSmoothCircleIconButton(
                topBar.transform, "VR Camera Switch Lens Button",
                new Vector2(-14f, 0f), new Vector2(1f, 0.5f), 22f,
                TopChromeBg, sprites.FlipCameraIcon, 12f, Color.white,
                out _, out _,
                () =>
                {
                    playSoundEffect?.Invoke(0x01000319u);
                    onSwitchLens?.Invoke();
                });
            switchLensButton.gameObject.SetActive(false);
            UpdateTopRightIconLayout();

            // Reset framing pill at top-center (hidden until pan/scale/focal modified)
            var resetObj = CreateRectObject("VR Camera Reset Framing Button", parent);
            var resetRect = (RectTransform)resetObj.transform;
            resetRect.anchorMin = resetRect.anchorMax = resetRect.pivot = new Vector2(0.5f, 1f);
            resetRect.anchoredPosition = new Vector2(0f, -8f);
            resetRect.sizeDelta = new Vector2(52f, 18f);
            var resetBg = CreatePillImage(resetObj, new Color32(0, 0, 0, 52), height: 18f);
            resetFramingButton = resetObj.AddComponent<Button>();
            resetFramingButton.targetGraphic = resetBg;
            resetFramingButton.onClick.AddListener(() =>
            {
                playSoundEffect?.Invoke(0x01000319u);
                onResetFraming?.Invoke();
            });
            CreateLabel(resetObj.transform, "Reset Framing Label", "复位",
                8, FontStyle.Bold, AccentCyan, TextAnchor.MiddleCenter);
            resetObj.SetActive(false);

            // Transient camera focal zoom pill (appears while two-finger pinching camera focal length)
            focalZoomBadgeRoot = CreateRectObject("VR Camera Focal Zoom Badge", parent);
            var zoomBadgeRect = (RectTransform)focalZoomBadgeRoot.transform;
            zoomBadgeRect.anchorMin = zoomBadgeRect.anchorMax = zoomBadgeRect.pivot = new Vector2(0.5f, 1f);
            zoomBadgeRect.anchoredPosition = new Vector2(0f, -8f);
            zoomBadgeRect.sizeDelta = new Vector2(56f, 18f);
            var zoomBadgeBg = CreatePillImage(focalZoomBadgeRoot, new Color32(0, 0, 0, 62), height: 18f);
            zoomBadgeBg.raycastTarget = false;
            focalZoomBadgeLabel = CreateLabel(focalZoomBadgeRoot.transform, "Focal Zoom Label", "焦距 1.0×",
                8, FontStyle.Bold, AccentGold, TextAnchor.MiddleCenter);
            focalZoomBadgeRoot.SetActive(false);
        }

        private void UpdateTopRightIconLayout()
        {
            if (flashButton != null)
            {
                var rect = (RectTransform)flashButton.transform;
                var flipShown = multipleCamerasAvailable && switchLensButton != null && switchLensButton.gameObject.activeSelf;
                rect.anchoredPosition = new Vector2(flipShown ? -40f : -14f, 0f);
            }
        }

        private void PositionSecondaryTopBadges()
        {
            var resetShown = resetFramingButton != null && resetFramingButton.gameObject.activeSelf;
            if (focalZoomBadgeRoot != null)
            {
                var rect = (RectTransform)focalZoomBadgeRoot.transform;
                rect.anchoredPosition = new Vector2(0f, resetShown ? -30f : -8f);
            }
        }

        private void BuildModelScaleBar(Transform parent)
        {
            // Horizontal girlfriend 3D scale selector bar (clean stadium capsule matching Figure 4)
            modelScaleBarRoot = CreateRectObject("VR Camera Model Scale Bar", parent);
            scaleBarTrackRect = (RectTransform)modelScaleBarRoot.transform;
            scaleBarTrackRect.anchorMin = scaleBarTrackRect.anchorMax = scaleBarTrackRect.pivot = new Vector2(0.5f, 0f);
            scaleBarTrackRect.anchoredPosition = new Vector2(0f, 66f);
            scaleBarTrackRect.sizeDelta = new Vector2(146f, 24f);

            var trackBg = CreatePillImage(modelScaleBarRoot, ScaleBarBg, height: 24f);
            trackBg.raycastTarget = true;

            var dragRelay = modelScaleBarRoot.AddComponent<HorizontalScaleBarRelay>();
            dragRelay.Initialize(scaleBarTrackRect, normalizedT =>
            {
                var nextScale = Mathf.Lerp(MinModelScale, MaxModelScale, Mathf.Clamp01(normalizedT));
                ApplyModelScaleFromUi(nextScale, playClick: false);
            });

            // Smooth floating circular badge behind active scale stop
            var activeChipObj = CreateRectObject("Scale Active Chip", modelScaleBarRoot.transform);
            scaleActiveChipRect = (RectTransform)activeChipObj.transform;
            scaleActiveChipRect.anchorMin = scaleActiveChipRect.anchorMax = scaleActiveChipRect.pivot = new Vector2(0.5f, 0.5f);
            scaleActiveChipRect.sizeDelta = new Vector2(21f, 21f);
            var activeChipImg = activeChipObj.AddComponent<Image>();
            activeChipImg.sprite = sprites.Circle;
            activeChipImg.color = ScaleActiveChipBg;
            activeChipImg.raycastTarget = false;

            scaleActiveChipLabel = CreateLabel(activeChipObj.transform, "Scale Active Label", "1×",
                7, FontStyle.Bold, AccentGold, TextAnchor.MiddleCenter);
            scaleActiveChipLabel.resizeTextForBestFit = true;
            scaleActiveChipLabel.resizeTextMinSize = 6;
            scaleActiveChipLabel.resizeTextMaxSize = 8;

            scalePresetButtons.Clear();
            scalePresetLabels.Clear();
            for (var i = 0; i < ModelScalePresets.Length; i++)
            {
                var preset = ModelScalePresets[i];
                var btnObj = CreateRectObject($"VR Camera Model Scale {i}", modelScaleBarRoot.transform);
                var btnRect = (RectTransform)btnObj.transform;
                btnRect.anchorMin = btnRect.anchorMax = btnRect.pivot = new Vector2(0.5f, 0.5f);
                btnRect.anchoredPosition = new Vector2(ScalePresetX(i), 0f);
                btnRect.sizeDelta = new Vector2(26f, 24f);

                var hit = btnObj.AddComponent<Image>();
                hit.color = Color.clear;
                hit.raycastTarget = true;

                var btn = btnObj.AddComponent<Button>();
                btn.targetGraphic = hit;
                btn.transition = Selectable.Transition.None;
                btn.onClick.AddListener(() => ApplyModelScaleFromUi(preset, playClick: true));

                var lbl = CreateLabel(btnObj.transform, "Label", FormatPresetNumber(preset),
                    8, FontStyle.Bold, new Color32(255, 255, 255, 232), TextAnchor.MiddleCenter);
                scalePresetButtons.Add(btn);
                scalePresetLabels.Add(lbl);
            }
        }

        private void ApplyModelScaleFromUi(float scale, bool playClick)
        {
            var clamped = Mathf.Clamp(scale, MinModelScale, MaxModelScale);
            if (playClick)
                playSoundEffect?.Invoke(0x01000319u);
            currentModelScale = clamped;
            RefreshModelScaleBarVisuals();
            onModelScaleChanged?.Invoke(currentModelScale);
        }

        private static float ScalePresetX(int index)
        {
            // 5 stops evenly distributed inside 148u pill: -54, -27, 0, +27, +54
            return (index - 2) * 27f;
        }

        private static string FormatPresetNumber(float value)
        {
            return Mathf.Abs(value - Mathf.Round(value)) < 0.01f
                ? Mathf.RoundToInt(value).ToString()
                : value.ToString("0.0");
        }

        private void RefreshModelScaleBarVisuals()
        {
            if (scaleActiveChipRect == null || scaleActiveChipLabel == null) return;

            var closestIdx = 0;
            var closestDist = float.MaxValue;
            for (var i = 0; i < ModelScalePresets.Length; i++)
            {
                var d = Mathf.Abs(currentModelScale - ModelScalePresets[i]);
                if (d < closestDist)
                {
                    closestDist = d;
                    closestIdx = i;
                }
            }

            // Compute smooth X position along preset stops
            float chipX;
            if (currentModelScale <= ModelScalePresets[0])
            {
                chipX = ScalePresetX(0);
            }
            else if (currentModelScale >= ModelScalePresets[ModelScalePresets.Length - 1])
            {
                chipX = ScalePresetX(ModelScalePresets.Length - 1);
            }
            else
            {
                chipX = 0f;
                for (var i = 0; i < ModelScalePresets.Length - 1; i++)
                {
                    if (currentModelScale >= ModelScalePresets[i] && currentModelScale <= ModelScalePresets[i + 1])
                    {
                        var segT = (currentModelScale - ModelScalePresets[i]) /
                                   Mathf.Max(1e-4f, ModelScalePresets[i + 1] - ModelScalePresets[i]);
                        chipX = Mathf.Lerp(ScalePresetX(i), ScalePresetX(i + 1), segT);
                        break;
                    }
                }
            }

            scaleActiveChipRect.anchoredPosition = new Vector2(chipX, 0f);
            scaleActiveChipLabel.text = FormatPresetNumber(currentModelScale) + "×";

            for (var i = 0; i < scalePresetLabels.Count; i++)
            {
                // Hide underlying preset number when the active floating circle covers it
                var covered = Mathf.Abs(ScalePresetX(i) - chipX) < 12.5f;
                scalePresetLabels[i].gameObject.SetActive(!covered);
            }
        }

        private void BuildBottomCameraBar(Transform parent)
        {
            // Clean, compact smartphone camera bar with ZERO gray background overlay
            bottomBarRoot = CreateRectObject("VR Camera Bottom Bar", parent);
            var barRect = (RectTransform)bottomBarRoot.transform;
            barRect.anchorMin = new Vector2(0f, 0f);
            barRect.anchorMax = new Vector2(1f, 0f);
            barRect.pivot = new Vector2(0.5f, 0f);
            barRect.anchoredPosition = new Vector2(0f, 12f);
            barRect.sizeDelta = new Vector2(0f, 48f);

            // Left: Circular Last Captured Photo Thumbnail (30x30 smooth AA circle, matching reference Figure 2)
            var thumbHost = CreateRectObject("VR Camera Last Photo Button", bottomBarRoot.transform);
            var thumbRect = (RectTransform)thumbHost.transform;
            thumbRect.anchorMin = thumbRect.anchorMax = thumbRect.pivot = new Vector2(0.5f, 0.5f);
            thumbRect.anchoredPosition = new Vector2(-68f, 0f);
            thumbRect.sizeDelta = new Vector2(30f, 30f);

            var thumbCircleBg = thumbHost.AddComponent<Image>();
            thumbCircleBg.sprite = sprites.Circle;
            thumbCircleBg.color = BottomSideBtnBg;
            lastPhotoButton = thumbHost.AddComponent<Button>();
            lastPhotoButton.targetGraphic = thumbCircleBg;
            lastPhotoButton.onClick.AddListener(() =>
            {
                if (lastCapturedPreviewTexture == null) return;
                playSoundEffect?.Invoke(0x01000319u);
                if (onOpenLastPhoto != null) onOpenLastPhoto();
                else OpenPreviewModal();
            });

            // Thin subtle outer ring for empty state
            var emptyRingObj = CreateRectObject("Empty Photo Ring", thumbHost.transform);
            Stretch((RectTransform)emptyRingObj.transform);
            var emptyRingImg = emptyRingObj.AddComponent<Image>();
            emptyRingImg.sprite = sprites.ThinRing;
            emptyRingImg.color = new Color32(255, 255, 255, 110);
            emptyRingImg.raycastTarget = false;

            lastPhotoEmptyIcon = CreateRectObject("Empty Photo Icon", thumbHost.transform);
            var emptyIconRect = (RectTransform)lastPhotoEmptyIcon.transform;
            emptyIconRect.anchorMin = emptyIconRect.anchorMax = emptyIconRect.pivot = new Vector2(0.5f, 0.5f);
            emptyIconRect.sizeDelta = new Vector2(14f, 14f);
            var emptyIconImg = lastPhotoEmptyIcon.AddComponent<Image>();
            emptyIconImg.sprite = sprites.EmptyPhotoIcon;
            emptyIconImg.color = new Color32(255, 255, 255, 200);
            emptyIconImg.raycastTarget = false;

            var thumbImgObj = CreateRectObject("Thumb Image", thumbHost.transform);
            Stretch((RectTransform)thumbImgObj.transform);
            lastPhotoThumbImage = thumbImgObj.AddComponent<RawImage>();
            lastPhotoThumbImage.raycastTarget = false;
            var circleShader = Resources.Load<Shader>("VrCameraCircleImage") ??
                               Shader.Find("LovePlusDemo/Shaders/VrCameraCircleImage");
            if (circleShader != null)
            {
                circlePhotoMaterial = new Material(circleShader)
                {
                    name = "LovePlus VR Camera Circle Thumb Mat",
                    hideFlags = HideFlags.HideAndDontSave,
                };
                circlePhotoMaterial.SetColor(CircleBorderColorId, new Color(1f, 1f, 1f, 0.92f));
                circlePhotoMaterial.SetFloat(CircleBorderWidthId, 0.045f);
                circlePhotoMaterial.SetVector(CircleUvScaleOffsetId, new Vector4(1f, 1f, 0f, 0f));
                lastPhotoThumbImage.material = circlePhotoMaterial;
            }
            lastPhotoThumbImage.gameObject.SetActive(false);

            // Center: Razor-smooth Compact White Phone Shutter Button (44x44 outer AA ring + 35x35 solid white AA disc)
            var shutterObj = CreateRectObject("VR Camera Shutter Button", bottomBarRoot.transform);
            var shutterRect = (RectTransform)shutterObj.transform;
            shutterRect.anchorMin = shutterRect.anchorMax = shutterRect.pivot = new Vector2(0.5f, 0.5f);
            shutterRect.anchoredPosition = Vector2.zero;
            shutterRect.sizeDelta = new Vector2(44f, 44f);

            var outerRingImg = shutterObj.AddComponent<Image>();
            outerRingImg.sprite = sprites.ShutterRing;
            outerRingImg.color = Color.white;

            var innerObj = CreateRectObject("Shutter Inner Disc", shutterObj.transform);
            shutterInnerDisc = (RectTransform)innerObj.transform;
            shutterInnerDisc.anchorMin = shutterInnerDisc.anchorMax = shutterInnerDisc.pivot = new Vector2(0.5f, 0.5f);
            shutterInnerDisc.anchoredPosition = Vector2.zero;
            shutterInnerDisc.sizeDelta = new Vector2(35f, 35f);
            shutterInnerImage = innerObj.AddComponent<Image>();
            shutterInnerImage.sprite = sprites.Circle;
            shutterInnerImage.color = Color.white;
            shutterInnerImage.raycastTarget = false;

            shutterButton = shutterObj.AddComponent<Button>();
            shutterButton.targetGraphic = outerRingImg;
            shutterButton.transition = Selectable.Transition.None;
            shutterButton.onClick.AddListener(() =>
            {
                if (captureBusy) return;
                onCapture?.Invoke();
            });
            var shutterScaleFeedback = shutterObj.AddComponent<ShutterPressScale>();
            shutterScaleFeedback.Target = shutterInnerDisc;

            // Right: Sleek Circular Pose Picker Button with 3x2 dot-grid icon (30x30, matching reference Figure 2 right box)
            poseTriggerButton = CreateSmoothCircleIconButton(
                bottomBarRoot.transform, "VR Camera Pose Button",
                new Vector2(68f, 0f), new Vector2(0.5f, 0.5f), 30f,
                BottomSideBtnBg, sprites.PoseGridIcon, 14f, Color.white,
                out _, out _,
                () =>
                {
                    playSoundEffect?.Invoke(0x01000319u);
                    SetPoseSheetOpen(true);
                });
        }

        private void BuildPosePickerSheet(Transform parent)
        {
            poseSheetRoot = CreateRectObject("VR Camera Pose Sheet", parent);
            var sheetRect = (RectTransform)poseSheetRoot.transform;
            sheetRect.anchorMin = new Vector2(0f, 0f);
            sheetRect.anchorMax = new Vector2(1f, 0f);
            sheetRect.pivot = new Vector2(0.5f, 0f);
            sheetRect.anchoredPosition = Vector2.zero;
            sheetRect.sizeDelta = new Vector2(0f, 206f);

            var sheetBg = CreateSlicedImage(poseSheetRoot, sprites.SheetTopPanel, SheetBackgroundColor, ppuMultiplier: 2.0f);
            sheetBg.raycastTarget = true; // Block drag gestures behind sheet

            // Header bar
            var header = CreateRectObject("Pose Sheet Header", poseSheetRoot.transform);
            var headerRect = (RectTransform)header.transform;
            headerRect.anchorMin = new Vector2(0f, 1f);
            headerRect.anchorMax = new Vector2(1f, 1f);
            headerRect.pivot = new Vector2(0.5f, 1f);
            headerRect.anchoredPosition = Vector2.zero;
            headerRect.sizeDelta = new Vector2(0f, 30f);

            var titleObj = CreateRectObject("Pose Sheet Title", header.transform);
            var titleRect = (RectTransform)titleObj.transform;
            titleRect.anchorMin = new Vector2(0f, 0f);
            titleRect.anchorMax = new Vector2(1f, 1f);
            titleRect.offsetMin = new Vector2(12f, 0f);
            titleRect.offsetMax = new Vector2(-58f, 0f);
            poseSheetCurrentLabel = CreateLabel(titleObj.transform, "Current Pose Label", "女友姿势",
                10, FontStyle.Bold, Color.white, TextAnchor.MiddleLeft);
            poseSheetCurrentLabel.horizontalOverflow = HorizontalWrapMode.Overflow;
            poseSheetCurrentLabel.resizeTextForBestFit = true;
            poseSheetCurrentLabel.resizeTextMinSize = 7;
            poseSheetCurrentLabel.resizeTextMaxSize = 10;

            var doneObj = CreateRectObject("VR Camera Pose Done Button", header.transform);
            var doneRect = (RectTransform)doneObj.transform;
            doneRect.anchorMin = doneRect.anchorMax = new Vector2(1f, 0.5f);
            doneRect.pivot = new Vector2(1f, 0.5f);
            doneRect.anchoredPosition = new Vector2(-10f, 0f);
            doneRect.sizeDelta = new Vector2(42f, 20f);
            var doneBg = CreatePillImage(doneObj, AccentCyan, height: 20f);
            var doneBtn = doneObj.AddComponent<Button>();
            doneBtn.targetGraphic = doneBg;
            doneBtn.onClick.AddListener(() =>
            {
                playSoundEffect?.Invoke(0x0100031au);
                SetPoseSheetOpen(false);
            });
            CreateLabel(doneObj.transform, "Done Label", "完成",
                9, FontStyle.Bold, AccentDarkInk, TextAnchor.MiddleCenter);

            var divider = CreateRectObject("Pose Sheet Divider", poseSheetRoot.transform);
            var divRect = (RectTransform)divider.transform;
            divRect.anchorMin = new Vector2(0f, 1f);
            divRect.anchorMax = new Vector2(1f, 1f);
            divRect.pivot = new Vector2(0.5f, 1f);
            divRect.anchoredPosition = new Vector2(0f, -30f);
            divRect.sizeDelta = new Vector2(-20f, 1f);
            var divImg = divider.AddComponent<Image>();
            divImg.color = SheetHeaderDivider;
            divImg.raycastTarget = false;

            // Sub-pose variation chips row (shown when PoseCount > 1)
            var varObj = CreateRectObject("VR Camera Pose Variant Row", poseSheetRoot.transform);
            variantRowRect = (RectTransform)varObj.transform;
            variantRowRect.anchorMin = new Vector2(0f, 1f);
            variantRowRect.anchorMax = new Vector2(1f, 1f);
            variantRowRect.pivot = new Vector2(0.5f, 1f);
            variantRowRect.anchoredPosition = new Vector2(0f, -33f);
            variantRowRect.sizeDelta = new Vector2(0f, 22f);

            var varLayout = varObj.AddComponent<HorizontalLayoutGroup>();
            varLayout.spacing = 6f;
            varLayout.padding = new RectOffset(10, 10, 1, 1);
            varLayout.childAlignment = TextAnchor.MiddleCenter;
            varLayout.childControlWidth = false;
            varLayout.childControlHeight = false;
            varLayout.childForceExpandWidth = false;
            varLayout.childForceExpandHeight = false;

            for (var i = 0; i < 4; i++)
            {
                var capturedPoseIdx = (byte)i;
                var chipObj = CreateRectObject($"VR Camera Variant {i + 1}", variantRowRect);
                var chipRect = (RectTransform)chipObj.transform;
                chipRect.sizeDelta = new Vector2(46f, 19f);
                var chipBg = CreatePillImage(chipObj, new Color32(255, 255, 255, 36), height: 19f);
                var chipBtn = chipObj.AddComponent<Button>();
                chipBtn.targetGraphic = chipBg;
                chipBtn.onClick.AddListener(() =>
                {
                    playSoundEffect?.Invoke(0x01000319u);
                    SelectPoseInternal(selectedGuideId, capturedPoseIdx);
                });
                var chipLbl = CreateLabel(chipObj.transform, "Label", $"动作 {i + 1}",
                    8, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);
                variantButtons.Add(chipBtn);
                variantBgs.Add(chipBg);
                variantLabels.Add(chipLbl);
            }

            // 4-column scrollable pose grid for all 46 Custom Date guides
            var vpObj = CreateRectObject("VR Camera Pose Grid Viewport", poseSheetRoot.transform);
            poseGridViewport = (RectTransform)vpObj.transform;
            poseGridViewport.anchorMin = Vector2.zero;
            poseGridViewport.anchorMax = Vector2.one;
            poseGridViewport.offsetMin = new Vector2(0f, 8f);
            poseGridViewport.offsetMax = new Vector2(0f, -58f);
            vpObj.AddComponent<Image>().color = Color.clear;
            vpObj.AddComponent<RectMask2D>();

            var contentObj = CreateRectObject("VR Camera Pose Grid Content", poseGridViewport);
            var contentRect = (RectTransform)contentObj.transform;
            contentRect.anchorMin = new Vector2(0f, 1f);
            contentRect.anchorMax = new Vector2(1f, 1f);
            contentRect.pivot = new Vector2(0.5f, 1f);
            contentRect.anchoredPosition = Vector2.zero;
            contentRect.sizeDelta = Vector2.zero;

            var grid = contentObj.AddComponent<GridLayoutGroup>();
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 4;
            grid.cellSize = new Vector2(51f, 54f);
            grid.spacing = new Vector2(5f, 5f);
            grid.padding = new RectOffset(10, 10, 3, 14);
            grid.childAlignment = TextAnchor.UpperCenter;
            contentObj.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            poseGridScroll = vpObj.AddComponent<ScrollRect>();
            poseGridScroll.viewport = poseGridViewport;
            poseGridScroll.content = contentRect;
            poseGridScroll.horizontal = false;
            poseGridScroll.vertical = true;
            poseGridScroll.movementType = ScrollRect.MovementType.Clamped;
            poseGridScroll.scrollSensitivity = 24f;

            var guides = LovePlusDokodemoDatePlaySession.Guides;
            for (var i = 0; i < guides.Count; i++)
            {
                var def = guides[i];
                var gid = def.GuideId;
                var tileObj = CreateRectObject($"VR Camera Pose Tile {gid:00}", contentRect);
                var tileBg = CreateSlicedImage(tileObj, sprites.RoundedCard, TileNormalBg, ppuMultiplier: 4.0f);

                var borderObj = CreateRectObject("Tile Border", tileObj.transform);
                Stretch((RectTransform)borderObj.transform);
                var tileBorder = CreateSlicedImage(borderObj, sprites.RoundedBorder, new Color32(255, 255, 255, 42), ppuMultiplier: 4.0f);
                tileBorder.raycastTarget = false;

                var tileBtn = tileObj.AddComponent<Button>();
                tileBtn.targetGraphic = tileBg;
                tileBtn.transition = Selectable.Transition.None;
                tileBtn.onClick.AddListener(() =>
                {
                    playSoundEffect?.Invoke(0x01000319u);
                    SelectPoseInternal(gid, 0);
                });

                var iconCard = CreateRectObject("Icon Card", tileObj.transform);
                var iconCardRect = (RectTransform)iconCard.transform;
                iconCardRect.anchorMin = iconCardRect.anchorMax = iconCardRect.pivot = new Vector2(0.5f, 1f);
                iconCardRect.anchoredPosition = new Vector2(0f, -4f);
                iconCardRect.sizeDelta = new Vector2(32f, 32f);
                var iconCardBg = CreateSlicedImage(iconCard, sprites.RoundedCard, new Color32(246, 250, 252, 224), ppuMultiplier: 5.5f);
                iconCardBg.raycastTarget = false;

                var iconTex = LovePlusDokodemoOriginalArt.LoadGuideIcon(gid);
                var iconObj = CreateRectObject("Pose Icon", iconCard.transform);
                var iconRect = (RectTransform)iconObj.transform;
                iconRect.anchorMin = iconRect.anchorMax = iconRect.pivot = new Vector2(0.5f, 0.5f);
                iconRect.sizeDelta = new Vector2(28f, 28f);
                var iconRaw = iconObj.AddComponent<RawImage>();
                iconRaw.texture = iconTex;
                iconRaw.raycastTarget = false;
                iconRaw.gameObject.SetActive(iconTex != null);

                if (iconTex == null)
                {
                    CreateLabel(iconCard.transform, "Icon Fallback", $"#{gid:00}",
                        9, FontStyle.Bold, AccentDarkInk, TextAnchor.MiddleCenter);
                }

                var labelObj = CreateRectObject("Pose Name", tileObj.transform);
                var labelRect = (RectTransform)labelObj.transform;
                labelRect.anchorMin = new Vector2(0f, 0f);
                labelRect.anchorMax = new Vector2(1f, 0f);
                labelRect.pivot = new Vector2(0.5f, 0f);
                labelRect.anchoredPosition = new Vector2(0f, 2f);
                labelRect.sizeDelta = new Vector2(-4f, 14f);
                var nameText = CreateLabel(labelObj.transform, "Label", ResolveDisplayPoseName(gid),
                    8, FontStyle.Normal, Color.white, TextAnchor.MiddleCenter);
                nameText.resizeTextForBestFit = true;
                nameText.resizeTextMinSize = 6;
                nameText.resizeTextMaxSize = 8;

                poseTiles.Add(new PoseTileView
                {
                    GuideId = gid,
                    Button = tileBtn,
                    CardBg = tileBg,
                    CardBorder = tileBorder,
                    Icon = iconRaw,
                    NameLabel = nameText,
                });
            }
        }

        private void BuildToast(Transform parent)
        {
            toastRoot = CreateRectObject("VR Camera Toast", parent);
            var toastRect = (RectTransform)toastRoot.transform;
            toastRect.anchorMin = toastRect.anchorMax = toastRect.pivot = new Vector2(0.5f, 0f);
            toastRect.anchoredPosition = new Vector2(0f, 96f);
            toastRect.sizeDelta = new Vector2(212f, 28f);

            var bg = CreatePillImage(toastRoot, new Color32(12, 16, 22, 186), height: 28f);
            bg.raycastTarget = false;

            var lblObj = CreateRectObject("Toast Text", toastRoot.transform);
            var lblRect = (RectTransform)lblObj.transform;
            Stretch(lblRect);
            lblRect.offsetMin = new Vector2(10f, 2f);
            lblRect.offsetMax = new Vector2(-10f, -2f);
            toastLabel = CreateLabel(lblObj.transform, "Label", string.Empty,
                9, FontStyle.Normal, Color.white, TextAnchor.MiddleCenter);
            toastLabel.resizeTextForBestFit = true;
            toastLabel.resizeTextMinSize = 7;
            toastLabel.resizeTextMaxSize = 9;

            var retryObj = CreateRectObject("VR Camera Retry Permission", toastRoot.transform);
            var retryRect = (RectTransform)retryObj.transform;
            retryRect.anchorMin = retryRect.anchorMax = retryRect.pivot = new Vector2(1f, 0.5f);
            retryRect.anchoredPosition = new Vector2(-5f, 0f);
            retryRect.sizeDelta = new Vector2(38f, 18f);
            var retryBg = CreatePillImage(retryObj, AccentCyan, height: 18f);
            toastRetryButton = retryObj.AddComponent<Button>();
            toastRetryButton.targetGraphic = retryBg;
            toastRetryButton.onClick.AddListener(() =>
            {
                playSoundEffect?.Invoke(0x01000319u);
                onRetryCamera?.Invoke();
            });
            CreateLabel(retryObj.transform, "Retry Label", "重试",
                8, FontStyle.Bold, AccentDarkInk, TextAnchor.MiddleCenter);
            retryObj.SetActive(false);

            toastRoot.SetActive(false);
        }

        private void BuildLoadingSpinner(Transform parent)
        {
            loadingSpinnerRoot = CreateRectObject("VR Camera Loading", parent);
            var rect = (RectTransform)loadingSpinnerRoot.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(92f, 74f);

            var bg = CreateSlicedImage(loadingSpinnerRoot, sprites.RoundedCard, new Color32(10, 14, 20, 138), ppuMultiplier: 2.6f);
            bg.raycastTarget = false;

            LovePlusLoadingSpinner.Create(
                loadingSpinnerRoot.transform, "Spinner", LovePlusLoadingColor.White,
                new Vector2(0f, 10f), size: 32f);

            var lblObj = CreateRectObject("Loading Text", loadingSpinnerRoot.transform);
            var lblRect = (RectTransform)lblObj.transform;
            lblRect.anchorMin = lblRect.anchorMax = lblRect.pivot = new Vector2(0.5f, 0f);
            lblRect.anchoredPosition = new Vector2(0f, 8f);
            lblRect.sizeDelta = new Vector2(84f, 16f);
            CreateLabel(lblObj.transform, "Label", "正在准备女友…",
                8, FontStyle.Normal, Color.white, TextAnchor.MiddleCenter);

            loadingSpinnerRoot.SetActive(false);
        }

        private void BuildShutterFlash(Transform parent)
        {
            var flashObj = CreateRectObject("VR Camera Shutter Flash", parent);
            Stretch((RectTransform)flashObj.transform);
            shutterFlashImage = flashObj.AddComponent<Image>();
            shutterFlashImage.color = Color.clear;
            shutterFlashImage.raycastTarget = false;
            flashObj.SetActive(false);
        }

        private void BuildPreviewModal(Transform parent)
        {
            previewModalRoot = CreateRectObject("VR Camera Photo Preview Modal", parent);
            Stretch((RectTransform)previewModalRoot.transform);
            var bg = previewModalRoot.AddComponent<Image>();
            bg.color = new Color32(6, 8, 10, 248);
            bg.raycastTarget = true;

            var imgHolder = CreateRectObject("Preview Image Holder", previewModalRoot.transform);
            var holderRect = (RectTransform)imgHolder.transform;
            Stretch(holderRect);
            holderRect.offsetMin = new Vector2(8f, 48f);
            holderRect.offsetMax = new Vector2(-8f, -48f);

            var imgObj = CreateRectObject("Preview Image", imgHolder.transform);
            Stretch((RectTransform)imgObj.transform);
            previewModalImage = imgObj.AddComponent<RawImage>();
            previewModalImage.raycastTarget = false;
            previewModalFitter = imgObj.AddComponent<AspectRatioFitter>();
            previewModalFitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;

            var modalSafe = CreateRectObject("Preview Modal Safe Area", previewModalRoot.transform);
            Stretch((RectTransform)modalSafe.transform);
            modalSafe.AddComponent<LovePlusSafeArea>();

            CreateSmoothCircleIconButton(
                modalSafe.transform, "VR Camera Preview Close",
                new Vector2(15f, -20f), new Vector2(0f, 1f), 24f,
                TopChromeBg, sprites.CloseIcon, 11f, Color.white,
                out _, out _, ClosePreviewModal);

            var capObj = CreateRectObject("Preview Caption", modalSafe.transform);
            var capRect = (RectTransform)capObj.transform;
            capRect.anchorMin = new Vector2(0f, 0f);
            capRect.anchorMax = new Vector2(1f, 0f);
            capRect.pivot = new Vector2(0.5f, 0f);
            capRect.anchoredPosition = new Vector2(0f, 12f);
            capRect.sizeDelta = new Vector2(-24f, 24f);
            previewModalCaption = CreateLabel(capObj.transform, "Caption Label", string.Empty,
                9, FontStyle.Normal, Color.white, TextAnchor.MiddleCenter);
            previewModalCaption.resizeTextForBestFit = true;
            previewModalCaption.resizeTextMinSize = 8;
            previewModalCaption.resizeTextMaxSize = 9;

            previewModalRoot.SetActive(false);
        }

        private void SelectPoseInternal(byte guideId, byte poseIndex)
        {
            var def = LovePlusDokodemoDatePlaySession.GetGuide(guideId);
            var clampedPose = (byte)Math.Clamp((int)poseIndex, 0, Math.Max(0, def.PoseCount - 1));
            selectedGuideId = def.GuideId;
            selectedPoseIndex = clampedPose;
            RefreshPoseDisplay();
            onSelectPose?.Invoke(selectedGuideId, selectedPoseIndex);
        }

        private void RefreshPoseDisplay()
        {
            var def = LovePlusDokodemoDatePlaySession.GetGuide(selectedGuideId);
            var name = ResolveDisplayPoseName(selectedGuideId);
            var suffix = def.PoseCount > 1 ? $" · {selectedPoseIndex + 1}/{def.PoseCount}" : string.Empty;

            if (poseSheetCurrentLabel != null)
                poseSheetCurrentLabel.text = $"女友姿势 · {name}{suffix}";

            var hasVariants = def.PoseCount > 1;
            if (variantRowRect != null)
                variantRowRect.gameObject.SetActive(hasVariants);
            if (poseGridViewport != null)
                poseGridViewport.offsetMax = new Vector2(0f, hasVariants ? -58f : -34f);

            for (var i = 0; i < variantButtons.Count; i++)
            {
                var visible = hasVariants && i < def.PoseCount;
                variantButtons[i].gameObject.SetActive(visible);
                if (!visible) continue;
                var active = i == selectedPoseIndex;
                variantBgs[i].color = active ? AccentCyan : new Color32(255, 255, 255, 36);
                variantLabels[i].color = active ? AccentDarkInk : Color.white;
            }

            for (var i = 0; i < poseTiles.Count; i++)
            {
                var tile = poseTiles[i];
                var selected = tile.GuideId == selectedGuideId;
                tile.CardBg.color = selected ? TileSelectedBg : TileNormalBg;
                tile.CardBorder.color = selected ? AccentCyan : new Color32(255, 255, 255, 34);
                tile.NameLabel.color = selected ? AccentCyan : Color.white;
            }
        }

        public static string ResolveDisplayPoseName(byte guideId)
        {
            var trbName = LovePlusDokodemoOriginalArt.GetGuideName(guideId);
            if (!string.IsNullOrWhiteSpace(trbName) && !trbName.StartsWith("姿势 ", StringComparison.Ordinal))
                return trbName;
            var def = LovePlusDokodemoDatePlaySession.GetGuide(guideId);
            return !string.IsNullOrWhiteSpace(def.Label) ? def.Label : trbName;
        }

        private Button CreateSmoothCircleIconButton(
            Transform parent,
            string name,
            Vector2 anchoredPos,
            Vector2 anchor,
            float size,
            Color32 bgColor,
            Sprite iconSprite,
            float iconSize,
            Color32 iconColor,
            out Image bgImage,
            out Image iconImage,
            Action onClick)
        {
            var obj = CreateRectObject(name, parent);
            var rect = (RectTransform)obj.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
            rect.anchoredPosition = anchoredPos;
            rect.sizeDelta = new Vector2(size, size);

            bgImage = obj.AddComponent<Image>();
            bgImage.sprite = sprites.Circle;
            bgImage.color = bgColor;

            var iconObj = CreateRectObject("Icon", obj.transform);
            var iconRect = (RectTransform)iconObj.transform;
            iconRect.anchorMin = iconRect.anchorMax = iconRect.pivot = new Vector2(0.5f, 0.5f);
            iconRect.anchoredPosition = Vector2.zero;
            iconRect.sizeDelta = new Vector2(iconSize, iconSize);
            iconImage = iconObj.AddComponent<Image>();
            iconImage.sprite = iconSprite;
            iconImage.color = iconColor;
            iconImage.raycastTarget = false;

            var btn = obj.AddComponent<Button>();
            btn.targetGraphic = bgImage;
            btn.transition = Selectable.Transition.ColorTint;
            btn.onClick.AddListener(() => onClick?.Invoke());
            return btn;
        }

        private Image CreatePillImage(GameObject target, Color32 color, float height)
        {
            // Pill sprite is 128px tall with 63px borders -> scaling PPU by 126/height yields true semicircular ends!
            var ppu = 126f / Mathf.Max(4f, height);
            return CreateSlicedImage(target, sprites.Pill, color, ppu);
        }

        private static Image CreateSlicedImage(GameObject target, Sprite sprite, Color32 color, float ppuMultiplier = 1f)
        {
            var img = target.AddComponent<Image>();
            img.sprite = sprite;
            img.type = Image.Type.Sliced;
            img.pixelsPerUnitMultiplier = ppuMultiplier;
            img.color = color;
            return img;
        }

        private Text CreateLabel(
            Transform parent,
            string name,
            string content,
            int fontSize,
            FontStyle style,
            Color color,
            TextAnchor alignment)
        {
            var obj = CreateRectObject(name, parent);
            Stretch((RectTransform)obj.transform);
            var text = obj.AddComponent<Text>();
            LovePlusFonts.Bind(text, uiFont);
            text.text = content;
            text.fontSize = fontSize;
            text.fontStyle = style;
            text.color = color;
            text.alignment = alignment;
            text.supportRichText = false;
            text.raycastTarget = false;
            return text;
        }

        private static GameObject CreateRectObject(string name, Transform parent)
        {
            var obj = new GameObject(name, typeof(RectTransform));
            obj.transform.SetParent(parent, false);
            return obj;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            rect.pivot = new Vector2(0.5f, 0.5f);
        }

        private sealed class ShutterPressScale : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
        {
            public RectTransform Target;
            public void OnPointerDown(PointerEventData eventData) { if (Target != null) Target.localScale = Vector3.one * 0.88f; }
            public void OnPointerUp(PointerEventData eventData) { if (Target != null) Target.localScale = Vector3.one; }
            public void OnPointerExit(PointerEventData eventData) { if (Target != null) Target.localScale = Vector3.one; }
            private void OnDisable() { if (Target != null) Target.localScale = Vector3.one; }
        }

        private sealed class HorizontalScaleBarRelay : MonoBehaviour, IBeginDragHandler, IDragHandler
        {
            private RectTransform track;
            private Action<float> onNormalizedChanged;

            public void Initialize(RectTransform trackRect, Action<float> callback)
            {
                track = trackRect;
                onNormalizedChanged = callback;
            }

            public void OnBeginDrag(PointerEventData eventData) => Report(eventData);
            public void OnDrag(PointerEventData eventData) => Report(eventData);

            private void Report(PointerEventData eventData)
            {
                if (track == null || onNormalizedChanged == null) return;
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    track, eventData.position, eventData.pressEventCamera, out var local))
                    return;
                // Map [-54, +54] (the 5 stop centers) to [0, 1]
                var t = Mathf.InverseLerp(-54f, 54f, local.x);
                onNormalizedChanged(t);
            }
        }

        private sealed class ViewfinderGestureRelay : MonoBehaviour, IPointerClickHandler, IBeginDragHandler, IDragHandler
        {
            private Action onTap;
            private Action<Vector2> onDrag;
            private bool dragged;

            public void Initialize(Action onTap, Action<Vector2> onDrag)
            {
                this.onTap = onTap;
                this.onDrag = onDrag;
            }

            public void OnBeginDrag(PointerEventData eventData) => dragged = true;

            public void OnDrag(PointerEventData eventData)
            {
                dragged = true;
                onDrag?.Invoke(eventData.delta);
            }

            public void OnPointerClick(PointerEventData eventData)
            {
                if (dragged)
                {
                    dragged = false;
                    return;
                }
                onTap?.Invoke();
            }
        }

        /// <summary>
        /// High-resolution analytical SDF / 4x4 supersampled procedural sprite set
        /// guaranteeing razor-smooth anti-aliased edges on every VR Camera control.
        /// </summary>
        private sealed class UiSpriteAtlas : IDisposable
        {
            private readonly List<Texture2D> textures = new List<Texture2D>();
            private readonly List<Sprite> sprites = new List<Sprite>();

            public Sprite Circle { get; private set; }
            public Sprite ShutterRing { get; private set; }
            public Sprite ThinRing { get; private set; }
            public Sprite Pill { get; private set; }
            public Sprite RoundedCard { get; private set; }
            public Sprite RoundedBorder { get; private set; }
            public Sprite SheetTopPanel { get; private set; }
            public Sprite CloseIcon { get; private set; }
            public Sprite FlashOffIcon { get; private set; }
            public Sprite FlashOnIcon { get; private set; }
            public Sprite FlipCameraIcon { get; private set; }
            public Sprite PoseGridIcon { get; private set; }
            public Sprite EmptyPhotoIcon { get; private set; }

            public static UiSpriteAtlas Create()
            {
                var atlas = new UiSpriteAtlas();
                atlas.Circle = atlas.MakeSdf(256, Vector4.zero, (x, y) =>
                    SmoothCoverage(Mathf.Sqrt(x * x + y * y) - 0.96f, 0.016f));

                atlas.ShutterRing = atlas.MakeSdf(256, Vector4.zero, (x, y) =>
                {
                    var r = Mathf.Sqrt(x * x + y * y);
                    var outer = SmoothCoverage(r - 0.96f, 0.016f);
                    var inner = SmoothCoverage(0.845f - r, 0.016f);
                    return Mathf.Min(outer, inner);
                });

                atlas.ThinRing = atlas.MakeSdf(256, Vector4.zero, (x, y) =>
                {
                    var r = Mathf.Sqrt(x * x + y * y);
                    var outer = SmoothCoverage(r - 0.96f, 0.016f);
                    var inner = SmoothCoverage(0.895f - r, 0.016f);
                    return Mathf.Min(outer, inner);
                });

                // 9-slice sprites using pixel-space SDF (crisp uniform stroke & corners via pixelsPerUnitMultiplier)
                atlas.Pill = atlas.MakeRoundedRect(128, radius: 61f, borderThickness: 0f, topOnly: false,
                    sliceBorder: new Vector4(63f, 63f, 63f, 63f));
                atlas.RoundedCard = atlas.MakeRoundedRect(128, radius: 24f, borderThickness: 0f, topOnly: false,
                    sliceBorder: new Vector4(28f, 28f, 28f, 28f));
                atlas.RoundedBorder = atlas.MakeRoundedRect(128, radius: 24f, borderThickness: 4.5f, topOnly: false,
                    sliceBorder: new Vector4(28f, 28f, 28f, 28f));
                atlas.SheetTopPanel = atlas.MakeRoundedRect(128, radius: 28f, borderThickness: 0f, topOnly: true,
                    sliceBorder: new Vector4(32f, 4f, 32f, 32f));

                // Icons (128x128 analytical SDF / 4x4 supersampled)
                atlas.CloseIcon = atlas.MakeSdf(128, Vector4.zero, (x, y) =>
                {
                    var d1 = SegmentDist(x, y, -0.58f, -0.58f, 0.58f, 0.58f);
                    var d2 = SegmentDist(x, y, -0.58f, 0.58f, 0.58f, -0.58f);
                    return SmoothCoverage(Mathf.Min(d1, d2) - 0.11f, 0.028f);
                });

                atlas.PoseGridIcon = atlas.MakeSdf(128, Vector4.zero, (x, y) =>
                {
                    var best = 10f;
                    float[] cols = { -0.52f, 0f, 0.52f };
                    float[] rows = { -0.28f, 0.28f };
                    for (var r = 0; r < rows.Length; r++)
                    {
                        for (var c = 0; c < cols.Length; c++)
                        {
                            var dx = x - cols[c];
                            var dy = y - rows[r];
                            best = Mathf.Min(best, Mathf.Sqrt(dx * dx + dy * dy) - 0.145f);
                        }
                    }
                    return SmoothCoverage(best, 0.028f);
                });

                atlas.FlashOnIcon = atlas.MakeSupersampled(128, (x, y) => InsideLightningBolt(x, y));

                atlas.FlashOffIcon = atlas.MakeSupersampled(128, (x, y) =>
                {
                    // Diagonal slash from top-left (-0.70, 0.70) to bottom-right (0.70, -0.70)
                    var slashDist = SegmentDist(x, y, -0.68f, 0.68f, 0.68f, -0.68f);
                    if (slashDist <= 0.085f) return true;
                    // Clear gap directly beside slash so bolt reads cleanly
                    if (slashDist <= 0.165f) return false;
                    return InsideLightningBolt(x, y);
                });

                atlas.FlipCameraIcon = atlas.MakeSupersampled(128, (x, y) =>
                {
                    var r = Mathf.Sqrt(x * x + y * y);
                    var ang = Mathf.Atan2(y, x) * Mathf.Rad2Deg; // [-180, 180]
                    // Top-left to top-right arc: [28..162] deg, arrow pointing CW at right end (~28 deg)
                    // Bottom-right to bottom-left arc: [-152..-18] deg, arrow pointing CW at left end (~-152 deg)
                    var onTopArc = Mathf.Abs(r - 0.60f) <= 0.085f && ang >= 24f && ang <= 165f;
                    var onBotArc = Mathf.Abs(r - 0.60f) <= 0.085f && ang >= -156f && ang <= -15f;
                    if (onTopArc || onBotArc) return true;

                    // Arrowhead 1 at right-top (tip pointing down-right along CW tangent)
                    if (InsideTriangle(x, y,
                        0.66f, 0.04f,
                        0.36f, 0.30f,
                        0.82f, 0.36f))
                        return true;
                    // Arrowhead 2 at left-bottom (tip pointing up-left along CW tangent)
                    if (InsideTriangle(x, y,
                        -0.66f, -0.04f,
                        -0.36f, -0.30f,
                        -0.82f, -0.36f))
                        return true;
                    return false;
                });

                atlas.EmptyPhotoIcon = atlas.MakeSupersampled(128, (x, y) =>
                {
                    // Outer rounded frame outline
                    var bx = Mathf.Abs(x) - 0.64f;
                    var by = Mathf.Abs(y) - 0.52f;
                    var frameDist = Mathf.Sqrt(Mathf.Max(bx, 0f) * Mathf.Max(bx, 0f) + Mathf.Max(by, 0f) * Mathf.Max(by, 0f)) +
                                    Mathf.Min(Mathf.Max(bx, by), 0f) - 0.12f;
                    if (Mathf.Abs(frameDist) <= 0.075f) return true;
                    // Small sun dot top-left
                    var sx = x + 0.30f;
                    var sy = y - 0.22f;
                    if (sx * sx + sy * sy <= 0.11f * 0.11f) return true;
                    // Minimal mountain silhouette bottom
                    if (y >= -0.44f && y <= 0.14f)
                    {
                        if (InsideTriangle(x, y, -0.54f, -0.44f, -0.10f, 0.04f, 0.22f, -0.44f)) return true;
                        if (InsideTriangle(x, y, -0.02f, -0.44f, 0.28f, 0.16f, 0.56f, -0.44f)) return true;
                    }
                    return false;
                });

                return atlas;
            }

            private static bool InsideLightningBolt(float x, float y)
            {
                // Classic sharp 2-triangle lightning bolt (y+ up)
                return InsideTriangle(x, y, 0.12f, 0.84f, -0.48f, -0.04f, 0.08f, -0.04f) ||
                       InsideTriangle(x, y, -0.12f, -0.84f, 0.48f, 0.04f, -0.08f, 0.04f);
            }

            private static bool InsideTriangle(float px, float py, float ax, float ay, float bx, float by, float cx, float cy)
            {
                var d1 = (px - bx) * (ay - by) - (ax - bx) * (py - by);
                var d2 = (px - cx) * (by - cy) - (bx - cx) * (py - cy);
                var d3 = (px - ax) * (cy - ay) - (cx - ax) * (py - ay);
                var hasNeg = (d1 < 0f) || (d2 < 0f) || (d3 < 0f);
                var hasPos = (d1 > 0f) || (d2 > 0f) || (d3 > 0f);
                return !(hasNeg && hasPos);
            }

            private static float SegmentDist(float px, float py, float ax, float ay, float bx, float by)
            {
                var vx = bx - ax;
                var vy = by - ay;
                var wx = px - ax;
                var wy = py - ay;
                var c1 = vx * wx + vy * wy;
                if (c1 <= 0f) return Mathf.Sqrt(wx * wx + wy * wy);
                var c2 = vx * vx + vy * vy;
                if (c2 <= c1)
                {
                    var dx = px - bx;
                    var dy = py - by;
                    return Mathf.Sqrt(dx * dx + dy * dy);
                }
                var t = c1 / c2;
                var projX = ax + t * vx;
                var projY = ay + t * vy;
                return Mathf.Sqrt((px - projX) * (px - projX) + (py - projY) * (py - projY));
            }

            private static float SmoothCoverage(float signedDist, float aaWidth)
            {
                var t = Mathf.Clamp01(0.5f - signedDist / Mathf.Max(1e-5f, aaWidth));
                return t * t * (3f - 2f * t);
            }

            private Sprite MakeSdf(int size, Vector4 border, Func<float, float, float> evalAlpha)
            {
                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
                {
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                    hideFlags = HideFlags.HideAndDontSave,
                };
                var pixels = new Color32[size * size];
                var inv = 2f / size;
                for (var py = 0; py < size; py++)
                {
                    var ny = (py + 0.5f) * inv - 1f;
                    var row = py * size;
                    for (var px = 0; px < size; px++)
                    {
                        var nx = (px + 0.5f) * inv - 1f;
                        var a = (byte)Mathf.RoundToInt(Mathf.Clamp01(evalAlpha(nx, ny)) * 255f);
                        pixels[row + px] = new Color32(255, 255, 255, a);
                    }
                }
                tex.SetPixels32(pixels);
                tex.Apply(false, false);
                return Register(tex, border);
            }

            private Sprite MakeSupersampled(int size, Func<float, float, bool> inside)
            {
                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
                {
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                    hideFlags = HideFlags.HideAndDontSave,
                };
                var pixels = new Color32[size * size];
                var inv = 2f / size;
                const int sub = 4;
                const float invSub = 1f / sub;
                const float norm = 1f / (sub * sub);
                for (var py = 0; py < size; py++)
                {
                    var row = py * size;
                    for (var px = 0; px < size; px++)
                    {
                        var hits = 0;
                        for (var sy = 0; sy < sub; sy++)
                        {
                            var ny = (py + (sy + 0.5f) * invSub) * inv - 1f;
                            for (var sx = 0; sx < sub; sx++)
                            {
                                var nx = (px + (sx + 0.5f) * invSub) * inv - 1f;
                                if (inside(nx, ny)) hits++;
                            }
                        }
                        var a = (byte)Mathf.RoundToInt(hits * norm * 255f);
                        pixels[row + px] = new Color32(255, 255, 255, a);
                    }
                }
                tex.SetPixels32(pixels);
                tex.Apply(false, false);
                return Register(tex, Vector4.zero);
            }

            private Sprite MakeRoundedRect(int size, float radius, float borderThickness, bool topOnly, Vector4 sliceBorder)
            {
                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
                {
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                    hideFlags = HideFlags.HideAndDontSave,
                };
                var pixels = new Color32[size * size];
                var half = size * 0.5f;
                var inset = 1.5f;
                var halfW = half - inset;
                var halfH = half - inset;
                for (var py = 0; py < size; py++)
                {
                    var y = (py + 0.5f) - half;
                    var row = py * size;
                    for (var px = 0; px < size; px++)
                    {
                        var x = (px + 0.5f) - half;
                        var effRadius = (topOnly && y < 0f) ? 0f : radius;
                        var bx = Mathf.Abs(x) - (halfW - effRadius);
                        var by = (topOnly && y < 0f)
                            ? (-y - half)
                            : (Mathf.Abs(y) - (halfH - effRadius));
                        var sd = Mathf.Sqrt(Mathf.Max(bx, 0f) * Mathf.Max(bx, 0f) + Mathf.Max(by, 0f) * Mathf.Max(by, 0f)) +
                                 Mathf.Min(Mathf.Max(bx, by), 0f) - effRadius;

                        float alpha;
                        if (borderThickness > 0f)
                        {
                            var outer = SmoothCoverage(sd, 1.4f);
                            var inner = SmoothCoverage(-(sd + borderThickness), 1.4f);
                            alpha = Mathf.Min(outer, inner);
                        }
                        else
                        {
                            alpha = SmoothCoverage(sd, 1.4f);
                        }
                        pixels[row + px] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
                    }
                }
                tex.SetPixels32(pixels);
                tex.Apply(false, false);
                return Register(tex, sliceBorder);
            }

            private Sprite Register(Texture2D tex, Vector4 border)
            {
                textures.Add(tex);
                var sp = Sprite.Create(
                    tex,
                    new Rect(0f, 0f, tex.width, tex.height),
                    new Vector2(0.5f, 0.5f),
                    pixelsPerUnit: 100f,
                    extrude: 0,
                    meshType: SpriteMeshType.FullRect,
                    border: border);
                sp.hideFlags = HideFlags.HideAndDontSave;
                sprites.Add(sp);
                return sp;
            }

            public void Dispose()
            {
                for (var i = 0; i < sprites.Count; i++)
                {
                    if (sprites[i] == null) continue;
                    if (Application.isPlaying) Destroy(sprites[i]);
                    else DestroyImmediate(sprites[i]);
                }
                sprites.Clear();
                for (var i = 0; i < textures.Count; i++)
                {
                    if (textures[i] == null) continue;
                    if (Application.isPlaying) Destroy(textures[i]);
                    else DestroyImmediate(textures[i]);
                }
                textures.Clear();
            }
        }
    }
}
