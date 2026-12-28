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
    /// Full どこでもデート (0x89 DateEditMenu) UI:
    /// - Self-Made (50) & Received (50) course list, .lpdate export/import, 3DS ExtData import
    /// - 1~5 spot course composer (title, catchphrase, transportation, skirt/skip flags)
    /// - Live WebCamTexture / local photo picker / sample landscape + 46-pose heroine silhouette guide
    /// - Foreground depth-mask paint editor (Pen, Eraser, Line, Rect, Ellipse, Bucket, Clear, Undo/Redo)
    /// - Non-mutating Lover save slot selector (save01..save06) launching DateEditPlay (0x8e).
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
            CourseHub = 0,
            CourseEditor = 1,
            SpotCapture = 2,
            MaskEditor = 3,
            SlotSelect = 4,
        }

        private static readonly string[] TransportLabels =
        {
            "徒歩", "自転車", "バス", "電車", "車", "船", "その他"
        };

        private static readonly string[] SeasonLabels = { "-", "春", "夏", "秋", "冬" };
        private static readonly string[] TimeLabels =
        {
            "-", "早朝(06時)", "朝(09時)", "昼(12時)", "午後(15時)", "夕方(18時)", "夜(21時)", "深夜(00時)"
        };
        private static readonly string[] WeatherLabels =
        {
            "-", "晴れ", "曇り", "雨", "雪", "快晴", "強風"
        };
        private static readonly string[] CategoryLabels =
        {
            "散歩道", "公園", "カフェ", "レストラン", "海辺", "駅前", "商店街", "神社・寺",
            "展望台", "美術館", "図書館", "遊園地", "水族館", "動物園", "ファストフード", "喫茶店"
        };
        private static readonly int[] BrushRadii = { 1, 3, 6, 10, 16 };
        private static readonly string[] GirlNames = { "高嶺 愛花", "小早川 凛子", "姉ヶ崎 寧々" };

        private Font uiFont;
        private LovePlusDokodemoDateStore store;
        private LovePlusJsonSaveStore saveStore;
        private Action onBackToTitle;
        private Action<LovePlusDokodemoCourse, string> onPlayCourse;

        private const int CoursesPerPage = 4;
        private const float CaptureViewportInnerWidth = 170f;
        private const float CaptureViewportInnerHeight = 126f;
        private const float MaskCanvasMaxWidth = 192f;
        private const float MaskCanvasMaxHeight = 144f;
        private const int MaxImportedPhotoEdge = 1024;

        private RectTransform contentRoot;
        private Page currentPage = Page.CourseHub;
        private bool showReceivedTab;
        private int selfPageIndex;
        private int receivedPageIndex;
        private string statusMessage = string.Empty;

        // Course & spot editing working state
        private LovePlusDokodemoCourse workingCourse;
        private readonly Dictionary<string, byte[]> workingPhotos = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        private readonly Dictionary<string, byte[]> workingMasks = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        private readonly HashSet<string> spotHasUserPhoto = new HashSet<string>(StringComparer.Ordinal);
        private int editingSpotIndex;
        private LovePlusDokodemoCourse pendingPlayCourse;

        // Live camera & mask canvas preview textures
        private WebCamTexture activeWebCam;
        private int selectedWebCamIndex;
        private bool webCamIndexInitialized;
        private RawImage capturePhotoImage;
        private RectTransform capturePhotoRect;
        private RectTransform captureSilhouetteRect;
        private Text spotStatusLabel;
        private Texture2D previewPhotoTex;
        private Texture2D previewOverlayTex;
        private Texture2D previewSilhouetteTex;
        private RawImage maskBackdropImage;
        private RawImage maskOverlayImage;
        private Text maskStatsLabel;
        private LovePlusDokodemoMaskCanvas activeMaskCanvas;
        private MaskPaintTool activeTool = MaskPaintTool.Pen;
        private int activeBrushSizeIndex = 2;
        private bool showSilhouetteInMask = true;
        private Vector2Int? dragStartPixel;
        private Vector2Int? lastDragPixel;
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
            var bg = root.GetComponent<Image>();
            bg.color = new Color(0.95f, 0.93f, 0.96f, 0.97f);

            var ui = root.AddComponent<LovePlusDokodemoDateUi>();
            ui.uiFont = font;
            ui.store = dateStore;
            ui.saveStore = jsonSaveStore;
            ui.onBackToTitle = backToTitle;
            ui.onPlayCourse = playCourse;

            var panelObj = new GameObject("Dokodemo Content", typeof(RectTransform));
            panelObj.transform.SetParent(root.transform, false);
            ui.contentRoot = (RectTransform)panelObj.transform;
            ui.contentRoot.anchorMin = new Vector2(0.5f, 0.5f);
            ui.contentRoot.anchorMax = new Vector2(0.5f, 0.5f);
            ui.contentRoot.sizeDelta = new Vector2(228f, 350f);

            root.SetActive(false);
            return ui;
        }

        public void ShowHub(string initialStatus = null)
        {
            StopWebCam();
            currentPage = Page.CourseHub;
            if (!string.IsNullOrEmpty(initialStatus))
                statusMessage = initialStatus;
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            Render();
        }

        public void Hide()
        {
            StopWebCam();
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
            DestroyPreviewTextures();
        }

        private void Update()
        {
            var permError = pendingCameraPermissionError;
            if (permError != null)
            {
                pendingCameraPermissionError = null;
                statusMessage = permError;
                UpdateSpotStatusLabel();
            }

            if (pendingCameraLaunchAfterPermission)
            {
                pendingCameraLaunchAfterPermission = false;
                if (currentPage == Page.SpotCapture && workingCourse != null &&
                    editingSpotIndex >= 0 && editingSpotIndex < workingCourse.Spots.Count)
                {
                    StartWebCamNow(workingCourse.Spots[editingSpotIndex]);
                }
            }

            if (pendingPickedPhotoCancelled)
            {
                pendingPickedPhotoCancelled = false;
                waitingForPhotoPicker = false;
                statusMessage = "已取消选择照片。";
                UpdateSpotStatusLabel();
            }

            var pickError = pendingPickedPhotoError;
            if (pickError != null)
            {
                pendingPickedPhotoError = null;
                waitingForPhotoPicker = false;
                statusMessage = "读取相册照片失败：" + pickError;
                UpdateSpotStatusLabel();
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
                    statusMessage = $"摄像头预览中（{CurrentWebCamFacingLabel()}），对齐剪影后点「シャッター撮影」";
                    UpdateSpotStatusLabel();
                }
            }
        }

        public void CloseToTitle()
        {
            Hide();
            onBackToTitle?.Invoke();
        }

        private static void SafeDestroy(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }

        private void Render()
        {
            if (contentRoot == null) return;
            capturePhotoImage = null;
            capturePhotoRect = null;
            captureSilhouetteRect = null;
            spotStatusLabel = null;
            maskBackdropImage = null;
            maskOverlayImage = null;
            maskStatsLabel = null;
            for (var i = contentRoot.childCount - 1; i >= 0; i--)
                SafeDestroy(contentRoot.GetChild(i).gameObject);

            var frame = LovePlusWindowFrame.Create(
                contentRoot,
                "Dokodemo Main Frame",
                LovePlusWindowStyle.TelephonePlus,
                Vector2.zero,
                new Vector2(226f, 344f));
            var body = frame.transform;

            switch (currentPage)
            {
                case Page.CourseHub:
                    RenderCourseHub(body);
                    break;
                case Page.CourseEditor:
                    RenderCourseEditor(body);
                    break;
                case Page.SpotCapture:
                    RenderSpotCapture(body);
                    break;
                case Page.MaskEditor:
                    RenderMaskEditor(body);
                    break;
                case Page.SlotSelect:
                    RenderSlotSelect(body);
                    break;
            }
        }

        private void RenderCourseHub(Transform body)
        {
            CreateLabel(body, "Header", "どこでもデート（随时随地约会）", new Vector2(0f, 152f), new Vector2(210f, 20f), 11, FontStyle.Bold);

            var selfCourses = store.GetSelfCourses();
            var recvCourses = store.GetReceivedCourses();
            CreateButton(body, "Tab Self", $"自制 ({selfCourses.Count}/{LovePlusDokodemoDateStore.MaxSelfCourses})",
                new Vector2(-54f, 130f), new Vector2(100f, 20f), () => { showReceivedTab = false; Render(); }, !showReceivedTab);
            CreateButton(body, "Tab Received", $"接收 ({recvCourses.Count}/{LovePlusDokodemoDateStore.MaxReceivedCourses})",
                new Vector2(54f, 130f), new Vector2(100f, 20f), () => { showReceivedTab = true; Render(); }, showReceivedTab);

            var list = showReceivedTab ? recvCourses : selfCourses;
            if (list.Count == 0)
            {
                CreateLabel(body, "Empty Hint",
                    showReceivedTab
                        ? "暂无接收/导入路线。\n可点击下方「导入路线」载入 .lpdate 或 3DS ExtData。"
                        : "暂无自制实景约会路线。\n点击下方「+ 新建路线」拍摄现实照片并绘制前景遮罩！",
                    new Vector2(0f, 30f), new Vector2(198f, 70f), 9);
            }
            else
            {
                var totalPages = Math.Max(1, (list.Count + CoursesPerPage - 1) / CoursesPerPage);
                var pageIndex = Math.Clamp(showReceivedTab ? receivedPageIndex : selfPageIndex, 0, totalPages - 1);
                if (showReceivedTab) receivedPageIndex = pageIndex;
                else selfPageIndex = pageIndex;

                var startIndex = pageIndex * CoursesPerPage;
                var shownCount = Math.Min(CoursesPerPage, list.Count - startIndex);
                for (var i = 0; i < shownCount; i++)
                {
                    var course = list[startIndex + i];
                    var y = 92f - i * 41f;
                    var row = CreateCardPanel(body, $"Course Row {i}", new Vector2(0f, y), new Vector2(206f, 38f));
                    var trName = TransportLabels[Math.Clamp((int)course.Transportation, 0, TransportLabels.Length - 1)];
                    CreateLabel(row.transform, "Title", $"{course.Title} ({course.Spots.Count}スポット・{trName})",
                        new Vector2(-34f, 8.5f), new Vector2(130f, 15f), 9, FontStyle.Bold, TextAnchor.MiddleLeft);
                    CreateLabel(row.transform, "Sub", string.IsNullOrWhiteSpace(course.Catchphrase) ? course.AuthorName : course.Catchphrase,
                        new Vector2(-34f, -8f), new Vector2(130f, 14f), 8, FontStyle.Normal, TextAnchor.MiddleLeft);

                    CreateButton(row.transform, "Play Course", "出発", new Vector2(50f, 8.5f), new Vector2(36f, 16f),
                        () => BeginSlotSelection(course));
                    CreateButton(row.transform, "Edit Course", "編集", new Vector2(86f, 8.5f), new Vector2(32f, 16f),
                        () => BeginEditCourse(course));
                    CreateButton(row.transform, "Export Course", "共有", new Vector2(50f, -8.5f), new Vector2(36f, 15f),
                        () => ExportCourseToShareFolder(course));
                    CreateButton(row.transform, "Delete Course", "削除", new Vector2(86f, -8.5f), new Vector2(32f, 15f),
                        () =>
                        {
                            store.DeleteCourse(course.CourseId);
                            statusMessage = $"已删除路线「{course.Title}」。";
                            Render();
                        });
                }

                if (totalPages > 1)
                {
                    var prevBtn = CreateButton(body, "Course Prev Page", "◀ 前頁", new Vector2(-68f, -72f), new Vector2(56f, 18f), () =>
                    {
                        if (showReceivedTab) receivedPageIndex = Math.Max(0, receivedPageIndex - 1);
                        else selfPageIndex = Math.Max(0, selfPageIndex - 1);
                        Render();
                    });
                    prevBtn.interactable = pageIndex > 0;

                    CreateLabel(body, "Course Page Indicator", $"{pageIndex + 1} / {totalPages} 頁",
                        new Vector2(0f, -72f), new Vector2(72f, 18f), 9, FontStyle.Bold);

                    var nextBtn = CreateButton(body, "Course Next Page", "次頁 ▶", new Vector2(68f, -72f), new Vector2(56f, 18f), () =>
                    {
                        if (showReceivedTab) receivedPageIndex = Math.Min(totalPages - 1, receivedPageIndex + 1);
                        else selfPageIndex = Math.Min(totalPages - 1, selfPageIndex + 1);
                        Render();
                    });
                    nextBtn.interactable = pageIndex < totalPages - 1;
                }
            }

            if (!string.IsNullOrWhiteSpace(statusMessage))
                CreateLabel(body, "Status", statusMessage, new Vector2(0f, -99f), new Vector2(206f, 24f), 8);

            CreateButton(body, "New Course", "+ 新建路线", new Vector2(-68f, -126f), new Vector2(68f, 22f), BeginCreateNewCourse);
            CreateButton(body, "Import Course", "导入路线", new Vector2(2f, -126f), new Vector2(64f, 22f), ImportFromShareFolder);
            CreateButton(body, "Dokodemo Back", "返回标题", new Vector2(70f, -126f), new Vector2(64f, 22f), CloseToTitle);
        }

        private void RenderCourseEditor(Transform body)
        {
            CreateLabel(body, "Header", "路线编排 (1~5 实景景点)", new Vector2(0f, 152f), new Vector2(210f, 18f), 11, FontStyle.Bold);

            CreateInputField(body, "Course Title Input", workingCourse.Title, new Vector2(-34f, 128f), new Vector2(134f, 20f),
                val => workingCourse.Title = string.IsNullOrWhiteSpace(val) ? "マイデートコース" : val);
            var trLabel = TransportLabels[Math.Clamp((int)workingCourse.Transportation, 0, TransportLabels.Length - 1)];
            CreateButton(body, "Cycle Transport", $"交通:{trLabel}", new Vector2(68f, 128f), new Vector2(64f, 20f), () =>
            {
                workingCourse.Transportation = (byte)((workingCourse.Transportation + 1) % TransportLabels.Length);
                Render();
            });

            CreateInputField(body, "Course Catchphrase Input", workingCourse.Catchphrase, new Vector2(0f, 104f), new Vector2(202f, 18f),
                val => workingCourse.Catchphrase = val ?? string.Empty);

            CreateButton(body, "Toggle Skirt", workingCourse.CanPutOnSkirt ? "服装:裙装OK" : "服装:仅裤装",
                new Vector2(-68f, 82f), new Vector2(66f, 18f), () => { workingCourse.CanPutOnSkirt = !workingCourse.CanPutOnSkirt; Render(); });
            CreateButton(body, "Toggle Skip Start", workingCourse.SkipStartScene ? "开场:跳过" : "开场:完整",
                new Vector2(0f, 82f), new Vector2(64f, 18f), () => { workingCourse.SkipStartScene = !workingCourse.SkipStartScene; Render(); });
            CreateButton(body, "Toggle Skip End", workingCourse.SkipEndScene ? "道别:跳过" : "道别:含接吻",
                new Vector2(68f, 82f), new Vector2(66f, 18f), () => { workingCourse.SkipEndScene = !workingCourse.SkipEndScene; Render(); });

            for (var i = 0; i < workingCourse.Spots.Count; i++)
            {
                var idx = i;
                var spot = workingCourse.Spots[i];
                var guide = LovePlusDokodemoDatePlaySession.GetGuide(spot.GuideId);
                var y = 48f - i * 28f;
                var row = CreateCardPanel(body, $"Spot Row {i}", new Vector2(0f, y), new Vector2(206f, 25f));
                var season = SeasonLabels[Math.Clamp((int)spot.Season, 1, 4)];
                var photoTag = spotHasUserPhoto.Contains(spot.SpotId) ? "实景" : "示例";
                CreateLabel(row.transform, "Spot Info", $"{i + 1}. {spot.Title} [{photoTag}/{season}/{guide.Label}]",
                    new Vector2(-34f, 0f), new Vector2(130f, 20f), 8, FontStyle.Normal, TextAnchor.MiddleLeft);
                CreateButton(row.transform, "Edit Spot", "撮影/遮罩", new Vector2(52f, 0f), new Vector2(44f, 19f),
                    () => OpenSpotCapture(idx, string.Empty));
                if (workingCourse.Spots.Count > 1)
                {
                    CreateButton(row.transform, "Remove Spot", "×", new Vector2(88f, 0f), new Vector2(22f, 19f), () =>
                    {
                        workingCourse.Spots.RemoveAt(idx);
                        Render();
                    });
                }
            }

            if (workingCourse.Spots.Count < LovePlusDokodemoDateStore.MaxSpotsPerCourse)
            {
                CreateButton(body, "Add Spot", $"+ 添加第 {workingCourse.Spots.Count + 1} 个实景景点",
                    new Vector2(0f, -94f), new Vector2(160f, 20f), () =>
                    {
                        var added = CreateDefaultSpot(workingCourse.Spots.Count + 1);
                        workingCourse.Spots.Add(added);
                        EnsureSpotHasPhoto(added);
                        OpenSpotCapture(workingCourse.Spots.Count - 1, "请点「カメラ起動」拍摄新景点，或点「アルバム読込」选图");
                    });
            }

            CreateButton(body, "Save Course", "保存路线", new Vector2(-54f, -126f), new Vector2(96f, 22f), CommitWorkingCourse);
            CreateButton(body, "Cancel Course", "返回列表", new Vector2(54f, -126f), new Vector2(96f, 22f), () =>
            {
                currentPage = Page.CourseHub;
                Render();
            });
        }

        private void RenderSpotCapture(Transform body)
        {
            var spot = workingCourse.Spots[editingSpotIndex];
            var guide = LovePlusDokodemoDatePlaySession.GetGuide(spot.GuideId);
            CreateLabel(body, "Header", $"スポット {editingSpotIndex + 1}: 实景取景与女友剪影引导",
                new Vector2(0f, 153f), new Vector2(210f, 16f), 10, FontStyle.Bold);

            // Aspect-preserving viewfinder viewport with clipping mask for live rotated camera / portrait & landscape photos
            var viewport = CreateCardPanel(body, "Capture Viewport", new Vector2(0f, 78f), new Vector2(176f, 132f));
            viewport.GetComponent<Image>().color = new Color(0.11f, 0.10f, 0.14f, 1f);
            viewport.AddComponent<RectMask2D>();

            var rawObj = new GameObject("Photo Preview", typeof(RectTransform), typeof(RawImage));
            rawObj.transform.SetParent(viewport.transform, false);
            capturePhotoRect = (RectTransform)rawObj.transform;
            capturePhotoRect.sizeDelta = new Vector2(CaptureViewportInnerWidth, CaptureViewportInnerHeight);
            capturePhotoImage = rawObj.GetComponent<RawImage>();

            // Silhouette wireframe overlay on top of camera/photo
            var silObj = new GameObject("Heroine Silhouette Guide", typeof(RectTransform), typeof(RawImage));
            silObj.transform.SetParent(viewport.transform, false);
            captureSilhouetteRect = (RectTransform)silObj.transform;
            captureSilhouetteRect.sizeDelta = new Vector2(CaptureViewportInnerWidth, CaptureViewportInnerHeight);
            var silImg = silObj.GetComponent<RawImage>();
            if (previewSilhouetteTex != null)
            {
                SafeDestroy(previewSilhouetteTex);
                previewSilhouetteTex = null;
            }
            previewSilhouetteTex = BuildSilhouetteOverlayTexture(spot.GuideId, spot.PoseIndex, 160, 120);
            silImg.texture = previewSilhouetteTex;
            silImg.raycastTarget = false;

            if (activeWebCam != null && activeWebCam.isPlaying)
            {
                capturePhotoImage.texture = activeWebCam;
                lastCamAngle = -1;
                if (activeWebCam.width > 16 && activeWebCam.height > 16)
                {
                    lastCamWidth = activeWebCam.width;
                    lastCamHeight = activeWebCam.height;
                    lastCamAngle = NormalizeRotationAngle(activeWebCam.videoRotationAngle);
                    lastCamMirrored = activeWebCam.videoVerticallyMirrored;
                    ApplyWebCamPreviewTransform(lastCamWidth, lastCamHeight, lastCamAngle, lastCamMirrored);
                }

                var devices = WebCamTexture.devices;
                if (devices != null && devices.Length > 1)
                {
                    CreateButton(viewport.transform, "Switch Camera", "切镜头",
                        new Vector2(64f, 54f), new Vector2(42f, 16f), () => SwitchWebCamFacing(spot));
                }
            }
            else
            {
                RefreshSpotPreviewTextures(spot);
                capturePhotoImage.texture = previewPhotoTex;
                capturePhotoImage.uvRect = new Rect(0f, 0f, 1f, 1f);
                capturePhotoRect.localEulerAngles = Vector3.zero;
                if (previewPhotoTex != null && previewPhotoTex.width > 0 && previewPhotoTex.height > 0)
                {
                    var fit = FitInsideBox(previewPhotoTex.width, previewPhotoTex.height,
                        CaptureViewportInnerWidth, CaptureViewportInnerHeight);
                    capturePhotoRect.sizeDelta = fit;
                    captureSilhouetteRect.sizeDelta = fit;
                }
            }

            // Always-visible status / guidance line for camera permission, warm-up, album & sample cues
            spotStatusLabel = CreateLabel(body, "Spot Status", ResolveSpotStatusText(spot),
                new Vector2(0f, -1f), new Vector2(208f, 18f), 8);

            // Camera / Album / Sample buttons
            CreateButton(body, "Toggle Camera", activeWebCam != null && activeWebCam.isPlaying ? "シャッター撮影" : "カメラ起動",
                new Vector2(-68f, -21f), new Vector2(66f, 20f), () => ToggleOrCaptureWebCam(spot),
                highlighted: activeWebCam != null && activeWebCam.isPlaying);
            CreateButton(body, "Load Local Photo", "アルバム読込",
                new Vector2(0f, -21f), new Vector2(64f, 20f), () => LoadLocalPhotoIntoSpot(spot));
            CreateButton(body, "Sample Photo", "サンプル風景",
                new Vector2(68f, -21f), new Vector2(66f, 20f), () =>
                {
                    StopWebCam();
                    workingPhotos[spot.SpotId] = GenerateSampleLandscapePng(editingSpotIndex, spot.Season);
                    spotHasUserPhoto.Remove(spot.SpotId);
                    statusMessage = "已切示例图（随时可点「カメラ起動」或「アルバム読込」替换）";
                    Render();
                });

            // Guide & Pose selector
            CreateButton(body, "Prev Guide", "◀ 姿勢", new Vector2(-74f, -45f), new Vector2(52f, 19f), () =>
            {
                spot.GuideId = (byte)(spot.GuideId <= 1 ? 46 : spot.GuideId - 1);
                spot.PoseIndex = 0;
                Render();
            });
            CreateLabel(body, "Guide Label", $"#{spot.GuideId} {guide.Label} (P{spot.PoseIndex + 1}/{guide.PoseCount})",
                new Vector2(4f, -45f), new Vector2(102f, 19f), 8, FontStyle.Bold);
            CreateButton(body, "Next Guide", "姿勢 ▶", new Vector2(78f, -45f), new Vector2(46f, 19f), () =>
            {
                spot.GuideId = (byte)(spot.GuideId >= 46 ? 1 : spot.GuideId + 1);
                spot.PoseIndex = 0;
                Render();
            });

            // Environment attributes
            CreateButton(body, "Cycle Pose", $"ポーズ:{spot.PoseIndex + 1}/{guide.PoseCount}",
                new Vector2(-68f, -67f), new Vector2(66f, 18f), () =>
                {
                    spot.PoseIndex = (byte)((spot.PoseIndex + 1) % Math.Max(1, (int)guide.PoseCount));
                    Render();
                });
            CreateButton(body, "Cycle Season", $"季節:{SeasonLabels[Math.Clamp((int)spot.Season, 1, 4)]}",
                new Vector2(0f, -67f), new Vector2(64f, 18f), () =>
                {
                    spot.Season = (byte)((spot.Season % 4) + 1);
                    Render();
                });
            CreateButton(body, "Cycle Time", TimeLabels[Math.Clamp((int)spot.TimeSlot, 1, 7)],
                new Vector2(68f, -67f), new Vector2(66f, 18f), () =>
                {
                    spot.TimeSlot = (byte)((spot.TimeSlot % 7) + 1);
                    Render();
                });

            CreateButton(body, "Cycle Weather", $"天気:{WeatherLabels[Math.Clamp((int)spot.Weather, 1, 6)]}",
                new Vector2(-52f, -88f), new Vector2(96f, 18f), () =>
                {
                    spot.Weather = (byte)((spot.Weather % 6) + 1);
                    Render();
                });
            var catName = CategoryLabels[spot.SpotCategory % CategoryLabels.Length];
            CreateButton(body, "Cycle Category", $"場所:{catName}",
                new Vector2(52f, -88f), new Vector2(96f, 18f), () =>
                {
                    spot.SpotCategory = (byte)((spot.SpotCategory + 1) % CategoryLabels.Length);
                    Render();
                });

            CreateInputField(body, "Spot Title Input", spot.Title, new Vector2(0f, -109f), new Vector2(202f, 18f),
                val => spot.Title = string.IsNullOrWhiteSpace(val) ? $"スポット {editingSpotIndex + 1}" : val);

            CreateButton(body, "Open Mask Editor", "前景遮罩画笔編集 ▶",
                new Vector2(-46f, -134f), new Vector2(112f, 22f), () => OpenMaskEditor(spot));
            CreateButton(body, "Done Spot", "完成景点",
                new Vector2(64f, -134f), new Vector2(78f, 22f), () =>
                {
                    StopWebCam();
                    statusMessage = string.Empty;
                    currentPage = Page.CourseEditor;
                    Render();
                });
        }

        private void RenderMaskEditor(Transform body)
        {
            var spot = workingCourse.Spots[editingSpotIndex];
            CreateLabel(body, "Header", "前景マスク編集 (涂抹前景以遮挡3D女友)",
                new Vector2(0f, 152f), new Vector2(212f, 18f), 10, FontStyle.Bold);

            // Aspect-preserving paint surface (photo & overlay share exact same fitted rect -> 1:1 UV match with 3D backdrop)
            var canvasHolder = CreateCardPanel(body, "Mask Canvas Frame", new Vector2(0f, 66f), new Vector2(196f, 148f));
            canvasHolder.GetComponent<Image>().color = new Color(0.11f, 0.10f, 0.14f, 1f);
            var photoObj = new GameObject("Mask Photo Base", typeof(RectTransform), typeof(RawImage));
            photoObj.transform.SetParent(canvasHolder.transform, false);
            var photoRect = (RectTransform)photoObj.transform;
            maskBackdropImage = photoObj.GetComponent<RawImage>();

            var overlayObj = new GameObject("Mask Paint Overlay", typeof(RectTransform), typeof(RawImage));
            overlayObj.transform.SetParent(canvasHolder.transform, false);
            var overlayRect = (RectTransform)overlayObj.transform;
            maskOverlayImage = overlayObj.GetComponent<RawImage>();

            var surface = overlayObj.AddComponent<MaskPointerSurface>();
            surface.Bind(this, overlayRect);

            RefreshSpotPreviewTextures(spot);
            var canvasSize = (previewPhotoTex != null && previewPhotoTex.width > 0 && previewPhotoTex.height > 0)
                ? FitInsideBox(previewPhotoTex.width, previewPhotoTex.height, MaskCanvasMaxWidth, MaskCanvasMaxHeight)
                : new Vector2(MaskCanvasMaxWidth, MaskCanvasMaxHeight);
            photoRect.sizeDelta = canvasSize;
            overlayRect.sizeDelta = canvasSize;
            maskBackdropImage.texture = previewPhotoTex;
            RefreshMaskOverlayTexture(spot);
            maskOverlayImage.texture = previewOverlayTex;

            // Tool selector row 1
            CreateButton(body, "Tool Pen", "画笔", new Vector2(-78f, -20f), new Vector2(46f, 19f),
                () => { activeTool = MaskPaintTool.Pen; Render(); }, activeTool == MaskPaintTool.Pen);
            CreateButton(body, "Tool Eraser", "橡皮", new Vector2(-26f, -20f), new Vector2(46f, 19f),
                () => { activeTool = MaskPaintTool.Eraser; Render(); }, activeTool == MaskPaintTool.Eraser);
            CreateButton(body, "Tool Line", "直线", new Vector2(26f, -20f), new Vector2(46f, 19f),
                () => { activeTool = MaskPaintTool.Line; Render(); }, activeTool == MaskPaintTool.Line);
            CreateButton(body, "Tool Bucket", "油漆桶", new Vector2(78f, -20f), new Vector2(46f, 19f),
                () => { activeTool = MaskPaintTool.Bucket; Render(); }, activeTool == MaskPaintTool.Bucket);

            // Tool selector row 2
            CreateButton(body, "Tool Rect", "矩形", new Vector2(-80f, -43f), new Vector2(44f, 19f),
                () => { activeTool = MaskPaintTool.Rect; Render(); }, activeTool == MaskPaintTool.Rect);
            CreateButton(body, "Tool Ellipse", "椭圆", new Vector2(-30f, -43f), new Vector2(44f, 19f),
                () => { activeTool = MaskPaintTool.Ellipse; Render(); }, activeTool == MaskPaintTool.Ellipse);
            CreateButton(body, "Cycle Brush", $"笔刷 {BrushRadii[activeBrushSizeIndex]}px", new Vector2(25f, -43f), new Vector2(56f, 19f),
                () => { activeBrushSizeIndex = (activeBrushSizeIndex + 1) % BrushRadii.Length; Render(); });
            CreateButton(body, "Toggle Preview", showSilhouetteInMask ? "剪影:开" : "剪影:关", new Vector2(81f, -43f), new Vector2(44f, 19f),
                () => { showSilhouetteInMask = !showSilhouetteInMask; RefreshMaskOverlayTexture(spot); });

            // Undo / Redo / Clear row
            CreateButton(body, "Mask Undo", "撤销", new Vector2(-68f, -67f), new Vector2(62f, 19f), () =>
            {
                if (activeMaskCanvas != null && activeMaskCanvas.Undo())
                    RefreshMaskOverlayTexture(spot);
            });
            CreateButton(body, "Mask Redo", "重做", new Vector2(0f, -67f), new Vector2(62f, 19f), () =>
            {
                if (activeMaskCanvas != null && activeMaskCanvas.Redo())
                    RefreshMaskOverlayTexture(spot);
            });
            CreateButton(body, "Mask Clear", "全清", new Vector2(68f, -67f), new Vector2(62f, 19f), () =>
            {
                activeMaskCanvas?.Clear(recordUndo: true);
                RefreshMaskOverlayTexture(spot);
            });

            maskStatsLabel = CreateLabel(body, "Mask Stats", string.Empty,
                new Vector2(0f, -94f), new Vector2(206f, 18f), 8);
            UpdateMaskStatsLabel();

            CreateButton(body, "Save Mask", "保存遮罩并返回", new Vector2(0f, -126f), new Vector2(140f, 22f), () =>
            {
                if (activeMaskCanvas != null)
                {
                    spot.MaskWidth = activeMaskCanvas.Width;
                    spot.MaskHeight = activeMaskCanvas.Height;
                    workingMasks[spot.SpotId] = activeMaskCanvas.ToNormalizedCopy();
                }
                currentPage = Page.SpotCapture;
                Render();
            });
        }

        private void RenderSlotSelect(Transform body)
        {
            CreateLabel(body, "Header", "选择出游的恋人存档槽位",
                new Vector2(0f, 152f), new Vector2(210f, 20f), 11, FontStyle.Bold);
            CreateLabel(body, "Hint",
                $"路线：「{pendingPlayCourse?.Title}」\n※ 独立沙盒游玩，不消耗行动点、不改写原存档日程，新拍照片存入该槽相册。",
                new Vector2(0f, 122f), new Vector2(206f, 34f), 8);

            var summaries = saveStore != null ? saveStore.LoadFileSelectSummaries() : Array.Empty<LovePlusFileSelectSlotSummary>();
            var anyLover = false;
            for (var i = 0; i < summaries.Length; i++)
            {
                var slotId = $"save{i + 1:00}";
                var summary = summaries[i];
                var isLover = summary != null && summary.has_data && summary.lover_girl_id >= 0 && summary.lover_girl_id < 3;
                anyLover |= isLover;
                var y = 76f - i * 28f;
                var playerName = summary == null ? string.Empty :
                    !string.IsNullOrWhiteSpace(summary.handle_name) ? summary.handle_name :
                    $"{summary.family_name} {summary.given_name}".Trim();
                var label = isLover
                    ? $"存档 {i + 1}: {GirlNames[summary.lover_girl_id]} ({playerName})"
                    : summary != null && summary.has_data
                        ? $"存档 {i + 1}: 朋友模式 (需恋人模式存档)"
                        : $"存档 {i + 1}: 空槽位";
                var btn = CreateButton(body, $"Select Lover Slot {i + 1}", label,
                    new Vector2(0f, y), new Vector2(198f, 24f), () =>
                    {
                        var course = pendingPlayCourse;
                        Hide();
                        onPlayCourse?.Invoke(course, slotId);
                    });
                btn.interactable = isLover;
            }

            if (!anyLover)
            {
                CreateLabel(body, "No Lover Save", "当前没有处于恋人模式的存档槽位，请先推进或导入恋人存档。",
                    new Vector2(0f, -98f), new Vector2(204f, 24f), 8);
            }

            CreateButton(body, "Back From Slot Select", "返回路线列表",
                new Vector2(0f, -126f), new Vector2(120f, 22f), () =>
                {
                    currentPage = Page.CourseHub;
                    Render();
                });
        }

        private void BeginCreateNewCourse()
        {
            workingPhotos.Clear();
            workingMasks.Clear();
            spotHasUserPhoto.Clear();
            var spot = CreateDefaultSpot(1);
            workingCourse = new LovePlusDokodemoCourse
            {
                CourseId = Guid.NewGuid().ToString("N"),
                Title = "マイデートコース",
                Catchphrase = "ふたりで歩くお気に入りの景色",
                CanPutOnSkirt = true,
                Spots = new List<LovePlusDokodemoSpot> { spot },
            };
            EnsureSpotHasPhoto(spot);
            editingSpotIndex = 0;
            statusMessage = "请点「カメラ起動」实景拍摄，或点「アルバム読込」选图";
            currentPage = Page.SpotCapture;
            Render();
        }

        private void BeginEditCourse(LovePlusDokodemoCourse course)
        {
            workingPhotos.Clear();
            workingMasks.Clear();
            spotHasUserPhoto.Clear();
            workingCourse = course.Clone();
            foreach (var spot in workingCourse.Spots)
            {
                var photo = store.ReadSpotPhotoBytes(spot);
                if (photo != null && photo.Length > 0)
                {
                    workingPhotos[spot.SpotId] = photo;
                    spotHasUserPhoto.Add(spot.SpotId);
                }
                var mask = store.ReadSpotMaskBytes(spot);
                if (mask != null) workingMasks[spot.SpotId] = mask;
            }
            statusMessage = string.Empty;
            currentPage = Page.CourseEditor;
            Render();
        }

        private void CommitWorkingCourse()
        {
            try
            {
                foreach (var spot in workingCourse.Spots)
                    EnsureSpotHasPhoto(spot);
                var saved = store.SaveCourse(workingCourse, workingPhotos, workingMasks);
                var targetList = saved.IsReceived ? store.GetReceivedCourses() : store.GetSelfCourses();
                var savedIdx = -1;
                for (var i = 0; i < targetList.Count; i++)
                {
                    if (string.Equals(targetList[i].CourseId, saved.CourseId, StringComparison.Ordinal))
                    {
                        savedIdx = i;
                        break;
                    }
                }
                if (savedIdx >= 0)
                {
                    if (saved.IsReceived) receivedPageIndex = savedIdx / CoursesPerPage;
                    else selfPageIndex = savedIdx / CoursesPerPage;
                }
                statusMessage = $"已保存路线「{saved.Title}」（共 {saved.Spots.Count} 处实景景点）。";
                currentPage = Page.CourseHub;
                Render();
            }
            catch (Exception ex)
            {
                statusMessage = ex.Message;
                currentPage = Page.CourseHub;
                Render();
            }
        }

        private void BeginSlotSelection(LovePlusDokodemoCourse course)
        {
            pendingPlayCourse = course.Clone();
            currentPage = Page.SlotSelect;
            Render();
        }

        private void OpenSpotCapture(int spotIndex, string initialStatus = null)
        {
            editingSpotIndex = Math.Clamp(spotIndex, 0, workingCourse.Spots.Count - 1);
            EnsureSpotHasPhoto(workingCourse.Spots[editingSpotIndex]);
            if (initialStatus != null)
                statusMessage = initialStatus;
            currentPage = Page.SpotCapture;
            Render();
        }

        private void OpenMaskEditor(LovePlusDokodemoSpot spot)
        {
            StopWebCam();
            EnsureSpotHasPhoto(spot);
            workingMasks.TryGetValue(spot.SpotId, out var existingMask);
            existingMask ??= store.ReadSpotMaskBytes(spot);
            activeMaskCanvas = new LovePlusDokodemoMaskCanvas(
                spot.MaskWidth > 0 ? spot.MaskWidth : LovePlusDokodemoDateStore.DefaultMaskWidth,
                spot.MaskHeight > 0 ? spot.MaskHeight : LovePlusDokodemoDateStore.DefaultMaskHeight,
                existingMask);
            currentPage = Page.MaskEditor;
            Render();
        }

        private static LovePlusDokodemoSpot CreateDefaultSpot(int number) => new LovePlusDokodemoSpot
        {
            SpotId = Guid.NewGuid().ToString("N"),
            Title = $"スポット {number}",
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

        private void EnsureSpotHasPhoto(LovePlusDokodemoSpot spot)
        {
            if (workingPhotos.TryGetValue(spot.SpotId, out var bytes) && bytes != null && bytes.Length > 0)
                return;
            var stored = store.ReadSpotPhotoBytes(spot);
            if (stored != null && stored.Length > 0)
            {
                workingPhotos[spot.SpotId] = stored;
                return;
            }
            workingPhotos[spot.SpotId] = GenerateSampleLandscapePng(0, spot.Season);
        }

        private void ToggleOrCaptureWebCam(LovePlusDokodemoSpot spot)
        {
            if (activeWebCam != null && activeWebCam.isPlaying)
            {
                if (activeWebCam.width <= 16 || activeWebCam.height <= 16)
                {
                    statusMessage = "摄像头画面正在启动，请稍候 1 秒后再点「シャッター撮影」…";
                    UpdateSpotStatusLabel();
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
                workingPhotos[spot.SpotId] = snap.EncodeToJPG(88);
                SafeDestroy(snap);
                spotHasUserPhoto.Add(spot.SpotId);
                StopWebCam();
                statusMessage = "已拍实景！可进「前景遮罩」涂抹遮挡，或点「完成景点」";
                Render();
                return;
            }

#if UNITY_ANDROID && !UNITY_EDITOR
            if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Camera))
            {
                var callbacks = new UnityEngine.Android.PermissionCallbacks();
                callbacks.PermissionGranted += _ =>
                {
                    pendingCameraLaunchAfterPermission = true;
                };
                callbacks.PermissionDenied += _ =>
                {
                    pendingCameraPermissionError = "未授予相机权限，也可点「アルバム読込」从相册选图";
                };
                callbacks.PermissionDeniedAndDontAskAgain += _ =>
                {
                    pendingCameraPermissionError = "相机权限已拒，请在系统设置开启相机或点「アルバム読込」";
                };
                statusMessage = "正在请求系统相机权限…";
                UpdateSpotStatusLabel();
                UnityEngine.Android.Permission.RequestUserPermission(UnityEngine.Android.Permission.Camera, callbacks);
                return;
            }
#endif
            StartWebCamNow(spot);
        }

        private void StartWebCamNow(LovePlusDokodemoSpot spot)
        {
            try
            {
                var devices = WebCamTexture.devices;
                if (devices == null || devices.Length == 0)
                {
                    statusMessage = "未检测到可用摄像头，请点「アルバム読込」从相册选图。";
                    UpdateSpotStatusLabel();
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
                UpdateSpotStatusLabel();
            }
        }

        private void SwitchWebCamFacing(LovePlusDokodemoSpot spot)
        {
            var devices = WebCamTexture.devices;
            if (devices == null || devices.Length <= 1) return;
            selectedWebCamIndex = (selectedWebCamIndex + 1) % devices.Length;
            webCamIndexInitialized = true;
            StopWebCam();
            StartWebCamNow(spot);
        }

        private static int SelectDefaultWebCamIndex(WebCamDevice[] devices)
        {
            if (devices == null || devices.Length == 0) return 0;
            for (var i = 0; i < devices.Length; i++)
            {
                if (!devices[i].isFrontFacing)
                    return i;
            }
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

        private static Vector2 FitInsideBox(float width, float height, float maxW, float maxH)
        {
            if (width <= 0f || height <= 0f) return new Vector2(maxW, maxH);
            var scale = Mathf.Min(maxW / width, maxH / height);
            return new Vector2(Mathf.Max(1f, width * scale), Mathf.Max(1f, height * scale));
        }

        private string ResolveSpotStatusText(LovePlusDokodemoSpot spot)
        {
            if (!string.IsNullOrWhiteSpace(statusMessage))
                return statusMessage;
            if (spot != null && !spotHasUserPhoto.Contains(spot.SpotId))
                return "示例图：点「カメラ起動」实拍或「アルバム読込」选图";
            return "已使用实景照片，可调整剪影或进入前景遮罩编辑";
        }

        private void UpdateSpotStatusLabel()
        {
            if (spotStatusLabel == null || workingCourse == null ||
                editingSpotIndex < 0 || editingSpotIndex >= workingCourse.Spots.Count)
                return;
            spotStatusLabel.text = ResolveSpotStatusText(workingCourse.Spots[editingSpotIndex]);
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

        private void LoadLocalPhotoIntoSpot(LovePlusDokodemoSpot spot)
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
                statusMessage = "请在系统相册 / 文件选择器中选取实景照片…";
                UpdateSpotStatusLabel();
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
                UpdateSpotStatusLabel();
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
                statusMessage = $"可将照片放入 {importDir} 后点击读取。";
                UpdateSpotStatusLabel();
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
                    UpdateSpotStatusLabel();
                    return;
                }
                if (workingCourse == null || editingSpotIndex < 0 || editingSpotIndex >= workingCourse.Spots.Count)
                    return;

                var rawBytes = File.ReadAllBytes(path);
                if (rawBytes == null || rawBytes.Length == 0)
                {
                    statusMessage = "所选照片为空，请重新选择 JPG 或 PNG 图片。";
                    UpdateSpotStatusLabel();
                    return;
                }
                var normalized = NormalizeImportedPhotoBytes(rawBytes, MaxImportedPhotoEdge);
                if (normalized == null || normalized.Length == 0)
                {
                    statusMessage = "无法解码所选照片，请选择 JPG 或 PNG 图片。";
                    UpdateSpotStatusLabel();
                    return;
                }
                var spot = workingCourse.Spots[editingSpotIndex];
                workingPhotos[spot.SpotId] = normalized;
                spotHasUserPhoto.Add(spot.SpotId);
                statusMessage = "已载入相册照片！可调剪影或进「前景遮罩画笔編集 ▶」";
                Render();
            }
            catch (Exception ex)
            {
                statusMessage = "载入照片失败：" + ex.Message;
                UpdateSpotStatusLabel();
            }
            finally
            {
                if (deleteAfterRead && !string.IsNullOrWhiteSpace(path))
                {
                    try { if (File.Exists(path)) File.Delete(path); }
                    catch { /* ignore temp cleanup failure */ }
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
                if (marker == 0xD9 || marker == 0xDA) break; // EOI or SOS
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

        private void ExportCourseToShareFolder(LovePlusDokodemoCourse course)
        {
            try
            {
                var shareDir = Path.Combine(store.RootDirectory, "shared");
                Directory.CreateDirectory(shareDir);
                var safeName = string.Concat((course.Title ?? "course").Where(ch => !Path.GetInvalidFileNameChars().Contains(ch)));
                if (string.IsNullOrWhiteSpace(safeName)) safeName = "course";
                var outPath = Path.Combine(shareDir, $"{safeName}_{course.CourseId.Substring(0, 6)}.lpdate");
                File.WriteAllBytes(outPath, store.ExportCoursePackageBytes(course.CourseId));
                statusMessage = $"已导出分享文件：{Path.GetFileName(outPath)}（位于 dokodemo-date/shared/）";
            }
            catch (Exception ex)
            {
                statusMessage = "导出失败：" + ex.Message;
            }
            Render();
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
                statusMessage = $"已从 dokodemo-date/shared/ 导入 {count} 条分享路线。";
                showReceivedTab = true;
                receivedPageIndex = Math.Max(0, (store.GetReceivedCourses().Count - 1) / CoursesPerPage);
                Render();
                return;
            }

            if (store.TryImport3dsExtData(shareDir, out _, out _, out var extMsg))
            {
                statusMessage = extMsg;
                showReceivedTab = true;
                receivedPageIndex = Math.Max(0, (store.GetReceivedCourses().Count - 1) / CoursesPerPage);
                Render();
                return;
            }

            statusMessage = "可将 .lpdate 路线包或 3DS LP_NET_DATEEDIT 目录放入 dokodemo-date/shared/ 后点击导入。";
            Render();
        }

        private void ImportSinglePath(string path)
        {
            try
            {
                if (path.EndsWith(".lpdate", StringComparison.OrdinalIgnoreCase))
                {
                    var imported = store.ImportCoursePackageBytes(File.ReadAllBytes(path), markAsReceived: true);
                    statusMessage = $"已导入路线「{imported.Title}」。";
                    showReceivedTab = true;
                    receivedPageIndex = Math.Max(0, (store.GetReceivedCourses().Count - 1) / CoursesPerPage);
                }
                else if (store.TryImport3dsExtData(path, out _, out _, out var msg))
                {
                    statusMessage = msg;
                    showReceivedTab = true;
                    receivedPageIndex = Math.Max(0, (store.GetReceivedCourses().Count - 1) / CoursesPerPage);
                }
                else
                {
                    statusMessage = msg;
                }
            }
            catch (Exception ex)
            {
                statusMessage = "导入失败：" + ex.Message;
            }
            Render();
        }

        internal void HandleMaskPointerDown(Vector2 normalizedUv)
        {
            if (activeMaskCanvas == null || workingCourse == null) return;
            var px = ToMaskPixel(normalizedUv);
            var spot = workingCourse.Spots[editingSpotIndex];
            var radius = BrushRadii[activeBrushSizeIndex];
            if (activeTool == MaskPaintTool.Bucket)
            {
                activeMaskCanvas.FloodFill(px.x, px.y, erase: false, recordUndo: true);
                RefreshMaskOverlayTexture(spot);
                return;
            }
            activeMaskCanvas.PushUndoSnapshot();
            dragStartPixel = px;
            lastDragPixel = px;
            if (activeTool == MaskPaintTool.Pen || activeTool == MaskPaintTool.Eraser)
            {
                activeMaskCanvas.PaintDisc(px.x, px.y, radius, erase: activeTool == MaskPaintTool.Eraser);
                RefreshMaskOverlayTexture(spot);
            }
        }

        internal void HandleMaskPointerDrag(Vector2 normalizedUv)
        {
            if (activeMaskCanvas == null || !lastDragPixel.HasValue) return;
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
                RefreshMaskOverlayTexture(workingCourse.Spots[editingSpotIndex]);
            }
            else
            {
                lastDragPixel = px;
            }
        }

        internal void HandleMaskPointerUp(Vector2 normalizedUv)
        {
            if (activeMaskCanvas == null || !dragStartPixel.HasValue) return;
            var start = dragStartPixel.Value;
            var end = ToMaskPixel(normalizedUv);
            var spot = workingCourse.Spots[editingSpotIndex];
            switch (activeTool)
            {
                case MaskPaintTool.Line:
                    activeMaskCanvas.DrawLine(start.x, start.y, end.x, end.y, BrushRadii[activeBrushSizeIndex], erase: false, recordUndo: false);
                    RefreshMaskOverlayTexture(spot);
                    break;
                case MaskPaintTool.Rect:
                    activeMaskCanvas.FillRect(start.x, start.y, end.x, end.y, erase: false, recordUndo: false);
                    RefreshMaskOverlayTexture(spot);
                    break;
                case MaskPaintTool.Ellipse:
                    activeMaskCanvas.FillEllipse(start.x, start.y, end.x, end.y, erase: false, recordUndo: false);
                    RefreshMaskOverlayTexture(spot);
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

        private void RefreshSpotPreviewTextures(LovePlusDokodemoSpot spot)
        {
            EnsureSpotHasPhoto(spot);
            if (!workingPhotos.TryGetValue(spot.SpotId, out var bytes) || bytes == null) return;
            if (previewPhotoTex == null)
                previewPhotoTex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            previewPhotoTex.LoadImage(bytes, false);
        }

        private void RefreshMaskOverlayTexture(LovePlusDokodemoSpot spot)
        {
            if (activeMaskCanvas == null) return;
            var w = activeMaskCanvas.Width;
            var h = activeMaskCanvas.Height;
            if (previewOverlayTex == null || previewOverlayTex.width != w || previewOverlayTex.height != h)
            {
                if (previewOverlayTex != null) Destroy(previewOverlayTex);
                previewOverlayTex = new Texture2D(w, h, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp,
                };
            }

            var colors = new Color32[w * h];
            for (var y = 0; y < h; y++)
            {
                var maskRow = (h - 1 - y) * w;
                var texRow = y * w;
                for (var x = 0; x < w; x++)
                {
                    var fg = activeMaskCanvas.Pixels[maskRow + x] != 0;
                    if (fg)
                        colors[texRow + x] = new Color32(0, 200, 225, 145);
                    else if (showSilhouetteInMask && IsInsideHeroineSilhouette(spot.GuideId, spot.PoseIndex, x / (float)w, y / (float)h))
                        colors[texRow + x] = new Color32(255, 110, 165, 95);
                    else
                        colors[texRow + x] = new Color32(0, 0, 0, 0);
                }
            }
            previewOverlayTex.SetPixels32(colors);
            previewOverlayTex.Apply(false, false);
            UpdateMaskStatsLabel();
        }

        private void UpdateMaskStatsLabel()
        {
            if (maskStatsLabel == null) return;
            var fgPct = activeMaskCanvas != null
                ? (100f * activeMaskCanvas.CountForegroundPixels() / Math.Max(1, activeMaskCanvas.Pixels.Length))
                : 0f;
            maskStatsLabel.text = $"青色涂抹区（{fgPct:F1}%）将在3D渲染与拍照时遮挡在女友前方";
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
                        ? new Color32(255, 85, 150, 225)
                        : new Color32(255, 155, 195, 70);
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
            var centerX = 0.5f + ((guideId % 3 == 1) ? 0f : (guideId % 3 == 2 ? -0.11f : 0.11f));
            var headY = standing ? 0.74f : 0.63f;
            var headR = guideId <= 3 ? 0.115f : 0.085f;
            var dx = (nx - centerX) * 1.25f;
            var dy = ny - headY;
            if (dx * dx + dy * dy <= headR * headR)
                return true;
            // Shoulders & torso silhouette
            var bodyTop = headY - headR * 0.85f;
            var bodyBottom = standing ? 0.05f : 0.14f;
            if (ny >= bodyBottom && ny <= bodyTop)
            {
                var t = (bodyTop - ny) / Math.Max(0.05f, bodyTop - bodyBottom);
                var halfW = Mathf.Lerp(headR * 1.15f, standing ? headR * 1.65f : headR * 1.85f, t);
                if (Mathf.Abs(nx - centerX) <= halfW)
                    return true;
            }
            // Dining table / Umbrella guide accents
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
                1 => new Color(0.68f, 0.85f, 0.98f), // Spring
                2 => new Color(0.32f, 0.69f, 0.96f), // Summer
                3 => new Color(0.94f, 0.64f, 0.42f), // Autumn sunset
                _ => new Color(0.75f, 0.83f, 0.92f), // Winter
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
                    // Foreground bench/railing on lower-left so mask painting has a clear visual anchor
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

        private void DestroyPreviewTextures()
        {
            if (previewPhotoTex != null) { SafeDestroy(previewPhotoTex); previewPhotoTex = null; }
            if (previewOverlayTex != null) { SafeDestroy(previewOverlayTex); previewOverlayTex = null; }
            if (previewSilhouetteTex != null) { SafeDestroy(previewSilhouetteTex); previewSilhouetteTex = null; }
        }

        private GameObject CreateCardPanel(Transform parent, string name, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            go.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.88f);
            return go;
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
            label.font = uiFont;
            label.fontSize = fontSize;
            label.fontStyle = style;
            label.alignment = anchor;
            label.color = new Color(0.22f, 0.16f, 0.24f, 1f);
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.text = text;
            return label;
        }

        private Button CreateButton(
            Transform parent,
            string name,
            string label,
            Vector2 pos,
            Vector2 size,
            Action onClick,
            bool highlighted = false)
        {
            var btn = LovePlusTexturedButton.Create(parent, uiFont, name, label, pos, size, onClick, fontSize: 9);
            if (highlighted && btn.targetGraphic != null)
                btn.targetGraphic.color = new Color(1f, 0.86f, 0.93f, 1f);
            return btn;
        }

        private InputField CreateInputField(
            Transform parent,
            string name,
            string initialValue,
            Vector2 pos,
            Vector2 size,
            Action<string> onChanged)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(InputField));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            go.GetComponent<Image>().color = Color.white;

            var txtGo = new GameObject("Text", typeof(RectTransform), typeof(Text));
            txtGo.transform.SetParent(go.transform, false);
            var txtRt = (RectTransform)txtGo.transform;
            txtRt.anchorMin = Vector2.zero;
            txtRt.anchorMax = Vector2.one;
            txtRt.offsetMin = new Vector2(4f, 1f);
            txtRt.offsetMax = new Vector2(-4f, -1f);
            var txt = txtGo.GetComponent<Text>();
            txt.font = uiFont;
            txt.fontSize = 9;
            txt.alignment = TextAnchor.MiddleLeft;
            txt.color = new Color(0.18f, 0.14f, 0.20f, 1f);

            var input = go.GetComponent<InputField>();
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
