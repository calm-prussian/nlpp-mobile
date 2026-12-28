using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>
    /// Authentic どこでもデート (0x89 DateEditMenu) mobile portrait UI built on shared LovePlus UI components:
    /// - Main menu (拍照 / 查看照片 / 编辑约会 / 游玩约会 / 通信菜单) + first-time Information dialog
    /// - Camera capture with live upright WebCamTexture, Android CAMERA permission, Android system gallery picker,
    ///   magenta heroine silhouette guide, 6-page 3x3 pose grid (46 guides), pose description overlay, & save dialog
    /// - 100-slot Photo Album (01/25 2x2 grid) with spot metadata panel, 3-icon action popup, foreground mask painter,
    ///   spot info editor, and delete confirmation dialog
    /// - 1~5 spot visual Course Timeline composer, course metadata/transport editor, and saved dialog
    /// - Play Date category menu, 50-slot scrollable course list + delete confirmation, and non-mutating Lover slot select.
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
            PlayDateCategory = 8,
            CourseList = 9,
            SlotSelect = 10,
            ShareMenu = 11,
        }

        private const float LayoutWidth = 228f;
        private const float LayoutHeight = 352f;
        private const float CaptureViewportInnerWidth = 208f;
        private const float CaptureViewportInnerHeight = 146f;
        private const float MaskCanvasMaxWidth = 200f;
        private const float MaskCanvasMaxHeight = 136f;
        private const int MaxImportedPhotoEdge = 1024;
        private const int PosesPerPage = 9;
        private const int TotalPosePages = 6;
        private const int AlbumPhotosPerPage = 4;
        private const int TotalAlbumPages = 25;

        private static readonly string[] TransportLabels =
        {
            "仅步行", "自行车", "巴士", "仅电车", "汽车", "乘船", "其他"
        };

        private static readonly string[] SeasonLabels = { "未设置", "春", "夏", "秋", "冬" };
        private static readonly string[] TimeLabels =
        {
            "未设置", "清晨", "早晨", "中午", "午后", "傍晚", "夜晚", "深夜"
        };
        private static readonly string[] WeatherLabels =
        {
            "未设置", "晴", "阴", "雨", "雪", "晴朗", "大风"
        };
        private static readonly string[] EnvironmentLabels =
        {
            "未设置", "开心", "放松", "浪漫", "热闹", "安静", "清爽"
        };
        private static readonly string[] CategoryLabels =
        {
            "未设置", "公园", "咖啡厅", "餐厅", "海边", "车站前", "商店街", "神社·寺庙",
            "展望台", "美术馆", "图书馆", "游乐园", "水族馆", "动物园", "快餐店", "茶室"
        };
        private static readonly string[] SituationLabels =
        {
            "未设置", "散步", "小憩", "约会中", "看风景", "购物", "拍照留念", "避雨", "享用美食"
        };
        private static readonly int[] BrushRadii = { 1, 3, 6, 10, 16 };
        private static readonly string[] GirlNames = { "高岭 爱花", "小早川 凛子", "姐崎 宁宁" };

        private static readonly string[] GuideShortNames =
        {
            "站立 1", "站立 2", "相合伞", "长椅 1", "长椅 2", "席地 1", "席地 2", "卧姿 1", "卧姿 2",
            "倚坐 1", "倚坐 2", "对坐 1", "对坐 2", "立柱 1", "立柱 2", "立柱 3", "立柱 4", "椅坐 1",
            "椅坐 2", "沙发 1", "沙发 2", "栏杆 1", "栏杆 2", "栏杆 3", "台阶 1", "台阶 2", "地板 1",
            "地板 2", "远景中", "远景左", "远景右", "中景左", "中景右", "回眸左", "回眸右", "探头望",
            "放松 1", "放松 2", "合影 1", "合影 2", "合影 3", "斜倚 1", "斜倚 2", "纪念照", "美食席", "喂食席"
        };

        private static readonly string[] GuideDescriptions =
        {
            "伫立的女朋友。自然的站姿，\n易于搭配任何背景。",
            "略微侧身站立的姿势。\n适合街道、走廊或有纵深的风景。",
            "共撑雨伞站立的姿势。\n适合雨天风景，会自动撑起雨伞。",
            "坐在长椅正面的姿势。\n请将长椅或座椅对齐在剪影下方。",
            "斜坐在长椅上的姿势。\n适合公园长椅与街边休息区。",
            "坐在咖啡座或草坪的姿势。\n轻松惬意，适合户外休闲场景。",
            "稍侧身坐着的姿势。\n适合草地、野餐垫或阶梯。",
            "倚靠矮桌或卧姿休息。\n适合室内、草坪或宽敞场景。",
            "放松侧卧的休息姿势。\n适合草坪、沙发或海边沙滩。",
            "轻靠在左侧边缘坐着的姿势。\n适合矮墙、石阶或花坛边。",
            "轻靠在右侧边缘坐着的姿势。\n适合矮墙、栏杆或窗台边。",
            "蹲下或对面近坐的姿势。\n适合花丛、宠物或矮桌旁。",
            "朝右侧蹲坐的姿势。\n适合路边小景或草坪互动。",
            "正面全身站立的姿势 A。\n适合建筑、树影或街道全景。",
            "正面全身站立的姿势 B。\n适合开阔景点与地标前留影。",
            "偏向左侧的全身站姿。\n可把右侧空间留给风景。",
            "偏向右侧的全身站姿。\n可把左侧空间留给风景。",
            "端坐于椅子的正面姿势 A。\n适合咖啡厅或室内休息座。",
            "端坐于椅子的正面姿势 B。\n适合餐桌或窗边座椅。",
            "坐在沙发左侧的放松姿势。\n适合客厅、咖啡馆或休息区。",
            "坐在沙发右侧的放松姿势。\n适合宽敞座椅或观景台长椅。",
            "手扶栏杆眺望的姿势 A。\n适合天桥、海滨或展望台。",
            "手扶栏杆眺望的姿势 B。\n适合走廊、阳台或桥边风景。",
            "手扶栏杆回望的姿势 C。\n适合临水或高处观景栏杆。",
            "坐在台阶左侧的姿势。\n适合神社石阶或公园长梯。",
            "坐在台阶右侧的姿势。\n适合缘侧、木廊或石阶。",
            "自然席地而坐的姿势 A。\n适合榻榻米、草坪或野餐布。",
            "自然席地而坐的姿势 B。\n适合公园绿地或室内地板。",
            "稍远距离居中的全身站姿。\n适合广场、大树或开阔风景。",
            "稍远距离偏左的全身站姿。\n适合宏伟建筑或海景。",
            "稍远距离偏右的全身站姿。\n适合道路延伸或花园景色。",
            "中景偏左的自然站姿。\n适合商店街或林荫道。",
            "中景偏右的自然站姿。\n适合橱窗或风景一角。",
            "向左回眸望向你的姿势。\n适合并肩散步的小路。",
            "向右回眸望向你的姿势。\n适合公园小径与林荫道。",
            "探身好奇张望的姿势。\n适合橱窗、展品或有趣小景。",
            "自在放松的坐姿 A。\n适合休闲座椅与室内空间。",
            "自在放松的坐姿 B。\n适合窗边长椅与咖啡馆。",
            "面向镜头的正面合影姿势。\n适合景点地标前留念。",
            "偏左摆出可爱动作的姿势。\n适合街角或公园合影。",
            "偏右摆出可爱动作的姿势。\n适合旅途风景留念。",
            "轻靠墙面或树干的姿势 A。\n适合砖墙、立柱或大树旁。",
            "轻靠墙面或树干的姿势 B。\n适合街角墙壁或窗框旁。",
            "充满仪式感的纪念合影站姿。\n适合重要地标与纪念碑前。",
            "在餐桌旁享用美食的特别姿势。\n游玩时会触发点餐互动环节。",
            "「啊～」互相喂食的甜蜜姿势。\n游玩时会触发亲密喂食互动。",
        };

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
        private Vector2 lastFittedBodySize = new Vector2(-1f, -1f);
        private float lastFittedLayoutHeight = -1f;

        private Page currentPage = Page.MainMenu;
        private string mainBannerMessage = string.Empty;
        private string statusMessage = string.Empty;

        // Modal dialog overlay (Information / Confirmation)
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
        private bool waitingForPhotoPicker;
        private DokodemoPhotoPickerReceiver photoPickerReceiver;
        private volatile bool pendingCameraLaunchAfterPermission;
        private volatile string pendingCameraPermissionError;
        private volatile string pendingPickedPhotoPath;
        private volatile string pendingPickedPhotoError;
        private volatile bool pendingPickedPhotoCancelled;

        // Photo Album state (拍照 p1..p5)
        private bool albumPickerMode;
        private bool albumSortByName;
        private int albumPageIndex;
        private string selectedAlbumSpotId;
        private bool albumActionPopupOpen;
        private LovePlusDokodemoSpot editingAlbumSpot;

        // Mask editor state (拍照 p3 / p4)
        private Texture2D maskPhotoTex;
        private Texture2D maskOverlayTex;
        private Texture2D maskUpperOverlayTex;
        private RawImage maskBackdropImage;
        private RawImage maskOverlayImage;
        private RawImage maskUpperOverlayImage;
        private Text maskStatsLabel;
        private LovePlusDokodemoMaskCanvas activeMaskCanvas;
        private MaskPaintTool activeTool = MaskPaintTool.Pen;
        private int activeBrushSizeIndex = 2;
        private bool showSilhouetteInMask = true;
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

        // Course List & Play state (游玩约会 p1..p4)
        private bool courseListReceived;
        private bool courseListEditMode;
        private int selectedCourseIndex;
        private LovePlusDokodemoCourse pendingPlayCourse;

        // Texture lifecycle pool
        private readonly List<Texture2D> dynamicTextures = new List<Texture2D>();
        private Texture2D previewPhotoTex;
        private Texture2D previewSilhouetteTex;

        public bool IsVisible => gameObject.activeSelf;
        public LovePlusDokodemoDateStore Store => store;

        public static LovePlusDokodemoDateUi Create(
            Transform parent,
            Font font,
            LovePlusDokodemoDateStore dateStore,
            LovePlusJsonSaveStore jsonSaveStore,
            Action backToTitle,
            Action<LovePlusDokodemoCourse, string> playCourse)
        {
            var root = new GameObject("Dokodemo Date UI", typeof(RectTransform), typeof(Image));
            root.transform.SetParent(parent, false);
            var rect = (RectTransform)root.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            root.GetComponent<Image>().color = Color.white;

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
                ShowInfoDialog(
                    "欢迎来到随时随地约会！\n请先拍摄或导入现实风景照片，\n设置好照片信息与前景蒙版后，\n即可编排属于您的专属约会路线。",
                    () =>
                    {
                        store.MarkIntroSeen();
                        CloseModal();
                    });
            }
        }

        public void Hide()
        {
            StopWebCam();
            CloseModal();
            ClearDynamicTextures();
            DestroyPreviewTextures();
            gameObject.SetActive(false);
        }

        private void OnDisable()
        {
            StopWebCam();
            waitingForPhotoPicker = false;
        }

        private void OnDestroy()
        {
            StopWebCam();
            ClearDynamicTextures();
            DestroyPreviewTextures();
        }

        private void OnRectTransformDimensionsChange() => FitBodyIfNeeded();

        public void CloseToTitle()
        {
            PlayConfirmSound();
            Hide();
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
                statusMessage = "已取消选择照片。";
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

            if (activeWebCam != null && activeWebCam.isPlaying && capturePhotoImage != null && capturePhotoRect != null)
            {
                var cw = activeWebCam.width;
                var ch = activeWebCam.height;
                var angle = NormalizeRotationAngle(activeWebCam.videoRotationAngle);
                var mirrored = activeWebCam.videoVerticallyMirrored;
                if (cw > 16 && ch > 16 &&
                    (cw != lastCamWidth || ch != lastCamHeight || angle != lastCamAngle || mirrored != lastCamMirrored))
                {
                    lastCamWidth = cw;
                    lastCamHeight = ch;
                    lastCamAngle = angle;
                    lastCamMirrored = mirrored;
                    ApplyWebCamPreviewTransform(cw, ch, angle, mirrored);
                    statusMessage = $"{CurrentWebCamFacingLabel()}摄像头取景中，对齐剪影后点击拍照";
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
            Page.PhotoInfoEditor => "照片信息",
            Page.MaskEditor => "编辑照片",
            Page.EditDateMenu => "编辑约会",
            Page.CourseTimeline => editingExistingCourse ? "再编辑约会" : "创建新约会",
            Page.CourseMetaEditor => editingExistingCourse ? "再编辑约会" : "创建新约会",
            Page.PlayDateCategory => "游玩约会",
            Page.CourseList => courseListEditMode ? "再编辑约会" : (courseListReceived ? "收到的约会" : "制作约会"),
            Page.SlotSelect => "游玩约会",
            Page.ShareMenu => "通信菜单",
            _ => "随时随地约会",
        };

        private void Render()
        {
            capturePhotoImage = null;
            capturePhotoRect = null;
            captureSilhouetteRect = null;
            cameraStatusLabel = null;
            maskBackdropImage = null;
            maskOverlayImage = null;
            maskUpperOverlayImage = null;
            maskStatsLabel = null;
            ClearDynamicTextures();
            CloseModal();

            if (pageRoot != null)
            {
                SafeDestroy(pageRoot.gameObject);
                pageRoot = null;
            }
            lastFittedBodySize = new Vector2(-1f, -1f);
            lastFittedLayoutHeight = -1f;

            pageRoot = FullScreenRect("Dokodemo Page", transform);
            pageRoot.gameObject.AddComponent<Image>().color = Color.white;

            if (LovePlus.Content.LovePlusResources.Load<Texture2D>(LovePlusTitleBar.PlateResource) != null)
            {
                var titleBar = LovePlusTitleBar.Create(pageRoot, uiFont, "Dokodemo Title Bar", CurrentPageTitle());
                titleBar.ShowShadow = false;
                titleBar.ThinShadowPixels = 2f;
            }
            else
            {
                var fallbackHeader = CreateLabel(pageRoot, "Dokodemo Fallback Title", CurrentPageTitle(),
                    Vector2.zero, new Vector2(240f, 28f), LovePlusTitleBar.DefaultFontSize, FontStyle.Bold);
                fallbackHeader.rectTransform.anchorMin = fallbackHeader.rectTransform.anchorMax = new Vector2(0.5f, 1f);
                fallbackHeader.rectTransform.pivot = new Vector2(0.5f, 1f);
                fallbackHeader.rectTransform.anchoredPosition = new Vector2(0f, -6f);
            }

            safeArea = FullScreenRect("Dokodemo Safe Area", pageRoot);
            safeArea.gameObject.AddComponent<LovePlusSafeArea>();

            bodyArea = FullScreenRect("Dokodemo Body Area", safeArea);
            bodyArea.offsetMin = new Vector2(0f, 40f);
            bodyArea.offsetMax = new Vector2(0f, -40f);

            layout = CreateRect("Dokodemo Layout", bodyArea, Vector2.zero, new Vector2(LayoutWidth, LayoutHeight));

            switch (currentPage)
            {
                case Page.MainMenu:
                    RenderMainMenu();
                    break;
                case Page.CameraCapture:
                    RenderCameraCapture();
                    break;
                case Page.PhotoAlbum:
                    RenderPhotoAlbum();
                    break;
                case Page.PhotoInfoEditor:
                    RenderPhotoInfoEditor();
                    break;
                case Page.MaskEditor:
                    RenderMaskEditor();
                    break;
                case Page.EditDateMenu:
                    RenderEditDateMenu();
                    break;
                case Page.CourseTimeline:
                    RenderCourseTimeline();
                    break;
                case Page.CourseMetaEditor:
                    RenderCourseMetaEditor();
                    break;
                case Page.PlayDateCategory:
                    RenderPlayDateCategory();
                    break;
                case Page.CourseList:
                    RenderCourseList();
                    break;
                case Page.SlotSelect:
                    RenderSlotSelect();
                    break;
                case Page.ShareMenu:
                    RenderShareMenu();
                    break;
            }

            FitBody();
        }

        private void FitBodyIfNeeded()
        {
            if (layout == null || bodyArea == null) return;
            var size = bodyArea.rect.size;
            var h = layout.sizeDelta.y;
            if (size == lastFittedBodySize && Mathf.Approximately(h, lastFittedLayoutHeight)) return;
            FitBody();
        }

        private void FitBody()
        {
            if (layout == null || bodyArea == null) return;
            var size = bodyArea.rect.size;
            lastFittedBodySize = size;
            lastFittedLayoutHeight = layout.sizeDelta.y;
            if (size.x <= 1f || size.y <= 1f)
            {
                layout.localScale = Vector3.one;
                return;
            }
            var scale = Mathf.Min(1f, Mathf.Max(0.1f, size.x - 8f) / LayoutWidth, Mathf.Max(0.1f, size.y - 4f) / lastFittedLayoutHeight);
            layout.localScale = Vector3.one * scale;
        }

        // =========================================================================
        // 1. Main Menu (p2.png & Fig 2 Red Box)
        // =========================================================================

        private void RenderMainMenu()
        {
            var prompt = string.IsNullOrWhiteSpace(mainBannerMessage)
                ? "拍摄照片来创建属于您的\n专属约会路线吧。"
                : mainBannerMessage;
            CreateLabel(layout, "Main Prompt", prompt, new Vector2(0f, 118f), new Vector2(214f, 84f), 11,
                anchor: TextAnchor.MiddleCenter);

            var items = new (string name, string label, Action action)[]
            {
                ("Menu Camera", "拍照", OpenCameraCapture),
                ("Menu Photo Album", "查看照片", () => OpenPhotoAlbum(pickerMode: false)),
                ("Menu Edit Date", "编辑约会", OpenEditDateMenu),
                ("Menu Play Date", "游玩约会", OpenPlayDateCategory),
                ("Menu Share", "通信菜单", OpenShareMenu),
            };
            const float startY = 44f;
            const float stepY = 42f;
            for (var i = 0; i < items.Length; i++)
            {
                var entry = items[i];
                var item = LovePlusOptionMenuItem.Create(
                    layout, uiFont, entry.name, entry.label,
                    new Vector2(0f, startY - i * stepY),
                    () => { PlayConfirmSound(); entry.action(); },
                    width: 214f,
                    alignment: TextAnchor.MiddleCenter,
                    height: 38f);
                BindPressSound(item);
            }

            CreateBottomLeftBack(CloseToTitle);
        }

        // =========================================================================
        // 2. Camera Capture & Pose Picker (p3.png / p4.png / p5.png / p6.png)
        // =========================================================================

        private void OpenCameraCapture()
        {
            cameraPoseSelectOpen = false;
            cameraPoseHelpOpen = false;
            pendingCapturedPhotoBytes = null;
            currentPage = Page.CameraCapture;
            statusMessage = string.Empty;
            Render();
            TryEnsureCameraStarted();
        }

        private void RenderCameraCapture()
        {
            var guide = LovePlusDokodemoDatePlaySession.GetGuide(captureGuideId);
            var guideName = GetGuideShortName(captureGuideId);

            // Upper Viewfinder (p3/p4/p5 top screen)
            var viewport = CreateDarkCard(layout, "Capture Viewport", new Vector2(0f, 94f), new Vector2(216f, 154f));
            viewport.gameObject.AddComponent<RectMask2D>();

            var photoObj = new GameObject("Photo Preview", typeof(RectTransform), typeof(RawImage));
            photoObj.transform.SetParent(viewport, false);
            capturePhotoRect = (RectTransform)photoObj.transform;
            capturePhotoRect.sizeDelta = new Vector2(CaptureViewportInnerWidth, CaptureViewportInnerHeight);
            capturePhotoImage = photoObj.GetComponent<RawImage>();

            // Magenta heroine silhouette guide (matches p3/p4/p5)
            var silObj = new GameObject("Heroine Silhouette Guide", typeof(RectTransform), typeof(RawImage));
            silObj.transform.SetParent(viewport, false);
            captureSilhouetteRect = (RectTransform)silObj.transform;
            captureSilhouetteRect.sizeDelta = new Vector2(CaptureViewportInnerWidth, CaptureViewportInnerHeight);
            var silImg = silObj.GetComponent<RawImage>();
            if (previewSilhouetteTex != null)
            {
                SafeDestroy(previewSilhouetteTex);
                previewSilhouetteTex = null;
            }
            previewSilhouetteTex = BuildSilhouetteOverlayTexture(captureGuideId, capturePoseIndex, 160, 120);
            silImg.texture = previewSilhouetteTex;
            silImg.raycastTarget = false;
            silImg.gameObject.SetActive(cameraSilhouetteVisible);

            if (pendingCapturedPhotoBytes != null && pendingCapturedPhotoBytes.Length > 0)
            {
                LoadPreviewPhotoTex(pendingCapturedPhotoBytes);
                capturePhotoImage.texture = previewPhotoTex;
                capturePhotoImage.color = Color.white;
                capturePhotoImage.uvRect = new Rect(0f, 0f, 1f, 1f);
                capturePhotoRect.localEulerAngles = Vector3.zero;
                var fit = FitInsideBox(previewPhotoTex.width, previewPhotoTex.height,
                    CaptureViewportInnerWidth, CaptureViewportInnerHeight);
                capturePhotoRect.sizeDelta = fit;
                captureSilhouetteRect.sizeDelta = fit;
            }
            else if (activeWebCam != null && activeWebCam.isPlaying)
            {
                capturePhotoImage.texture = activeWebCam;
                capturePhotoImage.color = Color.white;
                lastCamAngle = -1;
                if (activeWebCam.width > 16 && activeWebCam.height > 16)
                {
                    lastCamWidth = activeWebCam.width;
                    lastCamHeight = activeWebCam.height;
                    lastCamAngle = NormalizeRotationAngle(activeWebCam.videoRotationAngle);
                    lastCamMirrored = activeWebCam.videoVerticallyMirrored;
                    ApplyWebCamPreviewTransform(lastCamWidth, lastCamHeight, lastCamAngle, lastCamMirrored);
                }
            }
            else
            {
                capturePhotoImage.texture = null;
                capturePhotoImage.color = new Color(0.06f, 0.06f, 0.08f, 1f);
            }

            // Compact top-right viewfinder actions when not in pose picker
            if (!cameraPoseSelectOpen)
            {
                var devices = WebCamTexture.devices;
                if (activeWebCam != null && activeWebCam.isPlaying && devices != null && devices.Length > 1)
                {
                    var flipBtn = LovePlusTexturedButton.Create(viewport, uiFont, "Switch Camera", "切镜头",
                        new Vector2(82f, 62f), new Vector2(44f, 20f), () => { PlayConfirmSound(); SwitchWebCamFacing(); },
                        fontSize: 9);
                    BindPressSound(flipBtn);
                }
                var albumPickBtn = LovePlusTexturedButton.Create(viewport, uiFont, "Load Local Photo", "相册选图",
                    new Vector2(-74f, 62f), new Vector2(56f, 20f), () => { PlayConfirmSound(); LoadLocalPhotoFromSystem(); },
                    fontSize: 9);
                BindPressSound(albumPickBtn);
            }

            // p5.png: Floating translucent pose description overlay over top silhouette
            if (cameraPoseSelectOpen && cameraPoseHelpOpen)
            {
                var descOverlay = CreateRect("Pose Help Overlay", viewport, Vector2.zero, new Vector2(188f, 108f));
                var bg = descOverlay.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
                bg.color = new Color(0.28f, 0.28f, 0.30f, 0.78f);
                bg.ConfigureBorder(7f, 1.5f, new Color(1f, 1f, 1f, 0.92f), 0f);
                bg.raycastTarget = false;
                var descTitle = CreateLabel(descOverlay, "Pose Help Title", $"#{captureGuideId} {guideName}",
                    new Vector2(0f, 32f), new Vector2(174f, 18f), 10, FontStyle.Bold);
                descTitle.color = Color.white;
                var descBody = CreateLabel(descOverlay, "Pose Help Text", GetGuideDescription(captureGuideId),
                    new Vector2(0f, -6f), new Vector2(174f, 64f), 10);
                descBody.color = Color.white;
            }

            if (!cameraPoseSelectOpen)
            {
                RenderCameraShutterLower(guide, guideName);
            }
            else
            {
                RenderCameraPoseGridLower(guide);
            }
        }

        private void RenderCameraShutterLower(LovePlusDokodemoDatePlaySession.GuideDefinition guide, string guideName)
        {
            // Pose name pill (matches p3.png "站立 1")
            var pillText = guide.PoseCount > 1
                ? $"{guideName}（动作 {capturePoseIndex + 1}/{guide.PoseCount}）"
                : guideName;
            var posePill = CreatePillDisplay(layout, "Pose Name Pill", pillText, new Vector2(0f, -2f), new Vector2(182f, 22f),
                () =>
                {
                    if (guide.PoseCount > 1)
                    {
                        PlayConfirmSound();
                        capturePoseIndex = (byte)((capturePoseIndex + 1) % guide.PoseCount);
                        Render();
                    }
                    else
                    {
                        PlayConfirmSound();
                        OpenPosePicker();
                    }
                });
            BindPressSound(posePill);

            // Large centered Shutter Button (matches p3.png large camera icon button "摄影する")
            var shutterLabel = (activeWebCam != null && activeWebCam.isPlaying) ? "\n\n拍摄照片" : "\n\n启动相机";
            var shutterBtn = LovePlusTexturedButton.Create(layout, uiFont, "Toggle Camera", shutterLabel,
                new Vector2(0f, -58f), new Vector2(102f, 74f),
                () => { PlayConfirmSound(); HandleCameraShutterPressed(); },
                padding: new RectOffset(4, 4, 4, 4), fontSize: 11);
            BindPressSound(shutterBtn);
            AddCameraGlyph(shutterBtn.transform, new Vector2(0f, 10f));

            // Status line for permissions / warmup / fallback
            cameraStatusLabel = CreateLabel(layout, "Camera Status", ResolveCameraStatusText(),
                new Vector2(0f, -106f), new Vector2(216f, 18f), 8);

            // Bottom strip: 剪影引导 ON / OFF + 示例图 + Pose Picker icon button (p3.png bottom-right!)
            CreateLabel(layout, "Silhouette Heading", "剪影引导", new Vector2(-36f, -124f), new Vector2(88f, 14f), 9, FontStyle.Bold);
            var onBtn = LovePlusTexturedButton.Create(layout, uiFont, "Silhouette On", "ON",
                new Vector2(-60f, -144f), new Vector2(44f, 24f),
                () => { PlayConfirmSound(); cameraSilhouetteVisible = true; Render(); }, fontSize: 10);
            onBtn.Selected = cameraSilhouetteVisible;
            BindPressSound(onBtn);
            var offBtn = LovePlusTexturedButton.Create(layout, uiFont, "Silhouette Off", "OFF",
                new Vector2(-14f, -144f), new Vector2(44f, 24f),
                () => { PlayConfirmSound(); cameraSilhouetteVisible = false; Render(); }, fontSize: 10);
            offBtn.Selected = !cameraSilhouetteVisible;
            BindPressSound(offBtn);

            var sampleBtn = LovePlusTexturedButton.Create(layout, uiFont, "Sample Photo", "示例图",
                new Vector2(36f, -144f), new Vector2(46f, 24f),
                () =>
                {
                    PlayConfirmSound();
                    StopWebCam();
                    pendingCapturedPhotoBytes = GenerateSampleLandscapePng(captureGuideId % 2, 1);
                    PromptSaveCapturedPhoto();
                }, fontSize: 9);
            BindPressSound(sampleBtn);

            // p3.png bottom-right teal Pose Picker trigger button!
            var poseGridBtn = CreateTealActionButton(layout, "Open Pose Picker", "姿势",
                new Vector2(86f, -144f), new Vector2(44f, 26f), OpenPosePicker);
            BindPressSound(poseGridBtn);

            CreateBottomLeftBack(() =>
            {
                PlayConfirmSound();
                StopWebCam();
                currentPage = Page.MainMenu;
                Render();
            });
        }

        private void OpenPosePicker()
        {
            posePageIndex = Math.Clamp((captureGuideId - 1) / PosesPerPage, 0, TotalPosePages - 1);
            cameraPoseSelectOpen = true;
            cameraPoseHelpOpen = false;
            Render();
        }

        private void RenderCameraPoseGridLower(LovePlusDokodemoDatePlaySession.GuideDefinition currentGuide)
        {
            // 3x3 Pose Grid (matches p4.png & p5.png: 9 poses per page, 1/6 .. 6/6)
            var startGuide = posePageIndex * PosesPerPage + 1;
            for (var i = 0; i < PosesPerPage; i++)
            {
                var gid = startGuide + i;
                if (gid > 46) break;
                var col = i % 3;
                var row = i / 3;
                var x = (col - 1) * 54f;
                var y = -16f - row * 44f;
                var capturedGid = (byte)gid;
                var isSelected = capturedGid == captureGuideId;
                var cell = CreatePoseGridCell(layout, capturedGid, new Vector2(x, y), isSelected, () =>
                {
                    PlayConfirmSound();
                    captureGuideId = capturedGid;
                    capturePoseIndex = 0;
                    Render();
                });
                BindPressSound(cell);
            }

            // Left & Right chevrons (LovePlusChevronButton)
            var prevBtn = LovePlusChevronButton.Create(layout, "Pose Prev Page", new Vector2(-98f, -60f), right: false, () =>
            {
                PlayConfirmSound();
                posePageIndex = posePageIndex <= 0 ? TotalPosePages - 1 : posePageIndex - 1;
                Render();
            });
            var nextBtn = LovePlusChevronButton.Create(layout, "Pose Next Page", new Vector2(98f, -60f), right: true, () =>
            {
                PlayConfirmSound();
                posePageIndex = posePageIndex >= TotalPosePages - 1 ? 0 : posePageIndex + 1;
                Render();
            });
            BindPressSound(prevBtn);
            BindPressSound(nextBtn);

            // Top-right Description Toggle button (matches p4.png -> p5.png!)
            var helpBtn = CreateTealActionButton(layout, "Pose Help Toggle", "说明",
                new Vector2(96f, -14f), new Vector2(34f, 26f),
                () =>
                {
                    PlayConfirmSound();
                    cameraPoseHelpOpen = !cameraPoseHelpOpen;
                    Render();
                }, selected: cameraPoseHelpOpen);
            BindPressSound(helpBtn);

            // Pose variant toggle if >1 poses
            if (currentGuide.PoseCount > 1)
            {
                var poseVarBtn = LovePlusTexturedButton.Create(layout, uiFont, "Cycle Pose Variant",
                    $"动作{capturePoseIndex + 1}/{currentGuide.PoseCount}",
                    new Vector2(68f, -148f), new Vector2(56f, 20f),
                    () =>
                    {
                        PlayConfirmSound();
                        capturePoseIndex = (byte)((capturePoseIndex + 1) % currentGuide.PoseCount);
                        Render();
                    }, fontSize: 9);
                BindPressSound(poseVarBtn);
            }

            CreateLabel(layout, "Pose Page Indicator", $"{posePageIndex + 1} / {TotalPosePages}",
                new Vector2(0f, -148f), new Vector2(64f, 18f), 10, FontStyle.Bold);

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

        private Button CreatePoseGridCell(Transform parent, byte guideId, Vector2 pos, bool selected, Action onClick)
        {
            var rect = CreateRect($"Pose Cell {guideId}", parent, pos, new Vector2(48f, 38f));
            var frame = rect.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
            var fillColor = ResolveGuideCategoryColor(guideId);
            frame.color = fillColor;
            frame.ConfigureBorder(5f, selected ? 2.5f : 1f,
                selected ? LovePlusTexturedButton.HighlightBorderColor : new Color32(160, 175, 185, 255), 0f);

            var badge = CreateLabel(rect, "Num", $"#{guideId}", new Vector2(12f, 10f), new Vector2(22f, 12f), 8, FontStyle.Bold);
            badge.color = new Color32(40, 56, 72, 255);
            var title = CreateLabel(rect, "Name", GetGuideShortName(guideId), new Vector2(0f, -5f), new Vector2(44f, 18f), 9, FontStyle.Bold);
            title.color = new Color32(34, 42, 50, 255);

            var btn = rect.gameObject.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
            btn.onClick.AddListener(() => onClick?.Invoke());
            return btn;
        }

        private static Color32 ResolveGuideCategoryColor(byte guideId)
        {
            if (guideId == 45 || guideId == 46) return new Color32(252, 212, 226, 255); // Rose pink (dining/feeding)
            if (guideId <= 3) return new Color32(204, 232, 255, 255);                   // Sky blue (basic stand/umbrella)
            if (guideId <= 13) return new Color32(206, 242, 212, 255);                  // Mint green (bench/floor/lying/squat)
            if (guideId <= 28) return new Color32(255, 234, 184, 255);                  // Warm amber (chair/rail/stairs)
            return new Color32(218, 236, 252, 255);                                     // Light blue (far/mid/turn/photo)
        }

        private void HandleCameraShutterPressed()
        {
            if (activeWebCam != null && activeWebCam.isPlaying)
            {
                if (activeWebCam.width <= 16 || activeWebCam.height <= 16)
                {
                    statusMessage = "摄像头预热中，请稍候 1 秒后再拍…";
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
                    horizontallyMirrored: false,
                    out var dstW,
                    out var dstH);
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

        private void PromptSaveCapturedPhoto()
        {
            // Matches p6.png exact Information confirmation dialog!
            ShowConfirmDialog(
                "要保存拍摄的照片吗？\n将照片添加到约会路线后，\n即可游玩实景约会。\n请勿包含令他人不快、违法\n或个人隐私信息等内容。",
                onConfirm: () =>
                {
                    CloseModal();
                    try
                    {
                        var now = DateTime.Now;
                        var spot = CreateDefaultSpot(store.GetSpotAlbum().Count + 1);
                        spot.Title = $"景点{now:MMdd}";
                        spot.CreatedAtUtc = DateTime.UtcNow.ToString("O");
                        spot.GuideId = captureGuideId;
                        spot.PoseIndex = capturePoseIndex;
                        var emptyMask = new byte[spot.MaskWidth * spot.MaskHeight];
                        var saved = store.SaveSpotToAlbum(spot, pendingCapturedPhotoBytes, emptyMask);
                        selectedAlbumSpotId = saved.SpotId;
                        pendingCapturedPhotoBytes = null;
                        ShowInfoDialog($"照片「{saved.Title}」已保存至照片库！\n可前往「查看照片」编辑蒙版与信息，\n或前往「编辑约会」编排路线。", () =>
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
                callbacks.PermissionDenied += _ => { pendingCameraPermissionError = "未授予相机权限，可点左上角「相册选图」导入照片"; };
                callbacks.PermissionDeniedAndDontAskAgain += _ => { pendingCameraPermissionError = "相机权限已拒绝，请在系统设置开启或点「相册选图」"; };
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
                    statusMessage = "未检测到摄像头，可点左上角「相册选图」或「示例图」";
                    UpdateCameraStatusLabel();
                    return;
                }
                if (!webCamIndexInitialized)
                {
                    selectedWebCamIndex = SelectDefaultWebCamIndex(devices);
                    webCamIndexInitialized = true;
                }
                selectedWebCamIndex = Math.Clamp(selectedWebCamIndex, 0, devices.Length - 1);
                activeWebCam = new WebCamTexture(devices[selectedWebCamIndex].name, 1280, 960, 30);
                activeWebCam.Play();
                lastCamWidth = 0;
                lastCamHeight = 0;
                lastCamAngle = -1;
                lastCamMirrored = false;
                statusMessage = $"正在启动{CurrentWebCamFacingLabel()}摄像头…";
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

        private string CurrentWebCamFacingLabel()
        {
            var devices = WebCamTexture.devices;
            if (devices == null || selectedWebCamIndex < 0 || selectedWebCamIndex >= devices.Length)
                return string.Empty;
            return devices[selectedWebCamIndex].isFrontFacing ? "前置" : "后置";
        }

        private void ApplyWebCamPreviewTransform(int camW, int camH, int rotationAngleCw, bool verticallyMirrored)
        {
            if (capturePhotoImage == null || capturePhotoRect == null) return;
            var rotated90 = rotationAngleCw == 90 || rotationAngleCw == 270;
            var dispW = rotated90 ? camH : camW;
            var dispH = rotated90 ? camW : camH;
            var fit = FitInsideBox(dispW, dispH, CaptureViewportInnerWidth, CaptureViewportInnerHeight);
            capturePhotoRect.sizeDelta = rotated90 ? new Vector2(fit.y, fit.x) : fit;
            capturePhotoRect.localEulerAngles = new Vector3(0f, 0f, -rotationAngleCw);
            capturePhotoImage.uvRect = verticallyMirrored
                ? new Rect(0f, 1f, 1f, -1f)
                : new Rect(0f, 0f, 1f, 1f);
            if (captureSilhouetteRect != null)
                captureSilhouetteRect.sizeDelta = fit;
        }

        private string ResolveCameraStatusText()
        {
            if (!string.IsNullOrWhiteSpace(statusMessage)) return statusMessage;
            return (activeWebCam != null && activeWebCam.isPlaying)
                ? "对齐剪影后点击中央拍照，或点左上角从相册选图"
                : "点击中央启动相机，或点左上角「相册选图」导入照片";
        }

        private void UpdateCameraStatusLabel()
        {
            if (cameraStatusLabel != null)
                cameraStatusLabel.text = ResolveCameraStatusText();
        }

        private void StopWebCam()
        {
            lastCamWidth = 0;
            lastCamHeight = 0;
            lastCamAngle = -1;
            lastCamMirrored = false;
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
                ShowInfoDialog(
                    "使用右下方的编辑按钮，\n可以创建照片蒙版，\n也可以设置照片信息。",
                    () =>
                    {
                        store.MarkAlbumHintSeen();
                        CloseModal();
                    });
            }
        }

        private List<LovePlusDokodemoSpot> GetSortedAlbum()
        {
            var list = store != null ? store.GetSpotAlbum().ToList() : new List<LovePlusDokodemoSpot>();
            if (albumSortByName)
                list.Sort((a, b) => string.Compare(a.Title, b.Title, StringComparison.OrdinalIgnoreCase));
            else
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

            // Upper Photo Info Card (matches 拍照 p1.png top half)
            var infoCard = LovePlusWindowFrame.Create(layout, "Photo Info Card",
                LovePlusWindowStyle.TelephonePlus, new Vector2(0f, 100f), new Vector2(222f, 136f));
            RenderSpotDetailHeader(infoCard.transform, selected);

            // Lower 2x2 Thumbnail Grid (matches 拍照 p1.png bottom half)
            var gridFrame = LovePlusWindowFrame.Create(layout, "Album Grid Frame",
                LovePlusWindowStyle.ItemPanel, new Vector2(-4f, -58f), new Vector2(174f, 146f));

            if (album.Count == 0)
            {
                CreateLabel(gridFrame.transform, "Empty Album",
                    "照片库暂无照片。\n请先在「拍照」中拍摄\n或从系统相册导入。",
                    new Vector2(0f, 12f), new Vector2(146f, 64f), 10);
                var goCamBtn = LovePlusTexturedButton.Create(gridFrame.transform, uiFont, "Go Capture From Empty",
                    "去拍照 / 选图", new Vector2(0f, -34f), new Vector2(100f, 26f),
                    () =>
                    {
                        PlayConfirmSound();
                        albumPickerMode = false;
                        OpenCameraCapture();
                    }, fontSize: 10);
                BindPressSound(goCamBtn);
            }
            else
            {
                var startIdx = albumPageIndex * AlbumPhotosPerPage;
                for (var i = 0; i < AlbumPhotosPerPage; i++)
                {
                    var col = i % 2;
                    var row = i / 2;
                    var x = col == 0 ? -38f : 38f;
                    var y = row == 0 ? 31f : -31f;
                    var slotIdx = startIdx + i;
                    var spot = slotIdx < album.Count ? album[slotIdx] : null;
                    CreateAlbumThumbCell(gridFrame.transform, spot, new Vector2(x, y),
                        spot != null && selected != null && string.Equals(spot.SpotId, selected.SpotId, StringComparison.Ordinal),
                        () =>
                        {
                            if (spot == null) return;
                            PlayConfirmSound();
                            selectedAlbumSpotId = spot.SpotId;
                            albumActionPopupOpen = false;
                            Render();
                        });
                }
            }

            // Left/Right page chevrons
            var prevBtn = LovePlusChevronButton.Create(layout, "Album Prev Page", new Vector2(-98f, -58f), right: false, () =>
            {
                PlayConfirmSound();
                albumPageIndex = albumPageIndex <= 0 ? TotalAlbumPages - 1 : albumPageIndex - 1;
                albumActionPopupOpen = false;
                Render();
            });
            var nextBtn = LovePlusChevronButton.Create(layout, "Album Next Page", new Vector2(92f, -58f), right: true, () =>
            {
                PlayConfirmSound();
                albumPageIndex = albumPageIndex >= TotalAlbumPages - 1 ? 0 : albumPageIndex + 1;
                albumActionPopupOpen = false;
                Render();
            });
            BindPressSound(prevBtn);
            BindPressSound(nextBtn);

            // Top-right Sort toggle (matches 拍照 p1.png "50音 / 日付")
            var sortBtn = CreateTealActionButton(layout, "Album Sort Toggle", albumSortByName ? "名称" : "日期",
                new Vector2(96f, -8f), new Vector2(34f, 26f),
                () =>
                {
                    PlayConfirmSound();
                    albumSortByName = !albumSortByName;
                    albumPageIndex = 0;
                    Render();
                });
            BindPressSound(sortBtn);

            CreateLabel(layout, "Album Page Indicator", $"{albumPageIndex + 1:00} / {TotalAlbumPages:00}",
                new Vector2(-4f, -144f), new Vector2(72f, 18f), 10, FontStyle.Bold);

            // 拍照p2.png: 3-icon Edit Action Popup over grid
            if (!albumPickerMode && albumActionPopupOpen && selected != null)
            {
                var dim = FullScreenRect("Album Popup Dim", layout);
                var dimImg = dim.gameObject.AddComponent<Image>();
                dimImg.color = new Color(0f, 0f, 0f, 0.14f);
                var dimBtn = dim.gameObject.AddComponent<Button>();
                dimBtn.transition = Selectable.Transition.None;
                dimBtn.onClick.AddListener(() => { albumActionPopupOpen = false; Render(); });

                var popup = LovePlusWindowFrame.Create(layout, "Album Action Popup",
                    LovePlusWindowStyle.ItemPopupPlus, new Vector2(0f, -44f), new Vector2(158f, 126f));
                CreatePhotoThumbnailBox(popup.transform, selected, new Vector2(0f, 22f), new Vector2(82f, 52f));

                var maskBtn = CreateTealActionButton(popup.transform, "Album Edit Mask", "蒙版",
                    new Vector2(-46f, -32f), new Vector2(38f, 28f),
                    () => { PlayConfirmSound(); OpenMaskEditorForSpot(selected); });
                var infoBtn = CreateTealActionButton(popup.transform, "Album Edit Info", "信息",
                    new Vector2(0f, -32f), new Vector2(38f, 28f),
                    () =>
                    {
                        PlayConfirmSound();
                        editingAlbumSpot = selected.Clone();
                        albumActionPopupOpen = false;
                        currentPage = Page.PhotoInfoEditor;
                        Render();
                    });
                var delBtn = CreateTealActionButton(popup.transform, "Album Delete Photo", "删除",
                    new Vector2(46f, -32f), new Vector2(38f, 28f),
                    () =>
                    {
                        PlayConfirmSound();
                        // Matches 拍照 p5.png exact confirmation!
                        ShowConfirmDialog("将删除照片。\n删除的数据无法恢复。",
                            onConfirm: () =>
                            {
                                CloseModal();
                                store.DeleteSpotFromAlbum(selected.SpotId);
                                albumActionPopupOpen = false;
                                selectedAlbumSpotId = null;
                                Render();
                            },
                            onCancel: CloseModal);
                    });
                BindPressSound(maskBtn);
                BindPressSound(infoBtn);
                BindPressSound(delBtn);
            }

            CreateBottomLeftBack(() =>
            {
                PlayConfirmSound();
                if (albumActionPopupOpen)
                {
                    albumActionPopupOpen = false;
                    Render();
                    return;
                }
                if (albumPickerMode)
                {
                    albumPickerMode = false;
                    currentPage = Page.CourseTimeline;
                    Render();
                    return;
                }
                currentPage = Page.MainMenu;
                Render();
            });

            if (albumPickerMode)
            {
                CreateBottomRightAction("确定", () =>
                {
                    if (selected == null) return;
                    PlayConfirmSound();
                    AssignAlbumSpotToTimeline(selected);
                }, interactable: selected != null);
            }
            else
            {
                CreateBottomRightAction("编辑", () =>
                {
                    if (selected == null) return;
                    PlayConfirmSound();
                    albumActionPopupOpen = !albumActionPopupOpen;
                    Render();
                }, interactable: selected != null);
            }
        }

        private void RenderSpotDetailHeader(Transform parent, LovePlusDokodemoSpot spot)
        {
            CreatePhotoThumbnailBox(parent, spot, new Vector2(-68f, 30f), new Vector2(68f, 48f));
            var title = spot != null ? spot.Title : "———";
            var dateStr = spot != null ? FormatDateYmd(spot.CreatedAtUtc) : "———";
            var comment = spot != null && !string.IsNullOrWhiteSpace(spot.Comment) ? spot.Comment : "—";

            CreateInfoRow(parent, "景点名", title, new Vector2(36f, 48f), 132f);
            CreateInfoRow(parent, "拍摄日", dateStr, new Vector2(36f, 30f), 132f);
            CreateInfoRow(parent, "备注", comment, new Vector2(36f, 12f), 132f);

            var season = spot != null ? SeasonLabels[Math.Clamp((int)spot.Season, 0, SeasonLabels.Length - 1)] : "—";
            var time = spot != null ? TimeLabels[Math.Clamp((int)spot.TimeSlot, 0, TimeLabels.Length - 1)] : "—";
            var weather = spot != null ? WeatherLabels[Math.Clamp((int)spot.Weather, 0, WeatherLabels.Length - 1)] : "—";
            var env = spot != null ? EnvironmentLabels[Math.Clamp((int)spot.Environment, 0, EnvironmentLabels.Length - 1)] : "—";
            var cat = spot != null ? CategoryLabels[Math.Clamp((int)spot.SpotCategory, 0, CategoryLabels.Length - 1)] : "—";
            var sit = spot != null ? SituationLabels[Math.Clamp((int)spot.SituationId, 0, SituationLabels.Length - 1)] : "—";
            var pose = spot != null ? $"#{spot.GuideId} {GetGuideShortName(spot.GuideId)}" : "—";

            CreateStarBadgeRow(parent, "季节", season, new Vector2(-52f, -10f), activeStar: spot != null && spot.Season > 0);
            CreateStarBadgeRow(parent, "时间", time, new Vector2(52f, -10f), activeStar: spot != null && spot.TimeSlot > 0);
            CreateStarBadgeRow(parent, "天气", weather, new Vector2(-52f, -28f), activeStar: spot != null && spot.Weather > 0);
            CreateStarBadgeRow(parent, "氛围", env, new Vector2(52f, -28f), activeStar: spot != null && spot.Environment > 0);
            CreateLabel(parent, "Spot Extra", $"场所:{cat}  状况:{sit}  姿势:{pose}",
                new Vector2(0f, -48f), new Vector2(204f, 16f), 8);
        }

        private void CreateAlbumThumbCell(Transform parent, LovePlusDokodemoSpot spot, Vector2 pos, bool selected, Action onClick)
        {
            var rect = CreateRect(spot != null ? $"Album Cell {spot.SpotId}" : "Album Empty Cell", parent, pos, new Vector2(72f, 54f));
            var border = rect.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
            border.color = spot != null ? new Color32(236, 240, 244, 255) : new Color32(198, 202, 206, 255);
            border.ConfigureBorder(3f, selected ? 2.5f : 1f,
                selected ? LovePlusTexturedButton.HighlightBorderColor : new Color32(170, 176, 182, 255), 0f);
            if (spot != null)
            {
                var bytes = store.ReadSpotPhotoBytes(spot);
                if (bytes != null && bytes.Length > 0)
                {
                    var tex = CreateDynamicTextureFromBytes(bytes);
                    if (tex != null)
                    {
                        var imgObj = new GameObject("Thumb", typeof(RectTransform), typeof(RawImage));
                        imgObj.transform.SetParent(rect, false);
                        var fit = FitInsideBox(tex.width, tex.height, 66f, 48f);
                        ((RectTransform)imgObj.transform).sizeDelta = fit;
                        var raw = imgObj.GetComponent<RawImage>();
                        raw.texture = tex;
                        raw.raycastTarget = false;
                    }
                }
                var btn = rect.gameObject.AddComponent<Button>();
                btn.transition = Selectable.Transition.None;
                btn.onClick.AddListener(() => onClick?.Invoke());
                BindPressSound(btn);
            }
        }

        // =========================================================================
        // 4. Photo Info Editor (from 拍照p2.png "信息")
        // =========================================================================

        private void RenderPhotoInfoEditor()
        {
            var spot = editingAlbumSpot;
            if (spot == null)
            {
                currentPage = Page.PhotoAlbum;
                Render();
                return;
            }
            var card = LovePlusWindowFrame.Create(layout, "Photo Info Edit Frame",
                LovePlusWindowStyle.TelephonePlus, new Vector2(0f, 4f), new Vector2(222f, 316f));

            CreatePhotoThumbnailBox(card.transform, spot, new Vector2(-66f, 118f), new Vector2(64f, 46f));
            CreateLabel(card.transform, "Name Lbl", "景点名", new Vector2(-8f, 132f), new Vector2(40f, 16f), 9, anchor: TextAnchor.MiddleRight);
            CreateInputField(card.transform, "Spot Title Input", spot.Title, new Vector2(58f, 132f), new Vector2(88f, 20f),
                val => spot.Title = string.IsNullOrWhiteSpace(val) ? "景点" : val);

            CreateLabel(card.transform, "Comment Lbl", "备注", new Vector2(-8f, 106f), new Vector2(40f, 16f), 9, anchor: TextAnchor.MiddleRight);
            CreateInputField(card.transform, "Spot Comment Input", spot.Comment, new Vector2(58f, 106f), new Vector2(88f, 20f),
                val => spot.Comment = val ?? string.Empty);

            var guide = LovePlusDokodemoDatePlaySession.GetGuide(spot.GuideId);
            CreateInfoCycleRow(card.transform, "姿势", $"#{spot.GuideId} {GetGuideShortName(spot.GuideId)}", 66f,
                () => { spot.GuideId = (byte)(spot.GuideId <= 1 ? 46 : spot.GuideId - 1); spot.PoseIndex = 0; Render(); },
                () => { spot.GuideId = (byte)(spot.GuideId >= 46 ? 1 : spot.GuideId + 1); spot.PoseIndex = 0; Render(); });

            CreateInfoCycleRow(card.transform, "动作", $"动作 {spot.PoseIndex + 1}/{Math.Max(1, (int)guide.PoseCount)}", 34f,
                () => { var cnt = Math.Max(1, (int)guide.PoseCount); spot.PoseIndex = (byte)((spot.PoseIndex + cnt - 1) % cnt); Render(); },
                () => { var cnt = Math.Max(1, (int)guide.PoseCount); spot.PoseIndex = (byte)((spot.PoseIndex + 1) % cnt); Render(); });

            CreateInfoCycleRow(card.transform, "季节", SeasonLabels[Math.Clamp((int)spot.Season, 1, 4)], 2f,
                () => { spot.Season = (byte)(spot.Season <= 1 ? 4 : spot.Season - 1); Render(); },
                () => { spot.Season = (byte)((spot.Season % 4) + 1); Render(); });

            CreateInfoCycleRow(card.transform, "时间", TimeLabels[Math.Clamp((int)spot.TimeSlot, 1, 7)], -30f,
                () => { spot.TimeSlot = (byte)(spot.TimeSlot <= 1 ? 7 : spot.TimeSlot - 1); Render(); },
                () => { spot.TimeSlot = (byte)((spot.TimeSlot % 7) + 1); Render(); });

            CreateInfoCycleRow(card.transform, "天气", WeatherLabels[Math.Clamp((int)spot.Weather, 1, 6)], -62f,
                () => { spot.Weather = (byte)(spot.Weather <= 1 ? 6 : spot.Weather - 1); Render(); },
                () => { spot.Weather = (byte)((spot.Weather % 6) + 1); Render(); });

            CreateInfoCycleRow(card.transform, "氛围", EnvironmentLabels[Math.Clamp((int)spot.Environment, 1, 6)], -94f,
                () => { spot.Environment = (byte)(spot.Environment <= 1 ? 6 : spot.Environment - 1); Render(); },
                () => { spot.Environment = (byte)((spot.Environment % 6) + 1); Render(); });

            CreateInfoCycleRow(card.transform, "场所", CategoryLabels[spot.SpotCategory % CategoryLabels.Length], -126f,
                () => { spot.SpotCategory = (byte)((spot.SpotCategory + CategoryLabels.Length - 1) % CategoryLabels.Length); Render(); },
                () => { spot.SpotCategory = (byte)((spot.SpotCategory + 1) % CategoryLabels.Length); Render(); });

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
                var photoBytes = store.ReadSpotPhotoBytes(spot);
                var maskBytes = store.ReadSpotMaskBytes(spot);
                store.SaveSpotToAlbum(spot, photoBytes, maskBytes);
                selectedAlbumSpotId = spot.SpotId;
                editingAlbumSpot = null;
                currentPage = Page.PhotoAlbum;
                Render();
            }, interactable: true);
        }

        // =========================================================================
        // 5. Mask Editor (拍照 p3.png / p4.png)
        // =========================================================================

        private void OpenMaskEditorForSpot(LovePlusDokodemoSpot spot)
        {
            StopWebCam();
            editingAlbumSpot = spot.Clone();
            albumActionPopupOpen = false;
            var existingMask = store.ReadSpotMaskBytes(spot);
            activeMaskCanvas = new LovePlusDokodemoMaskCanvas(
                spot.MaskWidth > 0 ? spot.MaskWidth : LovePlusDokodemoDateStore.DefaultMaskWidth,
                spot.MaskHeight > 0 ? spot.MaskHeight : LovePlusDokodemoDateStore.DefaultMaskHeight,
                existingMask);
            currentPage = Page.MaskEditor;
            Render();
        }

        private void RenderMaskEditor()
        {
            var spot = editingAlbumSpot;
            if (spot == null)
            {
                currentPage = Page.PhotoAlbum;
                Render();
                return;
            }

            var photoBytes = store.ReadSpotPhotoBytes(spot) ?? GenerateSampleLandscapePng(0, spot.Season);
            if (maskPhotoTex == null)
                maskPhotoTex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            maskPhotoTex.LoadImage(photoBytes, false);

            // Upper preview with silhouette + occlusion preview (matches 拍照 p3.png upper screen!)
            var upperFrame = CreateDarkCard(layout, "Mask Upper Preview", new Vector2(0f, 114f), new Vector2(180f, 108f));
            var upperSize = FitInsideBox(maskPhotoTex.width, maskPhotoTex.height, 172f, 102f);
            var upperPhoto = new GameObject("Upper Photo", typeof(RectTransform), typeof(RawImage));
            upperPhoto.transform.SetParent(upperFrame, false);
            ((RectTransform)upperPhoto.transform).sizeDelta = upperSize;
            upperPhoto.GetComponent<RawImage>().texture = maskPhotoTex;

            var upperOverlay = new GameObject("Upper Mask Overlay", typeof(RectTransform), typeof(RawImage));
            upperOverlay.transform.SetParent(upperFrame, false);
            ((RectTransform)upperOverlay.transform).sizeDelta = upperSize;
            maskUpperOverlayImage = upperOverlay.GetComponent<RawImage>();
            maskUpperOverlayImage.raycastTarget = false;

            // Lower interactive paint canvas (matches 拍照 p3.png lower touch canvas!)
            var canvasHolder = CreateDarkCard(layout, "Mask Canvas Frame", new Vector2(0f, -18f), new Vector2(208f, 142f));
            var canvasSize = FitInsideBox(maskPhotoTex.width, maskPhotoTex.height, MaskCanvasMaxWidth, MaskCanvasMaxHeight);

            var photoObj = new GameObject("Mask Photo Base", typeof(RectTransform), typeof(RawImage));
            photoObj.transform.SetParent(canvasHolder, false);
            ((RectTransform)photoObj.transform).sizeDelta = canvasSize;
            maskBackdropImage = photoObj.GetComponent<RawImage>();
            maskBackdropImage.texture = maskPhotoTex;

            var overlayObj = new GameObject("Mask Paint Overlay", typeof(RectTransform), typeof(RawImage));
            overlayObj.transform.SetParent(canvasHolder, false);
            var overlayRect = (RectTransform)overlayObj.transform;
            overlayRect.sizeDelta = canvasSize;
            maskOverlayImage = overlayObj.GetComponent<RawImage>();

            var surface = overlayObj.AddComponent<MaskPointerSurface>();
            surface.Bind(this, overlayRect);

            RefreshMaskOverlayTextures(spot);
            maskOverlayImage.texture = maskOverlayTex;
            maskUpperOverlayImage.texture = maskUpperOverlayTex;

            // Compact tool selector row
            var tools = new (MaskPaintTool tool, string label)[]
            {
                (MaskPaintTool.Pen, "画笔"),
                (MaskPaintTool.Eraser, "橡皮"),
                (MaskPaintTool.Line, "直线"),
                (MaskPaintTool.Rect, "矩形"),
                (MaskPaintTool.Ellipse, "椭圆"),
                (MaskPaintTool.Bucket, "填充"),
            };
            for (var i = 0; i < tools.Length; i++)
            {
                var t = tools[i];
                var btn = LovePlusTexturedButton.Create(layout, uiFont, $"Tool {t.tool}", t.label,
                    new Vector2(-92.5f + i * 37f, -104f), new Vector2(34f, 20f),
                    () => { PlayConfirmSound(); activeTool = t.tool; Render(); }, fontSize: 9);
                btn.Selected = activeTool == t.tool;
                BindPressSound(btn);
            }

            // Bottom teal action strip matching 拍照 p3.png (保存 / 笔刷 / 撤销 / 重做 / 预览ON-OFF / 清空)
            var saveMaskBtn = CreateTealActionButton(layout, "Save Mask", "保存", new Vector2(-92.5f, -134f), new Vector2(34f, 26f),
                () =>
                {
                    PlayConfirmSound();
                    // Matches 拍照 p4.png exact confirmation!
                    ShowConfirmDialog("将保存蒙版。\n如已存在则会覆盖。\n确定吗？",
                        onConfirm: () =>
                        {
                            CloseModal();
                            if (activeMaskCanvas != null)
                            {
                                spot.MaskWidth = activeMaskCanvas.Width;
                                spot.MaskHeight = activeMaskCanvas.Height;
                                var bytes = store.ReadSpotPhotoBytes(spot);
                                store.SaveSpotToAlbum(spot, bytes, activeMaskCanvas.ToNormalizedCopy());
                                selectedAlbumSpotId = spot.SpotId;
                            }
                            editingAlbumSpot = null;
                            currentPage = Page.PhotoAlbum;
                            Render();
                        },
                        onCancel: CloseModal);
                });
            var brushBtn = CreateTealActionButton(layout, "Cycle Brush", $"{BrushRadii[activeBrushSizeIndex]}px",
                new Vector2(-55.5f, -134f), new Vector2(34f, 26f),
                () => { PlayConfirmSound(); activeBrushSizeIndex = (activeBrushSizeIndex + 1) % BrushRadii.Length; Render(); });
            var undoBtn = CreateTealActionButton(layout, "Mask Undo", "撤销", new Vector2(-18.5f, -134f), new Vector2(34f, 26f),
                () => { PlayConfirmSound(); if (activeMaskCanvas != null && activeMaskCanvas.Undo()) RefreshMaskOverlayTextures(spot); });
            var redoBtn = CreateTealActionButton(layout, "Mask Redo", "重做", new Vector2(18.5f, -134f), new Vector2(34f, 26f),
                () => { PlayConfirmSound(); if (activeMaskCanvas != null && activeMaskCanvas.Redo()) RefreshMaskOverlayTextures(spot); });
            var silToggleBtn = CreateTealActionButton(layout, "Toggle Silhouette", showSilhouetteInMask ? "剪影开" : "剪影关",
                new Vector2(55.5f, -134f), new Vector2(34f, 26f),
                () => { PlayConfirmSound(); showSilhouetteInMask = !showSilhouetteInMask; Render(); }, selected: showSilhouetteInMask);
            var clearBtn = CreateTealActionButton(layout, "Mask Clear", "清空", new Vector2(92.5f, -134f), new Vector2(34f, 26f),
                () => { PlayConfirmSound(); activeMaskCanvas?.Clear(recordUndo: true); RefreshMaskOverlayTextures(spot); });
            BindPressSound(saveMaskBtn);
            BindPressSound(brushBtn);
            BindPressSound(undoBtn);
            BindPressSound(redoBtn);
            BindPressSound(silToggleBtn);
            BindPressSound(clearBtn);

            maskStatsLabel = CreateLabel(layout, "Mask Stats", string.Empty, new Vector2(0f, -160f), new Vector2(216f, 16f), 8);
            UpdateMaskStatsLabel();

            CreateBottomLeftBack(() =>
            {
                PlayConfirmSound();
                editingAlbumSpot = null;
                currentPage = Page.PhotoAlbum;
                Render();
            });
        }

        // =========================================================================
        // 6. Edit Date Menu & Course Timeline (编辑约会 p1..p6)
        // =========================================================================

        private void OpenEditDateMenu()
        {
            StopWebCam();
            currentPage = Page.EditDateMenu;
            Render();
        }

        private void RenderEditDateMenu()
        {
            CreateLabel(layout, "Edit Date Prompt", "拍摄照片来创建属于您的\n专属约会路线吧。",
                new Vector2(0f, 102f), new Vector2(214f, 64f), 11);

            var createBtn = LovePlusOptionMenuItem.Create(layout, uiFont, "New Course", "创建新约会",
                new Vector2(0f, -12f), () => { PlayConfirmSound(); BeginCreateNewCourse(); },
                width: 214f, alignment: TextAnchor.MiddleCenter, height: 42f);
            var reeditBtn = LovePlusOptionMenuItem.Create(layout, uiFont, "Re-edit Course", "再编辑约会",
                new Vector2(0f, -62f), () =>
                {
                    PlayConfirmSound();
                    courseListEditMode = true;
                    courseListReceived = false;
                    selectedCourseIndex = 0;
                    currentPage = Page.CourseList;
                    Render();
                },
                width: 214f, alignment: TextAnchor.MiddleCenter, height: 42f);
            BindPressSound(createBtn);
            BindPressSound(reeditBtn);

            CreateBottomLeftBack(() => { PlayConfirmSound(); currentPage = Page.MainMenu; Render(); });
        }

        private void BeginCreateNewCourse()
        {
            editingExistingCourse = false;
            workingPhotos.Clear();
            workingMasks.Clear();
            timelineSlots.Clear();
            var now = DateTime.Now;
            workingCourse = new LovePlusDokodemoCourse
            {
                CourseId = Guid.NewGuid().ToString("N"),
                Title = $"デートコース{now:MMdd}",
                Catchphrase = string.Empty,
                AuthorName = ResolveDefaultAuthorName(),
                CreatedAtUtc = DateTime.UtcNow.ToString("O"),
                CanPutOnSkirt = true,
                Spots = new List<LovePlusDokodemoSpot>(),
            };
            // Start with 1 empty slot matching 编辑约会-p2.png!
            timelineSlots.Add(null);
            selectedTimelineSlotIndex = -1;
            timelineSlotPopupOpen = false;
            currentPage = Page.CourseTimeline;
            Render();
        }

        private void BeginEditExistingCourse(LovePlusDokodemoCourse course)
        {
            editingExistingCourse = true;
            workingPhotos.Clear();
            workingMasks.Clear();
            timelineSlots.Clear();
            workingCourse = course.Clone();
            foreach (var spot in workingCourse.Spots)
            {
                var photo = store.ReadSpotPhotoBytes(spot);
                if (photo != null) workingPhotos[spot.SpotId] = photo;
                var mask = store.ReadSpotMaskBytes(spot);
                if (mask != null) workingMasks[spot.SpotId] = mask;
                timelineSlots.Add(spot);
            }
            if (timelineSlots.Count == 0) timelineSlots.Add(null);
            selectedTimelineSlotIndex = -1;
            timelineSlotPopupOpen = false;
            currentPage = Page.CourseTimeline;
            Render();
        }

        private void RenderCourseTimeline()
        {
            // Upper prompt matching 编辑约会-p2.png!
            CreateLabel(layout, "Timeline Prompt",
                "按下空的照片框，就可以\n将照片配置到点位中。\n按下「添加」按钮，\n最多可以增加到 5 个。\n若更改了照片信息，\n请重新选择照片。",
                new Vector2(0f, 92f), new Vector2(214f, 118f), 10);

            // Horizontal spot chain (1..5 frames + arrow connectors + 添加 button)
            var count = timelineSlots.Count;
            var canAdd = count < LovePlusDokodemoDateStore.MaxSpotsPerCourse;
            const float slotW = 34f;
            const float slotH = 28f;
            const float arrowW = 10f;
            var addW = canAdd ? 46f : 0f;
            var totalW = count * slotW + Math.Max(0, count - 1) * arrowW + (canAdd ? (arrowW + addW) : 0f);
            var startX = -totalW * 0.5f + slotW * 0.5f;
            const float chainY = -44f;

            for (var i = 0; i < count; i++)
            {
                var idx = i;
                var x = startX + i * (slotW + arrowW);
                var slotSpot = timelineSlots[i];
                var slotRect = CreateRect($"Timeline Slot {i}", layout, new Vector2(x, chainY), new Vector2(slotW, slotH));
                var bg = slotRect.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
                bg.color = slotSpot != null ? Color.white : new Color32(168, 174, 180, 255);
                var isSelected = timelineSlotPopupOpen && selectedTimelineSlotIndex == idx;
                bg.ConfigureBorder(3f, isSelected ? 2f : 1.2f,
                    isSelected ? LovePlusTexturedButton.HighlightBorderColor : new Color32(96, 102, 108, 255), 0f);

                if (slotSpot != null && TryResolveWorkingPhotoBytes(slotSpot, out var photoBytes))
                {
                    var tex = CreateDynamicTextureFromBytes(photoBytes);
                    if (tex != null)
                    {
                        var imgObj = new GameObject("Slot Thumb", typeof(RectTransform), typeof(RawImage));
                        imgObj.transform.SetParent(slotRect, false);
                        ((RectTransform)imgObj.transform).sizeDelta = FitInsideBox(tex.width, tex.height, slotW - 4f, slotH - 4f);
                        var raw = imgObj.GetComponent<RawImage>();
                        raw.texture = tex;
                        raw.raycastTarget = false;
                    }
                }
                else
                {
                    var num = CreateLabel(slotRect, "Empty Num", $"{i + 1}", Vector2.zero, new Vector2(24f, 16f), 10, FontStyle.Bold);
                    num.color = Color.white;
                }

                var btn = slotRect.gameObject.AddComponent<Button>();
                btn.transition = Selectable.Transition.None;
                btn.onClick.AddListener(() =>
                {
                    PlayConfirmSound();
                    selectedTimelineSlotIndex = idx;
                    timelineSlotPopupOpen = true;
                    Render();
                });
                BindPressSound(btn);

                if (i < count - 1 || canAdd)
                {
                    var arrowX = x + slotW * 0.5f + arrowW * 0.5f;
                    var arrowLbl = CreateLabel(layout, $"Arrow {i}", "▶", new Vector2(arrowX, chainY), new Vector2(12f, 16f), 9);
                    arrowLbl.color = new Color32(95, 198, 214, 255);
                }
            }

            if (canAdd)
            {
                var addX = startX + count * (slotW + arrowW) - slotW * 0.5f + addW * 0.5f;
                var addBtn = LovePlusTexturedButton.Create(layout, uiFont, "Add Spot", "添加",
                    new Vector2(addX, chainY), new Vector2(addW, 26f),
                    () =>
                    {
                        PlayConfirmSound();
                        if (timelineSlots.Count < LovePlusDokodemoDateStore.MaxSpotsPerCourse)
                        {
                            timelineSlots.Add(null);
                            selectedTimelineSlotIndex = timelineSlots.Count - 1;
                            timelineSlotPopupOpen = true;
                            Render();
                        }
                    }, fontSize: 10);
                BindPressSound(addBtn);
            }

            var filledCount = timelineSlots.Count(s => s != null);
            CreateLabel(layout, "Timeline Count", $"已配置 {filledCount} / {timelineSlots.Count} 个约会点位（最多 5 个）",
                new Vector2(0f, -94f), new Vector2(214f, 18f), 9);

            // 编辑约会-p3.png / p4.png: Spot Action Popup Card
            if (timelineSlotPopupOpen && selectedTimelineSlotIndex >= 0 && selectedTimelineSlotIndex < timelineSlots.Count)
            {
                var dim = FullScreenRect("Timeline Popup Dim", layout);
                dim.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.14f);
                var dimBtn = dim.gameObject.AddComponent<Button>();
                dimBtn.transition = Selectable.Transition.None;
                dimBtn.onClick.AddListener(() => { timelineSlotPopupOpen = false; Render(); });

                var popup = LovePlusWindowFrame.Create(layout, "Timeline Slot Popup",
                    LovePlusWindowStyle.ItemPopupPlus, new Vector2(0f, -44f), new Vector2(158f, 126f));
                var curSpot = timelineSlots[selectedTimelineSlotIndex];
                CreateWorkingPhotoThumbnailBox(popup.transform, curSpot, new Vector2(0f, 22f), new Vector2(78f, 50f));

                if (timelineSlots.Count > 1)
                {
                    var moveLeft = LovePlusChevronButton.Create(popup.transform, "Slot Move Left", new Vector2(-56f, 22f), right: false, () =>
                    {
                        if (selectedTimelineSlotIndex <= 0) return;
                        PlayConfirmSound();
                        var tmp = timelineSlots[selectedTimelineSlotIndex - 1];
                        timelineSlots[selectedTimelineSlotIndex - 1] = timelineSlots[selectedTimelineSlotIndex];
                        timelineSlots[selectedTimelineSlotIndex] = tmp;
                        selectedTimelineSlotIndex--;
                        Render();
                    });
                    moveLeft.interactable = selectedTimelineSlotIndex > 0;
                    var moveRight = LovePlusChevronButton.Create(popup.transform, "Slot Move Right", new Vector2(56f, 22f), right: true, () =>
                    {
                        if (selectedTimelineSlotIndex >= timelineSlots.Count - 1) return;
                        PlayConfirmSound();
                        var tmp = timelineSlots[selectedTimelineSlotIndex + 1];
                        timelineSlots[selectedTimelineSlotIndex + 1] = timelineSlots[selectedTimelineSlotIndex];
                        timelineSlots[selectedTimelineSlotIndex] = tmp;
                        selectedTimelineSlotIndex++;
                        Render();
                    });
                    moveRight.interactable = selectedTimelineSlotIndex < timelineSlots.Count - 1;
                    BindPressSound(moveLeft);
                    BindPressSound(moveRight);
                }

                var pickPhotoBtn = CreateTealActionButton(popup.transform, "Timeline Pick Photo", "选照片",
                    new Vector2(-34f, -32f), new Vector2(54f, 28f),
                    () =>
                    {
                        PlayConfirmSound();
                        timelineSlotPopupOpen = false;
                        OpenPhotoAlbum(pickerMode: true);
                    });
                var delSlotBtn = CreateTealActionButton(popup.transform, "Timeline Remove Slot", "删除",
                    new Vector2(34f, -32f), new Vector2(54f, 28f),
                    () =>
                    {
                        PlayConfirmSound();
                        if (timelineSlots.Count > 1)
                            timelineSlots.RemoveAt(selectedTimelineSlotIndex);
                        else
                            timelineSlots[0] = null;
                        timelineSlotPopupOpen = false;
                        selectedTimelineSlotIndex = -1;
                        Render();
                    });
                BindPressSound(pickPhotoBtn);
                BindPressSound(delSlotBtn);
            }

            CreateBottomLeftBack(() =>
            {
                PlayConfirmSound();
                if (timelineSlotPopupOpen)
                {
                    timelineSlotPopupOpen = false;
                    Render();
                    return;
                }
                currentPage = Page.EditDateMenu;
                Render();
            });

            CreateBottomRightAction("保存", () =>
            {
                if (filledCount == 0) return;
                PlayConfirmSound();
                workingCourse.Spots = timelineSlots.Where(s => s != null).Select(s => s.Clone()).ToList();
                metaPreviewSpotIndex = 0;
                currentPage = Page.CourseMetaEditor;
                Render();
            }, interactable: filledCount > 0);
        }

        private void AssignAlbumSpotToTimeline(LovePlusDokodemoSpot albumSpot)
        {
            if (selectedTimelineSlotIndex < 0 || selectedTimelineSlotIndex >= timelineSlots.Count)
                selectedTimelineSlotIndex = 0;
            var cloned = albumSpot.Clone();
            cloned.SpotId = Guid.NewGuid().ToString("N");
            var photo = store.ReadSpotPhotoBytes(albumSpot);
            if (photo != null) workingPhotos[cloned.SpotId] = photo;
            var mask = store.ReadSpotMaskBytes(albumSpot);
            if (mask != null) workingMasks[cloned.SpotId] = mask;
            timelineSlots[selectedTimelineSlotIndex] = cloned;
            albumPickerMode = false;
            currentPage = Page.CourseTimeline;
            Render();
        }

        private void RenderCourseMetaEditor()
        {
            CreateLabel(layout, "Meta Prompt",
                "请确认约会路线名称、作者名、\n宣传语与交通方式。",
                new Vector2(0f, 134f), new Vector2(214f, 38f), 10);

            // Detail card matching 编辑约会-p5.png!
            var card = LovePlusWindowFrame.Create(layout, "Course Meta Card",
                LovePlusWindowStyle.TelephonePlus, new Vector2(0f, -20f), new Vector2(222f, 248f));

            CreateLabel(card.transform, "Title Lbl", "路线名", new Vector2(-78f, 96f), new Vector2(52f, 18f), 9, anchor: TextAnchor.MiddleRight);
            CreateInputField(card.transform, "Course Title Input", workingCourse.Title, new Vector2(24f, 96f), new Vector2(142f, 22f),
                val => workingCourse.Title = string.IsNullOrWhiteSpace(val) ? "デートコース" : val);

            // Cover spot thumbnail + arrows
            var spotCount = Math.Max(1, workingCourse.Spots.Count);
            metaPreviewSpotIndex = Math.Clamp(metaPreviewSpotIndex, 0, spotCount - 1);
            var previewSpot = workingCourse.Spots.Count > 0 ? workingCourse.Spots[metaPreviewSpotIndex] : null;
            CreateWorkingPhotoThumbnailBox(card.transform, previewSpot, new Vector2(0f, 44f), new Vector2(78f, 54f), highlightBorder: true);
            if (spotCount > 1)
            {
                var prevCover = LovePlusChevronButton.Create(card.transform, "Cover Prev", new Vector2(-58f, 44f), right: false, () =>
                {
                    PlayConfirmSound();
                    metaPreviewSpotIndex = (metaPreviewSpotIndex + spotCount - 1) % spotCount;
                    Render();
                });
                var nextCover = LovePlusChevronButton.Create(card.transform, "Cover Next", new Vector2(58f, 44f), right: true, () =>
                {
                    PlayConfirmSound();
                    metaPreviewSpotIndex = (metaPreviewSpotIndex + 1) % spotCount;
                    Render();
                });
                BindPressSound(prevCover);
                BindPressSound(nextCover);
            }

            CreateLabel(card.transform, "Author Lbl", "H N", new Vector2(-78f, -6f), new Vector2(52f, 18f), 9, anchor: TextAnchor.MiddleRight);
            CreateInputField(card.transform, "Author Input", workingCourse.AuthorName, new Vector2(24f, -6f), new Vector2(142f, 20f),
                val => workingCourse.AuthorName = val ?? string.Empty);

            CreateLabel(card.transform, "Catch Lbl", "宣传语", new Vector2(-78f, -34f), new Vector2(52f, 18f), 9, anchor: TextAnchor.MiddleRight);
            CreateInputField(card.transform, "Course Catchphrase Input", workingCourse.Catchphrase, new Vector2(24f, -34f), new Vector2(142f, 22f),
                val => workingCourse.Catchphrase = val ?? string.Empty);

            // Transport selector matching 编辑约会-p5.png ("交通 < 仅电车 >")
            var trLabel = TransportLabels[Math.Clamp((int)workingCourse.Transportation, 0, TransportLabels.Length - 1)];
            CreateInfoCycleRow(card.transform, "交通", trLabel, -66f,
                () => { workingCourse.Transportation = (byte)((workingCourse.Transportation + TransportLabels.Length - 1) % TransportLabels.Length); Render(); },
                () => { workingCourse.Transportation = (byte)((workingCourse.Transportation + 1) % TransportLabels.Length); Render(); });

            // Skirt / Skip Start / Skip End options
            var skirtBtn = LovePlusTexturedButton.Create(card.transform, uiFont, "Toggle Skirt",
                workingCourse.CanPutOnSkirt ? "裙装:OK" : "仅裤装",
                new Vector2(-68f, -98f), new Vector2(64f, 22f),
                () => { PlayConfirmSound(); workingCourse.CanPutOnSkirt = !workingCourse.CanPutOnSkirt; Render(); }, fontSize: 9);
            var startBtn = LovePlusTexturedButton.Create(card.transform, uiFont, "Toggle Skip Start",
                workingCourse.SkipStartScene ? "开场:略" : "开场:全",
                new Vector2(0f, -98f), new Vector2(64f, 22f),
                () => { PlayConfirmSound(); workingCourse.SkipStartScene = !workingCourse.SkipStartScene; Render(); }, fontSize: 9);
            var endBtn = LovePlusTexturedButton.Create(card.transform, uiFont, "Toggle Skip End",
                workingCourse.SkipEndScene ? "道别:略" : "含接吻",
                new Vector2(68f, -98f), new Vector2(64f, 22f),
                () => { PlayConfirmSound(); workingCourse.SkipEndScene = !workingCourse.SkipEndScene; Render(); }, fontSize: 9);
            BindPressSound(skirtBtn);
            BindPressSound(startBtn);
            BindPressSound(endBtn);

            CreateBottomLeftBack(() => { PlayConfirmSound(); currentPage = Page.CourseTimeline; Render(); });
            CreateBottomRightAction("确定", () =>
            {
                PlayConfirmSound();
                CommitWorkingCourse();
            }, interactable: true);
        }

        private void CommitWorkingCourse()
        {
            try
            {
                workingCourse.CreatedAtUtc = DateTime.UtcNow.ToString("O");
                foreach (var spot in workingCourse.Spots)
                {
                    if (!workingPhotos.ContainsKey(spot.SpotId))
                    {
                        var stored = store.ReadSpotPhotoBytes(spot);
                        workingPhotos[spot.SpotId] = stored ?? GenerateSampleLandscapePng(0, spot.Season);
                    }
                    if (!workingMasks.ContainsKey(spot.SpotId))
                        workingMasks[spot.SpotId] = store.ReadSpotMaskBytes(spot);
                }
                store.SaveCourse(workingCourse, workingPhotos, workingMasks);
                // Matches 编辑约会-p6.png exact Information dialog!
                ShowInfoDialog("约会信息已保存。", () =>
                {
                    CloseModal();
                    currentPage = Page.EditDateMenu;
                    Render();
                });
            }
            catch (Exception ex)
            {
                ShowInfoDialog("保存约会失败：" + ex.Message, CloseModal);
            }
        }

        // =========================================================================
        // 7. Play Date Category, Course List & Slot Select (游玩约会 p1..p4)
        // =========================================================================

        private void OpenPlayDateCategory()
        {
            StopWebCam();
            currentPage = Page.PlayDateCategory;
            Render();
        }

        private void RenderPlayDateCategory()
        {
            // Matches 游玩约会-p1.png exact upper prompt & 2 options!
            CreateLabel(layout, "Play Date Prompt",
                "通过「编辑约会」制作的\n数据保存在「制作约会」中，\n通过交换或导入获得的\n数据则保存在「收到的约会」中。",
                new Vector2(0f, 100f), new Vector2(214f, 84f), 10);

            var selfCount = store.GetSelfCourses().Count;
            var recvCount = store.GetReceivedCourses().Count;

            var selfBtn = LovePlusOptionMenuItem.Create(layout, uiFont, "Play Self Courses",
                $"制作约会 ({selfCount})",
                new Vector2(0f, -12f),
                () =>
                {
                    PlayConfirmSound();
                    courseListEditMode = false;
                    courseListReceived = false;
                    selectedCourseIndex = 0;
                    currentPage = Page.CourseList;
                    Render();
                }, width: 214f, alignment: TextAnchor.MiddleCenter, height: 42f);

            var recvBtn = LovePlusOptionMenuItem.Create(layout, uiFont, "Play Received Courses",
                $"收到的约会 ({recvCount})",
                new Vector2(0f, -62f),
                () =>
                {
                    PlayConfirmSound();
                    courseListEditMode = false;
                    courseListReceived = true;
                    selectedCourseIndex = 0;
                    currentPage = Page.CourseList;
                    Render();
                }, width: 214f, alignment: TextAnchor.MiddleCenter, height: 42f);

            BindPressSound(selfBtn);
            BindPressSound(recvBtn);

            CreateBottomLeftBack(() => { PlayConfirmSound(); currentPage = Page.MainMenu; Render(); });
        }

        private void RenderCourseList()
        {
            var courses = courseListReceived ? store.GetReceivedCourses() : store.GetSelfCourses();
            var slotCount = Math.Max(6, courses.Count);
            selectedCourseIndex = Math.Clamp(selectedCourseIndex, 0, slotCount - 1);
            var selectedCourse = selectedCourseIndex < courses.Count ? courses[selectedCourseIndex] : null;

            // Upper Course Detail Card (matches 游玩约会-p2.png top half!)
            var detailCard = LovePlusWindowFrame.Create(layout, "Course Detail Card",
                LovePlusWindowStyle.TelephonePlus, new Vector2(0f, 102f), new Vector2(222f, 134f));

            CreateInfoRow(detailCard.transform, "路线名", selectedCourse != null ? selectedCourse.Title : "———", new Vector2(0f, 48f), 204f);
            CreateInfoRow(detailCard.transform, "作成日", selectedCourse != null ? FormatDateYmd(selectedCourse.CreatedAtUtc) : "———", new Vector2(0f, 30f), 204f);

            var coverSpot = selectedCourse != null && selectedCourse.Spots.Count > 0 ? selectedCourse.Spots[0] : null;
            CreatePhotoThumbnailBox(detailCard.transform, coverSpot, new Vector2(-64f, -16f), new Vector2(68f, 48f));

            var author = selectedCourse != null && !string.IsNullOrWhiteSpace(selectedCourse.AuthorName) ? selectedCourse.AuthorName : "—";
            var trName = selectedCourse != null
                ? TransportLabels[Math.Clamp((int)selectedCourse.Transportation, 0, TransportLabels.Length - 1)]
                : "—";
            var spotSummary = selectedCourse != null ? $"{selectedCourse.Spots.Count} 景点 · {trName}" : "—";
            var catchphrase = selectedCourse != null && !string.IsNullOrWhiteSpace(selectedCourse.Catchphrase)
                ? selectedCourse.Catchphrase : "—";

            CreateInfoRow(detailCard.transform, "H N", author, new Vector2(36f, -2f), 128f);
            CreateInfoRow(detailCard.transform, "规格", spotSummary, new Vector2(36f, -20f), 128f);
            CreateInfoRow(detailCard.transform, "宣传语", catchphrase, new Vector2(36f, -38f), 128f);

            // Left "删除" button matching 游玩约会-p2.png!
            var deleteBtn = LovePlusTexturedButton.Create(layout, uiFont, "Delete Course", "删除",
                new Vector2(-92f, 8f), new Vector2(40f, 32f),
                () =>
                {
                    if (selectedCourse == null) return;
                    PlayConfirmSound();
                    // Matches 游玩约会-p3.png exact confirmation!
                    ShowConfirmDialog("将删除约会数据。\n删除的数据无法恢复。",
                        onConfirm: () =>
                        {
                            CloseModal();
                            store.DeleteCourse(selectedCourse.CourseId);
                            selectedCourseIndex = Math.Max(0, selectedCourseIndex - 1);
                            Render();
                        },
                        onCancel: CloseModal);
                }, fontSize: 10);
            deleteBtn.interactable = selectedCourse != null;
            BindPressSound(deleteBtn);

            // Lower Scrollable Course List (matches 游玩约会-p2.png!)
            var listFrame = LovePlusWindowFrame.Create(layout, "Course List Frame",
                LovePlusWindowStyle.TelephoneGray, new Vector2(22f, -66f), new Vector2(180f, 168f));
            const float rowH = 30f;
            const float rowStep = 33f;
            var contentHeight = slotCount * rowStep + 6f;
            var scroll = listFrame.CreateVerticalScroll(contentHeight);

            for (var i = 0; i < slotCount; i++)
            {
                var idx = i;
                var course = i < courses.Count ? courses[i] : null;
                var label = course != null ? $"{i + 1}: {course.Title}" : $"{i + 1}: ———";
                var item = LovePlusOptionMenuItem.Create(scroll.content, uiFont, $"Course Slot {i + 1}", label,
                    Vector2.zero,
                    () =>
                    {
                        PlayConfirmSound();
                        selectedCourseIndex = idx;
                        Render();
                    }, width: 142f, alignment: TextAnchor.MiddleLeft, height: rowH);
                var rt = (RectTransform)item.transform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
                rt.anchoredPosition = new Vector2(0f, -(4f + rowH * 0.5f + i * rowStep));
                item.Label.fontSize = 11;
                item.Selected = idx == selectedCourseIndex;
                BindPressSound(item);
            }

            CreateBottomLeftBack(() =>
            {
                PlayConfirmSound();
                currentPage = courseListEditMode ? Page.EditDateMenu : Page.PlayDateCategory;
                Render();
            });

            CreateBottomRightAction("确定", () =>
            {
                if (selectedCourse == null) return;
                PlayConfirmSound();
                if (courseListEditMode)
                {
                    BeginEditExistingCourse(selectedCourse);
                }
                else
                {
                    pendingPlayCourse = selectedCourse.Clone();
                    currentPage = Page.SlotSelect;
                    Render();
                }
            }, interactable: selectedCourse != null);
        }

        private void RenderSlotSelect()
        {
            // Matches 游玩约会-p4.png!
            CreateLabel(layout, "Slot Select Prompt",
                $"请选择要使用的文件。\n路线：「{pendingPlayCourse?.Title}」\n（独立沙盒游玩，不改写原存档）",
                new Vector2(0f, 126f), new Vector2(214f, 56f), 10);

            var summaries = saveStore != null
                ? saveStore.LoadFileSelectSummaries()
                : Array.Empty<LovePlusFileSelectSlotSummary>();
            var slotCount = Math.Max(LovePlusJsonSaveStore.StorySlotCount, summaries.Length);

            var listFrame = LovePlusWindowFrame.Create(layout, "Save Slot List Frame",
                LovePlusWindowStyle.TelephoneGlass, new Vector2(0f, -28f), new Vector2(222f, 226f));
            const float rowH = 38f;
            const float rowStep = 42f;
            var scroll = listFrame.CreateVerticalScroll(slotCount * rowStep + 8f);

            var anyLover = false;
            for (var i = 0; i < slotCount; i++)
            {
                var slotId = $"save{i + 1:00}";
                var summary = i < summaries.Length ? summaries[i] : null;
                var isLover = summary != null && summary.has_data && summary.lover_girl_id >= 0 && summary.lover_girl_id < 3;
                anyLover |= isLover;

                var card = CreateRect($"Select Lover Slot {i + 1}", scroll.content, Vector2.zero, new Vector2(184f, rowH));
                card.anchorMin = card.anchorMax = new Vector2(0.5f, 1f);
                card.anchoredPosition = new Vector2(0f, -(5f + rowH * 0.5f + i * rowStep));

                var face = card.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
                face.color = isLover ? Color.white : new Color32(204, 208, 212, 255);
                face.ConfigureBorder(6f, 1.5f, isLover ? new Color32(150, 160, 168, 255) : new Color32(176, 180, 184, 255), 0f);

                // Portrait / NO DATA icon on left (matches 游玩约会-p4.png!)
                var iconRect = CreateRect("Slot Icon", card, new Vector2(-66f, 0f), new Vector2(30f, 30f));
                Sprite portraitSprite = null;
                if (isLover)
                    portraitSprite = LovePlusFileSelectArt.Load($"D_Select_Chr{summary.lover_girl_id * 2:00}");
                if (portraitSprite != null)
                {
                    var pImg = iconRect.gameObject.AddComponent<LovePlusHighDefinitionUiImage>();
                    pImg.sprite = portraitSprite;
                    pImg.preserveAspect = true;
                    pImg.raycastTarget = false;
                }
                else
                {
                    var badgeBg = iconRect.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
                    badgeBg.color = isLover
                        ? (summary.lover_girl_id == 0 ? new Color32(150, 210, 248, 255)
                            : summary.lover_girl_id == 1 ? new Color32(142, 220, 192, 255)
                            : new Color32(246, 174, 194, 255))
                        : new Color32(156, 206, 210, 255);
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
                    : summary != null && summary.has_data
                        ? $"存档 {i + 1}（朋友模式）"
                        : string.Empty;
                var subText = isLover ? $"{GirlNames[summary.lover_girl_id]} · 存档 {i + 1}" : string.Empty;

                var titleLbl = CreateLabel(card, "Slot Title", mainText,
                    new Vector2(18f, string.IsNullOrEmpty(subText) ? 0f : 6f), new Vector2(126f, 18f), 11, FontStyle.Bold);
                if (!isLover) titleLbl.color = new Color32(118, 122, 126, 255);
                if (!string.IsNullOrEmpty(subText))
                {
                    var subLbl = CreateLabel(card, "Slot Sub", subText, new Vector2(18f, -10f), new Vector2(126f, 14f), 8);
                    subLbl.color = new Color32(96, 102, 110, 255);
                }

                var btn = card.gameObject.AddComponent<Button>();
                btn.transition = Selectable.Transition.None;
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
                    new Vector2(0f, -154f), new Vector2(214f, 18f), 9);
            }

            CreateBottomLeftBack(() => { PlayConfirmSound(); currentPage = Page.CourseList; Render(); });
        }

        // =========================================================================
        // 8. Share Menu (通信菜单: .lpdate / 3DS ExtData local exchange)
        // =========================================================================

        private void OpenShareMenu()
        {
            StopWebCam();
            currentPage = Page.ShareMenu;
            Render();
        }

        private void RenderShareMenu()
        {
            CreateLabel(layout, "Share Prompt",
                "在此可导入他人分享的 .lpdate 路线或\n3DS 约会数据，也可导出自制约会路线。",
                new Vector2(0f, 100f), new Vector2(214f, 64f), 10);

            var importBtn = LovePlusOptionMenuItem.Create(layout, uiFont, "Share Import", "导入约会路线",
                new Vector2(0f, 12f), () => { PlayConfirmSound(); ImportFromShareFolder(); },
                width: 214f, alignment: TextAnchor.MiddleCenter, height: 42f);
            var exportBtn = LovePlusOptionMenuItem.Create(layout, uiFont, "Share Export", "导出全部自制路线",
                new Vector2(0f, -38f), () => { PlayConfirmSound(); ExportAllSelfCourses(); },
                width: 214f, alignment: TextAnchor.MiddleCenter, height: 42f);
            BindPressSound(importBtn);
            BindPressSound(exportBtn);

            CreateBottomLeftBack(() => { PlayConfirmSound(); currentPage = Page.MainMenu; Render(); });
        }

        private void ExportAllSelfCourses()
        {
            var self = store.GetSelfCourses();
            if (self.Count == 0)
            {
                ShowInfoDialog("当前没有可导出的自制约会路线。", CloseModal);
                return;
            }
            try
            {
                var shareDir = Path.Combine(store.RootDirectory, "shared");
                Directory.CreateDirectory(shareDir);
                foreach (var course in self)
                {
                    var safeName = string.Concat((course.Title ?? "course").Where(ch => !Path.GetInvalidFileNameChars().Contains(ch)));
                    if (string.IsNullOrWhiteSpace(safeName)) safeName = "course";
                    var outPath = Path.Combine(shareDir, $"{safeName}_{course.CourseId.Substring(0, 6)}.lpdate");
                    File.WriteAllBytes(outPath, store.ExportCoursePackageBytes(course.CourseId));
                }
                ShowInfoDialog($"已导出 {self.Count} 条自制路线到\ndokodemo-date/shared/ 目录。", CloseModal);
            }
            catch (Exception ex)
            {
                ShowInfoDialog("导出失败：" + ex.Message, CloseModal);
            }
        }

        private void ImportFromShareFolder()
        {
#if UNITY_EDITOR
            var chosen = UnityEditor.EditorUtility.OpenFilePanel("导入 .lpdate 路线或 3DS LP_NET_DATEEDIT 文件", "", "lpdate,00,bin");
            if (!string.IsNullOrWhiteSpace(chosen) && File.Exists(chosen))
            {
                ImportSinglePath(chosen);
                return;
            }
#endif
            var shareDir = Path.Combine(store.RootDirectory, "shared");
            Directory.CreateDirectory(shareDir);
            var lpdateFiles = Directory.GetFiles(shareDir, "*.lpdate");
            if (lpdateFiles.Length > 0)
            {
                var count = 0;
                foreach (var file in lpdateFiles)
                {
                    store.ImportCoursePackageBytes(File.ReadAllBytes(file), markAsReceived: true);
                    count++;
                }
                ShowInfoDialog($"已从 dokodemo-date/shared/ 导入\n{count} 条分享约会路线至「收到的约会」。", CloseModal);
                return;
            }
            if (store.TryImport3dsExtData(shareDir, out _, out _, out var extMsg))
            {
                ShowInfoDialog(extMsg, CloseModal);
                return;
            }
            ShowInfoDialog("可将 .lpdate 路线包或 3DS 约会数据\n放入 dokodemo-date/shared/ 后点击导入。", CloseModal);
        }

        private void ImportSinglePath(string path)
        {
            try
            {
                if (path.EndsWith(".lpdate", StringComparison.OrdinalIgnoreCase))
                {
                    var imported = store.ImportCoursePackageBytes(File.ReadAllBytes(path), markAsReceived: true);
                    ShowInfoDialog($"已导入路线「{imported.Title}」\n至「收到的约会」。", CloseModal);
                }
                else if (store.TryImport3dsExtData(path, out _, out _, out var msg))
                {
                    ShowInfoDialog(msg, CloseModal);
                }
                else
                {
                    ShowInfoDialog(msg, CloseModal);
                }
            }
            catch (Exception ex)
            {
                ShowInfoDialog("导入失败：" + ex.Message, CloseModal);
            }
        }

        // =========================================================================
        // 9. Android System Photo Picker + EXIF / Rotation Pure C# Helpers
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

        public static int NormalizeRotationAngle(int rawAngle)
        {
            var snapped = ((Mathf.RoundToInt(rawAngle / 90f) * 90) % 360 + 360) % 360;
            return snapped;
        }

        /// <summary>
        /// Transforms Unity bottom-up Color32 pixels: optional vertical/horizontal mirror first,
        /// then clockwise rotation by 0/90/180/270 degrees (matching RawImage uvRect + localEulerAngles.z = -angle).
        /// </summary>
        public static Color32[] TransformPixels32(
            Color32[] src,
            int srcW,
            int srcH,
            int rotationAngleCw,
            bool verticallyMirrored,
            bool horizontallyMirrored,
            out int dstW,
            out int dstH)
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
                    int sx, syPrime;
                    switch (angle)
                    {
                        case 90:
                            sx = srcW - 1 - dy;
                            syPrime = dx;
                            break;
                        case 180:
                            sx = srcW - 1 - dx;
                            syPrime = srcH - 1 - dy;
                            break;
                        case 270:
                            sx = dy;
                            syPrime = srcH - 1 - dx;
                            break;
                        default:
                            sx = dx;
                            syPrime = dy;
                            break;
                    }
                    if (horizontallyMirrored) sx = srcW - 1 - sx;
                    var sy = verticallyMirrored ? (srcH - 1 - syPrime) : syPrime;
                    dst[dstRow + dx] = src[sy * srcW + sx];
                }
            }
            return dst;
        }

        /// <summary>
        /// Parses JPEG APP1 EXIF Orientation tag (0x0112). Returns 1..8 (1 = normal / absent / non-JPEG).
        /// </summary>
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
                    if (data[tiffStart] == (byte)'I' && data[tiffStart + 1] == (byte)'I')
                        littleEndian = true;
                    else if (data[tiffStart] == (byte)'M' && data[tiffStart + 1] == (byte)'M')
                        littleEndian = false;
                    else
                        return 1;

                    if (ReadUInt16(data, tiffStart + 2, littleEndian) != 42)
                        return 1;
                    var ifdOffset = ReadUInt32(data, tiffStart + 4, littleEndian);
                    var ifdPos = tiffStart + (int)ifdOffset;
                    if (ifdOffset > int.MaxValue || ifdPos < tiffStart || ifdPos + 2 > tiffEnd)
                        return 1;
                    var count = ReadUInt16(data, ifdPos, littleEndian);
                    var entryPos = ifdPos + 2;
                    for (var i = 0; i < count && entryPos + 12 <= tiffEnd; i++, entryPos += 12)
                    {
                        var tag = ReadUInt16(data, entryPos, littleEndian);
                        if (tag == 0x0112)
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
            littleEndian
                ? (data[offset] | (data[offset + 1] << 8))
                : ((data[offset] << 8) | data[offset + 1]);

        private static uint ReadUInt32(byte[] data, int offset, bool littleEndian) =>
            littleEndian
                ? (uint)(data[offset] | (data[offset + 1] << 8) | (data[offset + 2] << 16) | (data[offset + 3] << 24))
                : (uint)((data[offset] << 24) | (data[offset + 1] << 16) | (data[offset + 2] << 8) | data[offset + 3]);

        private static byte[] NormalizeImportedPhotoBytes(byte[] rawBytes, int maxEdge)
        {
            if (rawBytes == null || rawBytes.Length == 0) return null;
            var orientation = ReadJpegExifOrientation(rawBytes);
            var tex = new Texture2D(2, 2, TextureFormat.RGB24, false);
            try
            {
                if (!tex.LoadImage(rawBytes, false) || tex.width <= 0 || tex.height <= 0)
                    return null;
                var needsTransform = orientation != 1;
                var needsResize = Math.Max(tex.width, tex.height) > maxEdge;
                if (!needsTransform && !needsResize)
                    return rawBytes;

                var pixels = tex.GetPixels32();
                var curW = tex.width;
                var curH = tex.height;
                if (needsTransform)
                {
                    int rotCw = 0;
                    bool flipV = false;
                    bool flipH = false;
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

                if (Math.Max(curW, curH) > maxEdge)
                {
                    var scale = maxEdge / (float)Math.Max(curW, curH);
                    var targetW = Math.Max(1, Mathf.RoundToInt(curW * scale));
                    var targetH = Math.Max(1, Mathf.RoundToInt(curH * scale));
                    var resized = new Color32[targetW * targetH];
                    for (var y = 0; y < targetH; y++)
                    {
                        var sy = Math.Clamp((int)((y + 0.5f) * curH / targetH), 0, curH - 1);
                        var dstRow = y * targetW;
                        var srcRow = sy * curW;
                        for (var x = 0; x < targetW; x++)
                        {
                            var sx = Math.Clamp((int)((x + 0.5f) * curW / targetW), 0, curW - 1);
                            resized[dstRow + x] = pixels[srcRow + sx];
                        }
                    }
                    pixels = resized;
                    curW = targetW;
                    curH = targetH;
                }

                var outTex = new Texture2D(curW, curH, TextureFormat.RGB24, false);
                try
                {
                    outTex.SetPixels32(pixels);
                    outTex.Apply(false, false);
                    return outTex.EncodeToJPG(88);
                }
                finally
                {
                    SafeDestroy(outTex);
                }
            }
            finally
            {
                SafeDestroy(tex);
            }
        }

        // =========================================================================
        // 10. Mask Pointer & Silhouette Rendering Helpers
        // =========================================================================

        internal void HandleMaskPointerDown(Vector2 normalizedUv)
        {
            if (activeMaskCanvas == null || editingAlbumSpot == null) return;
            var px = ToMaskPixel(normalizedUv);
            var radius = BrushRadii[activeBrushSizeIndex];
            if (activeTool == MaskPaintTool.Bucket)
            {
                activeMaskCanvas.FloodFill(px.x, px.y, erase: false, recordUndo: true);
                RefreshMaskOverlayTextures(editingAlbumSpot);
                return;
            }
            activeMaskCanvas.PushUndoSnapshot();
            dragStartPixel = px;
            lastDragPixel = px;
            if (activeTool == MaskPaintTool.Pen || activeTool == MaskPaintTool.Eraser)
            {
                activeMaskCanvas.PaintDisc(px.x, px.y, radius, erase: activeTool == MaskPaintTool.Eraser);
                RefreshMaskOverlayTextures(editingAlbumSpot);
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
                RefreshMaskOverlayTextures(editingAlbumSpot);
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
                    RefreshMaskOverlayTextures(editingAlbumSpot);
                    break;
                case MaskPaintTool.Rect:
                    activeMaskCanvas.FillRect(start.x, start.y, end.x, end.y, erase: false, recordUndo: false);
                    RefreshMaskOverlayTextures(editingAlbumSpot);
                    break;
                case MaskPaintTool.Ellipse:
                    activeMaskCanvas.FillEllipse(start.x, start.y, end.x, end.y, erase: false, recordUndo: false);
                    RefreshMaskOverlayTextures(editingAlbumSpot);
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

        private void RefreshMaskOverlayTextures(LovePlusDokodemoSpot spot)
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
            if (maskUpperOverlayTex == null || maskUpperOverlayTex.width != w || maskUpperOverlayTex.height != h)
            {
                if (maskUpperOverlayTex != null) SafeDestroy(maskUpperOverlayTex);
                maskUpperOverlayTex = new Texture2D(w, h, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp,
                };
            }

            var paintColors = new Color32[w * h];
            var upperColors = new Color32[w * h];
            for (var y = 0; y < h; y++)
            {
                var maskRow = (h - 1 - y) * w;
                var texRow = y * w;
                var ny = y / (float)h;
                for (var x = 0; x < w; x++)
                {
                    var fg = activeMaskCanvas.Pixels[maskRow + x] != 0;
                    var inSil = showSilhouetteInMask && IsInsideHeroineSilhouette(spot.GuideId, spot.PoseIndex, x / (float)w, ny);
                    // Lower paint surface: red brush stroke (matches 拍照 p3.png!)
                    paintColors[texRow + x] = fg
                        ? new Color32(215, 50, 62, 168)
                        : (inSil ? new Color32(210, 45, 195, 72) : new Color32(0, 0, 0, 0));
                    // Upper preview: magenta heroine silhouette occluded by foreground mask!
                    upperColors[texRow + x] = fg
                        ? new Color32(0, 0, 0, 0)
                        : (inSil ? new Color32(212, 30, 196, 200) : new Color32(0, 0, 0, 0));
                }
            }
            maskOverlayTex.SetPixels32(paintColors);
            maskOverlayTex.Apply(false, false);
            maskUpperOverlayTex.SetPixels32(upperColors);
            maskUpperOverlayTex.Apply(false, false);
            UpdateMaskStatsLabel();
        }

        private void UpdateMaskStatsLabel()
        {
            if (maskStatsLabel == null) return;
            var fgPct = activeMaskCanvas != null
                ? (100f * activeMaskCanvas.CountForegroundPixels() / Math.Max(1, activeMaskCanvas.Pixels.Length))
                : 0f;
            maskStatsLabel.text = $"红色涂抹区（{fgPct:F1}%）将作为前景遮挡在3D女友前方";
        }

        private static Texture2D BuildSilhouetteOverlayTexture(byte guideId, byte poseIndex, int width, int height)
        {
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };
            var pixels = new Color32[width * height];
            for (var y = 0; y < height; y++)
            {
                var ny = y / (float)height;
                for (var x = 0; x < width; x++)
                {
                    var nx = x / (float)width;
                    var inside = IsInsideHeroineSilhouette(guideId, poseIndex, nx, ny);
                    if (!inside) continue;
                    var edge = !IsInsideHeroineSilhouette(guideId, poseIndex, nx - 1.5f / width, ny) ||
                               !IsInsideHeroineSilhouette(guideId, poseIndex, nx + 1.5f / width, ny) ||
                               !IsInsideHeroineSilhouette(guideId, poseIndex, nx, ny - 1.5f / height) ||
                               !IsInsideHeroineSilhouette(guideId, poseIndex, nx, ny + 1.5f / height);
                    pixels[y * width + x] = edge
                        ? new Color32(248, 120, 236, 215)
                        : new Color32(204, 20, 192, 165);
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            return tex;
        }

        private static bool IsInsideHeroineSilhouette(byte guideId, byte poseIndex, float nx, float ny)
        {
            var guide = LovePlusDokodemoDatePlaySession.GetGuide(guideId);
            var standing = guide.IsStanding(poseIndex);
            var centerX = 0.5f + ((guideId % 3 == 1) ? 0f : (guideId % 3 == 2 ? -0.10f : 0.10f));
            var headY = standing ? 0.72f : 0.60f;
            var headR = guideId <= 3 ? 0.125f : 0.09f;
            var dx = (nx - centerX) * 1.25f;
            var dy = ny - headY;
            if (dx * dx + dy * dy <= headR * headR)
                return true;
            var bodyTop = headY - headR * 0.85f;
            var bodyBottom = standing ? 0.02f : 0.10f;
            if (ny >= bodyBottom && ny <= bodyTop)
            {
                var t = (bodyTop - ny) / Math.Max(0.05f, bodyTop - bodyBottom);
                var halfW = Mathf.Lerp(headR * 1.25f, standing ? headR * 1.75f : headR * 1.95f, t);
                if (Mathf.Abs(nx - centerX) <= halfW)
                    return true;
            }
            if (guide.IsDining && ny >= 0.02f && ny <= 0.24f && Mathf.Abs(nx - 0.5f) <= 0.42f)
                return true;
            if (guide.IsUmbrella && ny >= headY + headR * 0.5f && ny <= 0.95f)
            {
                var udy = ny - (headY + headR * 0.5f);
                if (Mathf.Abs(nx - centerX) <= 0.30f - udy * 0.65f)
                    return true;
            }
            return false;
        }

        public static byte[] GenerateSampleLandscapePng(int index, byte season)
        {
            const int w = 256;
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
                    var benchX = (index % 2 == 0) ? (x >= 16 && x <= 92) : (x >= 164 && x <= 240);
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
        // 11. Shared Common-UI Modal Dialogs & Layout Helpers
        // =========================================================================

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
            var btn = LovePlusTexturedButton.CreateArced(safeArea, uiFont, "返回", "返回",
                Vector2.zero, arcOnRight: true, onClick: onClick);
            AnchorCorner((RectTransform)btn.transform, Vector2.zero);
            BindPressSound(btn);
            return btn;
        }

        private LovePlusTexturedButton CreateBottomRightAction(string label, Action onClick, bool interactable)
        {
            var btn = LovePlusTexturedButton.CreateArced(safeArea, uiFont, label, label,
                Vector2.zero, arcOnRight: false, onClick: onClick);
            AnchorCorner((RectTransform)btn.transform, new Vector2(1f, 0f));
            btn.interactable = interactable;
            BindPressSound(btn);
            return btn;
        }

        private LovePlusTexturedButton CreateTealActionButton(
            Transform parent, string name, string label, Vector2 pos, Vector2 size, Action onClick, bool selected = false)
        {
            var btn = LovePlusTexturedButton.Create(parent, uiFont, name, label, pos, size, onClick,
                padding: new RectOffset(2, 2, 1, 1), fontSize: 9, showPattern: false);
            var face = btn.transform.Find("Face")?.GetComponent<Image>();
            if (face != null) face.color = new Color32(150, 212, 218, 255);
            btn.Label.color = Color.white;
            btn.Label.fontStyle = FontStyle.Bold;
            btn.Selected = selected;
            return btn;
        }

        private Button CreatePillDisplay(Transform parent, string name, string text, Vector2 pos, Vector2 size, Action onClick)
        {
            var rect = CreateRect(name, parent, pos, size);
            var graphic = rect.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
            graphic.color = Color.white;
            graphic.ConfigureBorder(size.y * 0.48f, 1.2f, new Color32(152, 158, 162, 255), 0f);
            CreateLabel(rect, "Label", text, Vector2.zero, new Vector2(size.x - 14f, size.y - 2f), 10);
            var btn = rect.gameObject.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
            btn.onClick.AddListener(() => onClick?.Invoke());
            return btn;
        }

        private void AddCameraGlyph(Transform parent, Vector2 offset)
        {
            var body = CreateRect("Camera Glyph Body", parent, offset, new Vector2(36f, 24f));
            var bodyBg = body.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
            bodyBg.color = new Color32(50, 52, 54, 255);
            bodyBg.Configure(4f);
            bodyBg.raycastTarget = false;

            var top = CreateRect("Camera Glyph Top", body, new Vector2(0f, 13f), new Vector2(14f, 6f));
            var topBg = top.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
            topBg.color = new Color32(50, 52, 54, 255);
            topBg.Configure(2f);
            topBg.raycastTarget = false;

            var lens = CreateRect("Camera Glyph Lens", body, Vector2.zero, new Vector2(22f, 16f));
            var lensBg = lens.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
            lensBg.color = Color.white;
            lensBg.Configure(3f);
            lensBg.raycastTarget = false;
        }

        private void CreateInfoRow(Transform parent, string key, string value, Vector2 pos, float totalWidth)
        {
            var keyW = 42f;
            var valW = Math.Max(48f, totalWidth - keyW - 6f);
            CreateLabel(parent, $"Key {key}", key, new Vector2(pos.x - totalWidth * 0.5f + keyW * 0.5f, pos.y),
                new Vector2(keyW, 15f), 8, FontStyle.Bold, TextAnchor.MiddleRight);
            var pill = CreateRect($"Val {key}", parent, new Vector2(pos.x + totalWidth * 0.5f - valW * 0.5f, pos.y), new Vector2(valW, 15f));
            var bg = pill.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
            bg.color = Color.white;
            bg.ConfigureBorder(4f, 1f, new Color32(180, 186, 190, 255), 0f);
            bg.raycastTarget = false;
            CreateLabel(pill, "Text", value, Vector2.zero, new Vector2(valW - 6f, 14f), 8);
        }

        private void CreateStarBadgeRow(Transform parent, string key, string value, Vector2 pos, bool activeStar)
        {
            var star = CreateLabel(parent, $"Star {key}", "★", new Vector2(pos.x - 42f, pos.y), new Vector2(12f, 14f), 9);
            star.color = activeStar ? new Color32(252, 118, 108, 255) : new Color32(148, 152, 156, 255);
            CreateLabel(parent, $"Key {key}", key, new Vector2(pos.x - 24f, pos.y), new Vector2(26f, 14f), 8, FontStyle.Bold);
            var pill = CreateRect($"Pill {key}", parent, new Vector2(pos.x + 18f, pos.y), new Vector2(54f, 14f));
            var bg = pill.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
            bg.color = Color.white;
            bg.ConfigureBorder(4f, 1f, new Color32(180, 186, 190, 255), 0f);
            bg.raycastTarget = false;
            CreateLabel(pill, "Text", value, Vector2.zero, new Vector2(50f, 13f), 8);
        }

        private void CreateInfoCycleRow(Transform parent, string label, string value, float y, Action onPrev, Action onNext)
        {
            CreateLabel(parent, $"Lbl {label}", label, new Vector2(-80f, y), new Vector2(46f, 18f), 9, FontStyle.Bold, TextAnchor.MiddleRight);
            var prev = CreateTealActionButton(parent, $"Prev {label}", "◀", new Vector2(-42f, y), new Vector2(22f, 22f), () => { PlayConfirmSound(); onPrev?.Invoke(); });
            var pill = CreateRect($"Val {label}", parent, new Vector2(24f, y), new Vector2(102f, 22f));
            var bg = pill.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
            bg.color = Color.white;
            bg.ConfigureBorder(5f, 1f, new Color32(174, 180, 186, 255), 0f);
            bg.raycastTarget = false;
            CreateLabel(pill, "Text", value, Vector2.zero, new Vector2(96f, 18f), 9);
            var next = CreateTealActionButton(parent, $"Next {label}", "▶", new Vector2(90f, y), new Vector2(22f, 22f), () => { PlayConfirmSound(); onNext?.Invoke(); });
            BindPressSound(prev);
            BindPressSound(next);
        }

        private void CreatePhotoThumbnailBox(Transform parent, LovePlusDokodemoSpot spot, Vector2 pos, Vector2 size, bool highlightBorder = false)
        {
            var bytes = spot != null ? store.ReadSpotPhotoBytes(spot) : null;
            RenderThumbnailBytesBox(parent, bytes, pos, size, highlightBorder);
        }

        private void CreateWorkingPhotoThumbnailBox(Transform parent, LovePlusDokodemoSpot spot, Vector2 pos, Vector2 size, bool highlightBorder = false)
        {
            byte[] bytes = null;
            if (spot != null) TryResolveWorkingPhotoBytes(spot, out bytes);
            RenderThumbnailBytesBox(parent, bytes, pos, size, highlightBorder);
        }

        private void RenderThumbnailBytesBox(Transform parent, byte[] bytes, Vector2 pos, Vector2 size, bool highlightBorder)
        {
            var box = CreateRect("Photo Thumbnail Box", parent, pos, size);
            var bg = box.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
            bg.color = new Color32(28, 30, 34, 255);
            bg.ConfigureBorder(3f, highlightBorder ? 2f : 1f,
                highlightBorder ? LovePlusTexturedButton.HighlightBorderColor : new Color32(142, 148, 154, 255), 0f);
            bg.raycastTarget = false;
            if (bytes != null && bytes.Length > 0)
            {
                var tex = CreateDynamicTextureFromBytes(bytes);
                if (tex != null)
                {
                    var imgObj = new GameObject("Thumb Image", typeof(RectTransform), typeof(RawImage));
                    imgObj.transform.SetParent(box, false);
                    ((RectTransform)imgObj.transform).sizeDelta = FitInsideBox(tex.width, tex.height, size.x - 4f, size.y - 4f);
                    var raw = imgObj.GetComponent<RawImage>();
                    raw.texture = tex;
                    raw.raycastTarget = false;
                }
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

        private static string GetGuideShortName(byte guideId)
        {
            var idx = Math.Clamp((int)guideId, 1, GuideShortNames.Length) - 1;
            return GuideShortNames[idx];
        }

        private static string GetGuideDescription(byte guideId)
        {
            var idx = Math.Clamp((int)guideId, 1, GuideDescriptions.Length) - 1;
            return GuideDescriptions[idx];
        }

        private static LovePlusDokodemoSpot CreateDefaultSpot(int number) => new LovePlusDokodemoSpot
        {
            SpotId = Guid.NewGuid().ToString("N"),
            Title = $"景点 {number}",
            CreatedAtUtc = DateTime.UtcNow.ToString("O"),
            GuideId = 1,
            PoseIndex = 0,
            Season = 1,
            TimeSlot = 3,
            Weather = 1,
            Environment = 1,
            SituationId = 1,
            SpotCategory = 1,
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
            if (previewSilhouetteTex != null) { SafeDestroy(previewSilhouetteTex); previewSilhouetteTex = null; }
            if (maskPhotoTex != null) { SafeDestroy(maskPhotoTex); maskPhotoTex = null; }
            if (maskOverlayTex != null) { SafeDestroy(maskOverlayTex); maskOverlayTex = null; }
            if (maskUpperOverlayTex != null) { SafeDestroy(maskUpperOverlayTex); maskUpperOverlayTex = null; }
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

        private static RectTransform CreateDarkCard(Transform parent, string name, Vector2 pos, Vector2 size)
        {
            var rect = CreateRect(name, parent, pos, size);
            var bg = rect.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
            bg.color = new Color(0.08f, 0.08f, 0.10f, 1f);
            bg.ConfigureBorder(4f, 1f, new Color32(148, 154, 160, 255), 0f);
            return rect;
        }

        private Text CreateLabel(
            Transform parent,
            string name,
            string text,
            Vector2 pos,
            Vector2 size,
            int fontSize,
            FontStyle style = FontStyle.Normal,
            TextAnchor anchor = TextAnchor.MiddleCenter)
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
            Transform parent,
            string name,
            string initialValue,
            Vector2 pos,
            Vector2 size,
            Action<string> onChanged)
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
            txtRt.offsetMin = new Vector2(6f, 1f);
            txtRt.offsetMax = new Vector2(-6f, -1f);
            var txt = txtGo.GetComponent<Text>();
            LovePlusFonts.Bind(txt, uiFont);
            txt.fontSize = 9;
            txt.alignment = TextAnchor.MiddleLeft;
            txt.color = LovePlusTitleBar.TitleColor;

            var input = go.GetComponent<InputField>();
            input.targetGraphic = bg;
            input.textComponent = txt;
            input.text = initialValue ?? string.Empty;
            input.onEndEdit.AddListener(v => onChanged?.Invoke(v));
            input.onValueChanged.AddListener(v => onChanged?.Invoke(v));
            return input;
        }

        private sealed class DokodemoPhotoPickerReceiver : MonoBehaviour
        {
            public Action<string> Selected;
            public Action<string> Error;

            public void OnPackSelected(string path) => Selected?.Invoke(path ?? string.Empty);
            public void OnPackCopyProgress(string _) { }
            public void OnPackError(string error) => Error?.Invoke(error ?? "读取相册照片失败。");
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
                if (TryResolveUv(eventData, out var uv))
                    owner?.HandleMaskPointerDown(uv);
            }

            public void OnDrag(PointerEventData eventData)
            {
                if (TryResolveUv(eventData, out var uv))
                    owner?.HandleMaskPointerDrag(uv);
            }

            public void OnPointerUp(PointerEventData eventData)
            {
                if (TryResolveUv(eventData, out var uv))
                    owner?.HandleMaskPointerUp(uv);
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
