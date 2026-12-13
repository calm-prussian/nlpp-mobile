using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LovePlus.Content;
using LovePlus.Demo;
using LovePlus.Models;
using LovePlus.Scenario;
using LovePlus.StoryReview;
using LovePlus.UiAnimation;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Debugging
{
    [DisallowMultipleComponent]
    public sealed class LovePlusDebugBootstrap : MonoBehaviour
    {
        private const int ToolbarColumns = 4;
        private const float ToolbarButtonHeight = 40f;
        private const float ToolbarGap = 4f;
        private static readonly Color CanvasColor = Hex("F4F5F2");
        private static readonly Color HeaderColor = Hex("202522");
        private static readonly Color InkColor = Hex("1A1E1C");
        private static readonly Color MutedColor = Hex("626A66");
        private static readonly Color LineColor = Hex("D3D8D4");
        private static readonly Color GoodColor = Hex("137A52");
        private static readonly Color WarningColor = Hex("AA6A00");
        private static readonly Color ErrorColor = Hex("B72D37");

        private Font font;
        private Text summaryText;
        private Text rootText;
        private Text noticeText;
        private RectTransform scanProgressFill;
        private Image scanProgressFillImage;
        private RectTransform listContent;
        private RectTransform contentPageRoot;
        private Button rescanButton;
        private Button exportButton;
        private Button scenarioButton;
        private Button backgroundButton;
        private Button audioButton;
        private Button modelButton;
        private Button performanceButton;
        private Button uiAnimationButton;
        private LovePlusScenarioPlayerPage scenarioPage;
        private LovePlusBackgroundDebugPage backgroundPage;
        private LovePlusAudioDebugPage audioPage;
        private LovePlusModelDebugPage modelPage;
        private LovePlusPerformanceDebugPage performancePage;
        private LovePlusUiAnimationDebugPage uiAnimationPage;
        private LovePlusStoryRouteAuditPage storyRoutePage;
        private Task<LovePlusContentScanResult> scanTask;
        private LovePlusContentScanProgress scanProgress;
        private LovePlusContentScanResult latestScan;
        private float listHeight;

        private void Awake()
        {
            Application.runInBackground = true;
            Application.targetFrameRate = 60;
            font = Resources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular");
            if (font == null)
            {
                font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            }
            CreateEventSystem();
            CreateInterface();
            StartScan();
        }

        private void Update()
        {
            if (scanTask == null)
            {
                return;
            }
            if (!scanTask.IsCompleted)
            {
                RenderScanProgress(Volatile.Read(ref scanProgress));
                return;
            }
            var completed = scanTask;
            scanTask = null;
            if (completed.IsFaulted)
            {
                SetControlsEnabled(true);
                var exception = completed.Exception?.GetBaseException();
                noticeText.text = "SCAN FAILED  " + (exception?.Message ?? "Unknown error");
                noticeText.color = ErrorColor;
                UnityEngine.Debug.LogException(exception ?? new InvalidOperationException("Content scan failed."));
                return;
            }
            latestScan = completed.Result;
            SetControlsEnabled(true);
            RenderScan(latestScan);
        }

        private void StartScan()
        {
            if (scanTask != null)
            {
                return;
            }
            var root = LovePlusExternalContentRoot.DefaultPath;
            summaryText.text = "SCANNING CONTENT...";
            summaryText.color = WarningColor;
            rootText.text = root;
            noticeText.text = "Reading catalog and verifying changed files";
            noticeText.color = MutedColor;
            Volatile.Write(ref scanProgress, null);
            SetScanProgressBar(0f, WarningColor);
            ClearChildren(listContent);
            listHeight = 0f;
            listContent.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 0f);
            SetControlsEnabled(false);
            scanTask = Task.Run(() => LovePlusExternalContentScanner.Scan(
                root,
                true,
                progress => Volatile.Write(ref scanProgress, progress)));
        }

        private void RenderScanProgress(LovePlusContentScanProgress progress)
        {
            if (progress == null)
            {
                SetScanProgressBar(0f, WarningColor);
                return;
            }
            var normalized = Mathf.Clamp01((float)(progress.Percentage / 100d));
            SetScanProgressBar(normalized, WarningColor);
            summaryText.text =
                $"SCANNING CONTENT  {progress.Percentage:0.0}%";
            summaryText.color = WarningColor;
            var stage = ScanStageText(progress.Stage);
            var current = CompactPath(progress.CurrentRelativePath, 66);
            noticeText.text =
                $"{stage}  {progress.CompletedFileCount}/{progress.TotalFileCount} files  " +
                $"{FormatBytes(progress.CompletedBytes)}/{FormatBytes(progress.TotalBytes)}  " +
                $"{progress.CachedFileCount} cached" +
                (string.IsNullOrEmpty(current) ? string.Empty : "\n" + current);
            noticeText.color = MutedColor;
        }

        private void RenderScan(LovePlusContentScanResult scan)
        {
            rootText.text = scan.RootPath;
            ClearChildren(listContent);
            listHeight = 0f;
            listContent.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 0f);
            if (scan.Status == LovePlusContentScanStatus.InvalidCatalog ||
                scan.Status == LovePlusContentScanStatus.VersionMismatch)
            {
                summaryText.text = scan.Status == LovePlusContentScanStatus.VersionMismatch
                    ? "CONTENT VERSION MISMATCH"
                    : "CONTENT NOT READY";
                summaryText.color = ErrorColor;
                noticeText.text = scan.Status == LovePlusContentScanStatus.VersionMismatch
                    ? "This content pack targets a different Debug Runner version."
                    : "Catalog missing or invalid. Copy the M1 content pack, then rescan.";
                noticeText.color = ErrorColor;
                AddIssueRow("CATALOG", scan.CatalogError, ErrorColor);
                return;
            }

            var available = scan.Status == LovePlusContentScanStatus.Available;
            SetScanProgressBar(
                scan.Files.Count == 0
                    ? 0f
                    : Mathf.Clamp01(scan.AvailableFileCount / (float)scan.Files.Count),
                available ? GoodColor : ErrorColor);
            summaryText.text = available
                ? $"CONTENT READY  {scan.ContentVersion}"
                : $"CONTENT HAS {scan.IssueCount} ISSUE{(scan.IssueCount == 1 ? string.Empty : "S")}";
            summaryText.color = available ? GoodColor : ErrorColor;
            noticeText.text =
                $"{scan.AvailableFileCount}/{scan.Files.Count} files verified  " +
                $"{scan.ScannedAtUtc:yyyy-MM-dd HH:mm:ss} UTC";
            noticeText.color = MutedColor;

            foreach (var package in scan.Packages)
            {
                AddPackageRow(package);
                foreach (var file in package.Files)
                {
                    if (scan.Files.Count <= 6 ||
                        file.Status != LovePlusContentFileStatus.Available)
                    {
                        AddFileRow(file);
                    }
                }
            }
            UnityEngine.Debug.Log(
                $"LOVEPLUS_CONTENT_ROWS_RENDERED: packages={scan.Packages.Count}, " +
                $"files={scan.Files.Count}, rows={listContent.childCount}, height={listHeight}");
        }

        private void ExportLog()
        {
            if (latestScan == null)
            {
                noticeText.text = "No completed scan to export";
                noticeText.color = WarningColor;
                return;
            }
            try
            {
                var directory = Path.Combine(Application.persistentDataPath, "LovePlusDebugLogs");
                Directory.CreateDirectory(directory);
                var path = Path.Combine(
                    directory,
                    "content-scan-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + ".json");
                var document = new
                {
                    schema = "loveplus-content-scan-report-v1",
                    rootPath = latestScan.RootPath,
                    contentVersion = latestScan.ContentVersion,
                    status = StatusText(latestScan.Status),
                    catalogError = latestScan.CatalogError,
                    scannedAtUtc = latestScan.ScannedAtUtc.ToString("O"),
                    packages = latestScan.Packages.Select(package => new
                    {
                        id = package.Id,
                        status = StatusText(package.Status),
                        dependencies = package.Dependencies,
                        files = package.Files.Select(file => new
                        {
                            id = file.FileId,
                            path = file.RelativePath,
                            status = StatusText(file.Status),
                            expectedSize = file.ExpectedSize,
                            actualSize = file.ActualSize,
                            expectedSha256 = file.ExpectedSha256,
                            actualSha256 = file.ActualSha256,
                            hashCameFromCache = file.HashCameFromCache
                        })
                    })
                };
                File.WriteAllText(
                    path,
                    JsonConvert.SerializeObject(document, Formatting.Indented) + "\n");
                noticeText.text = "EXPORTED  " + path;
                noticeText.color = GoodColor;
                UnityEngine.Debug.Log("LOVEPLUS_CONTENT_SCAN_EXPORTED: " + path);
            }
            catch (Exception exception) when (
                exception is IOException || exception is UnauthorizedAccessException)
            {
                noticeText.text = "EXPORT FAILED  " + exception.Message;
                noticeText.color = ErrorColor;
            }
        }

        private void CreateInterface()
        {
            var canvasObject = new GameObject(
                "LovePlus Debug Canvas",
                typeof(Canvas),
                typeof(CanvasScaler),
                typeof(GraphicRaycaster));
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(360f, 640f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            var backdrop = CreateRect("Backdrop", canvasObject.transform);
            Stretch(backdrop);
            AddImage(backdrop.gameObject, CanvasColor);

            var safeArea = CreateRect("Safe Area", canvasObject.transform);
            Stretch(safeArea);
            safeArea.gameObject.AddComponent<LovePlusSafeArea>();

            contentPageRoot = CreateRect("Content Page", safeArea);
            Stretch(contentPageRoot);

            var header = CreateRect("Header", contentPageRoot);
            Anchor(header, 0f, 1f, 1f, 1f, 0f, -64f, 0f, 0f);
            AddImage(header.gameObject, HeaderColor);
            var title = CreateText("Title", header, "LOVEPLUS DEBUG", 19, Color.white, FontStyle.Bold);
            Anchor(title.rectTransform, 0f, 0f, 1f, 1f, 18f, 4f, -18f, -18f);
            title.alignment = TextAnchor.MiddleLeft;
            var milestone = CreateText("Milestone", header, "DEBUG TOOL SUITE", 10, Hex("9ED6BD"), FontStyle.Bold);
            Anchor(milestone.rectTransform, 0f, 0f, 1f, 1f, 18f, 34f, -18f, -5f);
            milestone.alignment = TextAnchor.MiddleLeft;

            var statusArea = CreateRect("Content Summary", contentPageRoot);
            Anchor(statusArea, 0f, 1f, 1f, 1f, 18f, -150f, -18f, -72f);
            summaryText = CreateText("Summary", statusArea, "SCANNING CONTENT...", 17, WarningColor, FontStyle.Bold);
            Anchor(summaryText.rectTransform, 0f, 1f, 1f, 1f, 0f, -34f, 0f, 0f);
            summaryText.alignment = TextAnchor.MiddleLeft;
            rootText = CreateText("Root", statusArea, LovePlusExternalContentRoot.DefaultPath, 10, MutedColor);
            Anchor(rootText.rectTransform, 0f, 0f, 1f, 1f, 0f, 10f, 0f, -35f);
            rootText.alignment = TextAnchor.UpperLeft;
            rootText.horizontalOverflow = HorizontalWrapMode.Wrap;
            var progressTrack = CreateRect("Scan Progress Track", statusArea);
            Anchor(progressTrack, 0f, 0f, 1f, 0f, 0f, 0f, 0f, 8f);
            AddImage(progressTrack.gameObject, Hex("D9DFDB"));
            var progressFill = CreateRect("Scan Progress Fill", progressTrack);
            progressFill.anchorMin = Vector2.zero;
            progressFill.anchorMax = new Vector2(0f, 1f);
            progressFill.offsetMin = Vector2.zero;
            progressFill.offsetMax = Vector2.zero;
            scanProgressFill = progressFill;
            scanProgressFillImage = AddImage(progressFill.gameObject, WarningColor);

            const int toolbarButtonCount = 8;
            var toolbarRows = (toolbarButtonCount + ToolbarColumns - 1) / ToolbarColumns;
            var toolbarHeight = toolbarRows * ToolbarButtonHeight +
                (toolbarRows - 1) * ToolbarGap;
            const float toolbarTop = 158f;
            var toolbarBottom = toolbarTop + toolbarHeight;
            var toolbar = CreateRect("Toolbar", contentPageRoot);
            Anchor(toolbar, 0f, 1f, 1f, 1f, 18f, -toolbarBottom, -18f, -toolbarTop);
            rescanButton = CreateButton("Rescan", toolbar, "SCAN", 0, true, StartScan);
            exportButton = CreateButton("Export", toolbar, "EXPORT", 1, false, ExportLog);
            scenarioButton = CreateButton(
                "Scenarios", toolbar, "SBIN2", 2, false, ShowScenarioPage);
            backgroundButton = CreateButton(
                "Backgrounds", toolbar, "BG", 3, false, ShowBackgroundPage);
            audioButton = CreateButton(
                "Audio", toolbar, "AUDIO", 4, false, ShowAudioPage);
            modelButton = CreateButton(
                "Models", toolbar, "MODEL", 5, false, ShowModelPage);
            performanceButton = CreateButton(
                "Performance", toolbar, "ANIM", 6, false, ShowPerformancePage);
            uiAnimationButton = CreateButton(
                "UI Animation", toolbar, "UI", 7, false, ShowUiAnimationPage);
            var divider = CreateRect("Divider", contentPageRoot);
            Anchor(divider, 0f, 1f, 1f, 1f, 18f, -toolbarBottom - 9f, -18f, -toolbarBottom - 8f);
            AddImage(divider.gameObject, LineColor);

            var listRegion = CreateRect("Status List", contentPageRoot);
            Anchor(listRegion, 0f, 0f, 1f, 1f, 0f, 48f, 0f, -toolbarBottom - 18f);
            var listTouchTarget = AddImage(listRegion.gameObject, Color.clear);
            listTouchTarget.raycastTarget = true;
            listRegion.gameObject.AddComponent<RectMask2D>();
            var listScroll = listRegion.gameObject.AddComponent<ScrollRect>();
            listScroll.viewport = listRegion;
            listScroll.horizontal = false;
            listScroll.vertical = true;
            listScroll.movementType = ScrollRect.MovementType.Clamped;
            listScroll.scrollSensitivity = 34f;
            listContent = CreateRect("Content", listRegion);
            listContent.anchorMin = new Vector2(0f, 1f);
            listContent.anchorMax = new Vector2(1f, 1f);
            listContent.pivot = new Vector2(0.5f, 1f);
            listContent.anchoredPosition = Vector2.zero;
            listContent.sizeDelta = new Vector2(-36f, 0f);
            listScroll.content = listContent;

            var footer = CreateRect("Footer", contentPageRoot);
            Anchor(footer, 0f, 0f, 1f, 0f, 18f, 0f, -18f, 48f);
            noticeText = CreateText(
                "Notice",
                footer,
                "Reading catalog and verifying changed files",
                10,
                MutedColor);
            Stretch(noticeText.rectTransform);
            noticeText.alignment = TextAnchor.MiddleLeft;
            noticeText.horizontalOverflow = HorizontalWrapMode.Wrap;

            var scenarioRoot = CreateRect("Scenario Player Page", safeArea);
            Stretch(scenarioRoot);
            scenarioPage = scenarioRoot.gameObject.AddComponent<LovePlusScenarioPlayerPage>();
            scenarioPage.Initialize(font, ShowContentPage, ShowStoryRoutePage);
            scenarioRoot.gameObject.SetActive(false);

            var backgroundRoot = CreateRect("Background Debug Page", safeArea);
            Stretch(backgroundRoot);
            backgroundPage = backgroundRoot.gameObject.AddComponent<LovePlusBackgroundDebugPage>();
            backgroundPage.Initialize(font, ShowContentPage);
            backgroundRoot.gameObject.SetActive(false);

            var audioRoot = CreateRect("Audio Debug Page", safeArea);
            Stretch(audioRoot);
            audioPage = audioRoot.gameObject.AddComponent<LovePlusAudioDebugPage>();
            audioPage.Initialize(font, ShowContentPage);
            audioRoot.gameObject.SetActive(false);

            var modelRoot = CreateRect("Model Debug Page", safeArea);
            Stretch(modelRoot);
            modelPage = modelRoot.gameObject.AddComponent<LovePlusModelDebugPage>();
            modelPage.Initialize(font, ShowContentPage);
            modelRoot.gameObject.SetActive(false);

            var performanceRoot = CreateRect("Performance Debug Page", safeArea);
            Stretch(performanceRoot);
            performancePage = performanceRoot.gameObject.AddComponent<LovePlusPerformanceDebugPage>();
            performancePage.Initialize(font, ShowContentPage);
            performanceRoot.gameObject.SetActive(false);

            var uiAnimationRoot = CreateRect("UI Animation Debug Page", safeArea);
            Stretch(uiAnimationRoot);
            uiAnimationPage = uiAnimationRoot.gameObject.AddComponent<LovePlusUiAnimationDebugPage>();
            uiAnimationPage.Initialize(font, ShowContentPage);
            uiAnimationRoot.gameObject.SetActive(false);

            var storyRouteRoot = CreateRect("Story Route Audit Page", safeArea);
            Stretch(storyRouteRoot);
            storyRoutePage = storyRouteRoot.gameObject.AddComponent<LovePlusStoryRouteAuditPage>();
            storyRoutePage.Initialize(font, ShowScenarioPage, OpenStoryRouteObject);
            storyRouteRoot.gameObject.SetActive(false);
        }

        private void ShowScenarioPage()
        {
            if (latestScan == null || latestScan.Status != LovePlusContentScanStatus.Available)
            {
                noticeText.text = "Scenario Player requires a verified M2 content pack";
                noticeText.color = ErrorColor;
                return;
            }
            contentPageRoot.gameObject.SetActive(false);
            backgroundPage.gameObject.SetActive(false);
            audioPage.gameObject.SetActive(false);
            modelPage.gameObject.SetActive(false);
            performancePage.gameObject.SetActive(false);
            uiAnimationPage.gameObject.SetActive(false);
            storyRoutePage.gameObject.SetActive(false);
            scenarioPage.gameObject.SetActive(true);
            scenarioPage.Show(latestScan);
        }

        private void ShowBackgroundPage()
        {
            if (latestScan?.FindPackage(LovePlusBackgroundContentLibrary.DataPackageId)?.Status !=
                LovePlusContentPackageStatus.Available)
            {
                noticeText.text = "Background Viewer requires verified M4 background data";
                noticeText.color = ErrorColor;
                return;
            }
            contentPageRoot.gameObject.SetActive(false);
            scenarioPage.gameObject.SetActive(false);
            audioPage.gameObject.SetActive(false);
            modelPage.gameObject.SetActive(false);
            performancePage.gameObject.SetActive(false);
            uiAnimationPage.gameObject.SetActive(false);
            storyRoutePage.gameObject.SetActive(false);
            backgroundPage.gameObject.SetActive(true);
            backgroundPage.Show(latestScan);
        }

        private void ShowAudioPage()
        {
            if (latestScan?.FindPackage(LovePlusAudioContentLibrary.DataPackageId)?.Status !=
                LovePlusContentPackageStatus.Available)
            {
                noticeText.text = "Audio Player requires verified M5 audio data";
                noticeText.color = ErrorColor;
                return;
            }
            contentPageRoot.gameObject.SetActive(false);
            scenarioPage.gameObject.SetActive(false);
            backgroundPage.gameObject.SetActive(false);
            modelPage.gameObject.SetActive(false);
            performancePage.gameObject.SetActive(false);
            uiAnimationPage.gameObject.SetActive(false);
            storyRoutePage.gameObject.SetActive(false);
            audioPage.gameObject.SetActive(true);
            audioPage.Show(latestScan);
        }

        private void ShowModelPage()
        {
            if (latestScan?.FindPackage(LovePlusModelDebugLibrary.PackageId)?.Status !=
                LovePlusContentPackageStatus.Available)
            {
                noticeText.text = "Model Lab requires verified M6 baseline models";
                noticeText.color = ErrorColor;
                return;
            }
            contentPageRoot.gameObject.SetActive(false);
            scenarioPage.gameObject.SetActive(false);
            backgroundPage.gameObject.SetActive(false);
            audioPage.gameObject.SetActive(false);
            performancePage.gameObject.SetActive(false);
            uiAnimationPage.gameObject.SetActive(false);
            storyRoutePage.gameObject.SetActive(false);
            modelPage.gameObject.SetActive(true);
            modelPage.Show(latestScan);
        }

        private void ShowPerformancePage()
        {
            if (latestScan?.FindPackage(LovePlusPerformanceLibrary.PackageId)?.Status !=
                LovePlusContentPackageStatus.Available)
            {
                noticeText.text = "Performance Lab requires verified M7 motion and fashion data";
                noticeText.color = ErrorColor;
                return;
            }
            contentPageRoot.gameObject.SetActive(false);
            scenarioPage.gameObject.SetActive(false);
            backgroundPage.gameObject.SetActive(false);
            audioPage.gameObject.SetActive(false);
            modelPage.gameObject.SetActive(false);
            uiAnimationPage.gameObject.SetActive(false);
            storyRoutePage.gameObject.SetActive(false);
            performancePage.gameObject.SetActive(true);
            performancePage.Show(latestScan);
        }

        private void ShowUiAnimationPage()
        {
            if (latestScan?.FindPackage(LovePlusUiAnimationLibrary.PackageId)?.Status !=
                LovePlusContentPackageStatus.Available)
            {
                noticeText.text = "UI Animation Player requires verified M8 TCLYT/BCLAN data";
                noticeText.color = ErrorColor;
                return;
            }
            contentPageRoot.gameObject.SetActive(false);
            scenarioPage.gameObject.SetActive(false);
            backgroundPage.gameObject.SetActive(false);
            audioPage.gameObject.SetActive(false);
            modelPage.gameObject.SetActive(false);
            performancePage.gameObject.SetActive(false);
            storyRoutePage.gameObject.SetActive(false);
            uiAnimationPage.gameObject.SetActive(true);
            uiAnimationPage.Show(latestScan);
        }

        private void ShowStoryRoutePage()
        {
            if (latestScan?.FindPackage(LovePlusStoryRouteAuditLibrary.PackageId)?.Status !=
                LovePlusContentPackageStatus.Available)
            {
                noticeText.text = "Route Review requires verified M9 audit data";
                noticeText.color = ErrorColor;
                return;
            }
            contentPageRoot.gameObject.SetActive(false);
            scenarioPage.gameObject.SetActive(false);
            backgroundPage.gameObject.SetActive(false);
            audioPage.gameObject.SetActive(false);
            modelPage.gameObject.SetActive(false);
            performancePage.gameObject.SetActive(false);
            uiAnimationPage.gameObject.SetActive(false);
            storyRoutePage.gameObject.SetActive(true);
            storyRoutePage.Show(latestScan);
        }

        private void OpenStoryRouteObject(int objectIndex)
        {
            if (latestScan?.FindPackage(
                    LovePlusStoryRouteAuditLibrary.ScenarioPackageId)?.Status !=
                LovePlusContentPackageStatus.Available)
            {
                return;
            }
            storyRoutePage.gameObject.SetActive(false);
            scenarioPage.gameObject.SetActive(true);
            scenarioPage.OpenStoryRouteObject(latestScan, objectIndex);
        }

        private void ShowContentPage()
        {
            scenarioPage.gameObject.SetActive(false);
            backgroundPage.gameObject.SetActive(false);
            audioPage.gameObject.SetActive(false);
            modelPage.gameObject.SetActive(false);
            performancePage.gameObject.SetActive(false);
            uiAnimationPage.gameObject.SetActive(false);
            storyRoutePage.gameObject.SetActive(false);
            contentPageRoot.gameObject.SetActive(true);
        }

        private void AddPackageRow(LovePlusContentPackageResult package)
        {
            var available = package.Status == LovePlusContentPackageStatus.Available;
            var dependencies = package.Dependencies.Count == 0
                ? "no dependencies"
                : "requires " + string.Join(", ", package.Dependencies);
            AddStatusRow(
                "Package " + package.Id,
                available ? "READY" : StatusText(package.Status).ToUpperInvariant(),
                $"{package.Files.Count} files  {dependencies}",
                available ? GoodColor : ErrorColor,
                true,
                56f);
        }

        private void AddFileRow(LovePlusContentFileResult file)
        {
            var available = file.Status == LovePlusContentFileStatus.Available;
            var detail = file.RelativePath;
            if (!available)
            {
                detail += $"  expected {FormatBytes(file.ExpectedSize)}";
                if (file.ActualSize.HasValue)
                {
                    detail += $", actual {FormatBytes(file.ActualSize.Value)}";
                }
            }
            AddStatusRow(
                file.FileId,
                available ? "OK" : StatusText(file.Status).ToUpperInvariant(),
                detail,
                available ? GoodColor : ErrorColor,
                false,
                52f);
        }

        private void AddIssueRow(string title, string detail, Color color)
        {
            AddStatusRow(title, "ERROR", detail ?? "Unknown catalog error", color, true, 80f);
        }

        private void AddStatusRow(
            string title,
            string badge,
            string detail,
            Color accent,
            bool strong,
            float height)
        {
            var row = CreateRect(title, listContent);
            row.anchorMin = new Vector2(0f, 1f);
            row.anchorMax = new Vector2(1f, 1f);
            row.pivot = new Vector2(0.5f, 1f);
            row.anchoredPosition = new Vector2(0f, -listHeight);
            row.sizeDelta = new Vector2(0f, height);
            listHeight += height + 1f;
            listContent.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, listHeight);
            AddImage(row.gameObject, strong ? Hex("E8ECE8") : Color.white);
            var stripe = CreateRect("Status", row);
            Anchor(stripe, 0f, 0f, 0f, 1f, 0f, 0f, 4f, 0f);
            AddImage(stripe.gameObject, accent);
            var headingSize = strong && title.Length > 28 ? 10 : strong ? 13 : 12;
            var heading = CreateText("Name", row, title, headingSize, InkColor, strong ? FontStyle.Bold : FontStyle.Normal);
            Anchor(heading.rectTransform, 0f, 1f, 0.82f, 1f, 14f, -26f, 0f, -5f);
            heading.alignment = TextAnchor.MiddleLeft;
            var badgeText = CreateText("Badge", row, badge, 9, accent, FontStyle.Bold);
            Anchor(badgeText.rectTransform, 0.8f, 1f, 1f, 1f, 0f, -26f, -10f, -5f);
            badgeText.alignment = TextAnchor.MiddleRight;
            var detailText = CreateText("Detail", row, detail, 9, MutedColor);
            Anchor(detailText.rectTransform, 0f, 0f, 1f, 1f, 14f, 4f, -10f, -28f);
            detailText.alignment = TextAnchor.UpperLeft;
            detailText.horizontalOverflow = HorizontalWrapMode.Wrap;
        }

        private Button CreateButton(
            string name,
            Transform parent,
            string label,
            int index,
            bool primary,
            UnityEngine.Events.UnityAction action)
        {
            var rect = CreateRect(name, parent);
            var column = index % ToolbarColumns;
            var row = index / ToolbarColumns;
            rect.anchorMin = new Vector2(column / (float)ToolbarColumns, 1f);
            rect.anchorMax = new Vector2((column + 1f) / ToolbarColumns, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            var top = row * (ToolbarButtonHeight + ToolbarGap);
            rect.offsetMin = new Vector2(
                column == 0 ? 0f : ToolbarGap * 0.5f,
                -top - ToolbarButtonHeight);
            rect.offsetMax = new Vector2(
                column == ToolbarColumns - 1 ? 0f : -ToolbarGap * 0.5f,
                -top);
            var image = AddImage(rect.gameObject, Color.white);
            image.raycastTarget = true;
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(action);
            var colors = button.colors;
            colors.normalColor = primary ? HeaderColor : Hex("E0E5E1");
            colors.highlightedColor = primary ? Hex("343C38") : Hex("CED5D0");
            colors.pressedColor = primary ? Hex("111411") : Hex("BAC3BD");
            colors.selectedColor = colors.highlightedColor;
            colors.disabledColor = Hex("C7CBC8");
            button.colors = colors;
            var text = CreateText(
                "Label",
                rect,
                label,
                label.Length > 9 ? 8 : 11,
                primary ? Color.white : InkColor,
                FontStyle.Bold);
            Stretch(text.rectTransform);
            text.alignment = TextAnchor.MiddleCenter;
            return button;
        }

        private void SetControlsEnabled(bool enabled)
        {
            rescanButton.interactable = enabled;
            exportButton.interactable = enabled && latestScan != null;
            if (scenarioButton != null)
            {
                scenarioButton.interactable = enabled &&
                    latestScan?.Status == LovePlusContentScanStatus.Available;
            }
            if (backgroundButton != null)
            {
                backgroundButton.interactable = enabled &&
                    latestScan?.FindPackage(LovePlusBackgroundContentLibrary.DataPackageId)?.Status ==
                    LovePlusContentPackageStatus.Available;
            }
            if (audioButton != null)
            {
                audioButton.interactable = enabled &&
                    latestScan?.FindPackage(LovePlusAudioContentLibrary.DataPackageId)?.Status ==
                    LovePlusContentPackageStatus.Available;
            }
            if (modelButton != null)
            {
                modelButton.interactable = enabled &&
                    latestScan?.FindPackage(LovePlusModelDebugLibrary.PackageId)?.Status ==
                    LovePlusContentPackageStatus.Available;
            }
            if (performanceButton != null)
            {
                performanceButton.interactable = enabled &&
                    latestScan?.FindPackage(LovePlusPerformanceLibrary.PackageId)?.Status ==
                    LovePlusContentPackageStatus.Available;
            }
            if (uiAnimationButton != null)
            {
                uiAnimationButton.interactable = enabled &&
                    latestScan?.FindPackage(LovePlusUiAnimationLibrary.PackageId)?.Status ==
                    LovePlusContentPackageStatus.Available;
            }
        }

        private static string StatusText(object status) =>
            string.Concat(status.ToString().Select((character, index) =>
                index > 0 && char.IsUpper(character) ? "_" + char.ToLowerInvariant(character) :
                char.ToLowerInvariant(character).ToString()));

        private static string ScanStageText(LovePlusContentScanStage stage)
        {
            switch (stage)
            {
                case LovePlusContentScanStage.ReadingCatalog:
                    return "Reading catalog";
                case LovePlusContentScanStage.VerifyingFiles:
                    return "Verifying files";
                case LovePlusContentScanStage.WritingCache:
                    return "Saving validation cache";
                case LovePlusContentScanStage.Complete:
                    return "Scan complete";
                default:
                    return "Scanning";
            }
        }

        private void SetScanProgressBar(float normalized, Color color)
        {
            if (scanProgressFill != null)
            {
                scanProgressFill.anchorMax = new Vector2(Mathf.Clamp01(normalized), 1f);
                scanProgressFill.offsetMax = Vector2.zero;
            }
            if (scanProgressFillImage != null)
            {
                scanProgressFillImage.color = color;
            }
        }

        private static string FormatBytes(long size)
        {
            if (size >= 1024L * 1024L * 1024L)
            {
                return (size / (1024d * 1024d * 1024d)).ToString("0.00") + " GB";
            }
            if (size >= 1024L * 1024L)
            {
                return (size / (1024d * 1024d)).ToString("0.0") + " MB";
            }
            if (size >= 1024L)
            {
                return (size / 1024d).ToString("0.0") + " KB";
            }
            return size + " B";
        }

        private static string CompactPath(string value, int maxLength)
        {
            if (string.IsNullOrEmpty(value) || value.Length <= maxLength)
            {
                return value;
            }
            return "..." + value.Substring(value.Length - maxLength + 3);
        }

        private void CreateEventSystem()
        {
            if (FindObjectOfType<EventSystem>() == null)
            {
                new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
            }
        }

        private Text CreateText(
            string name,
            Transform parent,
            string value,
            int size,
            Color color,
            FontStyle style = FontStyle.Normal)
        {
            var rect = CreateRect(name, parent);
            var text = rect.gameObject.AddComponent<Text>();
            text.font = font;
            text.text = value;
            text.fontSize = size;
            text.fontStyle = style;
            text.color = color;
            text.raycastTarget = false;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            return text;
        }

        private static Image AddImage(GameObject target, Color color)
        {
            var image = target.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static RectTransform CreateRect(string name, Transform parent)
        {
            var target = new GameObject(name, typeof(RectTransform));
            var rect = target.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private static void Anchor(
            RectTransform rect,
            float minX,
            float minY,
            float maxX,
            float maxY,
            float left,
            float bottom,
            float right,
            float top)
        {
            rect.anchorMin = new Vector2(minX, minY);
            rect.anchorMax = new Vector2(maxX, maxY);
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(right, top);
        }

        private static void ClearChildren(Transform parent)
        {
            for (var index = parent.childCount - 1; index >= 0; index--)
            {
                Destroy(parent.GetChild(index).gameObject);
            }
        }

        private static Color Hex(string value)
        {
            Color color;
            return ColorUtility.TryParseHtmlString("#" + value, out color) ? color : Color.magenta;
        }
    }
}
