using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Content;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>
    /// Authentic どこでもデート (0x89 DateEditMenu) mobile portrait UI combining shared LovePlus UI
    /// components (<see cref="LovePlusTitleBar"/>, <see cref="LovePlusOptionMenuItem"/>,
    /// <see cref="LovePlusTexturedButton"/>, <see cref="LovePlusWindowFrame"/>,
    /// <see cref="LovePlusInformationDialog"/>, <see cref="LovePlusSafeArea"/>) with original 3DS
    /// DateEdit icons, 46 pose tiles, 46 heroine silhouette guides, and TRB strings loaded directly
    /// from the player's installed ROM archive via <see cref="LovePlusDokodemoOriginalArt"/>.
    /// </summary>
    public sealed class LovePlusDokodemoDateUi : MonoBehaviour
    {
        public enum MaskPaintTool
        {
            Pen = 0,
            Eraser = 1,
            Line = 2,
            Rect = 3,
            Ellipse = 4,
            Bucket = 5,
        }

        private enum Page
        {
            MainMenu = 0,
            CameraCapture = 1,
            PhotoAlbum = 2,
            PhotoInfoEditor = 3,
            MaskEditor = 4,
            EditDateMenu = 5,
            CourseTimeline = 6,
            CourseMetaEditor = 7,
            CourseList = 8,
            SlotSelect = 9,
            ShareMenu = 10,
        }

        // Native 3DS portrait logical canvas is 240 units wide. Designing at 240x388 keeps native 1:1 scale
        // on all standard/tall phones (240x426..530) and shrinks cleanly only on ultra-short viewports.
        private const float LayoutWidth = 240f;
        private const float LayoutHeight = 388f;
        private const float CameraViewportWidth = 240f;
        private const float CameraViewportHeight = 144f; // Full-width 5:3 (400x240) 3DS top screen aspect ratio
        public const float DokodemoPhotoAspect = CameraViewportWidth / CameraViewportHeight;
        private const float ViewportWidth = 228f;
        private const float ViewportHeight = 137f; // 5:3 mask preview viewport
        private const float MaskCanvasWidth = 220f;
        private const float MaskCanvasHeight = 132f;
        private const int MaxImportedPhotoEdge = 1024;
        private const int PosesPerPage = 9;
        private const int TotalPosePages = 6;
        private const int AlbumPhotosPerPage = 4;
        private const int TotalAlbumPages = 25;

        private static readonly string[] FallbackSeasons = { "未设置", "春", "夏", "秋", "冬" };
        private static readonly string[] FallbackTimes = { "未设置", "清晨", "朝", "昼", "夕", "夜", "半夜", "深夜" };
        private static readonly string[] FallbackWeathers = { "未设置", "晴", "阴", "雨", "雪", "强风", "雷" };
        private static readonly string[] FallbackMoods =
        {
            "未设置", "开心", "安心", "幸福", "放松", "亲切感", "期待", "兴奋", "好奇心",
            "冷静", "不可思议", "紧张", "有趣", "快感", "优越感", "不安", "惊愕", "恐怖", "空腹"
        };
        private static readonly string[] FallbackSituations = { "未设置", "用餐", "购物", "观光", "漫步", "散步", "游乐设施" };
        private static readonly string[] FallbackPlaces =
        {
            "未设置", "风景／街景", "风景／海边", "风景／水边", "风景／自然",
            "昏暗／户外", "昏暗／室内", "明亮／户外", "明亮／室内",
            "狭窄／户外", "狭窄／室内", "宽敞／户外", "宽敞／室内",
            "日式餐馆", "寿司店", "餐厅１", "餐厅２", "意大利餐厅", "中餐馆",
            "咖喱店", "拉面店", "烤肉店", "和风甜品店", "蛋糕店", "汉堡包",
            "咖啡馆", "咖啡厅", "学校食堂", "海边小屋"
        };
        private static readonly string[] FallbackTransports = { "仅电车", "特快电车", "公交", "出租车", "自行车", "船", "大型喷气机" };
        private static readonly int[] BrushRadii = { 1, 3, 6, 10, 16 };
        private static readonly string[] GirlNames = { "高岭 爱花", "小早川 凛子", "姐崎 宁宁" };

        private Font uiFont;
        private LovePlusDokodemoDateStore store;
        private LovePlusJsonSaveStore saveStore;
        private Action onBackToTitle;
        private Action<LovePlusDokodemoCourse, string> onPlayCourse;

        public Action<uint> PlaySoundEffect { get; set; }

        private RectTransform pageRoot;
        private RectTransform safeArea;
        private RectTransform bodyArea;
        private RectTransform layout;
        private RectTransform whiteBackdropStrip;
        private float whiteBackdropStripBaseWidth;
        private Vector2 lastFittedBodySize = new Vector2(-1f, -1f);
        private Coroutine whiteTransitionRoutine;

        private Page currentPage = Page.MainMenu;
        private string mainBannerMessage = string.Empty;
        private string statusMessage = string.Empty;

        private GameObject modalRoot;

        // Camera capture state (p3 / p4 / p5 / p6)
        private byte captureGuideId = 1;
        private byte capturePoseIndex;
        private bool cameraPoseSelectOpen;
        private bool cameraPoseHelpOpen;
        private bool cameraSilhouetteVisible = true;
        private int posePageIndex;
        private byte[] pendingCapturedPhotoBytes;
        private WebCamTexture activeWebCam;
        private bool activeWebCamIsFrontFacing;
        private int selectedWebCamIndex;
        private bool webCamIndexInitialized;
        private RawImage capturePhotoImage;
        private RectTransform capturePhotoRect;
        private RectTransform captureSilhouetteRect;
        private Text cameraStatusLabel;
        private int lastCamWidth;
        private int lastCamHeight;
        private int lastCamAngle = -1;
        private bool lastCamMirrored;
        private bool lastCamFrontFacing;
        private bool waitingForPhotoPicker;
        private DokodemoPhotoPickerReceiver photoPickerReceiver;
        private volatile bool pendingCameraLaunchAfterPermission;
        private volatile string pendingCameraPermissionError;
        private volatile string pendingPickedPhotoPath;
        private volatile string pendingPickedPhotoError;
        private volatile bool pendingPickedPhotoCancelled;
        private bool waitingForDateFileIo;
        private DokodemoDateFileIoReceiver dateFileIoReceiver;
        private string pendingDateExportTempPath;
        private int pendingDateExportCount;
        private volatile string pendingDateImportPath;
        private volatile string pendingDateImportError;
        private volatile bool pendingDateImportCancelled;
        private volatile string pendingDateExportStatus;
        private volatile string pendingDateExportError;

        // Photo Album state (拍照 p1..p5)
        private bool albumPickerMode;
        private int albumPageIndex;
        private string selectedAlbumSpotId;
        private bool albumActionPopupOpen;
        private LovePlusDokodemoSpot editingAlbumSpot;

        // Mask editor state (拍照 p3 / p4)
        private Texture2D maskPhotoTex;
        private Texture2D maskOverlayTex;
        private Texture2D maskUpperForegroundTex;
        private Color32[] maskPhotoPixels;
        private int maskPhotoPixelsW;
        private int maskPhotoPixelsH;
        private RawImage maskBackdropImage;
        private RawImage maskOverlayImage;
        private RawImage maskUpperForegroundImage;
        private Button maskUndoButton;
        private Button maskRedoButton;
        private LovePlusDokodemoMaskCanvas activeMaskCanvas;
        private MaskPaintTool activeTool = MaskPaintTool.Pen;
        private int activeBrushSizeIndex = 2;
        private bool showSilhouetteInMask = true;
        private bool maskToolDrawerOpen;
        private Vector2Int? dragStartPixel;
        private Vector2Int? lastDragPixel;

        // Course Timeline & Meta Editor state (编辑约会 p1..p6)
        private LovePlusDokodemoCourse workingCourse;
        private bool editingExistingCourse;
        private readonly List<LovePlusDokodemoSpot> timelineSlots = new List<LovePlusDokodemoSpot>();
        private readonly Dictionary<string, byte[]> workingPhotos = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        private readonly Dictionary<string, byte[]> workingMasks = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        private int selectedTimelineSlotIndex = -1;
        private bool timelineSlotPopupOpen;
        private int metaPreviewSpotIndex;

        // Course List & Play state (unified course list — no Self/Received split!)
        private bool courseListEditMode;
        private int selectedCourseIndex;
        private LovePlusDokodemoCourse pendingPlayCourse;

        // Dynamic per-page photo texture pool + persistent-while-open spot thumbnail cache (0ms album clicks)
        private readonly List<Texture2D> dynamicTextures = new List<Texture2D>();
        private readonly Dictionary<string, Texture2D> spotThumbCache = new Dictionary<string, Texture2D>(StringComparer.Ordinal);
        private Texture2D previewPhotoTex;
        private Texture2D fallbackSilhouetteTex;

        public bool IsVisible => gameObject.activeSelf;
        public LovePlusDokodemoDateStore Store => store;

        public RectTransform[] TitleMotionTargets => layout == null
            ? Array.Empty<RectTransform>()
            : layout.GetComponentsInChildren<LovePlusOptionMenuItem>()
                .Select(item => (RectTransform)item.transform)
                .ToArray();

        public static LovePlusDokodemoDateUi Create(
            Transform parent,
            Font font,
            LovePlusDokodemoDateStore dateStore,
            LovePlusJsonSaveStore jsonSaveStore,
            Action backToTitle,
            Action<LovePlusDokodemoCourse, string> playCourse)
        {
            // Transparent root so the original animated 3DS scrolling Title grid/plus/heart background shows through!
            var root = new GameObject("Dokodemo Date UI", typeof(RectTransform));
            root.transform.SetParent(parent, false);
            var rect = (RectTransform)root.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            var ui = root.AddComponent<LovePlusDokodemoDateUi>();
            ui.uiFont = font;
            ui.store = dateStore;
            ui.saveStore = jsonSaveStore;
            ui.onBackToTitle = backToTitle;
            ui.onPlayCourse = playCourse;

            root.SetActive(false);
            return ui;
        }

        public void ShowHub(string initialStatus = null)
        {
            StopWebCam();
            CloseModal();
            currentPage = Page.MainMenu;
            mainBannerMessage = initialStatus ?? string.Empty;
            statusMessage = string.Empty;
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            Render();
            if (store != null && !store.HasSeenIntro && string.IsNullOrWhiteSpace(initialStatus))
            {
                var introMsg = LovePlusDokodemoOriginalArt.GetSystemText(220,
                    "通过「拍照」「编辑约会」可以\n制作属于你自己的约会。\n在「导入导出」中，还可以\n分享或导入他人的约会路线。");
                ShowInfoDialog(introMsg, () =>
                {
                    store.MarkIntroSeen();
                    CloseModal();
                });
            }
        }

        public void Hide()
        {
            CancelWhiteTransition();
            StopWebCam();
            CloseModal();
            CleanupPendingDateExportTemp();
            ClearDynamicTextures();
            ClearSpotThumbCache();
            DestroyPreviewTextures();
            gameObject.SetActive(false);
        }

        private void OnDisable()
        {
            CancelWhiteTransition();
            StopWebCam();
            waitingForPhotoPicker = false;
            waitingForDateFileIo = false;
        }

        private void OnDestroy()
        {
            CancelWhiteTransition();
            StopWebCam();
            CleanupPendingDateExportTemp();
            ClearDynamicTextures();
            ClearSpotThumbCache();
            DestroyPreviewTextures();
        }

        private void OnRectTransformDimensionsChange() => FitBodyIfNeeded();

        public void CloseToTitle()
        {
            PlayConfirmSound();
            StopWebCam();
            CloseModal();
            onBackToTitle?.Invoke();
        }

        private void Update()
        {
            var permError = pendingCameraPermissionError;
            if (permError != null)
            {
                pendingCameraPermissionError = null;
                statusMessage = permError;
                UpdateCameraStatusLabel();
            }

            if (pendingCameraLaunchAfterPermission)
            {
                pendingCameraLaunchAfterPermission = false;
                if (currentPage == Page.CameraCapture)
                    StartWebCamNow();
            }

            if (pendingPickedPhotoCancelled)
            {
                pendingPickedPhotoCancelled = false;
                waitingForPhotoPicker = false;
                statusMessage = "已取消选择照片";
                UpdateCameraStatusLabel();
            }

            var pickError = pendingPickedPhotoError;
            if (pickError != null)
            {
                pendingPickedPhotoError = null;
                waitingForPhotoPicker = false;
                statusMessage = "读取相册失败：" + pickError;
                UpdateCameraStatusLabel();
            }

            var pickedPath = pendingPickedPhotoPath;
            if (pickedPath != null)
            {
                pendingPickedPhotoPath = null;
                waitingForPhotoPicker = false;
                ConsumePickedPhotoFile(pickedPath, deleteAfterRead: true);
            }

            if (pendingDateImportCancelled)
            {
                pendingDateImportCancelled = false;
                waitingForDateFileIo = false;
                CloseModal();
            }

            var dateImportErr = pendingDateImportError;
            if (dateImportErr != null)
            {
                pendingDateImportError = null;
                waitingForDateFileIo = false;
                ShowInfoDialog("导入失败：" + dateImportErr, CloseModal);
            }

            var dateImportPath = pendingDateImportPath;
            if (dateImportPath != null)
            {
                pendingDateImportPath = null;
                waitingForDateFileIo = false;
                ConsumeImportedDatePackageFile(dateImportPath, deleteAfterRead: true);
            }

            var dateExportErr = pendingDateExportError;
            if (dateExportErr != null)
            {
                pendingDateExportError = null;
                waitingForDateFileIo = false;
                CleanupPendingDateExportTemp();
                ShowInfoDialog("导出失败：" + dateExportErr, CloseModal);
            }

            var dateExportStatus = pendingDateExportStatus;
            if (dateExportStatus != null)
            {
                pendingDateExportStatus = null;
                waitingForDateFileIo = false;
                var exportedCount = pendingDateExportCount;
                CleanupPendingDateExportTemp();
                if (!string.IsNullOrEmpty(dateExportStatus))
                    ShowInfoDialog($"已将全部 {exportedCount} 条约会路线\n导出为 .lpdate 文件。", CloseModal);
                else
                    CloseModal();
            }

            if (activeWebCam != null && activeWebCam.isPlaying && capturePhotoImage != null && capturePhotoRect != null)
            {
                var cw = activeWebCam.width;
                var ch = activeWebCam.height;
                var angle = NormalizeRotationAngle(activeWebCam.videoRotationAngle);
                var mirrored = activeWebCam.videoVerticallyMirrored;
                if (cw > 16 && ch > 16 &&
                    (cw != lastCamWidth || ch != lastCamHeight || angle != lastCamAngle ||
                     mirrored != lastCamMirrored || activeWebCamIsFrontFacing != lastCamFrontFacing))
                {
                    lastCamWidth = cw;
                    lastCamHeight = ch;
                    lastCamAngle = angle;
                    lastCamMirrored = mirrored;
                    lastCamFrontFacing = activeWebCamIsFrontFacing;
                    ApplyWebCamPreviewTransform(cw, ch, angle, mirrored, activeWebCamIsFrontFacing);
                    statusMessage = string.Empty;
                    UpdateCameraStatusLabel();
                }
            }
        }

        private static void SafeDestroy(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }

        private void PlayPressSound() => PlaySoundEffect?.Invoke(0x01000319u);
        private void PlayConfirmSound() => PlaySoundEffect?.Invoke(0x0100031au);

        private string CurrentPageTitle() => currentPage switch
        {
            Page.MainMenu => "随时随地约会",
            Page.CameraCapture => "拍照",
            Page.PhotoAlbum => albumPickerMode ? "选择照片" : "查看照片",
            Page.PhotoInfoEditor => "编辑照片",
            Page.MaskEditor => "编辑照片",
            Page.EditDateMenu => "编辑约会",
            Page.CourseTimeline => editingExistingCourse ? "再编辑约会" : "创建新约会",
            Page.CourseMetaEditor => editingExistingCourse ? "再编辑约会" : "创建新约会",
            Page.CourseList => courseListEditMode ? "再编辑约会" : "游玩约会",
            Page.SlotSelect => "游玩约会",
            Page.ShareMenu => "导入导出",
            _ => "随时随地约会",
        };

        // =========================================================================
        // Root Render Shell (LovePlusTitleBar + LovePlusSafeArea + Native 240pt Fit)
        // =========================================================================

        private void Render()
        {
            CloseModal();
            ClearDynamicTextures();
            capturePhotoImage = null;
            capturePhotoRect = null;
            captureSilhouetteRect = null;
            cameraStatusLabel = null;
            maskBackdropImage = null;
            maskOverlayImage = null;
            maskUpperForegroundImage = null;
            maskUndoButton = null;
            maskRedoButton = null;

            if (pageRoot != null)
            {
                SafeDestroy(pageRoot.gameObject);
                pageRoot = null;
            }

            pageRoot = FullScreenRect("Dokodemo Page Root", transform);

            // Uniform wide pure-white center vertical band across ALL Dokodemo Date pages (180u on PhotoAlbum matching gridCard, 186u everywhere else!)
            whiteBackdropStrip = null;
            whiteBackdropStripBaseWidth = currentPage == Page.PhotoAlbum ? 180f : 186f;
            if (whiteBackdropStripBaseWidth > 0f)
            {
                whiteBackdropStrip = CreateRect("Dokodemo White Center Strip", pageRoot, Vector2.zero, new Vector2(whiteBackdropStripBaseWidth, 0f));
                whiteBackdropStrip.anchorMin = new Vector2(0.5f, 0f);
                whiteBackdropStrip.anchorMax = new Vector2(0.5f, 1f);
                whiteBackdropStrip.pivot = new Vector2(0.5f, 0.5f);
                whiteBackdropStrip.offsetMin = new Vector2(-whiteBackdropStripBaseWidth * 0.5f, 0f);
                whiteBackdropStrip.offsetMax = new Vector2(whiteBackdropStripBaseWidth * 0.5f, 0f);
                var stripImg = whiteBackdropStrip.gameObject.AddComponent<Image>();
                stripImg.color = Color.white;
                stripImg.raycastTarget = false;
                whiteBackdropStrip.SetAsFirstSibling();
            }

            // Top title bar mounted directly on full-screen host (matches EventGallery & TitleOptions)
            if (LovePlusResources.Load<Texture2D>(LovePlusTitleBar.PlateResource) != null)
            {
                LovePlusTitleBar.Create(pageRoot, uiFont, "Dokodemo Title Bar", CurrentPageTitle());
            }
            else
            {
                var fallbackHeader = CreateRect("Dokodemo Title Fallback", pageRoot, Vector2.zero, new Vector2(240f, 28f));
                fallbackHeader.anchorMin = fallbackHeader.anchorMax = new Vector2(0.5f, 1f);
                fallbackHeader.pivot = new Vector2(0.5f, 1f);
                fallbackHeader.anchoredPosition = new Vector2(0f, -13f);
                CreateLabel(fallbackHeader, "Title Text", CurrentPageTitle(), Vector2.zero, new Vector2(240f, 28f),
                    LovePlusTitleBar.DefaultFontSize, FontStyle.Bold);
            }

            safeArea = FullScreenRect("Dokodemo Safe Area", pageRoot);
            safeArea.gameObject.AddComponent<LovePlusSafeArea>();

            bodyArea = CreateRect("Dokodemo Body Area", safeArea, Vector2.zero, Vector2.zero);
            bodyArea.anchorMin = Vector2.zero;
            bodyArea.anchorMax = Vector2.one;
            bodyArea.offsetMin = new Vector2(0f, 34f);
            bodyArea.offsetMax = new Vector2(0f, -40f);

            layout = CreateRect("Dokodemo Layout", bodyArea, Vector2.zero, new Vector2(LayoutWidth, LayoutHeight));
            layout.anchorMin = layout.anchorMax = layout.pivot = new Vector2(0.5f, 0.5f);
            lastFittedBodySize = new Vector2(-1f, -1f);

            switch (currentPage)
            {
                case Page.MainMenu: RenderMainMenu(); break;
                case Page.CameraCapture: RenderCameraCapture(); break;
                case Page.PhotoAlbum: RenderPhotoAlbum(); break;
                case Page.PhotoInfoEditor: RenderPhotoInfoEditor(); break;
                case Page.MaskEditor: RenderMaskEditor(); break;
                case Page.EditDateMenu: RenderEditDateMenu(); break;
                case Page.CourseTimeline: RenderCourseTimeline(); break;
                case Page.CourseMetaEditor: RenderCourseMetaEditor(); break;
                case Page.CourseList: RenderCourseList(); break;
                case Page.SlotSelect: RenderSlotSelect(); break;
                case Page.ShareMenu: RenderShareMenu(); break;
            }

            FitBodyIfNeeded();
        }

        private void FitBodyIfNeeded()
        {
            if (bodyArea == null || layout == null) return;
            var rect = bodyArea.rect;
            if (rect.width <= 1f || rect.height <= 1f) return;
            if (Mathf.Approximately(rect.width, lastFittedBodySize.x) &&
                Mathf.Approximately(rect.height, lastFittedBodySize.y))
            {
                return;
            }
            lastFittedBodySize = rect.size;
            // Native 1:1 on normal/tall portrait screens; shrink proportionally only if screen is smaller than 240x388.
            var scale = Mathf.Min(1f, rect.width / LayoutWidth, rect.height / LayoutHeight);
            layout.localScale = new Vector3(scale, scale, 1f);
            if (whiteBackdropStrip != null && whiteBackdropStripBaseWidth > 0f)
            {
                var halfW = whiteBackdropStripBaseWidth * scale * 0.5f;
                whiteBackdropStrip.offsetMin = new Vector2(-halfW, 0f);
                whiteBackdropStrip.offsetMax = new Vector2(halfW, 0f);
            }
        }

        private void RunWithWhiteTransition(Action onCovered, Func<bool> readyCheck = null, float maxReadyWaitSeconds = 0f)
        {
            if (!Application.isPlaying || !isActiveAndEnabled)
            {
                onCovered?.Invoke();
                return;
            }
            var hostCanvas = GetComponentInParent<Canvas>();
            if (hostCanvas == null)
            {
                onCovered?.Invoke();
                return;
            }
            var transition = LovePlusScreenTransition.ForCanvas(hostCanvas);
            if (transition.IsRunning || whiteTransitionRoutine != null)
            {
                onCovered?.Invoke();
                return;
            }
            whiteTransitionRoutine = StartCoroutine(RunWhiteTransitionCoroutine(transition, onCovered, readyCheck, maxReadyWaitSeconds));
        }

        private IEnumerator RunWhiteTransitionCoroutine(
            LovePlusScreenTransition transition, Action onCovered, Func<bool> readyCheck, float maxReadyWaitSeconds)
        {
            transition.Cover(0.14f, LovePlusScreenTransition.TransitionColor.White);
            var cover = transition.Surface;
            try
            {
                while (ReferenceEquals(transition.Surface, cover) && !transition.IsCovered)
                    yield return null;
                if (!ReferenceEquals(transition.Surface, cover) || !gameObject.activeInHierarchy)
                    yield break;

                onCovered?.Invoke();

                if (readyCheck != null && maxReadyWaitSeconds > 0f)
                {
                    var deadline = Time.realtimeSinceStartup + maxReadyWaitSeconds;
                    while (ReferenceEquals(transition.Surface, cover) &&
                           Time.realtimeSinceStartup < deadline &&
                           !readyCheck())
                    {
                        yield return null;
                    }
                }
                else
                {
                    yield return null;
                }

                if (ReferenceEquals(transition.Surface, cover))
                {
                    transition.Finish(0.20f);
                    while (ReferenceEquals(transition.Surface, cover))
                        yield return null;
                }
            }
            finally
            {
                if (ReferenceEquals(transition.Surface, cover))
                    transition.Cancel();
                whiteTransitionRoutine = null;
            }
        }

        private void CancelWhiteTransition()
        {
            if (whiteTransitionRoutine != null)
            {
                StopCoroutine(whiteTransitionRoutine);
                whiteTransitionRoutine = null;
            }
            var hostCanvas = GetComponentInParent<Canvas>();
            if (hostCanvas != null)
            {
                var transition = hostCanvas.rootCanvas.GetComponent<LovePlusScreenTransition>();
                if (transition != null && transition.IsRunning)
                    transition.Cancel();
            }
        }

        // =========================================================================
        // 1. Main Menu (p2.png)
        // =========================================================================

        private void RenderMainMenu()
        {
            var prompt = string.IsNullOrWhiteSpace(mainBannerMessage)
                ? "拍摄照片来创建属于您的\n专属约会路线吧。"
                : mainBannerMessage;
            CreatePromptLabel(layout, "Main Menu Prompt", prompt, new Vector2(0f, 128f), new Vector2(216f, 64f));

            var entries = new (string Name, string Label, Action Action)[]
            {
                ("Menu Camera", "拍照", OpenCameraCapture),
                ("Menu View Photos", "查看照片", () => OpenPhotoAlbum(pickerMode: false)),
                ("Menu Edit Date", "编辑约会", OpenEditDateMenu),
                ("Menu Play Date", "游玩约会", () => OpenCourseList(editMode: false)),
                ("Menu Share", "导入导出", OpenShareMenu),
            };

            // Exact same LovePlusOptionMenuItem default height (44), width (218), font & fontSize (14) as Event Gallery (图集)!
            const float startY = 42f;
            const float step = 48f;
            for (var i = 0; i < entries.Length; i++)
            {
                var item = entries[i];
                var btn = LovePlusOptionMenuItem.Create(
                    layout, uiFont, item.Name, item.Label,
                    new Vector2(0f, startY - i * step),
                    () => { PlayConfirmSound(); item.Action(); },
                    width: 218f, alignment: TextAnchor.MiddleCenter);
                BindPressSound(btn);
            }

            CreateBottomLeftBack(CloseToTitle);
        }

        // =========================================================================
        // 2. Camera Capture (p3.png) + 6-Page Pose Picker (p4.png / p5.png) + Save (p6.png)
        // =========================================================================

        private void OpenCameraCapture()
        {
            RunWithWhiteTransition(
                onCovered: () =>
                {
                    currentPage = Page.CameraCapture;
                    cameraPoseSelectOpen = false;
                    cameraPoseHelpOpen = false;
                    pendingCapturedPhotoBytes = null;
                    posePageIndex = Math.Clamp((captureGuideId - 1) / PosesPerPage, 0, TotalPosePages - 1);
                    statusMessage = string.Empty;
                    Render();
                    TryEnsureCameraStarted();
                },
                readyCheck: () => activeWebCam == null || !activeWebCam.isPlaying || (activeWebCam.width > 16 && activeWebCam.height > 16),
                maxReadyWaitSeconds: 0.45f);
        }

        private void RenderCameraCapture()
        {
            var currentGuide = LovePlusDokodemoDatePlaySession.GetGuide(captureGuideId);

            // Utility buttons placed cleanly ABOVE the camera viewport (zero overlap with camera preview!)
            if (!cameraPoseSelectOpen)
            {
                var pickBtn = CreateViewportUtilityChip(layout, "Load Local Photo", "相册",
                    new Vector2(-92f, 180f), new Vector2(44f, 19f),
                    () => { PlayConfirmSound(); LoadLocalPhotoFromSystem(); });
                BindPressSound(pickBtn);

                var camDevices = WebCamTexture.devices;
                if (camDevices != null && camDevices.Length > 1)
                {
                    var flipBtn = CreateViewportUtilityChip(layout, "Switch Camera Lens", "切镜头",
                        new Vector2(90f, 180f), new Vector2(48f, 19f),
                        () => { PlayConfirmSound(); SwitchWebCamFacing(); });
                    BindPressSound(flipBtn);
                }
                else
                {
                    // Offline/Editor fallback sample capture trigger when no hardware webcam exists
                    var sampleBtn = CreateViewportUtilityChip(layout, "Sample Photo", "示例",
                        new Vector2(92f, 180f), new Vector2(44f, 19f),
                        () =>
                        {
                            PlayConfirmSound();
                            StopWebCam();
                            pendingCapturedPhotoBytes = GenerateSampleLandscapePng(store.GetSpotAlbum().Count, 1);
                            Render();
                            PromptSaveCapturedPhoto();
                        });
                    BindPressSound(sampleBtn);
                }
            }

            // Full-width 5:3 Camera Viewport (240x144, zero left/right padding!)
            var vp = CreateDarkViewport(layout, "Camera Viewport", new Vector2(0f, 95f), new Vector2(CameraViewportWidth, CameraViewportHeight));

            var photoGo = new GameObject("Live Camera Photo", typeof(RectTransform), typeof(RawImage));
            photoGo.transform.SetParent(vp, false);
            capturePhotoRect = (RectTransform)photoGo.transform;
            capturePhotoRect.sizeDelta = new Vector2(CameraViewportWidth, CameraViewportHeight);
            capturePhotoImage = photoGo.GetComponent<RawImage>();
            capturePhotoImage.raycastTarget = false;

            if (activeWebCam != null && activeWebCam.isPlaying)
            {
                capturePhotoImage.texture = activeWebCam;
                capturePhotoImage.color = Color.white;
                if (activeWebCam.width > 16 && activeWebCam.height > 16)
                {
                    var angle = NormalizeRotationAngle(activeWebCam.videoRotationAngle);
                    var mirrored = activeWebCam.videoVerticallyMirrored;
                    lastCamWidth = activeWebCam.width;
                    lastCamHeight = activeWebCam.height;
                    lastCamAngle = angle;
                    lastCamMirrored = mirrored;
                    lastCamFrontFacing = activeWebCamIsFrontFacing;
                    ApplyWebCamPreviewTransform(activeWebCam.width, activeWebCam.height, angle, mirrored, activeWebCamIsFrontFacing);
                }
            }
            else if (pendingCapturedPhotoBytes != null && pendingCapturedPhotoBytes.Length > 0)
            {
                LoadPreviewPhotoTex(pendingCapturedPhotoBytes);
                capturePhotoImage.texture = previewPhotoTex;
                capturePhotoImage.color = Color.white;
                capturePhotoImage.uvRect = new Rect(0f, 0f, 1f, 1f);
                capturePhotoRect.localEulerAngles = Vector3.zero;
                var fillScale = Mathf.Max(
                    CameraViewportWidth / Mathf.Max(1f, previewPhotoTex.width),
                    CameraViewportHeight / Mathf.Max(1f, previewPhotoTex.height));
                capturePhotoRect.sizeDelta = new Vector2(previewPhotoTex.width * fillScale, previewPhotoTex.height * fillScale);
            }
            else
            {
                capturePhotoImage.texture = null;
                capturePhotoImage.color = new Color(0.02f, 0.02f, 0.03f, 1f);
            }

            // Original 3DS magenta heroine silhouette overlay (Package_04082..04127/GUIDE_*.png, 400x240 active UV)
            if (cameraSilhouetteVisible || cameraPoseSelectOpen)
            {
                var silGo = new GameObject("Heroine Silhouette", typeof(RectTransform), typeof(RawImage));
                silGo.transform.SetParent(vp, false);
                captureSilhouetteRect = (RectTransform)silGo.transform;
                captureSilhouetteRect.sizeDelta = new Vector2(CameraViewportWidth, CameraViewportHeight);
                var silRaw = silGo.GetComponent<RawImage>();
                silRaw.raycastTarget = false;
                var origSil = LovePlusDokodemoOriginalArt.LoadGuideSilhouette(captureGuideId);
                if (origSil != null)
                {
                    silRaw.texture = origSil;
                    silRaw.uvRect = LovePlusDokodemoOriginalArt.GuideActiveUvRect;
                    silRaw.color = Color.white;
                }
                else
                {
                    if (fallbackSilhouetteTex != null) SafeDestroy(fallbackSilhouetteTex);
                    fallbackSilhouetteTex = BuildFallbackSilhouetteTexture(captureGuideId, capturePoseIndex, 160, 96);
                    silRaw.texture = fallbackSilhouetteTex;
                    silRaw.uvRect = new Rect(0f, 0f, 1f, 1f);
                    silRaw.color = Color.white;
                }
            }

            // Pose Help semi-transparent grey-framed overlay on upper viewport (matches p5.png!)
            if (cameraPoseSelectOpen && cameraPoseHelpOpen)
            {
                var helpCard = CreateRect("Pose Help Overlay", vp, Vector2.zero, new Vector2(196f, 114f));
                var helpBg = helpCard.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
                helpBg.color = new Color32(126, 128, 132, 198);
                helpBg.ConfigureBorder(8f, 1.8f, new Color32(246, 248, 250, 245), 0f);
                helpBg.raycastTarget = false;

                var helpLbl = CreateLabel(helpCard, "Pose Help Text",
                    LovePlusDokodemoOriginalArt.GetGuideDescription(captureGuideId),
                    Vector2.zero, new Vector2(178f, 98f), 10);
                helpLbl.color = new Color32(28, 30, 32, 255);
                helpLbl.lineSpacing = 1.18f;
            }

            if (cameraPoseSelectOpen)
            {
                RenderPosePickerLower(currentGuide);
                return;
            }

            // ---- Lower Camera Control Panel (refined compact shutter & ON/OFF inside widened white band!) ----

            // 1. Pose Name Pill Box (站立 1)
            var posePill = CreatePillDisplay(layout, "Pose Name Pill",
                LovePlusDokodemoOriginalArt.GetGuideName(captureGuideId),
                new Vector2(0f, 6f), new Vector2(162f, 20f),
                () =>
                {
                    PlayConfirmSound();
                    cameraPoseSelectOpen = true;
                    cameraPoseHelpOpen = false;
                    posePageIndex = Math.Clamp((captureGuideId - 1) / PosesPerPage, 0, TotalPosePages - 1);
                    Render();
                });
            BindPressSound(posePill);

            // 2. Original 3DS Camera Shutter Button (compact 86u matching original balance)
            var shutterBtn = LovePlusDokodemoOriginalArt.CreateCameraShutterButton(
                layout, uiFont, "Toggle Camera", new Vector2(0f, -52f), 86f,
                () => { PlayConfirmSound(); HandleCameraShutterPressed(); });
            BindPressSound(shutterBtn);

            // Subtle camera error/status text only when non-empty
            cameraStatusLabel = CreateLabel(layout, "Camera Status", statusMessage,
                new Vector2(0f, -100f), new Vector2(218f, 14f), 8);
            cameraStatusLabel.color = new Color32(110, 114, 120, 255);

            // 3. Horizontally centered "拍摄花絮" label + centered ON | OFF toggle, with Pose Grid Icon on the right inside the 186u white band!
            var guideLbl = CreateLabel(layout, "Guide Label", "拍摄花絮", new Vector2(0f, -112f), new Vector2(84f, 13f), 9, FontStyle.Bold);
            guideLbl.color = LovePlusTitleBar.TitleColor;

            var toggleBtn = LovePlusDokodemoOriginalArt.CreateGuideToggle(
                layout, uiFont, "Guide Toggle", new Vector2(0f, -133f), new Vector2(80f, 22f),
                cameraSilhouetteVisible,
                () =>
                {
                    PlayConfirmSound();
                    cameraSilhouetteVisible = !cameraSilhouetteVisible;
                    Render();
                });
            BindPressSound(toggleBtn);

            var poseListBtn = LovePlusDokodemoOriginalArt.CreateSquareIconButton(
                layout, uiFont, "Open Pose Picker", new Vector2(68f, -133f), 32f,
                LovePlusDokodemoOriginalArt.IconPoseList, "姿势",
                () =>
                {
                    PlayConfirmSound();
                    cameraPoseSelectOpen = true;
                    cameraPoseHelpOpen = false;
                    posePageIndex = Math.Clamp((captureGuideId - 1) / PosesPerPage, 0, TotalPosePages - 1);
                    Render();
                });
            BindPressSound(poseListBtn);

            CreateBottomLeftBack(() =>
            {
                PlayConfirmSound();
                StopWebCam();
                currentPage = Page.MainMenu;
                Render();
            });
        }

        private void RenderPosePickerLower(LovePlusDokodemoDatePlaySession.GuideDefinition currentGuide)
        {
            // 3x3 Pose Grid in ORIGINAL COLUMN-MAJOR order (Lyt_De0102.bclyt & p4.png)
            const float cellStepX = 48f;
            const float cellStepY = 47f;
            const float gridCenterY = -56f;
            // Top edge of row 0 = gridCenterY + cellStepY + tileSz/2 = -56 + 47 + 22 = +13f.
            // Align Pose Help button's visible top edge (+11.7f from center for size=30f) flush with +13f -> y = +1f!
            var helpBtn = LovePlusDokodemoOriginalArt.CreateSquareIconButton(
                layout, uiFont, "Pose Help Toggle", new Vector2(96f, 1f), 30f,
                LovePlusDokodemoOriginalArt.IconPoseHelp, "说明",
                () =>
                {
                    PlayConfirmSound();
                    cameraPoseHelpOpen = !cameraPoseHelpOpen;
                    Render();
                }, selected: cameraPoseHelpOpen);
            BindPressSound(helpBtn);

            var startGuide = posePageIndex * PosesPerPage + 1;
            for (var i = 0; i < PosesPerPage; i++)
            {
                var gid = startGuide + i;
                if (gid > 46) break;
                var col = i / 3;
                var row = i % 3;
                var px = (col - 1) * cellStepX;
                var py = gridCenterY + (1 - row) * cellStepY;
                var captured = (byte)gid;
                var tileBtn = CreateOriginalPoseTile(layout, captured, new Vector2(px, py), captured == captureGuideId, () =>
                {
                    PlayConfirmSound();
                    captureGuideId = captured;
                    capturePoseIndex = 0;
                    Render();
                });
                BindPressSound(tileBtn);
            }

            // Left / Right HD Circular Arrows (LovePlusGalleryArrowGraphic with Com_Btn_Arrow01_L fallback)
            var prevBtn = LovePlusDokodemoOriginalArt.CreateCircularArrowButton(
                layout, "Pose Prev Page", new Vector2(-96f, gridCenterY), 26f, right: false, () =>
                {
                    PlayConfirmSound();
                    posePageIndex = posePageIndex <= 0 ? TotalPosePages - 1 : posePageIndex - 1;
                    Render();
                });
            var nextBtn = LovePlusDokodemoOriginalArt.CreateCircularArrowButton(
                layout, "Pose Next Page", new Vector2(96f, gridCenterY), 26f, right: true, () =>
                {
                    PlayConfirmSound();
                    posePageIndex = posePageIndex >= TotalPosePages - 1 ? 0 : posePageIndex + 1;
                    Render();
                });
            BindPressSound(prevBtn);
            BindPressSound(nextBtn);

            // Original 0100_num page counter (1/6) + semantic label for accessibility/smoke verification
            var pageText = $"{posePageIndex + 1} / {TotalPosePages}";
            LovePlusDokodemoOriginalArt.CreatePageCounter(layout, uiFont, "Pose Page Counter", $"{posePageIndex + 1}/{TotalPosePages}",
                new Vector2(0f, -148f), 20f);
            var semanticPageLbl = CreateLabel(layout, "Pose Page Indicator", pageText, new Vector2(0f, -148f), new Vector2(56f, 16f), 10);
            if (LovePlusDokodemoOriginalArt.LoadTexture(LovePlusDokodemoOriginalArt.PageDigitKey(0)) != null)
                semanticPageLbl.color = Color.clear;

            CreateBottomLeftBack(() =>
            {
                PlayConfirmSound();
                cameraPoseSelectOpen = false;
                cameraPoseHelpOpen = false;
                Render();
            });
            CreateBottomRightAction("确定", () =>
            {
                PlayConfirmSound();
                cameraPoseSelectOpen = false;
                cameraPoseHelpOpen = false;
                Render();
            }, interactable: true);
        }

        private Button CreateOriginalPoseTile(Transform parent, byte guideId, Vector2 pos, bool selected, Action onClick)
        {
            const float tileSz = 44f;
            var go = new GameObject($"Pose Cell {guideId}", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchoredPosition = pos;
            rect.sizeDelta = new Vector2(tileSz, tileSz);
            go.GetComponent<Image>().color = Color.clear;

            var vis = CreateRect("Visual", go.transform, Vector2.zero, new Vector2(tileSz, tileSz));
            var press = go.AddComponent<LovePlusDokodemoOriginalArt.PressOffsetVisual>();
            press.Visual = vis;

            var iconTex = LovePlusDokodemoOriginalArt.LoadGuideIcon(guideId);
            var baseTex = LovePlusDokodemoOriginalArt.LoadTexture(LovePlusDokodemoOriginalArt.GuideTileBase);
            var shadowTex = LovePlusDokodemoOriginalArt.LoadTexture(LovePlusDokodemoOriginalArt.GuideTileShadow);
            var flareTex = LovePlusDokodemoOriginalArt.LoadTexture(LovePlusDokodemoOriginalArt.GuideTileFlare);

            if (iconTex != null)
            {
                // Exact Lyt_De0102 proportions: shadow 64x64 offset (+1.5,-3), base 56x56, icon 50x50, flare 96x96
                var s = tileSz / 56f;
                if (shadowTex != null)
                    LovePlusDokodemoOriginalArt.AddRawLayer(vis, "Shadow", shadowTex, new Vector2(1.5f * s, -2.5f * s), new Vector2(64f * s, 64f * s));
                if (baseTex != null)
                    LovePlusDokodemoOriginalArt.AddRawLayer(vis, "Base", baseTex, Vector2.zero, new Vector2(56f * s, 56f * s));
                LovePlusDokodemoOriginalArt.AddRawLayer(vis, "GuideIcon", iconTex, Vector2.zero, new Vector2(50f * s, 50f * s));
                if (selected)
                {
                    if (flareTex != null)
                    {
                        LovePlusDokodemoOriginalArt.AddRawLayer(vis, "Flare", flareTex, Vector2.zero, new Vector2(96f * s, 96f * s));
                    }
                    else
                    {
                        var ring = CreateRect("SelectRing", vis, Vector2.zero, new Vector2(tileSz + 2f, tileSz + 2f));
                        var g = ring.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
                        g.color = Color.clear;
                        g.ConfigureBorder(5f, 2f, LovePlusTexturedButton.HighlightBorderColor, 0f);
                        g.raycastTarget = false;
                    }
                }
            }
            else
            {
                var bg = vis.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
                bg.color = new Color32(214, 234, 250, 255);
                bg.ConfigureBorder(5f, selected ? 2.5f : 1f,
                    selected ? LovePlusTexturedButton.HighlightBorderColor : new Color32(160, 175, 185, 255), 0f);
                bg.raycastTarget = false;
                CreateLabel(vis, "FallbackName", LovePlusDokodemoOriginalArt.GetGuideName(guideId),
                    Vector2.zero, new Vector2(tileSz - 4f, tileSz - 4f), 8, FontStyle.Bold);
            }

            var btn = go.GetComponent<Button>();
            btn.transition = Selectable.Transition.None;
            btn.onClick.AddListener(() => onClick?.Invoke());
            return btn;
        }

        private void HandleCameraShutterPressed()
        {
            if (activeWebCam != null && activeWebCam.isPlaying)
            {
                if (activeWebCam.width <= 16 || activeWebCam.height <= 16)
                {
                    statusMessage = "摄像头预热中，请稍候…";
                    UpdateCameraStatusLabel();
                    return;
                }
                var angle = NormalizeRotationAngle(activeWebCam.videoRotationAngle);
                var mirrored = activeWebCam.videoVerticallyMirrored;
                var uprightPixels = TransformPixels32(
                    activeWebCam.GetPixels32(),
                    activeWebCam.width,
                    activeWebCam.height,
                    angle,
                    mirrored,
                    horizontallyMirrored: activeWebCamIsFrontFacing,
                    out var dstW,
                    out var dstH);
                // Crop to the exact 5:3 center-fill region visible inside the viewfinder behind GUIDE_*.png
                // so Mask Editor (228x137 / 220x132), 160x96 foreground mask, and course playback align 1:1.
                uprightPixels = CropPixels32ToAspect(uprightPixels, dstW, dstH, DokodemoPhotoAspect, out dstW, out dstH);
                uprightPixels = ResizePixels32MaxEdge(uprightPixels, dstW, dstH, MaxImportedPhotoEdge, out dstW, out dstH);
                var snap = new Texture2D(dstW, dstH, TextureFormat.RGB24, false);
                snap.SetPixels32(uprightPixels);
                snap.Apply(false, false);
                pendingCapturedPhotoBytes = snap.EncodeToJPG(88);
                SafeDestroy(snap);
                StopWebCam();
                Render();
                PromptSaveCapturedPhoto();
                return;
            }
            TryEnsureCameraStarted();
        }

        public void TriggerSampleCaptureForTests()
        {
            StopWebCam();
            pendingCapturedPhotoBytes = GenerateSampleLandscapePng(store != null ? store.GetSpotAlbum().Count : 0, 1);
            Render();
            PromptSaveCapturedPhoto();
        }

        private void PromptSaveCapturedPhoto()
        {
            // Exact p6.png confirmation dialog (TRB 0xc000[118])
            var msg = LovePlusDokodemoOriginalArt.GetSystemText(118,
                "要保存拍摄的照片吗？\n将照片添加到约会路线后，\n即可通过本地通信\n向其他人公开。请勿包含\n令他人不快、违法、\n侵犯他人权利的内容\n以及个人信息等。");
            ShowConfirmDialog(
                msg,
                onConfirm: () =>
                {
                    CloseModal();
                    try
                    {
                        var now = DateTime.Now;
                        var spot = CreateDefaultSpot(store.GetSpotAlbum().Count + 1);
                        spot.Title = $"スポット{now:MMdd}";
                        spot.CreatedAtUtc = DateTime.UtcNow.ToString("O");
                        spot.GuideId = captureGuideId;
                        spot.PoseIndex = capturePoseIndex;
                        var emptyMask = new byte[spot.MaskWidth * spot.MaskHeight];
                        var saved = store.SaveSpotToAlbum(spot, pendingCapturedPhotoBytes, emptyMask);
                        InvalidateSpotThumbCache(saved.SpotId);
                        selectedAlbumSpotId = saved.SpotId;
                        pendingCapturedPhotoBytes = null;
                        ShowInfoDialog("照片已保存至照片库。", () =>
                        {
                            CloseModal();
                            if (currentPage == Page.CameraCapture)
                            {
                                Render();
                                TryEnsureCameraStarted();
                            }
                        });
                    }
                    catch (Exception ex)
                    {
                        pendingCapturedPhotoBytes = null;
                        ShowInfoDialog("保存照片失败：" + ex.Message, CloseModal);
                    }
                },
                onCancel: () =>
                {
                    CloseModal();
                    pendingCapturedPhotoBytes = null;
                    Render();
                    TryEnsureCameraStarted();
                });
        }

        private void TryEnsureCameraStarted()
        {
            if (activeWebCam != null && activeWebCam.isPlaying) return;
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Camera))
            {
                var callbacks = new UnityEngine.Android.PermissionCallbacks();
                callbacks.PermissionGranted += _ => { pendingCameraLaunchAfterPermission = true; };
                callbacks.PermissionDenied += _ => { pendingCameraPermissionError = "未授予相机权限，可点左上角「相册」选图"; };
                callbacks.PermissionDeniedAndDontAskAgain += _ => { pendingCameraPermissionError = "相机权限已拒绝，可点左上角「相册」选图"; };
                statusMessage = "正在请求系统相机权限…";
                UpdateCameraStatusLabel();
                UnityEngine.Android.Permission.RequestUserPermission(UnityEngine.Android.Permission.Camera, callbacks);
                return;
            }
#endif
            StartWebCamNow();
        }

        private void StartWebCamNow()
        {
            try
            {
                var devices = WebCamTexture.devices;
                if (devices == null || devices.Length == 0)
                {
                    statusMessage = "未检测到摄像头，可点左上角「相册」选图";
                    UpdateCameraStatusLabel();
                    return;
                }
                if (!webCamIndexInitialized)
                {
                    selectedWebCamIndex = SelectDefaultWebCamIndex(devices);
                    webCamIndexInitialized = true;
                }
                selectedWebCamIndex = Math.Clamp(selectedWebCamIndex, 0, devices.Length - 1);
                activeWebCamIsFrontFacing = devices[selectedWebCamIndex].isFrontFacing;
                activeWebCam = new WebCamTexture(devices[selectedWebCamIndex].name, 1280, 960, 30);
                activeWebCam.Play();
                lastCamWidth = 0;
                lastCamHeight = 0;
                lastCamAngle = -1;
                lastCamMirrored = false;
                lastCamFrontFacing = activeWebCamIsFrontFacing;
                statusMessage = string.Empty;
                Render();
            }
            catch (Exception ex)
            {
                StopWebCam();
                statusMessage = "摄像头启动失败：" + ex.Message;
                UpdateCameraStatusLabel();
            }
        }

        private void SwitchWebCamFacing()
        {
            var devices = WebCamTexture.devices;
            if (devices == null || devices.Length <= 1) return;
            selectedWebCamIndex = (selectedWebCamIndex + 1) % devices.Length;
            webCamIndexInitialized = true;
            StopWebCam();
            StartWebCamNow();
        }

        private static int SelectDefaultWebCamIndex(WebCamDevice[] devices)
        {
            if (devices == null || devices.Length == 0) return 0;
            for (var i = 0; i < devices.Length; i++)
                if (!devices[i].isFrontFacing) return i;
            return 0;
        }

        private void ApplyWebCamPreviewTransform(
            int camW,
            int camH,
            int rotationAngleCw,
            bool verticallyMirrored,
            bool horizontallyMirrored = false)
        {
            if (capturePhotoImage == null || capturePhotoRect == null) return;
            var rotated90 = rotationAngleCw == 90 || rotationAngleCw == 270;
            var dispW = rotated90 ? camH : camW;
            var dispH = rotated90 ? camW : camH;
            // Aspect-fill inside the full-width 5:3 viewfinder (masked by RectMask2D on viewport!) so there are no black sidebars!
            var fillScale = Mathf.Max(CameraViewportWidth / Mathf.Max(1f, dispW), CameraViewportHeight / Mathf.Max(1f, dispH));
            var fillW = dispW * fillScale;
            var fillH = dispH * fillScale;
            capturePhotoRect.sizeDelta = rotated90 ? new Vector2(fillH, fillW) : new Vector2(fillW, fillH);
            capturePhotoRect.localEulerAngles = new Vector3(0f, 0f, -rotationAngleCw);
            var flipU = !rotated90 && horizontallyMirrored;
            var flipV = rotated90 ? (verticallyMirrored ^ horizontallyMirrored) : verticallyMirrored;
            capturePhotoImage.uvRect = new Rect(
                flipU ? 1f : 0f,
                flipV ? 1f : 0f,
                flipU ? -1f : 1f,
                flipV ? -1f : 1f);
            if (captureSilhouetteRect != null)
                captureSilhouetteRect.sizeDelta = new Vector2(CameraViewportWidth, CameraViewportHeight);
        }

        private void UpdateCameraStatusLabel()
        {
            if (cameraStatusLabel != null)
                cameraStatusLabel.text = statusMessage ?? string.Empty;
        }

        private void StopWebCam()
        {
            lastCamWidth = 0;
            lastCamHeight = 0;
            lastCamAngle = -1;
            lastCamMirrored = false;
            lastCamFrontFacing = false;
            activeWebCamIsFrontFacing = false;
            if (activeWebCam == null) return;
            if (activeWebCam.isPlaying) activeWebCam.Stop();
            SafeDestroy(activeWebCam);
            activeWebCam = null;
        }

        // =========================================================================
        // 3. Photo Album (拍照 p1 / p2 / p5 / xxxx.png) & Photo Picker
        // =========================================================================

        private void OpenPhotoAlbum(bool pickerMode)
        {
            StopWebCam();
            RunWithWhiteTransition(onCovered: () =>
            {
                albumPickerMode = pickerMode;
                albumActionPopupOpen = false;
                currentPage = Page.PhotoAlbum;
                var album = GetSortedAlbum();
                if (album.Count > 0)
                {
                    var idx = album.FindIndex(s => string.Equals(s.SpotId, selectedAlbumSpotId, StringComparison.Ordinal));
                    if (idx < 0)
                    {
                        selectedAlbumSpotId = album[0].SpotId;
                        albumPageIndex = 0;
                    }
                    else
                    {
                        albumPageIndex = idx / AlbumPhotosPerPage;
                    }
                }
                else
                {
                    selectedAlbumSpotId = null;
                    albumPageIndex = 0;
                }
                Render();
                if (!pickerMode && store != null && !store.HasSeenAlbumHint)
                {
                    var hintMsg = LovePlusDokodemoOriginalArt.GetSystemText(128,
                        "使用右下方的编辑按钮，\n可以创建照片蒙版，\n也可以设置照片信息。");
                    ShowInfoDialog(hintMsg, () =>
                    {
                        store.MarkAlbumHintSeen();
                        CloseModal();
                    });
                }
            });
        }

        private List<LovePlusDokodemoSpot> GetSortedAlbum()
        {
            var list = store != null ? store.GetSpotAlbum().ToList() : new List<LovePlusDokodemoSpot>();
            // Always sort by capture date descending (newest first).
            list.Sort((a, b) => string.Compare(b.CreatedAtUtc, a.CreatedAtUtc, StringComparison.Ordinal));
            return list;
        }

        private void RenderPhotoAlbum()
        {
            var album = GetSortedAlbum();
            var selected = album.FirstOrDefault(s => string.Equals(s.SpotId, selectedAlbumSpotId, StringComparison.Ordinal));
            if (selected == null && album.Count > 0)
            {
                selected = album[0];
                selectedAlbumSpotId = selected.SpotId;
            }

            // Upper Spot Info Card: full screen width (240u, zero left/right padding!) & taller height (170u) for clean row spacing!
            var infoCard = CreateCleanWhitePanel(layout, "Photo Info Card", new Vector2(0f, 106f), new Vector2(240f, 170f));
            Action openSelectedInfoEditor = !albumPickerMode && selected != null
                ? () =>
                {
                    PlayConfirmSound();
                    albumActionPopupOpen = false;
                    editingAlbumSpot = selected.Clone();
                    currentPage = Page.PhotoInfoEditor;
                    Render();
                }
                : null;
            RenderSpotDetailHeader(infoCard, selected, openSelectedInfoEditor);

            // Lower 2x2 Thumbnail Grid Card (180u wide matching the 180u white background band; arrows sit cleanly outside!)
            var gridCard = CreateCleanWhitePanel(layout, "Album Grid Card", new Vector2(0f, -72f), new Vector2(180f, 144f));

            if (album.Count == 0)
            {
                CreateLabel(gridCard, "Empty Album",
                    LovePlusDokodemoOriginalArt.GetSystemText(1, "可浏览的照片\n一张也没有。\n拍照请从\n「拍照」中进行。"),
                    Vector2.zero, new Vector2(156f, 80f), 10);
            }
            else
            {
                var baseIdx = albumPageIndex * AlbumPhotosPerPage;
                const float thumbW = 74f;
                const float thumbH = 44f;
                for (var i = 0; i < AlbumPhotosPerPage; i++)
                {
                    var row = i / 2;
                    var col = i % 2;
                    var px = col == 0 ? -42f : 42f;
                    var py = row == 0 ? 34f : -20f;
                    var idx = baseIdx + i;
                    if (idx < album.Count)
                    {
                        var spot = album[idx];
                        var isSel = selected != null && string.Equals(spot.SpotId, selected.SpotId, StringComparison.Ordinal);
                        var slotRect = CreateRect($"Album Slot {i}", gridCard, new Vector2(px, py), new Vector2(thumbW, thumbH));
                        // Explicit raycastable hit target so every tap reliably switches selection!
                        var hit = slotRect.gameObject.AddComponent<Image>();
                        hit.color = Color.clear;
                        hit.raycastTarget = true;
                        CreatePhotoThumbnailBox(slotRect, spot, Vector2.zero, new Vector2(thumbW, thumbH),
                            highlightBorder: isSel, animateHighlight: isSel);
                        var btn = slotRect.gameObject.AddComponent<Button>();
                        btn.transition = Selectable.Transition.None;
                        btn.targetGraphic = hit;
                        btn.onClick.AddListener(() =>
                        {
                            PlayConfirmSound();
                            if (albumPickerMode)
                            {
                                AssignPickedPhotoToTimeline(spot);
                                return;
                            }
                            if (isSel)
                            {
                                albumActionPopupOpen = true;
                                Render();
                            }
                            else
                            {
                                selectedAlbumSpotId = spot.SpotId;
                                albumActionPopupOpen = false;
                                Render();
                            }
                        });
                        BindPressSound(btn);
                    }
                    else
                    {
                        // Exact flat medium-grey empty slot matching 拍照 p1.png
                        var empty = CreateRect($"Album Empty {i}", gridCard, new Vector2(px, py), new Vector2(thumbW, thumbH));
                        var bg = empty.gameObject.AddComponent<Image>();
                        bg.color = new Color32(166, 168, 170, 255);
                        bg.raycastTarget = false;
                    }
                }
            }

            // Original 0100_num 01/25 page counter inside bottom of grid card
            LovePlusDokodemoOriginalArt.CreatePageCounter(gridCard, uiFont, "Album Page Counter",
                $"{albumPageIndex + 1:00}/{TotalAlbumPages:00}", new Vector2(0f, -58f), 17f);

            // HD Circular Left / Right Arrows positioned cleanly OUTSIDE the 180u grid card (x = +-105f, 3u gap outside +-90f!)
            var prevBtn = LovePlusDokodemoOriginalArt.CreateCircularArrowButton(
                layout, "Album Prev Page", new Vector2(-105f, -68f), 24f, right: false, () =>
                {
                    PlayConfirmSound();
                    albumPageIndex = albumPageIndex <= 0 ? TotalAlbumPages - 1 : albumPageIndex - 1;
                    albumActionPopupOpen = false;
                    Render();
                });
            var nextBtn = LovePlusDokodemoOriginalArt.CreateCircularArrowButton(
                layout, "Album Next Page", new Vector2(105f, -68f), 24f, right: true, () =>
                {
                    PlayConfirmSound();
                    albumPageIndex = albumPageIndex >= TotalAlbumPages - 1 ? 0 : albumPageIndex + 1;
                    albumActionPopupOpen = false;
                    Render();
                });
            BindPressSound(prevBtn);
            BindPressSound(nextBtn);

            // 3-Icon Action Popup overlay (matches 拍照p2.png & Pts_0200_popup.bclyt!)
            if (!albumPickerMode && albumActionPopupOpen && selected != null)
                RenderAlbumActionPopup(selected);

            CreateBottomLeftBack(() =>
            {
                PlayConfirmSound();
                if (albumActionPopupOpen)
                {
                    albumActionPopupOpen = false;
                    Render();
                }
                else if (albumPickerMode)
                {
                    albumPickerMode = false;
                    currentPage = Page.CourseTimeline;
                    Render();
                }
                else
                {
                    currentPage = Page.MainMenu;
                    Render();
                }
            });

            if (albumPickerMode)
            {
                CreateBottomRightAction("确定", () =>
                {
                    if (selected == null) return;
                    PlayConfirmSound();
                    AssignPickedPhotoToTimeline(selected);
                }, interactable: selected != null);
            }
            else if (!albumActionPopupOpen)
            {
                CreateBottomRightAction("编辑", () =>
                {
                    if (selected == null) return;
                    PlayConfirmSound();
                    albumActionPopupOpen = true;
                    Render();
                }, interactable: selected != null);
            }
        }

        private void RenderSpotDetailHeader(Transform card, LovePlusDokodemoSpot spot, Action onEditInfo)
        {
            // Top half inside 240x170 card: left photo thumbnail (78x48) + right 3 rows (景点名, 拍摄时间, 备注)
            var thumbPos = new Vector2(-74f, 48f);
            if (spot != null)
            {
                CreatePhotoThumbnailBox(card, spot, thumbPos, new Vector2(78f, 48f));
            }
            else
            {
                var empty = CreateRect("No Spot Thumb", card, thumbPos, new Vector2(78f, 48f));
                empty.gameObject.AddComponent<Image>().color = new Color32(166, 168, 170, 255);
            }

            CreateInfoPillRow(card, "景点名", spot?.Title ?? "—", new Vector2(44f, 66f), 140f, 38f, 16f, onEditInfo);
            CreateInfoPillRow(card, "拍摄时间", spot != null ? FormatDateYmd(spot.CreatedAtUtc) : "—", new Vector2(44f, 47f), 140f, 38f, 16f, onEditInfo);
            CreateInfoPillRow(card, "备注", string.IsNullOrWhiteSpace(spot?.Comment) ? string.Empty : spot.Comment,
                new Vector2(44f, 22f), 140f, 38f, 26f, onEditInfo);

            // Bottom half: 2 columns with ORIGINAL coral/grey stars + generous vertical breathing room below dividers!
            var seasonTxt = GetSeasonLabel(spot?.Season ?? 0);
            var timeTxt = GetTimeLabel(spot?.TimeSlot ?? 0);
            var weatherTxt = GetWeatherLabel(spot?.Weather ?? 0);
            var moodTxt = GetMoodLabel(spot?.Environment ?? 0);
            var placeTxt = GetPlaceLabel(spot?.SpotCategory ?? 0);
            var sitTxt = GetSituationLabel(spot?.SituationId ?? 0);

            CreateStarBadgeRow(card, "季节", seasonTxt, new Vector2(-56f, -6f), (spot?.Season ?? 0) > 0, onEditInfo);
            CreateStarBadgeRow(card, "时间", timeTxt, new Vector2(56f, -6f), (spot?.TimeSlot ?? 0) > 0, onEditInfo);
            AddSubtleDivider(card, new Vector2(-56f, -18f), 104f);
            AddSubtleDivider(card, new Vector2(56f, -18f), 104f);

            CreateStarBadgeRow(card, "天气", weatherTxt, new Vector2(-56f, -29f), (spot?.Weather ?? 0) > 0, onEditInfo);
            CreateStarBadgeRow(card, "氛围", moodTxt, new Vector2(56f, -29f), (spot?.Environment ?? 0) > 0, onEditInfo);
            AddSubtleDivider(card, new Vector2(-56f, -41f), 104f);
            AddSubtleDivider(card, new Vector2(56f, -41f), 104f);

            CreateInfoPillRow(card, "场所", placeTxt, new Vector2(4f, -53f), 134f, 30f, 15f, onEditInfo);
            AddSubtleDivider(card, new Vector2(4f, -63f), 124f);
            CreateInfoPillRow(card, "状况", sitTxt, new Vector2(4f, -73f), 134f, 30f, 15f, onEditInfo);
        }

        private void RenderAlbumActionPopup(LovePlusDokodemoSpot spot)
        {
            // White translucent dimmer over lower area (matches 拍照p2.png!)
            var dim = CreateRect("Album Popup Dim", layout, new Vector2(0f, -72f), new Vector2(240f, 166f));
            var dimImg = dim.gameObject.AddComponent<Image>();
            dimImg.color = new Color(1f, 1f, 1f, 0.72f);
            var dimBtn = dim.gameObject.AddComponent<Button>();
            dimBtn.transition = Selectable.Transition.None;
            dimBtn.onClick.AddListener(() => { albumActionPopupOpen = false; Render(); });

            // Centered white rounded card (138x126, matches Pts_0200_popup.bclyt & 拍照p2.png!)
            var popup = CreateCleanWhitePanel(layout, "Album Action Popup", new Vector2(0f, -72f), new Vector2(138f, 126f), withShadow: true);
            CreatePhotoThumbnailBox(popup, spot, new Vector2(0f, 24f), new Vector2(88f, 54f));

            // 3 ORIGINAL cyan glossy round icon buttons (De_btn_02_* + De_btn_musk / De_btn_info / De_btn_photodel)
            var maskBtn = LovePlusDokodemoOriginalArt.CreateRoundIconButton(
                popup, uiFont, "Action Mask", new Vector2(-40f, -32f), 36f,
                LovePlusDokodemoOriginalArt.IconMaskPencil, "蒙版", () =>
                {
                    PlayConfirmSound();
                    albumActionPopupOpen = false;
                    OpenMaskEditor(spot);
                });
            var infoBtn = LovePlusDokodemoOriginalArt.CreateRoundIconButton(
                popup, uiFont, "Action Info", new Vector2(0f, -32f), 36f,
                LovePlusDokodemoOriginalArt.IconPhotoInfo, "i", () =>
                {
                    PlayConfirmSound();
                    albumActionPopupOpen = false;
                    editingAlbumSpot = spot.Clone();
                    currentPage = Page.PhotoInfoEditor;
                    Render();
                });
            var delBtn = LovePlusDokodemoOriginalArt.CreateRoundIconButton(
                popup, uiFont, "Action Delete", new Vector2(40f, -32f), 36f,
                LovePlusDokodemoOriginalArt.IconPhotoDelete, "删", () =>
                {
                    PlayConfirmSound();
                    PromptDeleteAlbumPhoto(spot);
                });
            BindPressSound(maskBtn);
            BindPressSound(infoBtn);
            BindPressSound(delBtn);
        }

        private void PromptDeleteAlbumPhoto(LovePlusDokodemoSpot spot)
        {
            // Exact 拍照 p5.png dialog (TRB 0xc000[121])
            var msg = LovePlusDokodemoOriginalArt.GetSystemText(121, "将删除照片。\n删除的数据无法恢复。");
            ShowConfirmDialog(
                msg,
                onConfirm: () =>
                {
                    CloseModal();
                    store.DeleteSpotFromAlbum(spot.SpotId);
                    InvalidateSpotThumbCache(spot.SpotId);
                    albumActionPopupOpen = false;
                    selectedAlbumSpotId = null;
                    Render();
                },
                onCancel: CloseModal);
        }

        // =========================================================================
        // 4. Photo Info Editor (Lyt_De0210.bclyt)
        // =========================================================================

        private void RenderPhotoInfoEditor()
        {
            if (editingAlbumSpot == null)
            {
                currentPage = Page.PhotoAlbum;
                Render();
                return;
            }

            // Upper thumbnail card
            var topCard = CreateCleanWhitePanel(layout, "Photo Edit Top Card", new Vector2(0f, 138f), new Vector2(226f, 80f));
            CreatePhotoThumbnailBox(topCard, editingAlbumSpot, new Vector2(-66f, 0f), new Vector2(82f, 52f));
            CreateLabel(topCard, "Edit Spot Name", editingAlbumSpot.Title ?? string.Empty,
                new Vector2(42f, 14f), new Vector2(126f, 18f), 11, FontStyle.Bold, TextAnchor.MiddleLeft);
            CreateLabel(topCard, "Edit Spot Date", FormatDateYmd(editingAlbumSpot.CreatedAtUtc),
                new Vector2(42f, -4f), new Vector2(126f, 15f), 9, FontStyle.Normal, TextAnchor.MiddleLeft);
            CreateLabel(topCard, "Edit Spot Pose", LovePlusDokodemoOriginalArt.GetGuideName(editingAlbumSpot.GuideId),
                new Vector2(42f, -20f), new Vector2(126f, 15f), 9, FontStyle.Normal, TextAnchor.MiddleLeft);

            // Lower Info Form Card (matches Lyt_De0210.bclyt with original stars, cyan < > steppers & generous bottom margin!)
            var form = CreateCleanWhitePanel(layout, "Photo Info Form", new Vector2(0f, -36f), new Vector2(226f, 242f));

            CreateLabel(form, "Lbl Title", "景点名", new Vector2(-84f, 98f), new Vector2(44f, 16f), 9, FontStyle.Bold, TextAnchor.MiddleRight);
            CreateInputField(form, "Spot Title Input", editingAlbumSpot.Title, new Vector2(20f, 98f), new Vector2(154f, 22f),
                v => editingAlbumSpot.Title = v);

            CreateLabel(form, "Lbl Comment", "备注", new Vector2(-84f, 68f), new Vector2(44f, 16f), 9, FontStyle.Bold, TextAnchor.MiddleRight);
            CreateInputField(form, "Spot Comment Input", editingAlbumSpot.Comment, new Vector2(20f, 68f), new Vector2(154f, 26f),
                v => editingAlbumSpot.Comment = v, multiline: true);

            CreateInfoCycleRow(form, "季节", GetSeasonLabel(editingAlbumSpot.Season), 38f, starred: editingAlbumSpot.Season > 0,
                () => { editingAlbumSpot.Season = (byte)((editingAlbumSpot.Season + 4) % 5); Render(); },
                () => { editingAlbumSpot.Season = (byte)((editingAlbumSpot.Season + 1) % 5); Render(); });

            CreateInfoCycleRow(form, "时间", GetTimeLabel(editingAlbumSpot.TimeSlot), 10f, starred: editingAlbumSpot.TimeSlot > 0,
                () => { editingAlbumSpot.TimeSlot = (byte)((editingAlbumSpot.TimeSlot + 7) % 8); Render(); },
                () => { editingAlbumSpot.TimeSlot = (byte)((editingAlbumSpot.TimeSlot + 1) % 8); Render(); });

            CreateInfoCycleRow(form, "天气", GetWeatherLabel(editingAlbumSpot.Weather), -18f, starred: editingAlbumSpot.Weather > 0,
                () => { editingAlbumSpot.Weather = (byte)((editingAlbumSpot.Weather + 6) % 7); Render(); },
                () => { editingAlbumSpot.Weather = (byte)((editingAlbumSpot.Weather + 1) % 7); Render(); });

            CreateInfoCycleRow(form, "氛围", GetMoodLabel(editingAlbumSpot.Environment), -46f, starred: editingAlbumSpot.Environment > 0,
                () => { editingAlbumSpot.Environment = (byte)((editingAlbumSpot.Environment + FallbackMoods.Length - 1) % FallbackMoods.Length); Render(); },
                () => { editingAlbumSpot.Environment = (byte)((editingAlbumSpot.Environment + 1) % FallbackMoods.Length); Render(); });

            CreateInfoCycleRow(form, "场所", GetPlaceLabel(editingAlbumSpot.SpotCategory), -74f, starred: null,
                () => { editingAlbumSpot.SpotCategory = (byte)((editingAlbumSpot.SpotCategory + FallbackPlaces.Length - 1) % FallbackPlaces.Length); Render(); },
                () => { editingAlbumSpot.SpotCategory = (byte)((editingAlbumSpot.SpotCategory + 1) % FallbackPlaces.Length); Render(); });

            CreateInfoCycleRow(form, "状况", GetSituationLabel(editingAlbumSpot.SituationId), -102f, starred: null,
                () => { editingAlbumSpot.SituationId = (byte)((editingAlbumSpot.SituationId + FallbackSituations.Length - 1) % FallbackSituations.Length); Render(); },
                () => { editingAlbumSpot.SituationId = (byte)((editingAlbumSpot.SituationId + 1) % FallbackSituations.Length); Render(); });

            CreateBottomLeftBack(() =>
            {
                PlayConfirmSound();
                editingAlbumSpot = null;
                currentPage = Page.PhotoAlbum;
                Render();
            });
            CreateBottomRightAction("保存", () =>
            {
                PlayConfirmSound();
                if (string.IsNullOrWhiteSpace(editingAlbumSpot.Title))
                    editingAlbumSpot.Title = $"スポット{DateTime.Now:MMdd}";
                var existingBytes = store.ReadSpotPhotoBytes(editingAlbumSpot);
                var existingMask = store.ReadSpotMaskBytes(editingAlbumSpot);
                store.SaveSpotToAlbum(editingAlbumSpot, existingBytes, existingMask);
                InvalidateSpotThumbCache(editingAlbumSpot.SpotId);
                selectedAlbumSpotId = editingAlbumSpot.SpotId;
                editingAlbumSpot = null;
                currentPage = Page.PhotoAlbum;
                Render();
            }, interactable: true);
        }

        // =========================================================================
        // 5. Foreground Mask Editor (拍照 p3.png / p4.png / Lyt_De0110.bclyt)
        // =========================================================================

        private void OpenMaskEditor(LovePlusDokodemoSpot spot)
        {
            StopWebCam();
            editingAlbumSpot = spot.Clone();
            maskToolDrawerOpen = false;
            var w = Math.Max(16, spot.MaskWidth > 0 ? spot.MaskWidth : LovePlusDokodemoDateStore.DefaultMaskWidth);
            var h = Math.Max(16, spot.MaskHeight > 0 ? spot.MaskHeight : LovePlusDokodemoDateStore.DefaultMaskHeight);
            var maskBytes = store.ReadSpotMaskBytes(spot);
            activeMaskCanvas = new LovePlusDokodemoMaskCanvas(w, h, maskBytes != null && maskBytes.Length == w * h ? maskBytes : null);

            var photoBytes = store.ReadSpotPhotoBytes(spot);
            if (maskPhotoTex != null) SafeDestroy(maskPhotoTex);
            maskPhotoTex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (photoBytes != null && photoBytes.Length > 0)
                maskPhotoTex.LoadImage(photoBytes, false);
            else
                maskPhotoTex.LoadImage(GenerateSampleLandscapePng(0, spot.Season), false);
            maskPhotoPixels = maskPhotoTex.GetPixels32();
            maskPhotoPixelsW = maskPhotoTex.width;
            maskPhotoPixelsH = maskPhotoTex.height;
            if (!IsFiveByThreeAspect(maskPhotoPixelsW, maskPhotoPixelsH))
            {
                maskPhotoPixels = CropPixels32ToAspect(
                    maskPhotoPixels, maskPhotoPixelsW, maskPhotoPixelsH,
                    DokodemoPhotoAspect, out maskPhotoPixelsW, out maskPhotoPixelsH);
                SafeDestroy(maskPhotoTex);
                maskPhotoTex = new Texture2D(maskPhotoPixelsW, maskPhotoPixelsH, TextureFormat.RGBA32, false);
                maskPhotoTex.SetPixels32(maskPhotoPixels);
                maskPhotoTex.Apply(false, false);
            }

            currentPage = Page.MaskEditor;
            Render();
        }

        private void RenderMaskEditor()
        {
            if (editingAlbumSpot == null || activeMaskCanvas == null)
            {
                currentPage = Page.PhotoAlbum;
                Render();
                return;
            }

            // Upper Preview Viewport (5:3): Photo + REAL GUIDE_*.png silhouette + Live Foreground Occlusion! (matches 拍照 p3.png!)
            var upperVp = CreateDarkViewport(layout, "Mask Upper Preview", new Vector2(0f, 118f), new Vector2(ViewportWidth, ViewportHeight));

            var upPhoto = new GameObject("Upper Photo", typeof(RectTransform), typeof(RawImage));
            upPhoto.transform.SetParent(upperVp, false);
            ((RectTransform)upPhoto.transform).sizeDelta = new Vector2(ViewportWidth, ViewportHeight);
            var upPhotoRaw = upPhoto.GetComponent<RawImage>();
            upPhotoRaw.texture = maskPhotoTex;
            upPhotoRaw.raycastTarget = false;

            if (showSilhouetteInMask)
            {
                var upSil = new GameObject("Upper Original Silhouette", typeof(RectTransform), typeof(RawImage));
                upSil.transform.SetParent(upperVp, false);
                ((RectTransform)upSil.transform).sizeDelta = new Vector2(ViewportWidth, ViewportHeight);
                var upSilRaw = upSil.GetComponent<RawImage>();
                upSilRaw.raycastTarget = false;
                var origSil = LovePlusDokodemoOriginalArt.LoadGuideSilhouette(editingAlbumSpot.GuideId);
                if (origSil != null)
                {
                    upSilRaw.texture = origSil;
                    upSilRaw.uvRect = LovePlusDokodemoOriginalArt.GuideActiveUvRect;
                }
                else
                {
                    if (fallbackSilhouetteTex != null) SafeDestroy(fallbackSilhouetteTex);
                    fallbackSilhouetteTex = BuildFallbackSilhouetteTexture(editingAlbumSpot.GuideId, editingAlbumSpot.PoseIndex, 160, 96);
                    upSilRaw.texture = fallbackSilhouetteTex;
                }
            }

            // Foreground photo pixels painted in mask occlude the silhouette right on top!
            var upFg = new GameObject("Upper Foreground Cutout", typeof(RectTransform), typeof(RawImage));
            upFg.transform.SetParent(upperVp, false);
            ((RectTransform)upFg.transform).sizeDelta = new Vector2(ViewportWidth, ViewportHeight);
            maskUpperForegroundImage = upFg.GetComponent<RawImage>();
            maskUpperForegroundImage.raycastTarget = false;

            // Lower Interactive Paint Canvas (matches 拍照 p3.png bottom screen!)
            var canvasHost = CreateDarkViewport(layout, "Mask Paint Canvas", new Vector2(0f, -34f), new Vector2(MaskCanvasWidth, MaskCanvasHeight));

            var photoObj = new GameObject("Mask Backdrop", typeof(RectTransform), typeof(RawImage));
            photoObj.transform.SetParent(canvasHost, false);
            var photoRect = (RectTransform)photoObj.transform;
            photoRect.sizeDelta = new Vector2(MaskCanvasWidth, MaskCanvasHeight);
            maskBackdropImage = photoObj.GetComponent<RawImage>();
            maskBackdropImage.texture = maskPhotoTex;
            maskBackdropImage.raycastTarget = false;

            var ovObj = new GameObject("Mask Red Stroke Overlay", typeof(RectTransform), typeof(RawImage));
            ovObj.transform.SetParent(canvasHost, false);
            var ovRect = (RectTransform)ovObj.transform;
            ovRect.sizeDelta = new Vector2(MaskCanvasWidth, MaskCanvasHeight);
            maskOverlayImage = ovObj.GetComponent<RawImage>();
            maskOverlayImage.raycastTarget = true;
            ovObj.AddComponent<MaskPointerSurface>().Bind(this, ovRect);

            RefreshMaskOverlayTextures();
            maskOverlayImage.texture = maskOverlayTex;
            maskUpperForegroundImage.texture = maskUpperForegroundTex;

            // Optional Floating Tool & Size Drawer (Pts_0110_Win00..Win05) when tool icon #2 is tapped
            if (maskToolDrawerOpen)
                RenderMaskToolDrawer();

            // Bottom 5 Original Cyan Square Toolbar Icons (Lyt_De0110.bclyt & 拍照 p3.png!)
            const float barY = -134f;
            const float iconSz = 36f;
            const float stepX = 43f;
            var saveBtn = LovePlusDokodemoOriginalArt.CreateSquareIconButton(
                layout, uiFont, "Mask Save", new Vector2(-stepX * 2f, barY), iconSz,
                LovePlusDokodemoOriginalArt.MaskToolSave, "保存", () =>
                {
                    PlayConfirmSound();
                    maskToolDrawerOpen = false;
                    PromptSaveMask();
                });
            var toolBtn = LovePlusDokodemoOriginalArt.CreateSquareIconButton(
                layout, uiFont, "Mask Tool Drawer", new Vector2(-stepX, barY), iconSz,
                ResolveActiveMaskToolIconKey(), "工具", () =>
                {
                    PlayConfirmSound();
                    maskToolDrawerOpen = !maskToolDrawerOpen;
                    Render();
                }, selected: maskToolDrawerOpen);
            var undoBtn = LovePlusDokodemoOriginalArt.CreateSquareIconButton(
                layout, uiFont, "Mask Undo", new Vector2(0f, barY), iconSz,
                LovePlusDokodemoOriginalArt.MaskToolUndo, "撤回", () =>
                {
                    PlayConfirmSound();
                    if (activeMaskCanvas.Undo())
                        RefreshMaskOverlayTextures();
                }, interactable: activeMaskCanvas.CanUndo);
            var redoBtn = LovePlusDokodemoOriginalArt.CreateSquareIconButton(
                layout, uiFont, "Mask Redo", new Vector2(stepX, barY), iconSz,
                LovePlusDokodemoOriginalArt.MaskToolRedo, "重做", () =>
                {
                    PlayConfirmSound();
                    if (activeMaskCanvas.Redo())
                        RefreshMaskOverlayTextures();
                }, interactable: activeMaskCanvas.CanRedo);
            maskUndoButton = undoBtn;
            maskRedoButton = redoBtn;
            var silBtn = LovePlusDokodemoOriginalArt.CreateSquareIconButton(
                layout, uiFont, "Mask Silhouette Toggle", new Vector2(stepX * 2f, barY), iconSz,
                showSilhouetteInMask ? LovePlusDokodemoOriginalArt.MaskToolGuideOn : LovePlusDokodemoOriginalArt.MaskToolGuideOff,
                showSilhouetteInMask ? "ON" : "OFF", () =>
                {
                    PlayConfirmSound();
                    showSilhouetteInMask = !showSilhouetteInMask;
                    Render();
                });
            BindPressSound(saveBtn);
            BindPressSound(toolBtn);
            BindPressSound(undoBtn);
            BindPressSound(redoBtn);
            BindPressSound(silBtn);

            CreateBottomLeftBack(() =>
            {
                PlayConfirmSound();
                editingAlbumSpot = null;
                activeMaskCanvas = null;
                maskToolDrawerOpen = false;
                currentPage = Page.PhotoAlbum;
                Render();
            });
        }

        private void RenderMaskToolDrawer()
        {
            var drawer = CreateCleanWhitePanel(layout, "Mask Tool Drawer", new Vector2(0f, -66f), new Vector2(220f, 88f), withShadow: true);
            // Row 1: 6 Original Paint Tools (Pen, Eraser, Line, Rect, Ellipse, Bucket)
            var tools = new (MaskPaintTool Tool, string IconKey, string Fallback)[]
            {
                (MaskPaintTool.Pen, LovePlusDokodemoOriginalArt.MaskPenIconKey(activeBrushSizeIndex), "笔"),
                (MaskPaintTool.Eraser, LovePlusDokodemoOriginalArt.MaskEraserIconKey(activeBrushSizeIndex), "擦"),
                (MaskPaintTool.Line, LovePlusDokodemoOriginalArt.MaskLineIconKey(activeBrushSizeIndex), "线"),
                (MaskPaintTool.Rect, LovePlusDokodemoOriginalArt.MaskShapeIconKey(false, true), "框"),
                (MaskPaintTool.Ellipse, LovePlusDokodemoOriginalArt.MaskShapeIconKey(true, true), "圆"),
                (MaskPaintTool.Bucket, LovePlusDokodemoOriginalArt.MaskToolBucket, "填"),
            };
            for (var i = 0; i < tools.Length; i++)
            {
                var item = tools[i];
                var bx = -87.5f + i * 35f;
                var tb = LovePlusDokodemoOriginalArt.CreateSquareIconButton(
                    drawer, uiFont, $"Tool {item.Tool}", new Vector2(bx, 18f), 30f,
                    item.IconKey, item.Fallback, () =>
                    {
                        PlayConfirmSound();
                        activeTool = item.Tool;
                        Render();
                    }, selected: activeTool == item.Tool);
                BindPressSound(tb);
            }

            // Row 2: 5 Original Brush Size Dots (DE_ture_261..265) + Clear All (DE_ture_252)
            for (var i = 0; i < BrushRadii.Length; i++)
            {
                var idx = i;
                var bx = -86f + i * 28f;
                var sb = LovePlusDokodemoOriginalArt.CreateSquareIconButton(
                    drawer, uiFont, $"BrushSize {i + 1}", new Vector2(bx, -20f), 24f,
                    LovePlusDokodemoOriginalArt.MaskBrushDotKey(i), $"{i + 1}", () =>
                    {
                        PlayConfirmSound();
                        activeBrushSizeIndex = idx;
                        Render();
                    }, selected: activeBrushSizeIndex == i);
                BindPressSound(sb);
            }

            var clearBtn = LovePlusDokodemoOriginalArt.CreateEditPillButton(
                drawer, uiFont, "Mask Clear All", "全消去", new Vector2(72f, -20f), new Vector2(58f, 24f), () =>
                {
                    PlayConfirmSound();
                    activeMaskCanvas.Clear(recordUndo: true);
                    RefreshMaskOverlayTextures();
                    maskToolDrawerOpen = false;
                    Render();
                }, fontSize: 10);
            BindPressSound(clearBtn);
        }

        private string ResolveActiveMaskToolIconKey() => activeTool switch
        {
            MaskPaintTool.Pen => LovePlusDokodemoOriginalArt.MaskPenIconKey(activeBrushSizeIndex),
            MaskPaintTool.Eraser => LovePlusDokodemoOriginalArt.MaskEraserIconKey(activeBrushSizeIndex),
            MaskPaintTool.Line => LovePlusDokodemoOriginalArt.MaskLineIconKey(activeBrushSizeIndex),
            MaskPaintTool.Rect => LovePlusDokodemoOriginalArt.MaskShapeIconKey(false, true),
            MaskPaintTool.Ellipse => LovePlusDokodemoOriginalArt.MaskShapeIconKey(true, true),
            MaskPaintTool.Bucket => LovePlusDokodemoOriginalArt.MaskToolBucket,
            _ => LovePlusDokodemoOriginalArt.MaskPenIconKey(2),
        };

        private void PromptSaveMask()
        {
            // Exact 拍照 p4.png dialog (TRB 0xc000[125])
            var msg = LovePlusDokodemoOriginalArt.GetSystemText(125, "将保存蒙版。\n如已存在则会覆盖。\n确定吗？");
            ShowConfirmDialog(
                msg,
                onConfirm: () =>
                {
                    CloseModal();
                    var photoBytes = store.ReadSpotPhotoBytes(editingAlbumSpot);
                    store.SaveSpotToAlbum(editingAlbumSpot, photoBytes, activeMaskCanvas.ToNormalizedCopy());
                    var doneMsg = LovePlusDokodemoOriginalArt.GetSystemText(124, "蒙版已保存。");
                    ShowInfoDialog(doneMsg, () =>
                    {
                        CloseModal();
                        editingAlbumSpot = null;
                        activeMaskCanvas = null;
                        currentPage = Page.PhotoAlbum;
                        Render();
                    });
                },
                onCancel: CloseModal);
        }

        // =========================================================================
        // 6. Edit Date Menu (编辑约会-p1.png) + Course Timeline (编辑约会-p2..p4.png)
        //    + Course Metadata Editor (编辑约会-p5 / p6.png)
        // =========================================================================

        private void OpenEditDateMenu()
        {
            StopWebCam();
            currentPage = Page.EditDateMenu;
            Render();
        }

        private void RenderEditDateMenu()
        {
            CreatePromptLabel(layout, "Edit Date Prompt",
                "拍摄照片来创建属于您的\n专属约会路线吧。",
                new Vector2(0f, 118f), new Vector2(216f, 64f));

            var createNew = LovePlusOptionMenuItem.Create(layout, uiFont, "Create New Course", "创建新约会",
                new Vector2(0f, -10f), () =>
                {
                    PlayConfirmSound();
                    BeginNewCourseTimeline();
                }, width: 218f, alignment: TextAnchor.MiddleCenter, height: 44f);
            var reEdit = LovePlusOptionMenuItem.Create(layout, uiFont, "Re-edit Course", "再编辑约会",
                new Vector2(0f, -60f), () =>
                {
                    PlayConfirmSound();
                    OpenCourseList(editMode: true);
                }, width: 218f, alignment: TextAnchor.MiddleCenter, height: 44f);
            BindPressSound(createNew);
            BindPressSound(reEdit);

            CreateBottomLeftBack(() => { PlayConfirmSound(); currentPage = Page.MainMenu; Render(); });
        }

        private void BeginNewCourseTimeline()
        {
            editingExistingCourse = false;
            var now = DateTime.Now;
            workingCourse = new LovePlusDokodemoCourse
            {
                CourseId = Guid.NewGuid().ToString("N"),
                Title = $"デートコース{now:MMdd}",
                AuthorName = ResolveDefaultAuthorName(),
                Catchphrase = string.Empty,
                Transportation = 0,
                CanPutOnSkirt = true,
                Spots = new List<LovePlusDokodemoSpot>(),
            };
            timelineSlots.Clear();
            workingPhotos.Clear();
            workingMasks.Clear();
            timelineSlots.Add(null); // Start with 1 empty slot box (matches 编辑约会-p2.png!)
            selectedTimelineSlotIndex = -1;
            timelineSlotPopupOpen = false;
            currentPage = Page.CourseTimeline;
            Render();
        }

        private void BeginReEditCourseTimeline(LovePlusDokodemoCourse existing)
        {
            if (existing == null) return;
            editingExistingCourse = true;
            workingCourse = existing.Clone();
            timelineSlots.Clear();
            workingPhotos.Clear();
            workingMasks.Clear();
            foreach (var spot in existing.Spots)
            {
                timelineSlots.Add(spot.Clone());
                var photo = store.ReadSpotPhotoBytes(spot);
                if (photo != null) workingPhotos[spot.SpotId] = photo;
                var mask = store.ReadSpotMaskBytes(spot);
                if (mask != null) workingMasks[spot.SpotId] = mask;
            }
            if (timelineSlots.Count == 0) timelineSlots.Add(null);
            selectedTimelineSlotIndex = -1;
            timelineSlotPopupOpen = false;
            currentPage = Page.CourseTimeline;
            Render();
        }

        private void RenderCourseTimeline()
        {
            // Exact 6-line prompt from 编辑约会-p2.png (TRB 0xc000[222])
            var prompt = LovePlusDokodemoOriginalArt.GetSystemText(222,
                "按下空的照片框，就可以\n将照片配置到点位中。\n按下「追加」按钮，\n最多可以增加到5个。\n若更改了照片信息，\n请重新选择照片。");
            CreatePromptLabel(layout, "Timeline Prompt", prompt, new Vector2(0f, 114f), new Vector2(216f, 118f));

            // Horizontal 1..5 Spot Timeline left-anchored like Lyt_De0310_spot.bclyt & 编辑约会-p2/p4.png!
            const float rowY = -48f;
            var slotCount = timelineSlots.Count;
            var hasAddBtn = slotCount < LovePlusDokodemoDateStore.MaxSpotsPerCourse;
            const float slotW = 36f;
            const float slotH = 24f;
            const float arrowW = 9f;
            const float addW = 38f;

            var cursorX = -108f;

            var noPhotoTex = LovePlusDokodemoOriginalArt.LoadTexture(LovePlusDokodemoOriginalArt.TimelineNoPhoto);
            var slotSdwTex = LovePlusDokodemoOriginalArt.LoadTexture(LovePlusDokodemoOriginalArt.TimelineSlotShadow);
            var arrowTex = LovePlusDokodemoOriginalArt.LoadTexture(LovePlusDokodemoOriginalArt.TimelineArrow);

            for (var i = 0; i < slotCount; i++)
            {
                var idx = i;
                var spot = timelineSlots[i];
                var centerX = cursorX + slotW * 0.5f;
                var isSel = selectedTimelineSlotIndex == i;

                var box = CreateRect($"Timeline Slot {i + 1}", layout, new Vector2(centerX, rowY), new Vector2(slotW, slotH));
                if (slotSdwTex != null)
                    LovePlusDokodemoOriginalArt.AddRawLayer(box, "Shadow", slotSdwTex, new Vector2(2f, -2f), new Vector2(slotW + 7f, slotH + 7f));

                if (spot != null && TryResolveWorkingPhotoBytes(spot, out _))
                {
                    CreateWorkingPhotoThumbnailBox(box, spot, Vector2.zero, new Vector2(slotW, slotH), highlightBorder: isSel);
                }
                else if (noPhotoTex != null)
                {
                    LovePlusDokodemoOriginalArt.AddRawLayer(box, "EmptySlot", noPhotoTex, Vector2.zero, new Vector2(slotW, slotH));
                }
                else
                {
                    var emptyBg = box.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
                    emptyBg.color = new Color32(158, 162, 166, 255);
                    emptyBg.ConfigureBorder(2f, isSel ? 2f : 1f,
                        isSel ? LovePlusTexturedButton.HighlightBorderColor : new Color32(118, 122, 126, 255), 0f);
                    emptyBg.raycastTarget = false;
                }

                var hitImg = box.gameObject.AddComponent<Image>();
                hitImg.color = Color.clear;
                var slotBtn = box.gameObject.AddComponent<Button>();
                slotBtn.transition = Selectable.Transition.None;
                slotBtn.onClick.AddListener(() =>
                {
                    PlayConfirmSound();
                    selectedTimelineSlotIndex = idx;
                    timelineSlotPopupOpen = true;
                    Render();
                });
                BindPressSound(slotBtn);

                cursorX += slotW;
                if (i < slotCount - 1 || hasAddBtn)
                {
                    if (arrowTex != null)
                    {
                        LovePlusDokodemoOriginalArt.AddRawLayer(layout, $"Arrow_{i}", arrowTex,
                            new Vector2(cursorX + arrowW * 0.5f, rowY), new Vector2(9f, 12f),
                            new Color32(126, 212, 222, 255));
                    }
                    else
                    {
                        var arr = CreateLabel(layout, $"Arrow_{i}", "▶", new Vector2(cursorX + arrowW * 0.5f, rowY), new Vector2(arrowW, 14f), 9);
                        arr.color = new Color32(116, 204, 216, 255);
                    }
                    cursorX += arrowW;
                }
            }

            if (hasAddBtn)
            {
                var addBtn = LovePlusDokodemoOriginalArt.CreateEditPillButton(
                    layout, uiFont, "Timeline Add Spot", "添加",
                    new Vector2(cursorX + addW * 0.5f, rowY), new Vector2(addW, 22f),
                    () =>
                    {
                        PlayConfirmSound();
                        timelineSlots.Add(null);
                        timelineSlotPopupOpen = false;
                        Render();
                    }, fontSize: 9);
                BindPressSound(addBtn);
            }

            // Slot Action Popup (matches 编辑约会-p3.png & 编辑约会-p4.png & Lyt_De0310_pop.bclyt!)
            if (timelineSlotPopupOpen && selectedTimelineSlotIndex >= 0 && selectedTimelineSlotIndex < timelineSlots.Count)
                RenderTimelineSlotPopup(selectedTimelineSlotIndex);

            var filledCount = timelineSlots.Count(s => s != null);

            CreateBottomLeftBack(() =>
            {
                PlayConfirmSound();
                if (timelineSlotPopupOpen)
                {
                    timelineSlotPopupOpen = false;
                    Render();
                }
                else
                {
                    currentPage = Page.EditDateMenu;
                    Render();
                }
            });

            if (!timelineSlotPopupOpen)
            {
                CreateBottomRightAction("保存", () =>
                {
                    if (filledCount == 0)
                    {
                        ShowInfoDialog("请先点击照片框配置至少 1 张照片。", CloseModal);
                        return;
                    }
                    PlayConfirmSound();
                    metaPreviewSpotIndex = 0;
                    currentPage = Page.CourseMetaEditor;
                    Render();
                }, interactable: filledCount > 0);
            }
        }

        private void RenderTimelineSlotPopup(int slotIdx)
        {
            var spot = timelineSlots[slotIdx];
            var dim = CreateRect("Timeline Popup Dim", layout, new Vector2(0f, -54f), new Vector2(236f, 184f));
            var dimImg = dim.gameObject.AddComponent<Image>();
            dimImg.color = new Color(1f, 1f, 1f, 0.72f);
            var dimBtn = dim.gameObject.AddComponent<Button>();
            dimBtn.transition = Selectable.Transition.None;
            dimBtn.onClick.AddListener(() => { timelineSlotPopupOpen = false; Render(); });

            // White rounded card (matches 编辑约会-p3.png / p4.png!)
            var popup = CreateCleanWhitePanel(layout, "Timeline Slot Popup", new Vector2(0f, -56f), new Vector2(124f, 128f), withShadow: true);

            if (spot != null && TryResolveWorkingPhotoBytes(spot, out _))
            {
                CreateWorkingPhotoThumbnailBox(popup, spot, new Vector2(0f, 26f), new Vector2(56f, 34f));
            }
            else
            {
                var noPhotoTex = LovePlusDokodemoOriginalArt.LoadTexture(LovePlusDokodemoOriginalArt.TimelineNoPhoto);
                if (noPhotoTex != null)
                {
                    LovePlusDokodemoOriginalArt.AddRawLayer(popup, "EmptyPopupSlot", noPhotoTex, new Vector2(0f, 26f), new Vector2(52f, 32f));
                }
                else
                {
                    var empty = CreateRect("EmptyPopupSlot", popup, new Vector2(0f, 26f), new Vector2(52f, 32f));
                    empty.gameObject.AddComponent<Image>().color = new Color32(154, 158, 162, 255);
                }
            }

            // Original Circular Reorder Arrows straddling popup edges when >1 slots (matches 编辑约会-p4.png!)
            if (timelineSlots.Count > 1)
            {
                if (slotIdx > 0)
                {
                    var moveLeft = LovePlusDokodemoOriginalArt.CreateCircularArrowButton(
                        popup, "Slot Move Left", new Vector2(-60f, 26f), 26f, right: false, () =>
                        {
                            PlayConfirmSound();
                            (timelineSlots[slotIdx - 1], timelineSlots[slotIdx]) = (timelineSlots[slotIdx], timelineSlots[slotIdx - 1]);
                            selectedTimelineSlotIndex = slotIdx - 1;
                            Render();
                        });
                    BindPressSound(moveLeft);
                }
                if (slotIdx < timelineSlots.Count - 1)
                {
                    var moveRight = LovePlusDokodemoOriginalArt.CreateCircularArrowButton(
                        popup, "Slot Move Right", new Vector2(60f, 26f), 26f, right: true, () =>
                        {
                            PlayConfirmSound();
                            (timelineSlots[slotIdx + 1], timelineSlots[slotIdx]) = (timelineSlots[slotIdx], timelineSlots[slotIdx + 1]);
                            selectedTimelineSlotIndex = slotIdx + 1;
                            Render();
                        });
                    BindPressSound(moveRight);
                }
            }

            // 2 ORIGINAL cyan glossy round icon buttons (De_btn_02_* + De_btn_change album book & De_btn_photodel trash!)
            var pickBtn = LovePlusDokodemoOriginalArt.CreateRoundIconButton(
                popup, uiFont, "Popup Pick Photo", new Vector2(-28f, -28f), 38f,
                LovePlusDokodemoOriginalArt.IconPhotoChange, "换图", () =>
                {
                    PlayConfirmSound();
                    timelineSlotPopupOpen = false;
                    OpenPhotoAlbum(pickerMode: true);
                });
            var delBtn = LovePlusDokodemoOriginalArt.CreateRoundIconButton(
                popup, uiFont, "Popup Delete Slot", new Vector2(28f, -28f), 38f,
                LovePlusDokodemoOriginalArt.IconPhotoDelete, "删", () =>
                {
                    PlayConfirmSound();
                    if (timelineSlots.Count > 1)
                        timelineSlots.RemoveAt(slotIdx);
                    else
                        timelineSlots[0] = null;
                    selectedTimelineSlotIndex = -1;
                    timelineSlotPopupOpen = false;
                    Render();
                });
            BindPressSound(pickBtn);
            BindPressSound(delBtn);
        }

        private void AssignPickedPhotoToTimeline(LovePlusDokodemoSpot albumSpot)
        {
            if (albumSpot == null) return;
            var clone = albumSpot.Clone();
            var photoBytes = store.ReadSpotPhotoBytes(albumSpot);
            var maskBytes = store.ReadSpotMaskBytes(albumSpot);
            if (photoBytes != null) workingPhotos[clone.SpotId] = photoBytes;
            if (maskBytes != null) workingMasks[clone.SpotId] = maskBytes;

            if (selectedTimelineSlotIndex >= 0 && selectedTimelineSlotIndex < timelineSlots.Count)
                timelineSlots[selectedTimelineSlotIndex] = clone;
            else if (timelineSlots.Count < LovePlusDokodemoDateStore.MaxSpotsPerCourse)
                timelineSlots.Add(clone);

            albumPickerMode = false;
            timelineSlotPopupOpen = false;
            currentPage = Page.CourseTimeline;
            Render();
        }

        private void RenderCourseMetaEditor()
        {
            var filledSpots = timelineSlots.Where(s => s != null).ToList();
            if (workingCourse == null || filledSpots.Count == 0)
            {
                currentPage = Page.CourseTimeline;
                Render();
                return;
            }

            metaPreviewSpotIndex = Math.Clamp(metaPreviewSpotIndex, 0, filledSpots.Count - 1);
            var previewSpot = filledSpots[metaPreviewSpotIndex];

            // Upper instruction text (matches 编辑约会-p5.png!)
            var prompt = LovePlusDokodemoOriginalArt.GetSystemText(222,
                "按下空的照片框，就可以\n将照片配置到点位中。\n按下「追加」按钮，\n最多可以增加到5个。\n若更改了照片信息，\n请重新选择照片。");
            CreatePromptLabel(layout, "Meta Prompt", prompt, new Vector2(0f, 128f), new Vector2(216f, 108f));

            // Lower White Bordered Form Card (matches 编辑约会-p5.png & Lyt_De0311.bclyt!)
            var card = CreateCleanWhitePanel(layout, "Course Meta Card", new Vector2(0f, -52f), new Vector2(228f, 206f));

            // Row 1: 路线名 + Input + Original white 编辑 pill button (De_Btn_he_base)
            CreateLabel(card, "Lbl CourseName", "路线名", new Vector2(-90f, 80f), new Vector2(40f, 18f), 9, FontStyle.Bold, TextAnchor.MiddleRight);
            var titleInput = CreateInputField(card, "Course Title Input", workingCourse.Title,
                new Vector2(-4f, 80f), new Vector2(124f, 20f), v => workingCourse.Title = v);
            var editTitleBtn = LovePlusDokodemoOriginalArt.CreateEditPillButton(
                card, uiFont, "Edit Title Pill", "编辑", new Vector2(84f, 80f), new Vector2(44f, 20f),
                () => { PlayConfirmSound(); titleInput.ActivateInputField(); }, fontSize: 9);
            BindPressSound(editTitleBtn);

            // Row 2: Original Circular Arrows + Cover Thumbnail with bright cyan flare (DE_0311_flare)!
            var prevSpotBtn = LovePlusDokodemoOriginalArt.CreateCircularArrowButton(
                card, "Meta Prev Photo", new Vector2(-66f, 34f), 24f, right: false, () =>
                {
                    PlayConfirmSound();
                    metaPreviewSpotIndex = (metaPreviewSpotIndex + filledSpots.Count - 1) % filledSpots.Count;
                    Render();
                }, interactable: filledSpots.Count > 1);
            CreateWorkingPhotoThumbnailBox(card, previewSpot, new Vector2(0f, 34f), new Vector2(80f, 48f), highlightBorder: true);
            var nextSpotBtn = LovePlusDokodemoOriginalArt.CreateCircularArrowButton(
                card, "Meta Next Photo", new Vector2(66f, 34f), 24f, right: true, () =>
                {
                    PlayConfirmSound();
                    metaPreviewSpotIndex = (metaPreviewSpotIndex + 1) % filledSpots.Count;
                    Render();
                }, interactable: filledSpots.Count > 1);
            BindPressSound(prevSpotBtn);
            BindPressSound(nextSpotBtn);

            // Row 3: HN (Handle Name)
            CreateLabel(card, "Lbl HN", "HN", new Vector2(-90f, -12f), new Vector2(40f, 18f), 9, FontStyle.Bold, TextAnchor.MiddleRight);
            CreateInputField(card, "Course Author Input", workingCourse.AuthorName,
                new Vector2(-4f, -12f), new Vector2(124f, 20f), v => workingCourse.AuthorName = v);

            // Row 4: 推荐评论 + Multi-line wrapped Input + Original white 编辑 pill button
            CreateLabel(card, "Lbl Catchphrase", "推荐\n评论", new Vector2(-90f, -46f), new Vector2(40f, 28f), 9, FontStyle.Bold, TextAnchor.MiddleRight);
            var commentInput = CreateInputField(card, "Course Comment Input", workingCourse.Catchphrase,
                new Vector2(-4f, -46f), new Vector2(124f, 32f), v => workingCourse.Catchphrase = v, multiline: true);
            var editCommentBtn = LovePlusDokodemoOriginalArt.CreateEditPillButton(
                card, uiFont, "Edit Comment Pill", "编辑", new Vector2(84f, -46f), new Vector2(44f, 20f),
                () => { PlayConfirmSound(); commentInput.ActivateInputField(); }, fontSize: 9);
            BindPressSound(editCommentBtn);

            // Row 5: 交通 + Original Cyan < > Stepper Buttons with clean spacing
            CreateLabel(card, "Lbl Transport", "交通", new Vector2(-90f, -82f), new Vector2(40f, 18f), 9, FontStyle.Bold, TextAnchor.MiddleRight);
            var prevTr = LovePlusDokodemoOriginalArt.CreateCyanStepperButton(
                card, uiFont, "Prev Transport", new Vector2(-52f, -82f), 21f, right: false, () =>
                {
                    PlayConfirmSound();
                    workingCourse.Transportation = (byte)((workingCourse.Transportation + FallbackTransports.Length - 1) % FallbackTransports.Length);
                    Render();
                });
            var trPill = CreateRect("Transport Pill", card, new Vector2(13f, -82f), new Vector2(96f, 20f));
            var trBg = trPill.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
            trBg.color = Color.white;
            trBg.ConfigureBorder(5f, 1f, new Color32(174, 180, 186, 255), 0f);
            trBg.raycastTarget = false;
            CreateLabel(trPill, "Transport Text", GetTransportLabel(workingCourse.Transportation),
                Vector2.zero, new Vector2(90f, 18f), 9);
            var nextTr = LovePlusDokodemoOriginalArt.CreateCyanStepperButton(
                card, uiFont, "Next Transport", new Vector2(78f, -82f), 21f, right: true, () =>
                {
                    PlayConfirmSound();
                    workingCourse.Transportation = (byte)((workingCourse.Transportation + 1) % FallbackTransports.Length);
                    Render();
                });
            BindPressSound(prevTr);
            BindPressSound(nextTr);

            CreateBottomLeftBack(() =>
            {
                PlayConfirmSound();
                currentPage = Page.CourseTimeline;
                Render();
            });
            CreateBottomRightAction("O K", () =>
            {
                PlayConfirmSound();
                SaveWorkingCourse(filledSpots);
            }, interactable: true);
        }

        private void SaveWorkingCourse(List<LovePlusDokodemoSpot> filledSpots)
        {
            if (string.IsNullOrWhiteSpace(workingCourse.Title))
                workingCourse.Title = $"デートコース{DateTime.Now:MMdd}";
            if (string.IsNullOrWhiteSpace(workingCourse.AuthorName))
                workingCourse.AuthorName = ResolveDefaultAuthorName();

            workingCourse.Spots = filledSpots.Select(s => s.Clone()).ToList();
            var photosToSave = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            var masksToSave = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            for (var i = 0; i < workingCourse.Spots.Count; i++)
            {
                var spot = workingCourse.Spots[i];
                if (TryResolveWorkingPhotoBytes(spot, out var pb))
                    photosToSave[spot.SpotId] = pb;
                if (workingMasks.TryGetValue(spot.SpotId, out var mb))
                    masksToSave[spot.SpotId] = mb;
                else
                {
                    var storedMask = store.ReadSpotMaskBytes(spot);
                    if (storedMask != null) masksToSave[spot.SpotId] = storedMask;
                }
            }

            store.SaveCourse(workingCourse, photosToSave, masksToSave);

            // Exact 编辑约会-p6.png saved dialog (TRB 0xc000[159])
            var msg = LovePlusDokodemoOriginalArt.GetSystemText(159, "约会信息已保存。");
            ShowInfoDialog(msg, () =>
            {
                CloseModal();
                workingCourse = null;
                timelineSlots.Clear();
                currentPage = Page.MainMenu;
                Render();
            });
        }

        // =========================================================================
        // 7. Unified Course List (游玩约会 / 再编辑约会) + Lover Save Slot Select
        // =========================================================================

        private void OpenCourseList(bool editMode)
        {
            StopWebCam();
            courseListEditMode = editMode;
            selectedCourseIndex = 0;
            currentPage = Page.CourseList;
            Render();
        }

        private void RenderCourseList()
        {
            var courses = store.GetAllCourses();
            if (courses.Count > 0)
                selectedCourseIndex = Math.Clamp(selectedCourseIndex, 0, courses.Count - 1);
            else
                selectedCourseIndex = 0;

            var selected = selectedCourseIndex < courses.Count ? courses[selectedCourseIndex] : null;

            // Upper Course Detail Card (matches 游玩约会-p2.png & Lyt_De0320up.bclyt!)
            var detailCard = CreateCleanWhitePanel(layout, "Course Detail Card", new Vector2(0f, 114f), new Vector2(224f, 148f));
            CreateInfoPillRow(detailCard, "路线名", selected?.Title ?? "————", new Vector2(2f, 56f), 206f, 44f, 16f);
            CreateInfoPillRow(detailCard, "创建日期", selected != null ? FormatDateYmd(selected.CreatedAtUtc) : "————",
                new Vector2(2f, 36f), 206f, 44f, 16f);

            var coverSpot = selected?.Spots?.FirstOrDefault();
            if (coverSpot != null)
            {
                CreatePhotoThumbnailBox(detailCard, coverSpot, new Vector2(0f, 2f), new Vector2(74f, 44f));
            }
            else
            {
                var emptyCover = CreateRect("Empty Cover", detailCard, new Vector2(0f, 2f), new Vector2(74f, 44f));
                emptyCover.gameObject.AddComponent<Image>().color = new Color32(166, 168, 170, 255);
            }

            CreateInfoPillRow(detailCard, "HN", selected?.AuthorName ?? "—", new Vector2(2f, -32f), 206f, 44f, 16f);
            CreateInfoPillRow(detailCard, "推荐评论", string.IsNullOrWhiteSpace(selected?.Catchphrase) ? string.Empty : selected.Catchphrase,
                new Vector2(2f, -54f), 206f, 44f, 20f);

            // Compact shared UI "删除" button (LovePlusTexturedButton.Create compact sizing)
            var deleteBtn = LovePlusTexturedButton.Create(
                layout, uiFont, "Course Delete", "删除",
                new Vector2(-97f, 6f), new Vector2(34f, 26f),
                () =>
                {
                    if (selected == null) return;
                    PlayConfirmSound();
                    PromptDeleteCourse(selected);
                }, padding: new RectOffset(2, 2, 1, 1), fontSize: 10);
            deleteBtn.interactable = selected != null;
            BindPressSound(deleteBtn);

            // Lower Scrollable Course List Frame — uses LovePlusWindowFrame's single built-in scrollbar (no duplicate!)
            var listFrame = LovePlusWindowFrame.Create(layout, "Course List Frame",
                LovePlusWindowStyle.InventoryPatternRounded, new Vector2(18f, -64f), new Vector2(186f, 166f));

            var visibleSlots = Math.Max(6, Math.Min(LovePlusDokodemoDateStore.MaxCourses, courses.Count + 5));
            const float rowH = 22.5f;
            const float rowStep = 24.5f;
            var scroll = listFrame.CreateVerticalScroll(visibleSlots * rowStep + 6f);

            for (var i = 0; i < visibleSlots; i++)
            {
                var idx = i;
                var course = i < courses.Count ? courses[i] : null;
                var isSel = i == selectedCourseIndex;
                var label = course != null ? $"{i + 1}:  {course.Title}" : $"{i + 1}:  ————";
                var row = LovePlusOptionMenuItem.Create(
                    scroll.content, uiFont, $"Course Slot {i + 1}", label,
                    Vector2.zero,
                    () =>
                    {
                        PlayConfirmSound();
                        selectedCourseIndex = idx;
                        Render();
                    },
                    width: 158f, alignment: TextAnchor.MiddleLeft, height: rowH);
                var rr = (RectTransform)row.transform;
                rr.anchorMin = rr.anchorMax = new Vector2(0.5f, 1f);
                rr.anchoredPosition = new Vector2(-2f, -(4f + rowH * 0.5f + i * rowStep));
                row.Label.fontSize = 10;
                row.Selected = isSel;
                if (course == null) row.Label.color = new Color32(132, 136, 142, 255);
                BindPressSound(row);
            }

            CreateBottomLeftBack(() =>
            {
                PlayConfirmSound();
                currentPage = courseListEditMode ? Page.EditDateMenu : Page.MainMenu;
                Render();
            });

            CreateBottomRightAction("确定", () =>
            {
                if (selected == null) return;
                PlayConfirmSound();
                if (courseListEditMode)
                {
                    BeginReEditCourseTimeline(selected);
                }
                else
                {
                    pendingPlayCourse = selected;
                    currentPage = Page.SlotSelect;
                    Render();
                }
            }, interactable: selected != null);
        }

        private void PromptDeleteCourse(LovePlusDokodemoCourse course)
        {
            // Exact 游玩约会-p3.png dialog (TRB 0xc000[167])
            var msg = LovePlusDokodemoOriginalArt.GetSystemText(167, "将删除约会数据。\n删除的数据无法恢复。");
            ShowConfirmDialog(
                msg,
                onConfirm: () =>
                {
                    CloseModal();
                    store.DeleteCourse(course.CourseId);
                    Render();
                },
                onCancel: CloseModal);
        }

        private void RenderSlotSelect()
        {
            // Exact 游玩约会-p4.png prompt (TRB 0xc000[219])
            var prompt = LovePlusDokodemoOriginalArt.GetSystemText(219, "请选择要使用的文件。");
            CreatePromptLabel(layout, "Slot Select Prompt", prompt, new Vector2(0f, 142f), new Vector2(216f, 36f));

            var summaries = saveStore != null
                ? saveStore.LoadFileSelectSummaries()
                : Array.Empty<LovePlusFileSelectSlotSummary>();
            var slotCount = Math.Max(LovePlusJsonSaveStore.StorySlotCount, summaries.Length);

            // Float all 6 save-slot plates cleanly over the animated Title background without a clunky outer frame (matches 游玩约会-p4.png!)
            const float rowH = 38f;
            const float rowStep = 43f;
            var startY = 92f;

            var anyLover = false;
            for (var i = 0; i < slotCount; i++)
            {
                var slotId = $"save{i + 1:00}";
                var summary = i < summaries.Length ? summaries[i] : null;
                var isLover = summary != null && summary.has_data && summary.lover_girl_id >= 0 && summary.lover_girl_id < 3;
                anyLover |= isLover;

                var cardPos = new Vector2(0f, startY - i * rowStep);
                var cardSize = new Vector2(198f, rowH);
                var card = CreateRect($"Select Lover Slot {i + 1}", layout, cardPos, cardSize);

                if (isLover)
                {
                    var shadow = CreateRect("DropShadow", card, new Vector2(1.5f, -2f), cardSize);
                    var sg = shadow.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
                    sg.color = new Color32(60, 68, 76, 40);
                    sg.Configure(7f);
                    sg.raycastTarget = false;
                }

                var faceHost = CreateRect("Face", card, Vector2.zero, cardSize);
                var face = faceHost.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
                face.color = isLover ? Color.white : new Color32(204, 206, 208, 255);
                if (isLover)
                    face.ConfigureBorder(7f, 1.6f, new Color32(166, 174, 180, 255), 0f);
                else
                    face.Configure(7f);
                face.raycastTarget = true;

                // Original NCommon teal line-art chibi heroine / light-cyan NO DATA icon (matches 游玩约会-p4.png!)
                var iconPos = new Vector2(-72f, 0f);
                var origIcon = LovePlusDokodemoOriginalArt.LoadTexture(
                    isLover
                        ? LovePlusDokodemoOriginalArt.GirlFileIconKey(summary.lover_girl_id)
                        : LovePlusDokodemoOriginalArt.FileIconNoData);
                if (origIcon != null)
                {
                    var iconSz = isLover ? new Vector2(32f, 34f) : new Vector2(28f, 28f);
                    LovePlusDokodemoOriginalArt.AddRawLayer(card, "Slot Ficon", origIcon, iconPos, iconSz);
                }
                else
                {
                    var iconRect = CreateRect("Slot Icon", card, iconPos, new Vector2(30f, 30f));
                    var badgeBg = iconRect.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
                    badgeBg.color = isLover ? new Color32(150, 210, 248, 255) : new Color32(156, 206, 210, 255);
                    badgeBg.ConfigureBorder(5f, 1f, Color.white, 0f);
                    badgeBg.raycastTarget = false;
                    var badgeTxt = CreateLabel(iconRect, "Badge Text",
                        isLover ? GirlNames[summary.lover_girl_id].Substring(0, 1) : "NO\nDATA",
                        Vector2.zero, new Vector2(28f, 26f), isLover ? 12 : 7, FontStyle.Bold);
                    badgeTxt.color = Color.white;
                }

                var playerName = summary == null ? string.Empty :
                    !string.IsNullOrWhiteSpace(summary.handle_name) ? summary.handle_name :
                    $"{summary.family_name} {summary.given_name}".Trim();
                var mainText = isLover
                    ? (string.IsNullOrWhiteSpace(playerName) ? $"存档 {i + 1}" : playerName)
                    : (summary != null && summary.has_data ? $"存档 {i + 1}（朋友模式）" : string.Empty);

                var titleLbl = CreateLabel(card, "Slot Title", mainText,
                    new Vector2(12f, 0f), new Vector2(134f, 22f), 12, FontStyle.Normal);
                titleLbl.color = isLover ? LovePlusTitleBar.TitleColor : new Color32(120, 124, 128, 255);

                var btn = card.gameObject.AddComponent<Button>();
                btn.transition = Selectable.Transition.None;
                btn.targetGraphic = face;
                btn.interactable = isLover;
                btn.onClick.AddListener(() =>
                {
                    PlayConfirmSound();
                    var course = pendingPlayCourse;
                    Hide();
                    onPlayCourse?.Invoke(course, slotId);
                });
                BindPressSound(btn);
            }

            if (!anyLover)
            {
                CreateLabel(layout, "No Lover Save", "暂无恋人模式存档，请先进入恋人模式或导入存档。",
                    new Vector2(0f, -152f), new Vector2(216f, 18f), 9);
            }

            CreateBottomLeftBack(() => { PlayConfirmSound(); currentPage = Page.CourseList; Render(); });
        }

        // =========================================================================
        // 8. Import / Export Menu (导入导出 — Phone SAF .lpdate Export & Free-Slot Import)
        // =========================================================================

        private void OpenShareMenu()
        {
            StopWebCam();
            currentPage = Page.ShareMenu;
            Render();
        }

        private void RenderShareMenu()
        {
            var used = store != null ? store.CourseCount : 0;
            var total = LovePlusDokodemoDateStore.MaxCourses;
            CreatePromptLabel(layout, "Share Prompt",
                $"导出所有约会路线为 .lpdate 文件保存，\n或导入他人的 .lpdate 文件到空槽中。\n当前路线槽位：{used} / {total}",
                new Vector2(0f, 118f), new Vector2(216f, 76f));

            var importBtn = LovePlusOptionMenuItem.Create(layout, uiFont, "Share Import", "导入约会路线",
                new Vector2(0f, -10f), () => { PlayConfirmSound(); StartImportDatePackage(); },
                width: 218f, alignment: TextAnchor.MiddleCenter);
            var exportBtn = LovePlusOptionMenuItem.Create(layout, uiFont, "Share Export", "导出全部约会路线",
                new Vector2(0f, -60f), () => { PlayConfirmSound(); StartExportAllCourses(); },
                width: 218f, alignment: TextAnchor.MiddleCenter);
            BindPressSound(importBtn);
            BindPressSound(exportBtn);

            CreateBottomLeftBack(() => { PlayConfirmSound(); currentPage = Page.MainMenu; Render(); });
        }

        private void EnsureDateFileIoReceiver()
        {
            if (dateFileIoReceiver != null) return;
            var go = new GameObject("LovePlusDokodemoDateIo_" + GetInstanceID());
            go.transform.SetParent(transform, false);
            dateFileIoReceiver = go.AddComponent<DokodemoDateFileIoReceiver>();
            dateFileIoReceiver.ImportSelected = path =>
            {
                if (string.IsNullOrWhiteSpace(path))
                    pendingDateImportCancelled = true;
                else
                    pendingDateImportPath = path;
            };
            dateFileIoReceiver.ImportError = error =>
            {
                pendingDateImportError = string.IsNullOrWhiteSpace(error) ? "读取路线文件失败。" : error;
            };
            dateFileIoReceiver.ExportCompleted = status =>
            {
                pendingDateExportStatus = status ?? string.Empty;
            };
            dateFileIoReceiver.ExportError = error =>
            {
                pendingDateExportError = string.IsNullOrWhiteSpace(error) ? "保存导出文件失败。" : error;
            };
        }

        private void CleanupPendingDateExportTemp()
        {
            if (string.IsNullOrWhiteSpace(pendingDateExportTempPath)) return;
            try
            {
                if (File.Exists(pendingDateExportTempPath))
                    File.Delete(pendingDateExportTempPath);
            }
            catch { /* ignore temp cleanup errors */ }
            pendingDateExportTempPath = null;
        }

        private void StartExportAllCourses()
        {
            if (waitingForDateFileIo) return;
            var all = store.GetAllCourses();
            if (all.Count == 0)
            {
                ShowInfoDialog("当前没有可导出的约会路线。", CloseModal);
                return;
            }
            try
            {
                var bytes = store.ExportAllCoursesPackageBytes();
                var fileName = $"LovePlus-dates-{DateTime.Now:yyyyMMdd-HHmmss}.lpdate";
#if UNITY_EDITOR
                var savePath = UnityEditor.EditorUtility.SaveFilePanel("导出约会路线 (.lpdate)", "", fileName, "lpdate");
                if (!string.IsNullOrWhiteSpace(savePath))
                {
                    File.WriteAllBytes(savePath, bytes);
                    ShowInfoDialog($"已将全部 {all.Count} 条约会路线\n导出为 .lpdate 文件。", CloseModal);
                }
                return;
#elif UNITY_ANDROID
                CleanupPendingDateExportTemp();
                var tempDir = Path.Combine(Application.temporaryCachePath, "loveplus-dokodemo-export");
                Directory.CreateDirectory(tempDir);
                pendingDateExportTempPath = Path.Combine(tempDir, fileName);
                pendingDateExportCount = all.Count;
                File.WriteAllBytes(pendingDateExportTempPath, bytes);
                EnsureDateFileIoReceiver();
                waitingForDateFileIo = true;
                using (var picker = new AndroidJavaClass("dev.loveplus.content.LocalSavePicker"))
                {
                    picker.CallStatic(
                        "exportFile",
                        dateFileIoReceiver.gameObject.name,
                        pendingDateExportTempPath,
                        fileName,
                        "application/octet-stream");
                }
                return;
#else
                var shareDir = Path.Combine(store.RootDirectory, "shared");
                Directory.CreateDirectory(shareDir);
                var outPath = Path.Combine(shareDir, fileName);
                File.WriteAllBytes(outPath, bytes);
                ShowInfoDialog($"已导出全部 {all.Count} 条约会路线至\ndokodemo-date/shared/{fileName}。", CloseModal);
#endif
            }
            catch (Exception ex)
            {
                waitingForDateFileIo = false;
                CleanupPendingDateExportTemp();
                ShowInfoDialog("导出失败：" + ex.Message, CloseModal);
            }
        }

        private void StartImportDatePackage()
        {
            if (waitingForDateFileIo) return;
            if (store.FreeCourseSlots <= 0)
            {
                ShowInfoDialog(
                    $"约会路线槽位已满（{LovePlusDokodemoDateStore.MaxCourses} / {LovePlusDokodemoDateStore.MaxCourses}）。\n请先在「游玩约会」或「再编辑约会」中\n删除几个不需要的路线后再导入。",
                    CloseModal);
                return;
            }
#if UNITY_EDITOR
            var chosen = UnityEditor.EditorUtility.OpenFilePanel("选择约会路线文件 (.lpdate)", "", "lpdate");
            if (!string.IsNullOrWhiteSpace(chosen) && File.Exists(chosen))
                ConsumeImportedDatePackageFile(chosen, deleteAfterRead: false);
            return;
#elif UNITY_ANDROID
            try
            {
                EnsureDateFileIoReceiver();
                waitingForDateFileIo = true;
                using (var picker = new AndroidJavaClass("dev.loveplus.content.ContentPicker"))
                {
                    picker.CallStatic(
                        "chooseDatePackage",
                        dateFileIoReceiver.gameObject.name,
                        Path.Combine(Application.temporaryCachePath, "loveplus-dokodemo-import"));
                }
                return;
            }
            catch (Exception ex)
            {
                waitingForDateFileIo = false;
                ShowInfoDialog("无法打开系统文件选择器：" + ex.Message, CloseModal);
                return;
            }
#else
            var shareDir = Path.Combine(store.RootDirectory, "shared");
            Directory.CreateDirectory(shareDir);
            var lpdateFiles = Directory.GetFiles(shareDir, "*.lpdate");
            if (lpdateFiles.Length > 0)
            {
                ConsumeImportedDatePackageFile(lpdateFiles[0], deleteAfterRead: false);
                return;
            }
            ShowInfoDialog("请选择有效的 .lpdate 约会路线文件进行导入。", CloseModal);
#endif
        }

        private void ConsumeImportedDatePackageFile(string path, bool deleteAfterRead)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                {
                    ShowInfoDialog("未找到所选的约会路线文件。", CloseModal);
                    return;
                }
                var bytes = File.ReadAllBytes(path);
                var result = store.ImportCoursePackageBundleBytes(bytes);
                if (result.ImportedCount == 0 && result.SlotsFull)
                {
                    ShowInfoDialog(
                        $"约会路线槽位已满（{LovePlusDokodemoDateStore.MaxCourses} / {LovePlusDokodemoDateStore.MaxCourses}）。\n请先删除几个不需要的路线后再导入。",
                        CloseModal);
                }
                else if (result.SkippedDueToFull > 0)
                {
                    Render();
                    ShowInfoDialog(
                        $"已将 {result.ImportedCount} 条约会路线导入剩余空槽。\n因槽位已满，另有 {result.SkippedDueToFull} 条未能导入，\n请删除几个路线后再导入剩余内容。",
                        CloseModal);
                }
                else
                {
                    Render();
                    ShowInfoDialog(
                        $"已成功导入 {result.ImportedCount} 条约会路线至空槽，\n当前剩余空槽：{result.RemainingFreeSlots} 个。",
                        CloseModal);
                }
            }
            catch (Exception ex)
            {
                ShowInfoDialog("导入失败：" + ex.Message, CloseModal);
            }
            finally
            {
                if (deleteAfterRead && !string.IsNullOrWhiteSpace(path))
                {
                    try { if (File.Exists(path)) File.Delete(path); }
                    catch { /* ignore cleanup errors */ }
                }
            }
        }

        // =========================================================================
        // 9. Android System Photo Picker + Pure-C# EXIF / Rotation Helpers
        // =========================================================================

        private void LoadLocalPhotoFromSystem()
        {
            StopWebCam();
            if (waitingForPhotoPicker) return;
#if UNITY_EDITOR
            var selected = UnityEditor.EditorUtility.OpenFilePanel("选择实景照片", "", "png,jpg,jpeg");
            if (!string.IsNullOrWhiteSpace(selected) && File.Exists(selected))
            {
                ConsumePickedPhotoFile(selected, deleteAfterRead: false);
                return;
            }
#elif UNITY_ANDROID
            try
            {
                EnsurePhotoPickerReceiver();
                waitingForPhotoPicker = true;
                statusMessage = "请在系统相册中选取实景照片…";
                UpdateCameraStatusLabel();
                using (var picker = new AndroidJavaClass("dev.loveplus.content.ContentPicker"))
                {
                    picker.CallStatic(
                        "chooseImage",
                        photoPickerReceiver.gameObject.name,
                        Path.Combine(Application.temporaryCachePath, "loveplus-dokodemo-photo"));
                }
                return;
            }
            catch (Exception ex)
            {
                waitingForPhotoPicker = false;
                statusMessage = "无法打开系统相册：" + ex.Message;
                UpdateCameraStatusLabel();
                return;
            }
#endif
            var importDir = Path.Combine(store.RootDirectory, "import-photos");
            Directory.CreateDirectory(importDir);
            var candidate = Directory.GetFiles(importDir)
                .FirstOrDefault(f => f.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
                                     f.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) ||
                                     f.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase));
            if (candidate != null)
            {
                ConsumePickedPhotoFile(candidate, deleteAfterRead: false);
            }
            else
            {
                statusMessage = "请使用系统相册选图，或放入 import-photos 目录";
                UpdateCameraStatusLabel();
            }
        }

        private void EnsurePhotoPickerReceiver()
        {
            if (photoPickerReceiver != null) return;
            var go = new GameObject("LovePlusDokodemoPhotoPicker_" + GetInstanceID());
            go.transform.SetParent(transform, false);
            photoPickerReceiver = go.AddComponent<DokodemoPhotoPickerReceiver>();
            photoPickerReceiver.Selected = path =>
            {
                if (string.IsNullOrWhiteSpace(path))
                    pendingPickedPhotoCancelled = true;
                else
                    pendingPickedPhotoPath = path;
            };
            photoPickerReceiver.Error = error =>
            {
                pendingPickedPhotoError = string.IsNullOrWhiteSpace(error) ? "读取照片失败。" : error;
            };
        }

        private void ConsumePickedPhotoFile(string path, bool deleteAfterRead)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                {
                    statusMessage = "未找到所选照片文件。";
                    UpdateCameraStatusLabel();
                    return;
                }
                var rawBytes = File.ReadAllBytes(path);
                var normalized = NormalizeImportedPhotoBytes(rawBytes, MaxImportedPhotoEdge);
                if (normalized == null || normalized.Length == 0)
                {
                    statusMessage = "无法解码所选照片，请选择 JPG 或 PNG 图片。";
                    UpdateCameraStatusLabel();
                    return;
                }
                pendingCapturedPhotoBytes = normalized;
                Render();
                PromptSaveCapturedPhoto();
            }
            catch (Exception ex)
            {
                statusMessage = "载入照片失败：" + ex.Message;
                UpdateCameraStatusLabel();
            }
            finally
            {
                if (deleteAfterRead && !string.IsNullOrWhiteSpace(path))
                {
                    try { if (File.Exists(path)) File.Delete(path); }
                    catch { /* ignore cleanup errors */ }
                }
            }
        }

        public static int NormalizeRotationAngle(int rawAngle) =>
            ((Mathf.RoundToInt(rawAngle / 90f) * 90) % 360 + 360) % 360;

        public static Color32[] TransformPixels32(
            Color32[] src, int srcW, int srcH,
            int rotationAngleCw, bool verticallyMirrored, bool horizontallyMirrored,
            out int dstW, out int dstH)
        {
            var angle = NormalizeRotationAngle(rotationAngleCw);
            var rotated90 = angle == 90 || angle == 270;
            dstW = rotated90 ? srcH : srcW;
            dstH = rotated90 ? srcW : srcH;
            if (src == null || srcW <= 0 || srcH <= 0 || src.Length < srcW * srcH)
                return Array.Empty<Color32>();

            if (angle == 0 && !verticallyMirrored && !horizontallyMirrored)
            {
                var copy = new Color32[srcW * srcH];
                Array.Copy(src, copy, copy.Length);
                return copy;
            }

            var dst = new Color32[dstW * dstH];
            for (var dy = 0; dy < dstH; dy++)
            {
                var dstRow = dy * dstW;
                for (var dx = 0; dx < dstW; dx++)
                {
                    var ux = horizontallyMirrored ? (dstW - 1 - dx) : dx;
                    int sx, syPrime;
                    switch (angle)
                    {
                        case 90: sx = srcW - 1 - dy; syPrime = ux; break;
                        case 180: sx = srcW - 1 - ux; syPrime = srcH - 1 - dy; break;
                        case 270: sx = dy; syPrime = srcH - 1 - ux; break;
                        default: sx = ux; syPrime = dy; break;
                    }
                    var sy = verticallyMirrored ? (srcH - 1 - syPrime) : syPrime;
                    dst[dstRow + dx] = src[sy * srcW + sx];
                }
            }
            return dst;
        }

        public static bool IsFiveByThreeAspect(int width, int height)
        {
            if (width <= 0 || height <= 0) return false;
            var tolerance = Mathf.Max(0.015f, 2f / Mathf.Max(1, height));
            return Mathf.Abs((float)width / height - DokodemoPhotoAspect) <= tolerance;
        }

        public static Color32[] CropPixels32ToAspect(
            Color32[] src, int srcW, int srcH, float targetAspect,
            out int dstW, out int dstH)
        {
            if (src == null || srcW <= 0 || srcH <= 0 || src.Length < srcW * srcH || targetAspect <= 1e-4f)
            {
                dstW = Math.Max(1, srcW);
                dstH = Math.Max(1, srcH);
                return src ?? Array.Empty<Color32>();
            }
            var srcAspect = (float)srcW / srcH;
            if (srcAspect > targetAspect)
            {
                dstH = srcH;
                dstW = Math.Clamp(Mathf.RoundToInt(srcH * targetAspect), 1, srcW);
            }
            else
            {
                dstW = srcW;
                dstH = Math.Clamp(Mathf.RoundToInt(srcW / targetAspect), 1, srcH);
            }
            if (dstW == srcW && dstH == srcH)
                return src;

            var offsetX = (srcW - dstW) / 2;
            var offsetY = (srcH - dstH) / 2;
            var cropped = new Color32[dstW * dstH];
            for (var y = 0; y < dstH; y++)
                Array.Copy(src, (offsetY + y) * srcW + offsetX, cropped, y * dstW, dstW);
            return cropped;
        }

        private static Color32[] ResizePixels32MaxEdge(
            Color32[] src, int srcW, int srcH, int maxEdge,
            out int dstW, out int dstH)
        {
            dstW = srcW;
            dstH = srcH;
            if (src == null || srcW <= 0 || srcH <= 0 || maxEdge <= 0 || Math.Max(srcW, srcH) <= maxEdge)
                return src;

            var scale = maxEdge / (float)Math.Max(srcW, srcH);
            dstW = Math.Max(1, Mathf.RoundToInt(srcW * scale));
            dstH = Math.Max(1, Mathf.RoundToInt(srcH * scale));
            var resized = new Color32[dstW * dstH];
            for (var y = 0; y < dstH; y++)
            {
                var sy = Math.Clamp((int)((y + 0.5f) * srcH / dstH), 0, srcH - 1);
                var dstRow = y * dstW;
                var srcRow = sy * srcW;
                for (var x = 0; x < dstW; x++)
                {
                    var sx = Math.Clamp((int)((x + 0.5f) * srcW / dstW), 0, srcW - 1);
                    resized[dstRow + x] = src[srcRow + sx];
                }
            }
            return resized;
        }

        public static int ReadJpegExifOrientation(byte[] data)
        {
            if (data == null || data.Length < 12 || data[0] != 0xFF || data[1] != 0xD8)
                return 1;
            var offset = 2;
            while (offset + 4 <= data.Length)
            {
                while (offset < data.Length && data[offset] == 0xFF) offset++;
                if (offset >= data.Length) break;
                var marker = data[offset++];
                if (marker == 0xD9 || marker == 0xDA) break;
                if (marker == 0x01 || (marker >= 0xD0 && marker <= 0xD7)) continue;
                if (offset + 2 > data.Length) break;
                var segLen = (data[offset] << 8) | data[offset + 1];
                if (segLen < 2 || offset + segLen > data.Length) break;
                if (marker == 0xE1 && segLen >= 16 &&
                    data[offset + 2] == (byte)'E' && data[offset + 3] == (byte)'x' &&
                    data[offset + 4] == (byte)'i' && data[offset + 5] == (byte)'f' &&
                    data[offset + 6] == 0 && data[offset + 7] == 0)
                {
                    var tiffStart = offset + 8;
                    var tiffEnd = offset + segLen;
                    if (tiffStart + 8 > tiffEnd) return 1;
                    bool littleEndian;
                    if (data[tiffStart] == (byte)'I' && data[tiffStart + 1] == (byte)'I') littleEndian = true;
                    else if (data[tiffStart] == (byte)'M' && data[tiffStart + 1] == (byte)'M') littleEndian = false;
                    else return 1;

                    if (ReadUInt16(data, tiffStart + 2, littleEndian) != 42) return 1;
                    var ifdOffset = ReadUInt32(data, tiffStart + 4, littleEndian);
                    var ifdPos = tiffStart + (int)ifdOffset;
                    if (ifdOffset > int.MaxValue || ifdPos < tiffStart || ifdPos + 2 > tiffEnd) return 1;
                    var count = ReadUInt16(data, ifdPos, littleEndian);
                    var entryPos = ifdPos + 2;
                    for (var i = 0; i < count && entryPos + 12 <= tiffEnd; i++, entryPos += 12)
                    {
                        if (ReadUInt16(data, entryPos, littleEndian) == 0x0112)
                        {
                            var orient = ReadUInt16(data, entryPos + 8, littleEndian);
                            return orient >= 1 && orient <= 8 ? orient : 1;
                        }
                    }
                    return 1;
                }
                offset += segLen;
            }
            return 1;
        }

        private static int ReadUInt16(byte[] data, int offset, bool littleEndian) =>
            littleEndian ? (data[offset] | (data[offset + 1] << 8)) : ((data[offset] << 8) | data[offset + 1]);

        private static uint ReadUInt32(byte[] data, int offset, bool littleEndian) =>
            littleEndian
                ? (uint)(data[offset] | (data[offset + 1] << 8) | (data[offset + 2] << 16) | (data[offset + 3] << 24))
                : (uint)((data[offset] << 24) | (data[offset + 1] << 16) | (data[offset + 2] << 8) | data[offset + 3]);

        public static byte[] NormalizeImportedPhotoBytes(byte[] rawBytes, int maxEdge)
        {
            if (rawBytes == null || rawBytes.Length == 0) return null;
            var orientation = ReadJpegExifOrientation(rawBytes);
            var tex = new Texture2D(2, 2, TextureFormat.RGB24, false);
            try
            {
                if (!tex.LoadImage(rawBytes, false) || tex.width <= 0 || tex.height <= 0) return null;
                var needsTransform = orientation != 1;
                var needsCrop = !IsFiveByThreeAspect(tex.width, tex.height);
                var needsResize = Math.Max(tex.width, tex.height) > maxEdge;
                if (!needsTransform && !needsCrop && !needsResize) return rawBytes;

                var pixels = tex.GetPixels32();
                var curW = tex.width;
                var curH = tex.height;
                if (needsTransform)
                {
                    int rotCw = 0; bool flipV = false; bool flipH = false;
                    switch (orientation)
                    {
                        case 2: flipH = true; break;
                        case 3: rotCw = 180; break;
                        case 4: flipV = true; break;
                        case 5: rotCw = 90; flipV = true; break;
                        case 6: rotCw = 90; break;
                        case 7: rotCw = 270; flipV = true; break;
                        case 8: rotCw = 270; break;
                    }
                    pixels = TransformPixels32(pixels, curW, curH, rotCw, flipV, flipH, out curW, out curH);
                }

                pixels = CropPixels32ToAspect(pixels, curW, curH, DokodemoPhotoAspect, out curW, out curH);
                pixels = ResizePixels32MaxEdge(pixels, curW, curH, maxEdge, out curW, out curH);

                var outTex = new Texture2D(curW, curH, TextureFormat.RGB24, false);
                try
                {
                    outTex.SetPixels32(pixels);
                    outTex.Apply(false, false);
                    return outTex.EncodeToJPG(88);
                }
                finally { SafeDestroy(outTex); }
            }
            finally { SafeDestroy(tex); }
        }

        // =========================================================================
        // 10. Mask Painting & Live Foreground Occlusion Helpers
        // =========================================================================

        internal void HandleMaskPointerDown(Vector2 normalizedUv)
        {
            if (activeMaskCanvas == null || editingAlbumSpot == null) return;
            var px = ToMaskPixel(normalizedUv);
            var radius = BrushRadii[activeBrushSizeIndex];
            if (activeTool == MaskPaintTool.Bucket)
            {
                activeMaskCanvas.FloodFill(px.x, px.y, erase: false, recordUndo: true);
                RefreshMaskOverlayTextures();
                return;
            }
            activeMaskCanvas.PushUndoSnapshot();
            dragStartPixel = px;
            lastDragPixel = px;
            if (activeTool == MaskPaintTool.Pen || activeTool == MaskPaintTool.Eraser)
            {
                activeMaskCanvas.PaintDisc(px.x, px.y, radius, erase: activeTool == MaskPaintTool.Eraser);
                RefreshMaskOverlayTextures();
            }
        }

        internal void HandleMaskPointerDrag(Vector2 normalizedUv)
        {
            if (activeMaskCanvas == null || !lastDragPixel.HasValue || editingAlbumSpot == null) return;
            var px = ToMaskPixel(normalizedUv);
            if (activeTool == MaskPaintTool.Pen || activeTool == MaskPaintTool.Eraser)
            {
                activeMaskCanvas.DrawLine(
                    lastDragPixel.Value.x, lastDragPixel.Value.y,
                    px.x, px.y,
                    BrushRadii[activeBrushSizeIndex],
                    erase: activeTool == MaskPaintTool.Eraser,
                    recordUndo: false);
                lastDragPixel = px;
                RefreshMaskOverlayTextures();
            }
            else
            {
                lastDragPixel = px;
            }
        }

        internal void HandleMaskPointerUp(Vector2 normalizedUv)
        {
            if (activeMaskCanvas == null || !dragStartPixel.HasValue || editingAlbumSpot == null) return;
            var start = dragStartPixel.Value;
            var end = ToMaskPixel(normalizedUv);
            switch (activeTool)
            {
                case MaskPaintTool.Line:
                    activeMaskCanvas.DrawLine(start.x, start.y, end.x, end.y, BrushRadii[activeBrushSizeIndex], erase: false, recordUndo: false);
                    RefreshMaskOverlayTextures();
                    break;
                case MaskPaintTool.Rect:
                    activeMaskCanvas.FillRect(start.x, start.y, end.x, end.y, erase: false, recordUndo: false);
                    RefreshMaskOverlayTextures();
                    break;
                case MaskPaintTool.Ellipse:
                    activeMaskCanvas.FillEllipse(start.x, start.y, end.x, end.y, erase: false, recordUndo: false);
                    RefreshMaskOverlayTextures();
                    break;
            }
            dragStartPixel = null;
            lastDragPixel = null;
        }

        private Vector2Int ToMaskPixel(Vector2 uv)
        {
            var x = Mathf.Clamp(Mathf.RoundToInt(uv.x * (activeMaskCanvas.Width - 1)), 0, activeMaskCanvas.Width - 1);
            var y = Mathf.Clamp(Mathf.RoundToInt((1f - uv.y) * (activeMaskCanvas.Height - 1)), 0, activeMaskCanvas.Height - 1);
            return new Vector2Int(x, y);
        }

        private void RefreshMaskOverlayTextures()
        {
            if (activeMaskCanvas == null) return;
            var w = activeMaskCanvas.Width;
            var h = activeMaskCanvas.Height;
            if (maskOverlayTex == null || maskOverlayTex.width != w || maskOverlayTex.height != h)
            {
                if (maskOverlayTex != null) SafeDestroy(maskOverlayTex);
                maskOverlayTex = new Texture2D(w, h, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp,
                };
            }
            if (maskUpperForegroundTex == null || maskUpperForegroundTex.width != w || maskUpperForegroundTex.height != h)
            {
                if (maskUpperForegroundTex != null) SafeDestroy(maskUpperForegroundTex);
                maskUpperForegroundTex = new Texture2D(w, h, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                };
            }

            var paintColors = new Color32[w * h];
            var fgColors = new Color32[w * h];
            var hasPhoto = maskPhotoPixels != null && maskPhotoPixelsW > 0 && maskPhotoPixelsH > 0;
            for (var y = 0; y < h; y++)
            {
                var maskRow = (h - 1 - y) * w;
                var texRow = y * w;
                var py = hasPhoto ? Math.Clamp(y * maskPhotoPixelsH / h, 0, maskPhotoPixelsH - 1) : 0;
                var photoRow = py * maskPhotoPixelsW;
                for (var x = 0; x < w; x++)
                {
                    if (activeMaskCanvas.Pixels[maskRow + x] != 0)
                    {
                        // Lower canvas: authentic crimson red stroke matching 拍照 p3.png!
                        paintColors[texRow + x] = new Color32(198, 40, 44, 178);
                        // Upper preview: real photo pixels occluding the original silhouette!
                        if (hasPhoto)
                        {
                            var px = Math.Clamp(x * maskPhotoPixelsW / w, 0, maskPhotoPixelsW - 1);
                            var c = maskPhotoPixels[photoRow + px];
                            fgColors[texRow + x] = new Color32(c.r, c.g, c.b, 255);
                        }
                        else
                        {
                            fgColors[texRow + x] = new Color32(16, 16, 18, 255);
                        }
                    }
                }
            }
            maskOverlayTex.SetPixels32(paintColors);
            maskOverlayTex.Apply(false, false);
            maskUpperForegroundTex.SetPixels32(fgColors);
            maskUpperForegroundTex.Apply(false, false);
            RefreshMaskUndoRedoButtons();
        }

        private void RefreshMaskUndoRedoButtons()
        {
            if (activeMaskCanvas == null) return;
            LovePlusDokodemoOriginalArt.SetSquareButtonInteractable(maskUndoButton, activeMaskCanvas.CanUndo);
            LovePlusDokodemoOriginalArt.SetSquareButtonInteractable(maskRedoButton, activeMaskCanvas.CanRedo);
        }

        private static Texture2D BuildFallbackSilhouetteTexture(byte guideId, byte poseIndex, int width, int height)
        {
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };
            var pixels = new Color32[width * height];
            var guide = LovePlusDokodemoDatePlaySession.GetGuide(guideId);
            var standing = guide.IsStanding(poseIndex);
            var headY = standing ? 0.72f : 0.60f;
            const float headR = 0.11f;
            for (var y = 0; y < height; y++)
            {
                var ny = y / (float)height;
                for (var x = 0; x < width; x++)
                {
                    var nx = x / (float)width;
                    var dx = (nx - 0.5f) * 1.4f;
                    var dy = ny - headY;
                    var inside = dx * dx + dy * dy <= headR * headR ||
                                 (ny >= 0.02f && ny <= headY - headR * 0.6f && Mathf.Abs(nx - 0.5f) <= 0.16f);
                    if (inside)
                        pixels[y * width + x] = new Color32(204, 24, 192, 175);
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            return tex;
        }

        public static byte[] GenerateSampleLandscapePng(int index, byte season)
        {
            const int w = 320;
            const int h = 192;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            var skyTop = season switch
            {
                1 => new Color(0.68f, 0.85f, 0.98f),
                2 => new Color(0.32f, 0.69f, 0.96f),
                3 => new Color(0.94f, 0.64f, 0.42f),
                _ => new Color(0.75f, 0.83f, 0.92f),
            };
            var ground = season switch
            {
                1 => new Color(0.55f, 0.78f, 0.52f),
                2 => new Color(0.36f, 0.72f, 0.42f),
                3 => new Color(0.76f, 0.56f, 0.35f),
                _ => new Color(0.88f, 0.91f, 0.95f),
            };
            var pixels = new Color[w * h];
            for (var y = 0; y < h; y++)
            {
                var t = y / (float)(h - 1);
                var baseCol = t > 0.38f
                    ? Color.Lerp(Color.white, skyTop, (t - 0.38f) / 0.62f)
                    : Color.Lerp(ground * 0.82f, ground, t / 0.38f);
                for (var x = 0; x < w; x++)
                {
                    var col = baseCol;
                    var benchX = (index % 2 == 0) ? (x >= 16 && x <= 92) : (x >= w - 92 && x <= w - 16);
                    if (benchX && y >= 18 && y <= 62 && (y >= 52 || y <= 28 || x % 24 < 5))
                        col = new Color(0.46f, 0.31f, 0.20f);
                    pixels[y * w + x] = col;
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, false);
            var png = tex.EncodeToPNG();
            SafeDestroy(tex);
            return png;
        }

        // =========================================================================
        // 11. Shared UI Component Helpers & TRB Option Label Resolvers
        // =========================================================================

        private static string GetSeasonLabel(byte v) =>
            v == 0 ? FallbackSeasons[0] : LovePlusDokodemoOriginalArt.GetOptionLabel(Math.Clamp(v - 1, 0, 3), FallbackSeasons[Math.Clamp((int)v, 0, FallbackSeasons.Length - 1)]);

        private static string GetTimeLabel(byte v) =>
            v == 0 ? FallbackTimes[0] : LovePlusDokodemoOriginalArt.GetOptionLabel(4 + Math.Clamp(v - 1, 0, 6), FallbackTimes[Math.Clamp((int)v, 0, FallbackTimes.Length - 1)]);

        private static string GetWeatherLabel(byte v) =>
            v == 0 ? FallbackWeathers[0] : LovePlusDokodemoOriginalArt.GetOptionLabel(11 + Math.Clamp(v - 1, 0, 5), FallbackWeathers[Math.Clamp((int)v, 0, FallbackWeathers.Length - 1)]);

        private static string GetMoodLabel(byte v) =>
            v == 0 ? FallbackMoods[0] : LovePlusDokodemoOriginalArt.GetOptionLabel(17 + Math.Clamp(v - 1, 0, 17), FallbackMoods[Math.Clamp((int)v, 0, FallbackMoods.Length - 1)]);

        private static string GetSituationLabel(byte v) =>
            v == 0 ? LovePlusDokodemoOriginalArt.GetOptionLabel(35, "未设置") : LovePlusDokodemoOriginalArt.GetOptionLabel(35 + Math.Clamp((int)v, 1, 6), FallbackSituations[Math.Clamp((int)v, 0, FallbackSituations.Length - 1)]);

        private static string GetPlaceLabel(byte v) =>
            v == 0 ? LovePlusDokodemoOriginalArt.GetOptionLabel(42, "未设置") : LovePlusDokodemoOriginalArt.GetOptionLabel(42 + Math.Clamp((int)v, 1, 28), FallbackPlaces[Math.Clamp((int)v, 0, FallbackPlaces.Length - 1)]);

        private static string GetTransportLabel(byte v) =>
            LovePlusDokodemoOriginalArt.GetOptionLabel(71 + Math.Clamp((int)v, 0, 6), FallbackTransports[Math.Clamp((int)v, 0, FallbackTransports.Length - 1)]);

        private static void ConfigureDialogTypography(LovePlusInformationDialog dialog, string message)
        {
            if (dialog?.MessageLabel == null || string.IsNullOrEmpty(message)) return;
            var lineCount = 1;
            for (var i = 0; i < message.Length; i++)
                if (message[i] == '\n') lineCount++;
            if (lineCount >= 5 || message.Length >= 44)
            {
                // Ensures 7-line original confirmation notices (e.g. TRB 0xc000[118]) fit completely without clipping or scrolling!
                dialog.MessageLabel.fontSize = 10;
                dialog.MessageLabel.resizeTextMaxSize = 10;
                dialog.MessageLabel.lineSpacing = 1.15f;
            }
        }

        private void ShowInfoDialog(string message, Action onOk)
        {
            CloseModal();
            if (pageRoot == null) return;
            modalRoot = FullScreenRect("Dokodemo Info Modal", pageRoot).gameObject;
            modalRoot.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.14f);
            var area = FullScreenRect("Dokodemo Modal Safe Area", modalRoot.transform);
            area.gameObject.AddComponent<LovePlusSafeArea>();
            var dialog = LovePlusInformationDialog.Create(area, uiFont, "Dokodemo Information Dialog", Vector2.zero);
            dialog.ConfigureSysPopupSounds(PlaySoundEffect);
            ConfigureDialogTypography(dialog, message);
            dialog.ShowAcknowledgement(message, () => onOk?.Invoke(), label: "O K");
            modalRoot.transform.SetAsLastSibling();
        }

        private void ShowConfirmDialog(string message, Action onConfirm, Action onCancel)
        {
            CloseModal();
            if (pageRoot == null) return;
            modalRoot = FullScreenRect("Dokodemo Confirm Modal", pageRoot).gameObject;
            modalRoot.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.14f);
            var area = FullScreenRect("Dokodemo Modal Safe Area", modalRoot.transform);
            area.gameObject.AddComponent<LovePlusSafeArea>();
            var dialog = LovePlusInformationDialog.Create(area, uiFont, "Dokodemo Confirmation Dialog", Vector2.zero);
            dialog.ConfigureSysPopupSounds(PlaySoundEffect);
            ConfigureDialogTypography(dialog, message);
            dialog.ShowConfirmation(message, () => onConfirm?.Invoke(), () => onCancel?.Invoke(), confirmLabel: "是", cancelLabel: "否");
            modalRoot.transform.SetAsLastSibling();
        }

        private void CloseModal()
        {
            if (modalRoot == null) return;
            SafeDestroy(modalRoot);
            modalRoot = null;
        }

        private LovePlusTexturedButton CreateBottomLeftBack(Action onClick)
        {
            var btn = LovePlusTexturedButton.CreateArced(pageRoot, uiFont, "返回", "返回",
                Vector2.zero, arcOnRight: true, onClick: onClick);
            AnchorCorner((RectTransform)btn.transform, Vector2.zero);
            BindPressSound(btn);
            return btn;
        }

        private LovePlusTexturedButton CreateBottomRightAction(string label, Action onClick, bool interactable)
        {
            var btn = LovePlusTexturedButton.CreateArced(pageRoot, uiFont, label, label,
                Vector2.zero, arcOnRight: false, onClick: onClick);
            AnchorCorner((RectTransform)btn.transform, new Vector2(1f, 0f));
            btn.interactable = interactable;
            BindPressSound(btn);
            return btn;
        }

        private Button CreateViewportUtilityChip(Transform parent, string name, string label, Vector2 pos, Vector2 size, Action onClick)
        {
            var rect = CreateRect(name, parent, pos, size);
            var bg = rect.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
            bg.color = new Color32(255, 255, 255, 228);
            bg.ConfigureBorder(size.y * 0.45f, 1f, new Color32(166, 174, 180, 235), 0f);
            CreateLabel(rect, "Text", label, Vector2.zero, new Vector2(size.x - 6f, size.y - 2f), 8, FontStyle.Bold);
            var btn = rect.gameObject.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
            btn.onClick.AddListener(() => onClick?.Invoke());
            return btn;
        }

        private Button CreatePillDisplay(Transform parent, string name, string text, Vector2 pos, Vector2 size, Action onClick)
        {
            var rect = CreateRect(name, parent, pos, size);
            var graphic = rect.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
            graphic.color = Color.white;
            graphic.ConfigureBorder(size.y * 0.45f, 1.1f, new Color32(150, 156, 160, 255), 0f);
            CreateLabel(rect, "Label", text, Vector2.zero, new Vector2(size.x - 14f, size.y - 2f), 10);
            var btn = rect.gameObject.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
            btn.onClick.AddListener(() => onClick?.Invoke());
            return btn;
        }

        private RectTransform CreateCleanWhitePanel(Transform parent, string name, Vector2 pos, Vector2 size, bool withShadow = false)
        {
            // Keep host empty so DropShadow (child 0) draws cleanly BEHIND solid white Face (child 1),
            // and all caller-added children (child 2+) draw cleanly ON TOP of crisp pure white!
            var host = CreateRect(name, parent, pos, size);
            if (withShadow)
            {
                var shadow = CreateRect("DropShadow", host, new Vector2(2f, -3f), size);
                var sg = shadow.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
                sg.color = new Color32(60, 68, 76, 48);
                sg.Configure(8f);
                sg.raycastTarget = false;
            }
            var face = CreateRect("CardFace", host, Vector2.zero, size);
            var bg = face.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
            bg.color = Color.white;
            bg.ConfigureBorder(7f, 1.5f, new Color32(174, 180, 186, 255), 0f);
            bg.raycastTarget = withShadow;
            return host;
        }

        private static RectTransform CreateDarkViewport(Transform parent, string name, Vector2 pos, Vector2 size)
        {
            var rect = CreateRect(name, parent, pos, size);
            var bg = rect.gameObject.AddComponent<Image>();
            bg.color = new Color32(10, 10, 12, 255);
            bg.raycastTarget = false;
            rect.gameObject.AddComponent<RectMask2D>();
            return rect;
        }

        private void CreatePromptLabel(Transform parent, string name, string text, Vector2 pos, Vector2 size)
        {
            // Subtle white backing keeps text effortlessly legible over the scrolling grid background (matches p2.png white center column!)
            var lbl = CreateLabel(parent, name, text, pos, size, 11);
            lbl.lineSpacing = 1.22f;
        }

        private void CreateInfoPillRow(Transform parent, string key, string value, Vector2 pos, float totalWidth, float keyWidth, float pillHeight, Action onTap = null)
        {
            var valW = Math.Max(46f, totalWidth - keyWidth - 5f);
            CreateLabel(parent, $"Key {key}", key, new Vector2(pos.x - totalWidth * 0.5f + keyWidth * 0.5f, pos.y),
                new Vector2(keyWidth, pillHeight), 8, FontStyle.Bold, TextAnchor.MiddleRight);
            var pill = CreateRect($"Val {key}", parent, new Vector2(pos.x + totalWidth * 0.5f - valW * 0.5f, pos.y), new Vector2(valW, pillHeight));
            var bg = pill.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
            bg.color = Color.white;
            bg.ConfigureBorder(4f, 1f, new Color32(174, 180, 186, 255), 0f);
            bg.raycastTarget = onTap != null;
            CreateLabel(pill, "Text", value, Vector2.zero, new Vector2(valW - 6f, pillHeight - 2f), 8);
            if (onTap != null)
            {
                var btn = pill.gameObject.AddComponent<Button>();
                btn.transition = Selectable.Transition.None;
                btn.targetGraphic = bg;
                btn.onClick.AddListener(() => onTap());
                BindPressSound(btn);
            }
        }

        private void CreateStarBadgeRow(Transform parent, string key, string value, Vector2 pos, bool activeStar, Action onTap = null)
        {
            var starTex = LovePlusDokodemoOriginalArt.LoadTexture(
                activeStar ? LovePlusDokodemoOriginalArt.StarOn : LovePlusDokodemoOriginalArt.StarOff);
            if (starTex != null)
            {
                LovePlusDokodemoOriginalArt.AddRawLayer(parent, $"Star {key}", starTex,
                    new Vector2(pos.x - 44f, pos.y), new Vector2(13f, 13f));
            }
            else
            {
                var star = CreateLabel(parent, $"Star {key}", "★", new Vector2(pos.x - 44f, pos.y), new Vector2(12f, 14f), 9);
                star.color = activeStar ? new Color32(252, 118, 108, 255) : new Color32(148, 152, 156, 255);
            }
            CreateLabel(parent, $"Key {key}", key, new Vector2(pos.x - 25f, pos.y), new Vector2(24f, 14f), 8, FontStyle.Bold);
            var pill = CreateRect($"Pill {key}", parent, new Vector2(pos.x + 20f, pos.y), new Vector2(60f, 15f));
            var bg = pill.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
            bg.color = Color.white;
            bg.ConfigureBorder(4f, 1f, new Color32(174, 180, 186, 255), 0f);
            bg.raycastTarget = onTap != null;
            CreateLabel(pill, "Text", value, Vector2.zero, new Vector2(54f, 14f), 8);
            if (onTap != null)
            {
                var btn = pill.gameObject.AddComponent<Button>();
                btn.transition = Selectable.Transition.None;
                btn.targetGraphic = bg;
                btn.onClick.AddListener(() => onTap());
                BindPressSound(btn);
            }
        }

        private static void AddSubtleDivider(Transform parent, Vector2 pos, float width)
        {
            var line = CreateRect("Divider", parent, pos, new Vector2(width, 1f));
            var img = line.gameObject.AddComponent<Image>();
            img.color = new Color32(214, 218, 222, 255);
            img.raycastTarget = false;
        }

        private void CreateInfoCycleRow(Transform parent, string label, string value, float y, bool? starred, Action onPrev, Action onNext)
        {
            if (starred.HasValue)
            {
                var starTex = LovePlusDokodemoOriginalArt.LoadTexture(
                    starred.Value ? LovePlusDokodemoOriginalArt.StarOn : LovePlusDokodemoOriginalArt.StarOff);
                if (starTex != null)
                {
                    LovePlusDokodemoOriginalArt.AddRawLayer(parent, $"Star {label}", starTex,
                        new Vector2(-100f, y), new Vector2(14f, 14f));
                }
            }

            CreateLabel(parent, $"Lbl {label}", label, new Vector2(-76f, y), new Vector2(34f, 18f), 9, FontStyle.Bold, TextAnchor.MiddleRight);
            var prev = LovePlusDokodemoOriginalArt.CreateCyanStepperButton(
                parent, uiFont, $"Prev {label}", new Vector2(-43f, y), 21f, right: false,
                () => { PlayConfirmSound(); onPrev?.Invoke(); });
            var pill = CreateRect($"Val {label}", parent, new Vector2(22f, y), new Vector2(96f, 20f));
            var bg = pill.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
            bg.color = Color.white;
            bg.ConfigureBorder(5f, 1f, new Color32(174, 180, 186, 255), 0f);
            bg.raycastTarget = false;
            CreateLabel(pill, "Text", value, Vector2.zero, new Vector2(90f, 18f), 9);
            var next = LovePlusDokodemoOriginalArt.CreateCyanStepperButton(
                parent, uiFont, $"Next {label}", new Vector2(87f, y), 21f, right: true,
                () => { PlayConfirmSound(); onNext?.Invoke(); });
            BindPressSound(prev);
            BindPressSound(next);
        }

        private void CreatePhotoThumbnailBox(Transform parent, LovePlusDokodemoSpot spot, Vector2 pos, Vector2 size, bool highlightBorder = false, bool animateHighlight = false)
        {
            var tex = ResolveCachedSpotThumb(spot);
            RenderThumbnailTextureBox(parent, tex, pos, size, highlightBorder, animateHighlight);
        }

        private void CreateWorkingPhotoThumbnailBox(Transform parent, LovePlusDokodemoSpot spot, Vector2 pos, Vector2 size, bool highlightBorder = false)
        {
            byte[] bytes = null;
            if (spot != null) TryResolveWorkingPhotoBytes(spot, out bytes);
            var tex = bytes != null && bytes.Length > 0 ? CreateDynamicTextureFromBytes(bytes) : null;
            RenderThumbnailTextureBox(parent, tex, pos, size, highlightBorder, animateHighlight: false);
        }

        private Texture2D ResolveCachedSpotThumb(LovePlusDokodemoSpot spot)
        {
            if (spot == null || string.IsNullOrEmpty(spot.SpotId)) return null;
            if (spotThumbCache.TryGetValue(spot.SpotId, out var cached) && cached != null)
                return cached;
            var bytes = store != null ? store.ReadSpotPhotoBytes(spot) : null;
            if (bytes == null || bytes.Length == 0) return null;
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!tex.LoadImage(bytes, false))
            {
                SafeDestroy(tex);
                return null;
            }
            spotThumbCache[spot.SpotId] = tex;
            return tex;
        }

        private void InvalidateSpotThumbCache(string spotId)
        {
            if (string.IsNullOrEmpty(spotId)) return;
            if (spotThumbCache.TryGetValue(spotId, out var tex))
            {
                SafeDestroy(tex);
                spotThumbCache.Remove(spotId);
            }
        }

        private void ClearSpotThumbCache()
        {
            foreach (var kv in spotThumbCache)
                SafeDestroy(kv.Value);
            spotThumbCache.Clear();
        }

        private void RenderThumbnailTextureBox(Transform parent, Texture2D tex, Vector2 pos, Vector2 size, bool highlightBorder, bool animateHighlight)
        {
            var box = CreateRect("Photo Thumbnail Box", parent, pos, size);
            var bg = box.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
            bg.color = new Color32(18, 20, 24, 255);
            bg.ConfigureBorder(2f, highlightBorder && !animateHighlight ? 2.2f : 1f,
                highlightBorder && !animateHighlight ? LovePlusTexturedButton.HighlightBorderColor : new Color32(142, 148, 154, 255), 0f);
            bg.raycastTarget = false;
            if (tex != null)
            {
                var clip = CreateRect("Thumb Clip", box, Vector2.zero, new Vector2(size.x - 4f, size.y - 4f));
                clip.gameObject.AddComponent<RectMask2D>();
                var imgObj = new GameObject("Thumb Image", typeof(RectTransform), typeof(RawImage));
                imgObj.transform.SetParent(clip, false);
                // Aspect-fill thumbnails so landscape/portrait camera captures look clean without awkward black bars!
                var fillScale = Mathf.Max((size.x - 4f) / Mathf.Max(1f, tex.width), (size.y - 4f) / Mathf.Max(1f, tex.height));
                ((RectTransform)imgObj.transform).sizeDelta = new Vector2(tex.width * fillScale, tex.height * fillScale);
                var raw = imgObj.GetComponent<RawImage>();
                raw.texture = tex;
                raw.raycastTarget = false;
            }
            if (highlightBorder && animateHighlight)
            {
                // Prominent breathing cyan selection border matching original 3DS album highlight!
                var glow = CreateRect("Selection Glow Border", box, Vector2.zero, new Vector2(size.x + 6f, size.y + 6f));
                var glowGraphic = glow.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
                glowGraphic.color = Color.clear;
                glowGraphic.ConfigureBorder(4f, 4.2f, new Color32(72, 240, 255, 255), 0.55f);
                glowGraphic.raycastTarget = false;
                var cg = glow.gameObject.AddComponent<CanvasGroup>();
                cg.interactable = false;
                cg.blocksRaycasts = false;
                glow.gameObject.AddComponent<SelectionBorderPulse>().Bind(cg);
            }
        }

        private sealed class SelectionBorderPulse : MonoBehaviour
        {
            private CanvasGroup group;
            public void Bind(CanvasGroup canvasGroup) => group = canvasGroup;
            private void Update()
            {
                if (group == null) return;
                // Smooth fade-in / fade-out breathing cycle (~1.5s period matching original 3DS selection flare)
                var wave = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 4.2f);
                group.alpha = Mathf.Lerp(0.42f, 1f, wave);
            }
        }

        private bool TryResolveWorkingPhotoBytes(LovePlusDokodemoSpot spot, out byte[] bytes)
        {
            bytes = null;
            if (spot == null) return false;
            if (workingPhotos.TryGetValue(spot.SpotId, out var mem) && mem != null && mem.Length > 0)
            {
                bytes = mem;
                return true;
            }
            var stored = store.ReadSpotPhotoBytes(spot);
            if (stored != null && stored.Length > 0)
            {
                bytes = stored;
                return true;
            }
            return false;
        }

        private string ResolveDefaultAuthorName()
        {
            var summaries = saveStore?.LoadFileSelectSummaries();
            if (summaries != null)
            {
                foreach (var s in summaries)
                {
                    if (s == null || !s.has_data) continue;
                    if (!string.IsNullOrWhiteSpace(s.handle_name)) return s.handle_name;
                    var full = $"{s.family_name} {s.given_name}".Trim();
                    if (!string.IsNullOrWhiteSpace(full)) return full;
                }
            }
            return "カレシ";
        }

        private static string FormatDateYmd(string utcIso)
        {
            if (DateTimeOffset.TryParse(utcIso, out var dto))
                return dto.ToLocalTime().ToString("yyyy/MM/dd");
            return DateTime.Now.ToString("yyyy/MM/dd");
        }

        private static LovePlusDokodemoSpot CreateDefaultSpot(int number) => new LovePlusDokodemoSpot
        {
            SpotId = Guid.NewGuid().ToString("N"),
            Title = $"スポット{number:00}",
            CreatedAtUtc = DateTime.UtcNow.ToString("O"),
            GuideId = 1,
            PoseIndex = 0,
            Season = 1,
            TimeSlot = 3,
            Weather = 1,
            Environment = 1,
            SituationId = 0,
            SpotCategory = 0,
            MaskWidth = LovePlusDokodemoDateStore.DefaultMaskWidth,
            MaskHeight = LovePlusDokodemoDateStore.DefaultMaskHeight,
        };

        private static Vector2 FitInsideBox(float width, float height, float maxW, float maxH)
        {
            if (width <= 0f || height <= 0f) return new Vector2(maxW, maxH);
            var scale = Mathf.Min(maxW / width, maxH / height);
            return new Vector2(Mathf.Max(1f, width * scale), Mathf.Max(1f, height * scale));
        }

        private void LoadPreviewPhotoTex(byte[] bytes)
        {
            if (previewPhotoTex == null)
                previewPhotoTex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            previewPhotoTex.LoadImage(bytes, false);
        }

        private Texture2D CreateDynamicTextureFromBytes(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0) return null;
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!tex.LoadImage(bytes, false))
            {
                SafeDestroy(tex);
                return null;
            }
            dynamicTextures.Add(tex);
            return tex;
        }

        private void ClearDynamicTextures()
        {
            for (var i = 0; i < dynamicTextures.Count; i++)
                SafeDestroy(dynamicTextures[i]);
            dynamicTextures.Clear();
        }

        private void DestroyPreviewTextures()
        {
            if (previewPhotoTex != null) { SafeDestroy(previewPhotoTex); previewPhotoTex = null; }
            if (fallbackSilhouetteTex != null) { SafeDestroy(fallbackSilhouetteTex); fallbackSilhouetteTex = null; }
            if (maskPhotoTex != null) { SafeDestroy(maskPhotoTex); maskPhotoTex = null; }
            if (maskOverlayTex != null) { SafeDestroy(maskOverlayTex); maskOverlayTex = null; }
            if (maskUpperForegroundTex != null) { SafeDestroy(maskUpperForegroundTex); maskUpperForegroundTex = null; }
            maskPhotoPixels = null;
        }

        private void BindPressSound(Button button)
        {
            if (button == null || PlaySoundEffect == null) return;
            LovePlusButtonPressSound.Bind(button, () =>
            {
                if (button != null && button.IsActive() && button.IsInteractable())
                    PlayPressSound();
            });
        }

        private static RectTransform CreateRect(string name, Transform parent, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        private static RectTransform FullScreenRect(string name, Transform parent)
        {
            var rt = CreateRect(name, parent, Vector2.zero, Vector2.zero);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            return rt;
        }

        private static void AnchorCorner(RectTransform rect, Vector2 corner)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = corner;
            rect.anchoredPosition = Vector2.zero;
        }

        private Text CreateLabel(
            Transform parent, string name, string text, Vector2 pos, Vector2 size,
            int fontSize, FontStyle style = FontStyle.Normal, TextAnchor anchor = TextAnchor.MiddleCenter)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var label = go.GetComponent<Text>();
            LovePlusFonts.Bind(label, uiFont);
            label.fontSize = fontSize;
            label.fontStyle = style;
            label.alignment = anchor;
            label.color = LovePlusTitleBar.TitleColor;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.raycastTarget = false;
            label.text = text;
            return label;
        }

        private InputField CreateInputField(
            Transform parent, string name, string initialValue, Vector2 pos, Vector2 size, Action<string> onChanged, bool multiline = false)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(InputField));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var bg = go.AddComponent<LovePlusRoundedRectGraphic>();
            bg.color = Color.white;
            bg.ConfigureBorder(5f, 1f, new Color32(174, 180, 186, 255), 0f);

            var txtGo = new GameObject("Text", typeof(RectTransform), typeof(Text));
            txtGo.transform.SetParent(go.transform, false);
            var txtRt = (RectTransform)txtGo.transform;
            txtRt.anchorMin = Vector2.zero;
            txtRt.anchorMax = Vector2.one;
            txtRt.offsetMin = new Vector2(6f, 2f);
            txtRt.offsetMax = new Vector2(-6f, -2f);
            var txt = txtGo.GetComponent<Text>();
            LovePlusFonts.Bind(txt, uiFont);
            txt.fontSize = 9;
            txt.alignment = multiline ? TextAnchor.UpperLeft : TextAnchor.MiddleLeft;
            txt.horizontalOverflow = multiline ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow;
            txt.verticalOverflow = VerticalWrapMode.Truncate;
            txt.color = LovePlusTitleBar.TitleColor;

            var input = go.GetComponent<InputField>();
            input.targetGraphic = bg;
            input.textComponent = txt;
            input.lineType = multiline ? InputField.LineType.MultiLineSubmit : InputField.LineType.SingleLine;
            input.text = initialValue ?? string.Empty;
            input.onEndEdit.AddListener(v => onChanged?.Invoke(v));
            input.onValueChanged.AddListener(v => onChanged?.Invoke(v));
            return input;
        }

        private sealed class DokodemoPhotoPickerReceiver : MonoBehaviour
        {
            public Action<string> Selected;
            public Action<string> Error;

            [UnityEngine.Scripting.Preserve]
            public void OnPackSelected(string path) => Selected?.Invoke(path ?? string.Empty);
            [UnityEngine.Scripting.Preserve]
            public void OnPackCopyProgress(string _) { }
            [UnityEngine.Scripting.Preserve]
            public void OnPackError(string error) => Error?.Invoke(error ?? "读取照片失败。");
        }

        private sealed class DokodemoDateFileIoReceiver : MonoBehaviour
        {
            public Action<string> ImportSelected;
            public Action<string> ImportError;
            public Action<string> ExportCompleted;
            public Action<string> ExportError;

            [UnityEngine.Scripting.Preserve]
            public void OnPackSelected(string path) => ImportSelected?.Invoke(path ?? string.Empty);
            [UnityEngine.Scripting.Preserve]
            public void OnPackCopyProgress(string _) { }
            [UnityEngine.Scripting.Preserve]
            public void OnPackError(string error) => ImportError?.Invoke(error ?? "读取约会路线文件失败。");
            [UnityEngine.Scripting.Preserve]
            public void OnSaveExported(string status) => ExportCompleted?.Invoke(status ?? string.Empty);
            [UnityEngine.Scripting.Preserve]
            public void OnSaveExportError(string error) => ExportError?.Invoke(error ?? "保存约会路线文件失败。");
        }

        private sealed class MaskPointerSurface : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
        {
            private LovePlusDokodemoDateUi owner;
            private RectTransform rect;

            public void Bind(LovePlusDokodemoDateUi ui, RectTransform targetRect)
            {
                owner = ui;
                rect = targetRect;
            }

            public void OnPointerDown(PointerEventData eventData)
            {
                if (TryResolveUv(eventData, out var uv)) owner?.HandleMaskPointerDown(uv);
            }

            public void OnDrag(PointerEventData eventData)
            {
                if (TryResolveUv(eventData, out var uv)) owner?.HandleMaskPointerDrag(uv);
            }

            public void OnPointerUp(PointerEventData eventData)
            {
                if (TryResolveUv(eventData, out var uv)) owner?.HandleMaskPointerUp(uv);
            }

            private bool TryResolveUv(PointerEventData eventData, out Vector2 uv)
            {
                uv = Vector2.zero;
                if (rect == null) return false;
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                        rect, eventData.position, eventData.pressEventCamera, out var local))
                    return false;
                var r = rect.rect;
                if (r.width <= 0f || r.height <= 0f) return false;
                uv = new Vector2(
                    Mathf.Clamp01((local.x - r.xMin) / r.width),
                    Mathf.Clamp01((local.y - r.yMin) / r.height));
                return true;
            }
        }
    }
}
