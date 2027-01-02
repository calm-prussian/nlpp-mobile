using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using LovePlus.Content;
using LovePlus.Diagnostics;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusGameSettingsOverlay
    {
        public const string GitHubRepositoryUrl = "https://github.com/dongxuan/nlpp-mobile";
        public const string GitHubBugReportUrl = "https://github.com/dongxuan/nlpp-mobile/issues/new?template=bug_report.yml";
        public const string KnownIssuesDocsRelativePath = "docs/known-issues.txt";
        public const string KnownIssuesResourceName = "LovePlusKnownIssues";
        public const string ContributorsDocsRelativePath = "CONTRIBUTORS.md";
        public const string ContributorsResourceName = "LovePlusContributors";
        public const string GitHubContributorsDocUrl = "https://github.com/dongxuan/nlpp-mobile/blob/main/CONTRIBUTORS.md";
        public const string GitHubContributorsRawMainUrl = "https://raw.githubusercontent.com/dongxuan/nlpp-mobile/main/CONTRIBUTORS.md";
        public const string GitHubContributorsRawDevelopUrl = "https://raw.githubusercontent.com/dongxuan/nlpp-mobile/develop/CONTRIBUTORS.md";

        public sealed class ContributorSection
        {
            public string Title { get; }
            public IReadOnlyList<string> Names { get; }

            public ContributorSection(string title, IReadOnlyList<string> names)
            {
                Title = title ?? string.Empty;
                Names = names ?? Array.Empty<string>();
            }
        }

        private static readonly Vector2 AboutPanelSize = new Vector2(226f, 444f);
        private static readonly Color32 AboutTitleInk = new Color32(34, 54, 58, 255);
        private static readonly Color32 AboutSubtleInk = new Color32(96, 118, 122, 255);
        private static readonly Color32 AboutAccentInk = new Color32(28, 138, 134, 255);
        private static readonly Color32 AboutDividerColor = new Color32(200, 218, 219, 255);

#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern void lp_save_export(string receiver, string sourcePath);
#endif

        private GameObject aboutPageRoot;
        private RectTransform aboutPanelArea;
        private RectTransform aboutPanel;
        private Text aboutVersionValueLabel;
        private Text aboutResourceValueLabel;
        private LovePlusOptionMenuItem aboutDebugModeItem;
        private LovePlusRoundedRectGraphic aboutDebugPillBg;
        private Text aboutDebugPillLabel;
        private Text aboutExperimentalHintLabel;
        private Text aboutExportLogsHintLabel;
        private Text aboutFeedbackNoticeLabel;

        // Shared TelephonePlus modal dialogs
        private RectTransform aboutDialogModal;
        private RectTransform aboutDialogArea;
        private GameObject aboutBugDialogRoot;
        private LovePlusStandardButton aboutBugCancelButton;
        private LovePlusStandardButton aboutBugConfirmButton;
        private GameObject aboutCreditsDialogRoot;
        private ScrollRect aboutCreditsScroll;
        private Text aboutCreditsSourceLabel;
        private string renderedContributorsMarkdown;
        private static string cachedRemoteContributorsMarkdown;
        private static bool remoteContributorsFetchAttempted;
        private bool remoteContributorsFetchRunning;
        private GameObject aboutKnownIssuesDialogRoot;
        private ScrollRect aboutKnownIssuesScroll;
        private Text aboutKnownIssuesBodyText;
        private GameObject aboutDisclaimerDialogRoot;
        private ScrollRect aboutDisclaimerScroll;
        private GameObject aboutDebugNoticeDialogRoot;
        private GameObject aboutExperimentalDialogRoot;
        private LovePlusOptionMenuItem aboutExperimentalVrCameraItem;
        private LovePlusRoundedRectGraphic aboutExperimentalVrCameraPillBg;
        private Text aboutExperimentalVrCameraPillLabel;
        private GameObject aboutExportLogsDialogRoot;
        private Text aboutExportLogsStatsLabel;
        private LovePlusOptionMenuItem aboutExportIncludeSaveItem;
        private LovePlusRoundedRectGraphic aboutExportIncludeSavePillBg;
        private Text aboutExportIncludeSavePillLabel;
        private LovePlusStandardButton aboutExportLogsCancelButton;
        private LovePlusStandardButton aboutExportLogsConfirmButton;
        private LovePlusInformationDialog aboutExportProgressDialog;
        private bool exportLogsIncludeSaveData = true;
        private bool isExportingDiagnosticArchive;
        private string pendingDiagnosticExportTempDir;
        private string pendingDiagnosticExportFileName;
        private DiagnosticExportFileReceiver diagnosticExportReceiver;

        private bool aboutFromHost;

        public Func<string> BugReportProvider { get; set; }
        public Func<string> ContributorsMarkdownProvider { get; set; }
        public Action<string> OpenExternalUrlHandler { get; set; }
        public Action<string> ClipboardWriteHandler { get; set; }
        public Func<bool> DefaultDebugEnvironmentProvider { get; set; }
        public Action OpenResourceManagementHandler { get; set; }
        public Func<string> SaveDirectoryProvider { get; set; }
        public Func<string> ActiveSaveSlotProvider { get; set; }
        public Action PrepareSaveStoreForExportHandler { get; set; }
        public Func<LovePlusDiagnosticLogService> DiagnosticLogServiceProvider { get; set; }
        public Action<string, string, Action<string>, Action<string>> DiagnosticArchiveSaveHandler { get; set; }

        public bool IsAboutVisible => aboutPageRoot != null && aboutPageRoot.activeInHierarchy;
        public bool IsAboutModalVisible => aboutDialogModal != null && aboutDialogModal.gameObject.activeInHierarchy;
        public bool IsBugReportDialogVisible => IsAboutModalVisible && aboutBugDialogRoot != null && aboutBugDialogRoot.activeSelf;
        public bool IsCreditsDialogVisible => IsAboutModalVisible && aboutCreditsDialogRoot != null && aboutCreditsDialogRoot.activeSelf;
        public bool IsKnownIssuesDialogVisible => IsAboutModalVisible && aboutKnownIssuesDialogRoot != null && aboutKnownIssuesDialogRoot.activeSelf;
        public bool IsDisclaimerDialogVisible => IsAboutModalVisible && aboutDisclaimerDialogRoot != null && aboutDisclaimerDialogRoot.activeSelf;
        public bool IsDebugNoticeDialogVisible => IsAboutModalVisible && aboutDebugNoticeDialogRoot != null && aboutDebugNoticeDialogRoot.activeSelf;
        public bool IsExperimentalDialogVisible => IsAboutModalVisible && aboutExperimentalDialogRoot != null && aboutExperimentalDialogRoot.activeSelf;
        public bool IsExportLogsDialogVisible => IsAboutModalVisible && aboutExportLogsDialogRoot != null && aboutExportLogsDialogRoot.activeSelf;
        public bool IsExportLogsProgressVisible => IsAboutModalVisible && aboutExportProgressDialog != null && aboutExportProgressDialog.gameObject.activeSelf;
        public bool ExportLogsIncludeSaveData => exportLogsIncludeSaveData;

        public void SetDirectAboutEntryVisible(bool visible)
        {
            directAboutButton?.SetActive(visible);
        }

        public void ShowAbout(
            LovePlusGameSettingsHost host,
            Action onClosed,
            params GameObject[] hideWhileOpen)
        {
            Show(host, onClosed, hideWhileOpen);
            aboutFromHost = true;
            aboutPageRoot.GetComponent<Image>().color = host == LovePlusGameSettingsHost.Title
                ? new Color(0f, 0f, 0f, 0.24f)
                : Color.clear;
            PrepareAboutForDisplay();
            ShowSubpage(aboutPageRoot);
        }

        public void OpenAboutSubpage()
        {
            if (!IsVisible) return;
            aboutFromHost = false;
            aboutPageRoot.GetComponent<Image>().color = Color.clear;
            PrepareAboutForDisplay();
            ShowSubpage(aboutPageRoot);
        }

        private void PrepareAboutForDisplay()
        {
            DismissAboutDialogImmediately();
            if (aboutFeedbackNoticeLabel != null)
            {
                aboutFeedbackNoticeLabel.text = string.Empty;
                aboutFeedbackNoticeLabel.gameObject.SetActive(false);
            }
            RefreshAboutControls();
        }

        private void BuildAboutPage()
        {
            LovePlusDiagnosticLogBuffer.EnsureInstalled();

            aboutPageRoot = CreateRectObject("About Page", overlayRoot.transform);
            Stretch((RectTransform)aboutPageRoot.transform);
            aboutPageRoot.AddComponent<Image>().color = Color.clear;
            LovePlusTitleBar.Create(aboutPageRoot.transform, font, "About Title Bar", "关于");

            var safe = (RectTransform)CreateRectObject("About Safe Area", aboutPageRoot.transform).transform;
            Stretch(safe);
            safe.gameObject.AddComponent<LovePlusSafeArea>();

            aboutPanelArea = (RectTransform)CreateRectObject("About Panel Area", safe).transform;
            Stretch(aboutPanelArea);
            aboutPanelArea.offsetMin = new Vector2(0f, 43f);
            aboutPanelArea.offsetMax = new Vector2(0f, -40f);

            var frame = LovePlusWindowFrame.Create(aboutPanelArea, "About Panel",
                LovePlusWindowStyle.TelephonePlus, Vector2.zero, AboutPanelSize);
            aboutPanel = frame.rectTransform;

            // Project Header ("nlpp-mobile")
            var titleLabel = CreateAboutLabel(aboutPanel, "About Project Title", "nlpp-mobile",
                16, FontStyle.Bold, TextAnchor.MiddleCenter, AboutTitleInk,
                new Vector2(0f, 196f), new Vector2(204f, 24f));
            titleLabel.resizeTextForBestFit = false;

            var accentBar = RoundedSurface(aboutPanel, "About Header Accent",
                new Vector2(0f, 180f), new Vector2(44f, 2.5f), 1.25f, new Color32(102, 206, 206, 220));
            accentBar.raycastTarget = false;
            AddSolidImage("About Header Divider", aboutPanel, AboutDividerColor,
                new Vector2(0f, 171f), new Vector2(198f, 1f));

            // 10 DataPlate items stacked cleanly inside the panel
            const float firstRowY = 148f;
            const float rowStep = 34.4f;
            const float rowWidth = 200f;
            const float rowHeight = 31f;

            // 1. 版本号
            var versionItem = CreateAboutDataPlateItem(
                aboutPanel, "About Version Item", "版本号",
                new Vector2(0f, firstRowY), rowWidth, rowHeight, null, interactive: false);
            aboutVersionValueLabel = AddDataPlateRightText(versionItem, "About Version Value",
                string.Empty, 11, FontStyle.Normal, AboutSubtleInk);

            // 2. 资源包管理（标题页点击可直达数据管理更新完整包/导入覆盖 ZIP；游玩中提示返回标题页操作）
            var resourceItem = CreateAboutDataPlateItem(
                aboutPanel, "About Resource Pack Item", "资源包管理",
                new Vector2(0f, firstRowY - rowStep * 1f), rowWidth, rowHeight,
                OnAboutResourcePackClicked, interactive: true);
            aboutResourceValueLabel = AddDataPlateRightText(resourceItem, "About Resource Pack Value",
                string.Empty, 10, FontStyle.Normal, AboutSubtleInk);

            // 3. 调试模式 ON/OFF
            aboutDebugModeItem = CreateAboutDataPlateItem(
                aboutPanel, "About Debug Mode Item", "调试模式",
                new Vector2(0f, firstRowY - rowStep * 2f), rowWidth, rowHeight,
                ToggleDebugMode, interactive: true);
            CreateDebugStatusPill(aboutDebugModeItem);

            // 4. 实验功能（打开实验性功能开关弹窗）
            var experimentalItem = CreateAboutDataPlateItem(
                aboutPanel, "About Experimental Item", "实验功能",
                new Vector2(0f, firstRowY - rowStep * 3f), rowWidth, rowHeight,
                OpenExperimentalFeaturesDialog, interactive: true);
            aboutExperimentalHintLabel = AddDataPlateRightText(experimentalItem, "About Experimental Hint",
                "管理开关 ›", 10, FontStyle.Normal, AboutSubtleInk);

            // 5. 开源仓库
            var repoItem = CreateAboutDataPlateItem(
                aboutPanel, "About Open Repository", "开源仓库",
                new Vector2(0f, firstRowY - rowStep * 4f), rowWidth, rowHeight,
                OpenRepositoryUrl, interactive: true);
            AddDataPlateRightText(repoItem, "About Repo Hint",
                "GitHub ›", 10, FontStyle.Normal, AboutSubtleInk);

            // 6. 反馈
            var bugItem = CreateAboutDataPlateItem(
                aboutPanel, "About Report Bug", "反馈",
                new Vector2(0f, firstRowY - rowStep * 5f), rowWidth, rowHeight,
                PromptBugReportConfirmation, interactive: true);
            AddDataPlateRightText(bugItem, "About Bug Hint",
                "问题上报 ›", 10, FontStyle.Normal, AboutSubtleInk);

            // 7. 导出日志（打包持久化日志与可选存档状态保存至手机）
            var exportLogsItem = CreateAboutDataPlateItem(
                aboutPanel, "About Export Logs Item", "导出日志",
                new Vector2(0f, firstRowY - rowStep * 6f), rowWidth, rowHeight,
                OpenExportLogsDialog, interactive: true);
            aboutExportLogsHintLabel = AddDataPlateRightText(exportLogsItem, "About Export Logs Hint",
                "保存至手机 ›", 10, FontStyle.Normal, AboutSubtleInk);

            // 8. 致谢
            var creditsItem = CreateAboutDataPlateItem(
                aboutPanel, "About Credits Item", "致谢",
                new Vector2(0f, firstRowY - rowStep * 7f), rowWidth, rowHeight,
                OpenCreditsDialog, interactive: true);
            AddDataPlateRightText(creditsItem, "About Credits Hint",
                "致谢名单 ›", 10, FontStyle.Normal, AboutSubtleInk);

            // 9. 已知问题
            var knownIssuesItem = CreateAboutDataPlateItem(
                aboutPanel, "About Known Issues Item", "已知问题",
                new Vector2(0f, firstRowY - rowStep * 8f), rowWidth, rowHeight,
                OpenKnownIssuesDialog, interactive: true);
            AddDataPlateRightText(knownIssuesItem, "About Known Issues Hint",
                "查看详情 ›", 10, FontStyle.Normal, AboutSubtleInk);

            // 10. 免责声明
            var disclaimerItem = CreateAboutDataPlateItem(
                aboutPanel, "About Disclaimer Item", "免责声明",
                new Vector2(0f, firstRowY - rowStep * 9f), rowWidth, rowHeight,
                OpenDisclaimerDialog, interactive: true);
            AddDataPlateRightText(disclaimerItem, "About Disclaimer Hint",
                "查看详情 ›", 10, FontStyle.Normal, AboutSubtleInk);

            aboutFeedbackNoticeLabel = CreateAboutLabel(aboutPanel, "About Feedback Notice", string.Empty,
                9, FontStyle.Normal, TextAnchor.MiddleCenter, AboutAccentInk,
                new Vector2(0f, -198f), new Vector2(198f, 18f));
            aboutFeedbackNoticeLabel.resizeTextForBestFit = true;
            aboutFeedbackNoticeLabel.resizeTextMinSize = 7;
            aboutFeedbackNoticeLabel.resizeTextMaxSize = 9;
            aboutFeedbackNoticeLabel.gameObject.SetActive(false);

            var back = LovePlusTexturedButton.CreateArced(safe, font, "About Back Button", "返回",
                Vector2.zero, arcOnRight: true, onClick: BackFromAboutPage, height: 29f);
            LovePlusButtonPressSound.Bind(back, () =>
            {
                if (navigationHost == LovePlusGameSettingsHost.Myroom) Play(cursorSound);
            });
            AnchorFontAction((RectTransform)back.transform, Vector2.zero);

            BuildAboutModalDialogs();
            aboutPageRoot.SetActive(false);
        }

        private LovePlusOptionMenuItem CreateAboutDataPlateItem(
            Transform parent,
            string name,
            string label,
            Vector2 position,
            float width,
            float height,
            Action onClick,
            bool interactive)
        {
            var item = LovePlusOptionMenuItem.CreateDataPlate(
                parent, font, name, label, position, onClick,
                width: width, alignment: TextAnchor.MiddleLeft);
            var rect = (RectTransform)item.transform;
            rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
            item.Label.fontSize = 12;
            item.Label.color = SettingLabelInk;
            var labelRect = item.Label.rectTransform;
            labelRect.offsetMin = new Vector2(14f, 1f);
            labelRect.offsetMax = new Vector2(-78f, -1f);

            if (interactive && onClick != null)
            {
                LovePlusButtonPressSound.Bind(item, () => Play(cursorSound));
            }
            else
            {
                // Keep crisp full-opacity DataPlate appearance while ignoring clicks.
                var hitArea = item.GetComponent<Image>();
                if (hitArea != null) hitArea.raycastTarget = false;
                item.navigation = new Navigation { mode = Navigation.Mode.None };
            }

            return item;
        }

        private Text AddDataPlateRightText(
            LovePlusOptionMenuItem item,
            string name,
            string value,
            int fontSize,
            FontStyle style,
            Color color)
        {
            var visualParent = item.Label.transform.parent;
            var node = CreateRectObject(name, visualParent);
            var rect = (RectTransform)node.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = new Vector2(92f, 1f);
            rect.offsetMax = new Vector2(-13f, -1f);

            var text = node.AddComponent<Text>();
            LovePlusFonts.Bind(text, font);
            text.text = value;
            text.fontSize = fontSize;
            text.fontStyle = style;
            text.color = color;
            text.alignment = TextAnchor.MiddleRight;
            text.supportRichText = false;
            text.raycastTarget = false;
            return text;
        }

        private void CreateDebugStatusPill(LovePlusOptionMenuItem item)
        {
            var visualParent = item.Label.transform.parent;
            var pill = CreateRectObject("About Debug Status Pill", visualParent);
            var pillRect = (RectTransform)pill.transform;
            pillRect.anchorMin = new Vector2(1f, 0.5f);
            pillRect.anchorMax = new Vector2(1f, 0.5f);
            pillRect.pivot = new Vector2(1f, 0.5f);
            pillRect.anchoredPosition = new Vector2(-12f, 0f);
            pillRect.sizeDelta = new Vector2(44f, 20f);

            aboutDebugPillBg = pill.AddComponent<LovePlusRoundedRectGraphic>();
            aboutDebugPillBg.ConfigureBorder(10f, 1.2f, new Color32(194, 204, 206, 255), 0.7f);
            aboutDebugPillBg.color = new Color32(238, 242, 243, 255);
            aboutDebugPillBg.raycastTarget = false;

            var textNode = CreateRectObject("About Debug Status Text", pill.transform);
            Stretch((RectTransform)textNode.transform);
            aboutDebugPillLabel = textNode.AddComponent<Text>();
            LovePlusFonts.Bind(aboutDebugPillLabel, font);
            aboutDebugPillLabel.fontSize = 10;
            aboutDebugPillLabel.fontStyle = FontStyle.Bold;
            aboutDebugPillLabel.alignment = TextAnchor.MiddleCenter;
            aboutDebugPillLabel.supportRichText = false;
            aboutDebugPillLabel.raycastTarget = false;
        }

        private void BuildAboutModalDialogs()
        {
            aboutDialogModal = LovePlusInformationDialog.CreateModalLayer(aboutPageRoot.transform, "About Dialog Modal");
            aboutDialogModal.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.48f);

            var modalSafe = (RectTransform)CreateRectObject("About Dialog Safe Area", aboutDialogModal).transform;
            Stretch(modalSafe);
            modalSafe.gameObject.AddComponent<LovePlusSafeArea>();
            aboutDialogArea = (RectTransform)CreateRectObject("About Dialog Area", modalSafe).transform;
            Stretch(aboutDialogArea);
            aboutDialogArea.offsetMin = new Vector2(0f, 12f);
            aboutDialogArea.offsetMax = new Vector2(0f, -12f);

            BuildBugReportTelephoneDialog(aboutDialogArea);
            BuildCreditsTelephoneDialog(aboutDialogArea);
            BuildKnownIssuesTelephoneDialog(aboutDialogArea);
            BuildDisclaimerTelephoneDialog(aboutDialogArea);
            BuildDebugNoticeTelephoneDialog(aboutDialogArea);
            BuildExperimentalFeaturesTelephoneDialog(aboutDialogArea);
            BuildExportLogsTelephoneDialog(aboutDialogArea);
            BuildExportLogsProgressDialog(aboutDialogArea);

            aboutDialogModal.gameObject.SetActive(false);
        }

        private void BuildBugReportTelephoneDialog(Transform parent)
        {
            var frame = LovePlusWindowFrame.Create(parent, "About Bug Report Dialog",
                LovePlusWindowStyle.TelephonePlus, Vector2.zero, new Vector2(224f, 224f));
            frame.raycastTarget = true;
            aboutBugDialogRoot = frame.gameObject;

            CreateAboutLabel(frame.transform, "Bug Dialog Title", "问题反馈",
                14, FontStyle.Bold, TextAnchor.MiddleCenter, AboutTitleInk,
                new Vector2(0f, 86f), new Vector2(196f, 22f));
            AddSolidImage("Bug Dialog Divider", frame.transform, AboutDividerColor,
                new Vector2(0f, 68f), new Vector2(192f, 1f));

            var body = CreateAboutLabel(frame.transform, "Bug Dialog Body",
                "将把当前设备信息、游戏上下文状态与最新运行日志复制到剪贴板，并在浏览器中打开 GitHub Issue 页面。\n\n（仅在点击「同意」后才复制）",
                11, FontStyle.Normal, TextAnchor.MiddleCenter, SettingLabelInk,
                new Vector2(0f, 8f), new Vector2(194f, 108f));
            body.lineSpacing = 1.25f;
            body.horizontalOverflow = HorizontalWrapMode.Wrap;
            body.verticalOverflow = VerticalWrapMode.Overflow;

            aboutBugCancelButton = LovePlusStandardButton.Create(frame.transform, font,
                "About Bug Cancel", "取消", new Vector2(-51f, -79f), new Vector2(90f, 34f),
                CancelAboutDialog);
            ConfigureDialogButton(aboutBugCancelButton);

            aboutBugConfirmButton = LovePlusStandardButton.Create(frame.transform, font,
                "About Bug Confirm", "同意", new Vector2(51f, -79f), new Vector2(90f, 34f),
                ConfirmCopyAndOpenBugReport);
            ConfigureDialogButton(aboutBugConfirmButton);

            aboutBugDialogRoot.SetActive(false);
        }

        private void BuildCreditsTelephoneDialog(Transform parent)
        {
            var frame = LovePlusWindowFrame.Create(parent, "About Credits Dialog",
                LovePlusWindowStyle.TelephonePlus, Vector2.zero, new Vector2(226f, 366f));
            frame.raycastTarget = true;
            aboutCreditsDialogRoot = frame.gameObject;

            CreateAboutLabel(frame.transform, "Credits Dialog Title", "致 谢",
                15, FontStyle.Bold, TextAnchor.MiddleCenter, AboutTitleInk,
                new Vector2(0f, 158f), new Vector2(196f, 22f));
            CreateAboutLabel(frame.transform, "Credits Dialog Subtitle", "CONTRIBUTORS · GITHUB",
                8, FontStyle.Bold, TextAnchor.MiddleCenter, AboutAccentInk,
                new Vector2(0f, 142f), new Vector2(196f, 13f));
            AddSolidImage("Credits Dialog Divider", frame.transform, AboutDividerColor,
                new Vector2(0f, 132f), new Vector2(196f, 1f));

            aboutCreditsScroll = frame.CreateVerticalScroll(contentHeight: 0f);
            var viewport = aboutCreditsScroll.viewport;
            viewport.offsetMin = new Vector2(13f, 78f);
            viewport.offsetMax = new Vector2(-13f, -54f);

            var content = aboutCreditsScroll.content;
            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(2, 4, 3, 6);
            layout.spacing = 4f;
            layout.childAlignment = TextAnchor.UpperLeft;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            aboutCreditsSourceLabel = CreateAboutLabel(frame.transform, "Credits Dialog Footer",
                "引用自 GitHub CONTRIBUTORS.md",
                8, FontStyle.Normal, TextAnchor.MiddleCenter, AboutSubtleInk,
                new Vector2(0f, -119f), new Vector2(196f, 15f));

            AddSolidImage("Credits Footer Divider", frame.transform, AboutDividerColor,
                new Vector2(0f, -130f), new Vector2(196f, 1f));

            var githubButton = LovePlusStandardButton.Create(frame.transform, font,
                "About Credits GitHub", "GitHub 名单", new Vector2(-50f, -155f), new Vector2(92f, 34f),
                OpenContributorsDocUrl);
            ConfigureDialogButton(githubButton);

            var closeButton = LovePlusStandardButton.Create(frame.transform, font,
                "About Credits Close", "关闭", new Vector2(50f, -155f), new Vector2(92f, 34f),
                CancelAboutDialog);
            ConfigureDialogButton(closeButton);

            aboutCreditsDialogRoot.SetActive(false);
        }

        private void RebuildCreditsContentIfNeeded(bool force = false)
        {
            if (aboutCreditsScroll == null || aboutCreditsScroll.content == null)
                return;

            var markdown = ResolveContributorsMarkdown();
            if (!force && string.Equals(renderedContributorsMarkdown, markdown, StringComparison.Ordinal))
                return;

            renderedContributorsMarkdown = markdown;
            var content = aboutCreditsScroll.content;
            for (var i = content.childCount - 1; i >= 0; i--)
                DestroyImmediate(content.GetChild(i).gameObject);

            var sections = ParseContributorsMarkdown(markdown);
            const float maxRowWidth = 190f;
            const float chipHeight = 22f;
            const float gapX = 5f;
            var totalCount = 0;

            for (var s = 0; s < sections.Count; s++)
            {
                var section = sections[s];
                if (section.Names.Count == 0) continue;

                if (s > 0)
                {
                    var spacer = CreateRectObject("Credits Section Spacer " + s, content);
                    var spacerLayout = spacer.AddComponent<LayoutElement>();
                    spacerLayout.minHeight = 3f;
                    spacerLayout.preferredHeight = 3f;
                }

                if (!string.IsNullOrWhiteSpace(section.Title))
                {
                    var headerNode = CreateRectObject("Credits Section " + section.Title, content);
                    var headerLayout = headerNode.AddComponent<LayoutElement>();
                    headerLayout.minHeight = 16f;
                    headerLayout.preferredHeight = 16f;

                    var headerLabel = CreateAboutLabel(headerNode.transform, "Credits Section Title",
                        "✦ " + section.Title, 10, FontStyle.Bold, TextAnchor.MiddleLeft, AboutTitleInk,
                        Vector2.zero, Vector2.zero);
                    Stretch(headerLabel.rectTransform);
                    headerLabel.rectTransform.offsetMin = new Vector2(1f, 0f);
                }

                var currentRow = new List<(string Name, float Width)>();
                var currentWidth = 0f;
                var rowIndex = 0;

                void FlushRow()
                {
                    if (currentRow.Count == 0) return;
                    var rowNode = CreateRectObject($"Credits Row {s}_{rowIndex++}", content);
                    var rowLayout = rowNode.AddComponent<LayoutElement>();
                    rowLayout.minHeight = chipHeight;
                    rowLayout.preferredHeight = chipHeight;

                    var cursorX = 0f;
                    for (var c = 0; c < currentRow.Count; c++)
                    {
                        var entry = currentRow[c];
                        var chip = RoundedSurface(rowNode.transform, "Credit Card " + entry.Name,
                            Vector2.zero, new Vector2(entry.Width, chipHeight), 6f,
                            new Color32(243, 251, 251, 255));
                        chip.ConfigureBorder(6f, 1.1f, new Color32(182, 222, 223, 255), 0.7f);
                        chip.raycastTarget = false;

                        var chipRect = chip.rectTransform;
                        chipRect.anchorMin = new Vector2(0f, 0.5f);
                        chipRect.anchorMax = new Vector2(0f, 0.5f);
                        chipRect.pivot = new Vector2(0f, 0.5f);
                        chipRect.anchoredPosition = new Vector2(cursorX, 0f);
                        chipRect.sizeDelta = new Vector2(entry.Width, chipHeight);

                        var nameLabel = CreateAboutLabel(chip.transform, "Credit Name " + entry.Name, entry.Name,
                            10, FontStyle.Bold, TextAnchor.MiddleCenter, AboutTitleInk,
                            Vector2.zero, Vector2.zero);
                        Stretch(nameLabel.rectTransform);
                        nameLabel.rectTransform.offsetMin = new Vector2(5f, 0f);
                        nameLabel.rectTransform.offsetMax = new Vector2(-5f, 0f);
                        nameLabel.resizeTextForBestFit = true;
                        nameLabel.resizeTextMinSize = 7;
                        nameLabel.resizeTextMaxSize = 10;

                        cursorX += entry.Width + gapX;
                    }
                    currentRow.Clear();
                    currentWidth = 0f;
                }

                foreach (var contributor in section.Names)
                {
                    totalCount++;
                    var chipWidth = MeasureContributorChipWidth(contributor, maxRowWidth);
                    var needed = currentRow.Count == 0 ? chipWidth : currentWidth + gapX + chipWidth;
                    if (currentRow.Count > 0 && needed > maxRowWidth)
                        FlushRow();
                    currentRow.Add((contributor, chipWidth));
                    currentWidth = currentRow.Count == 1 ? chipWidth : currentWidth + gapX + chipWidth;
                }
                FlushRow();
            }

            if (aboutCreditsSourceLabel != null)
            {
                aboutCreditsSourceLabel.text = totalCount > 0
                    ? $"引用自 GitHub {ContributorsDocsRelativePath}（共 {totalCount} 位）"
                    : $"引用自 GitHub {ContributorsDocsRelativePath}";
            }
        }

        private float MeasureContributorChipWidth(string text, float maxRowWidth)
        {
            const int chipFontSize = 10;
            const float horizontalPadding = 16f;
            const float minChipWidth = 54f;

            var textWidth = 0f;
            if (font != null && !string.IsNullOrEmpty(text))
            {
                var generator = new TextGenerator();
                var genSettings = new TextGenerationSettings
                {
                    font = font,
                    fontSize = chipFontSize,
                    fontStyle = FontStyle.Bold,
                    scaleFactor = 1f,
                    color = AboutTitleInk,
                    textAnchor = TextAnchor.MiddleCenter,
                    alignByGeometry = false,
                    resizeTextForBestFit = false,
                    horizontalOverflow = HorizontalWrapMode.Overflow,
                    verticalOverflow = VerticalWrapMode.Overflow,
                    generateOutOfBounds = true,
                };
                textWidth = generator.GetPreferredWidth(text, genSettings);
            }

            if (textWidth <= 1f && !string.IsNullOrEmpty(text))
            {
                foreach (var ch in text)
                    textWidth += ch > 0x7F ? 10.2f : 6.3f;
            }

            return Mathf.Clamp(Mathf.Ceil(textWidth) + horizontalPadding, minChipWidth, maxRowWidth);
        }

        private string ResolveContributorsMarkdown()
        {
            var overridden = ContributorsMarkdownProvider?.Invoke();
            if (!string.IsNullOrWhiteSpace(overridden))
                return overridden;
            if (!string.IsNullOrWhiteSpace(cachedRemoteContributorsMarkdown))
                return cachedRemoteContributorsMarkdown;
            return LoadBundledContributorsMarkdown();
        }

        public static string LoadBundledContributorsMarkdown()
        {
            string raw = null;
#if UNITY_EDITOR
            try
            {
                var docsFile = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ContributorsDocsRelativePath));
                if (File.Exists(docsFile))
                    raw = File.ReadAllText(docsFile, Encoding.UTF8);
            }
            catch
            {
                raw = null;
            }
#endif
            if (string.IsNullOrWhiteSpace(raw))
            {
                var asset = LovePlusResources.Load<TextAsset>(ContributorsResourceName) ??
                            Resources.Load<TextAsset>(ContributorsResourceName);
                raw = asset != null ? asset.text : null;
            }
            return string.IsNullOrWhiteSpace(raw) ? string.Empty : raw;
        }

        public static IReadOnlyList<ContributorSection> ParseContributorsMarkdown(string raw)
        {
            var sections = new List<ContributorSection>();
            if (!string.IsNullOrWhiteSpace(raw))
            {
                var stripped = StripHtmlComments(raw.Replace("\r\n", "\n").Replace("\r", "\n"));
                var currentTitle = string.Empty;
                var currentNames = new List<string>();
                var seenInSection = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var inCodeFence = false;

                void CommitSection()
                {
                    if (currentNames.Count == 0) return;
                    sections.Add(new ContributorSection(currentTitle, currentNames.ToArray()));
                    currentNames = new List<string>();
                    seenInSection.Clear();
                }

                foreach (var rawLine in stripped.Split('\n'))
                {
                    var trimmed = rawLine.Trim();
                    if (trimmed.StartsWith("```", StringComparison.Ordinal))
                    {
                        inCodeFence = !inCodeFence;
                        continue;
                    }
                    if (inCodeFence || string.IsNullOrEmpty(trimmed))
                        continue;

                    if (trimmed.StartsWith("## ", StringComparison.Ordinal) ||
                        trimmed.StartsWith("### ", StringComparison.Ordinal))
                    {
                        CommitSection();
                        currentTitle = trimmed.TrimStart('#').Trim();
                        continue;
                    }

                    if (trimmed.StartsWith("#", StringComparison.Ordinal) ||
                        trimmed.StartsWith(">", StringComparison.Ordinal) ||
                        trimmed.StartsWith("---", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    if (trimmed.StartsWith("- ", StringComparison.Ordinal) ||
                        trimmed.StartsWith("* ", StringComparison.Ordinal) ||
                        trimmed.StartsWith("+ ", StringComparison.Ordinal))
                    {
                        var payload = trimmed.Substring(2).Trim();
                        foreach (var token in ExtractContributorNamesFromBullet(payload))
                        {
                            if (!string.IsNullOrEmpty(token) && seenInSection.Add(token))
                                currentNames.Add(token);
                        }
                    }
                }
                CommitSection();
            }

            if (sections.Count == 0)
            {
                sections.Add(new ContributorSection("项目与协作致谢", new[] { "yseternal", "codex", "gemini" }));
            }

            return sections;
        }

        private static string StripHtmlComments(string input)
        {
            var sb = new StringBuilder(input.Length);
            var index = 0;
            while (index < input.Length)
            {
                var start = input.IndexOf("<!--", index, StringComparison.Ordinal);
                if (start < 0)
                {
                    sb.Append(input, index, input.Length - index);
                    break;
                }
                sb.Append(input, index, start - index);
                var end = input.IndexOf("-->", start + 4, StringComparison.Ordinal);
                if (end < 0) break;
                index = end + 3;
            }
            return sb.ToString();
        }

        private static IEnumerable<string> ExtractContributorNamesFromBullet(string bullet)
        {
            if (string.IsNullOrWhiteSpace(bullet))
                yield break;

            var cleaned = bullet;
            foreach (var sep in new[] { " — ", " – ", " - ", "：" })
            {
                var cut = FindSeparatorOutsideParens(cleaned, sep);
                if (cut > 0)
                {
                    cleaned = cleaned.Substring(0, cut).Trim();
                    break;
                }
            }

            var parts = cleaned.Split(new[] { '、', '，', ',' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var part in parts)
            {
                var token = part.Trim();
                if (token.StartsWith("[", StringComparison.Ordinal))
                {
                    var closeBracket = token.IndexOf("](", StringComparison.Ordinal);
                    if (closeBracket > 1)
                        token = token.Substring(1, closeBracket - 1).Trim();
                }
                token = token.Trim('*', '`', ' ', '\t');
                if (token.StartsWith("@", StringComparison.Ordinal) && token.Length > 1)
                    token = token.Substring(1).Trim();
                if (!string.IsNullOrWhiteSpace(token))
                    yield return token;
            }
        }

        private static int FindSeparatorOutsideParens(string text, string separator)
        {
            var depth = 0;
            for (var i = 0; i <= text.Length - separator.Length; i++)
            {
                var ch = text[i];
                if (ch == '(' || ch == '[') depth++;
                else if ((ch == ')' || ch == ']') && depth > 0) depth--;
                else if (depth == 0 && string.CompareOrdinal(text, i, separator, 0, separator.Length) == 0)
                    return i;
            }
            return -1;
        }

        private void BuildKnownIssuesTelephoneDialog(Transform parent)
        {
            var frame = LovePlusWindowFrame.Create(parent, "About Known Issues Dialog",
                LovePlusWindowStyle.TelephonePlus, Vector2.zero, new Vector2(226f, 366f));
            frame.raycastTarget = true;
            aboutKnownIssuesDialogRoot = frame.gameObject;

            CreateAboutLabel(frame.transform, "Known Issues Dialog Title", "已知问题",
                14, FontStyle.Bold, TextAnchor.MiddleCenter, AboutTitleInk,
                new Vector2(0f, 159f), new Vector2(196f, 22f));
            AddSolidImage("Known Issues Dialog Divider", frame.transform, AboutDividerColor,
                new Vector2(0f, 143f), new Vector2(196f, 1f));

            aboutKnownIssuesScroll = frame.CreateVerticalScroll(contentHeight: 0f);
            var viewport = aboutKnownIssuesScroll.viewport;
            viewport.offsetMin = new Vector2(13f, 58f);
            viewport.offsetMax = new Vector2(-13f, -43f);

            var content = aboutKnownIssuesScroll.content;
            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(2, 4, 4, 8);
            layout.spacing = 4f;
            layout.childAlignment = TextAnchor.UpperLeft;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var bodyNode = CreateRectObject("Known Issues Dialog Body", content);
            aboutKnownIssuesBodyText = bodyNode.AddComponent<Text>();
            LovePlusFonts.Bind(aboutKnownIssuesBodyText, font);
            aboutKnownIssuesBodyText.text = string.Empty;
            aboutKnownIssuesBodyText.fontSize = 10;
            aboutKnownIssuesBodyText.fontStyle = FontStyle.Normal;
            aboutKnownIssuesBodyText.color = SettingLabelInk;
            aboutKnownIssuesBodyText.alignment = TextAnchor.UpperLeft;
            aboutKnownIssuesBodyText.lineSpacing = 1.28f;
            aboutKnownIssuesBodyText.horizontalOverflow = HorizontalWrapMode.Wrap;
            aboutKnownIssuesBodyText.verticalOverflow = VerticalWrapMode.Overflow;
            aboutKnownIssuesBodyText.supportRichText = false;
            aboutKnownIssuesBodyText.raycastTarget = false;

            AddSolidImage("Known Issues Footer Divider", frame.transform, AboutDividerColor,
                new Vector2(0f, -130f), new Vector2(196f, 1f));
            var closeButton = LovePlusStandardButton.Create(frame.transform, font,
                "About Known Issues Close", "关闭", new Vector2(0f, -155f), new Vector2(114f, 34f),
                CancelAboutDialog);
            ConfigureDialogButton(closeButton);

            aboutKnownIssuesDialogRoot.SetActive(false);
        }

        private void BuildDebugNoticeTelephoneDialog(Transform parent)
        {
            var frame = LovePlusWindowFrame.Create(parent, "About Debug Notice Dialog",
                LovePlusWindowStyle.TelephonePlus, Vector2.zero, new Vector2(224f, 236f));
            frame.raycastTarget = true;
            aboutDebugNoticeDialogRoot = frame.gameObject;

            CreateAboutLabel(frame.transform, "Debug Notice Dialog Title", "调试模式已开启",
                14, FontStyle.Bold, TextAnchor.MiddleCenter, AboutTitleInk,
                new Vector2(0f, 92f), new Vector2(196f, 22f));
            AddSolidImage("Debug Notice Dialog Divider", frame.transform, AboutDividerColor,
                new Vector2(0f, 74f), new Vector2(192f, 1f));

            var body = CreateAboutLabel(frame.transform, "Debug Notice Dialog Body",
                "调试模式会开启【调试菜单】，点击游戏中的模式图标（Friend/RT）时可以修改/查看状态信息。恋人模式点击剧情中日期，可以随意调整时间。",
                11, FontStyle.Normal, TextAnchor.MiddleLeft, SettingLabelInk,
                new Vector2(0f, 8f), new Vector2(192f, 118f));
            body.lineSpacing = 1.3f;
            body.horizontalOverflow = HorizontalWrapMode.Wrap;
            body.verticalOverflow = VerticalWrapMode.Overflow;

            var confirmButton = LovePlusStandardButton.Create(frame.transform, font,
                "About Debug Notice Confirm", "我知道了", new Vector2(0f, -84f), new Vector2(118f, 34f),
                CancelAboutDialog);
            ConfigureDialogButton(confirmButton);

            aboutDebugNoticeDialogRoot.SetActive(false);
        }

        private void BuildExperimentalFeaturesTelephoneDialog(Transform parent)
        {
            var frame = LovePlusWindowFrame.Create(parent, "About Experimental Dialog",
                LovePlusWindowStyle.TelephonePlus, Vector2.zero, new Vector2(226f, 254f));
            frame.raycastTarget = true;
            aboutExperimentalDialogRoot = frame.gameObject;

            CreateAboutLabel(frame.transform, "Experimental Dialog Title", "实验功能",
                14, FontStyle.Bold, TextAnchor.MiddleCenter, AboutTitleInk,
                new Vector2(0f, 101f), new Vector2(196f, 22f));
            AddSolidImage("Experimental Dialog Divider", frame.transform, AboutDividerColor,
                new Vector2(0f, 83f), new Vector2(196f, 1f));

            var intro = CreateAboutLabel(frame.transform, "Experimental Dialog Intro",
                "开启后将在对应界面显示实验性功能入口。",
                10, FontStyle.Normal, TextAnchor.MiddleCenter, AboutSubtleInk,
                new Vector2(0f, 62f), new Vector2(196f, 24f));
            intro.horizontalOverflow = HorizontalWrapMode.Wrap;

            aboutExperimentalVrCameraItem = CreateAboutDataPlateItem(
                frame.transform, "About Experimental Vr Camera Toggle", "VR 摄影",
                new Vector2(0f, 24f), 196f, 34f,
                ToggleExperimentalVrCamera, interactive: true);
            CreateToggleStatusPill(
                aboutExperimentalVrCameraItem,
                "About Vr Camera Status Pill",
                "About Vr Camera Status Text",
                out aboutExperimentalVrCameraPillBg,
                out aboutExperimentalVrCameraPillLabel);

            var vrDesc = CreateAboutLabel(frame.transform, "Experimental Vr Camera Description",
                "在恋人模式「选项菜单」中显示「VR 摄影」，进入后可直接打开相机并选择自由约会姿势与女友合影保存。",
                10, FontStyle.Normal, TextAnchor.UpperLeft, SettingLabelInk,
                new Vector2(0f, -26f), new Vector2(192f, 52f));
            vrDesc.lineSpacing = 1.25f;
            vrDesc.horizontalOverflow = HorizontalWrapMode.Wrap;
            vrDesc.verticalOverflow = VerticalWrapMode.Overflow;

            AddSolidImage("Experimental Footer Divider", frame.transform, AboutDividerColor,
                new Vector2(0f, -66f), new Vector2(196f, 1f));

            var closeButton = LovePlusStandardButton.Create(frame.transform, font,
                "About Experimental Close", "关闭", new Vector2(0f, -94f), new Vector2(114f, 34f),
                CancelAboutDialog);
            ConfigureDialogButton(closeButton);

            aboutExperimentalDialogRoot.SetActive(false);
        }

        private void BuildExportLogsTelephoneDialog(Transform parent)
        {
            var frame = LovePlusWindowFrame.Create(parent, "About Export Logs Dialog",
                LovePlusWindowStyle.TelephonePlus, Vector2.zero, new Vector2(226f, 272f));
            frame.raycastTarget = true;
            aboutExportLogsDialogRoot = frame.gameObject;

            CreateAboutLabel(frame.transform, "Export Logs Dialog Title", "导出诊断日志",
                14, FontStyle.Bold, TextAnchor.MiddleCenter, AboutTitleInk,
                new Vector2(0f, 110f), new Vector2(196f, 22f));
            AddSolidImage("Export Logs Dialog Divider", frame.transform, AboutDividerColor,
                new Vector2(0f, 92f), new Vector2(196f, 1f));

            aboutExportLogsStatsLabel = CreateAboutLabel(frame.transform, "Export Logs Stats Label",
                string.Empty,
                10, FontStyle.Normal, TextAnchor.MiddleCenter, AboutAccentInk,
                new Vector2(0f, 68f), new Vector2(196f, 34f));
            aboutExportLogsStatsLabel.lineSpacing = 1.2f;
            aboutExportLogsStatsLabel.horizontalOverflow = HorizontalWrapMode.Wrap;
            aboutExportLogsStatsLabel.verticalOverflow = VerticalWrapMode.Overflow;

            aboutExportIncludeSaveItem = CreateAboutDataPlateItem(
                frame.transform, "About Export Include Save Toggle", "附带存档数据",
                new Vector2(0f, 26f), 196f, 33f,
                ToggleExportIncludeSaveData, interactive: true);
            CreateToggleStatusPill(
                aboutExportIncludeSaveItem,
                "About Export Save Status Pill",
                "About Export Save Status Text",
                out aboutExportIncludeSavePillBg,
                out aboutExportIncludeSavePillLabel);

            var desc = CreateAboutLabel(frame.transform, "Export Logs Description",
                "将持久化运行日志与设备诊断摘要压缩为 .zip 保存到手机。\n勾选附带存档时仅打包 JSON 状态文件（不含相册照片），便于排查流程与原版不符问题。",
                9, FontStyle.Normal, TextAnchor.UpperLeft, SettingLabelInk,
                new Vector2(0f, -26f), new Vector2(194f, 58f));
            desc.lineSpacing = 1.25f;
            desc.horizontalOverflow = HorizontalWrapMode.Wrap;
            desc.verticalOverflow = VerticalWrapMode.Overflow;

            AddSolidImage("Export Logs Footer Divider", frame.transform, AboutDividerColor,
                new Vector2(0f, -68f), new Vector2(196f, 1f));

            aboutExportLogsCancelButton = LovePlusStandardButton.Create(frame.transform, font,
                "About Export Logs Cancel", "取消", new Vector2(-51f, -99f), new Vector2(90f, 34f),
                CancelAboutDialog);
            ConfigureDialogButton(aboutExportLogsCancelButton);

            aboutExportLogsConfirmButton = LovePlusStandardButton.Create(frame.transform, font,
                "About Export Logs Confirm", "导出保存", new Vector2(51f, -99f), new Vector2(90f, 34f),
                StartExportDiagnosticLogs);
            ConfigureDialogButton(aboutExportLogsConfirmButton);

            aboutExportLogsDialogRoot.SetActive(false);
        }

        private void BuildExportLogsProgressDialog(Transform parent)
        {
            aboutExportProgressDialog = LovePlusInformationDialog.Create(
                parent,
                font,
                "About Log Export Progress Dialog",
                Vector2.zero,
                title: "I N F O R M A T I O N");
            aboutExportProgressDialog.gameObject.SetActive(false);
        }

        private void CreateToggleStatusPill(
            LovePlusOptionMenuItem item,
            string pillName,
            string textName,
            out LovePlusRoundedRectGraphic pillBg,
            out Text pillLabel)
        {
            var visualParent = item.Label.transform.parent;
            var pill = CreateRectObject(pillName, visualParent);
            var pillRect = (RectTransform)pill.transform;
            pillRect.anchorMin = new Vector2(1f, 0.5f);
            pillRect.anchorMax = new Vector2(1f, 0.5f);
            pillRect.pivot = new Vector2(1f, 0.5f);
            pillRect.anchoredPosition = new Vector2(-12f, 0f);
            pillRect.sizeDelta = new Vector2(44f, 20f);

            pillBg = pill.AddComponent<LovePlusRoundedRectGraphic>();
            pillBg.ConfigureBorder(10f, 1.2f, new Color32(194, 204, 206, 255), 0.7f);
            pillBg.color = new Color32(238, 242, 243, 255);
            pillBg.raycastTarget = false;

            var textNode = CreateRectObject(textName, pill.transform);
            Stretch((RectTransform)textNode.transform);
            pillLabel = textNode.AddComponent<Text>();
            LovePlusFonts.Bind(pillLabel, font);
            pillLabel.fontSize = 10;
            pillLabel.fontStyle = FontStyle.Bold;
            pillLabel.alignment = TextAnchor.MiddleCenter;
            pillLabel.supportRichText = false;
            pillLabel.raycastTarget = false;
        }

        private static void ApplyToggleStatusPillStyle(
            LovePlusRoundedRectGraphic pillBg,
            Text pillLabel,
            bool enabled)
        {
            if (pillBg == null || pillLabel == null) return;
            if (enabled)
            {
                pillBg.color = new Color32(226, 248, 247, 255);
                pillBg.ConfigureBorder(10f, 1.2f, new Color32(72, 206, 206, 255), 0.7f);
                pillLabel.text = "ON";
                pillLabel.color = AboutAccentInk;
            }
            else
            {
                pillBg.color = new Color32(238, 242, 243, 255);
                pillBg.ConfigureBorder(10f, 1.2f, new Color32(194, 204, 206, 255), 0.7f);
                pillLabel.text = "OFF";
                pillLabel.color = new Color32(126, 138, 142, 255);
            }
        }

        private void BuildDisclaimerTelephoneDialog(Transform parent)
        {
            var frame = LovePlusWindowFrame.Create(parent, "About Disclaimer Dialog",
                LovePlusWindowStyle.TelephonePlus, Vector2.zero, new Vector2(226f, 366f));
            frame.raycastTarget = true;
            aboutDisclaimerDialogRoot = frame.gameObject;

            CreateAboutLabel(frame.transform, "Disclaimer Dialog Title", "免责声明",
                14, FontStyle.Bold, TextAnchor.MiddleCenter, AboutTitleInk,
                new Vector2(0f, 159f), new Vector2(196f, 22f));
            AddSolidImage("Disclaimer Dialog Divider", frame.transform, AboutDividerColor,
                new Vector2(0f, 143f), new Vector2(196f, 1f));

            aboutDisclaimerScroll = frame.CreateVerticalScroll(contentHeight: 0f);
            var viewport = aboutDisclaimerScroll.viewport;
            viewport.offsetMin = new Vector2(13f, 58f);
            viewport.offsetMax = new Vector2(-13f, -43f);

            var content = aboutDisclaimerScroll.content;
            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(2, 4, 4, 8);
            layout.spacing = 6f;
            layout.childAlignment = TextAnchor.UpperLeft;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            CreateDisclaimerSection(content, "版权与合规声明",
                "•\u00A0本项目（nlpp-mobile）为非官方开源技术研究与跨平台运行时重实现项目，与 KONAMI、Nintendo 或原版权方无任何关联。\n" +
                "•\u00A0本应用与开源仓库不包含任何受版权保护的原版游戏文件（不含 ROM、镜像、3D 模型、贴图、角色 CG、语音、音乐或剧本）。\n" +
                "•\u00A0使用本应用前，玩家须自备合法拥有的 3DS《New Love Plus+》已解密镜像，在本地电脑通过离线资源构建器生成 .lpk 资源包后导入设备游玩。\n" +
                "•\u00A0请勿在 GitHub Issue、PR 或社区中索要、上传或分享盗版镜像、解密密钥及商业版权素材。");

            CreateDisclaimerSection(content, "开源协议与字体许可",
                "•\u00A0本项目原创源码遵循 MIT License 开源发布；项目按「现状（AS IS）」提供，不附带任何明示或暗示的担保。\n" +
                "•\u00A0随应用分发的全部字体均严格遵循 SIL OFL 1.1 协议，第三方开源库许可清单详见仓库 licenses 目录。");

            AddSolidImage("Disclaimer Footer Divider", frame.transform, AboutDividerColor,
                new Vector2(0f, -130f), new Vector2(196f, 1f));
            var closeButton = LovePlusStandardButton.Create(frame.transform, font,
                "About Disclaimer Close", "关闭", new Vector2(0f, -155f), new Vector2(114f, 34f),
                CancelAboutDialog);
            ConfigureDialogButton(closeButton);

            aboutDisclaimerDialogRoot.SetActive(false);
        }

        private void CreateDisclaimerSection(Transform parent, string heading, string bodyText)
        {
            var headNode = CreateRectObject("Disclaimer Section " + heading, parent);
            var headLabel = headNode.AddComponent<Text>();
            LovePlusFonts.Bind(headLabel, font);
            headLabel.text = heading;
            headLabel.fontSize = 11;
            headLabel.fontStyle = FontStyle.Bold;
            headLabel.color = AboutTitleInk;
            headLabel.alignment = TextAnchor.MiddleLeft;
            headLabel.supportRichText = false;
            headLabel.raycastTarget = false;

            var bodyNode = CreateRectObject("Disclaimer Body " + heading, parent);
            var bodyLabel = bodyNode.AddComponent<Text>();
            LovePlusFonts.Bind(bodyLabel, font);
            bodyLabel.text = bodyText;
            bodyLabel.fontSize = 10;
            bodyLabel.fontStyle = FontStyle.Normal;
            bodyLabel.color = SettingLabelInk;
            bodyLabel.alignment = TextAnchor.UpperLeft;
            bodyLabel.lineSpacing = 1.28f;
            bodyLabel.horizontalOverflow = HorizontalWrapMode.Wrap;
            bodyLabel.verticalOverflow = VerticalWrapMode.Overflow;
            bodyLabel.supportRichText = false;
            bodyLabel.raycastTarget = false;
        }

        private void ConfigureDialogButton(LovePlusStandardButton button)
        {
            button.Label.resizeTextForBestFit = false;
            button.Label.fontSize = 12;
            LovePlusButtonPressSound.Bind(button, () => Play(cursorSound));
        }

        private Text CreateAboutLabel(
            Transform parent,
            string name,
            string value,
            int fontSize,
            FontStyle style,
            TextAnchor alignment,
            Color color,
            Vector2 position,
            Vector2 size)
        {
            var label = SettingsLabel(parent, name, value, fontSize, position, size, alignment);
            label.fontStyle = style;
            label.color = color;
            return label;
        }

        private bool ResolveEffectiveDebugMode()
        {
            if (settings == null) return false;
            var defaultDebug = DefaultDebugEnvironmentProvider?.Invoke() ?? LovePlusGameSettingsState.IsDefaultDebugEnvironment();
            return settings.IsDebugModeEnabled(defaultDebug);
        }

        private void ToggleDebugMode()
        {
            var next = !ResolveEffectiveDebugMode();
            SetDebugModeEnabled(next, showEnabledNotice: next);
        }

        private void SetDebugModeEnabled(bool enabled, bool showEnabledNotice = false)
        {
            if (settings == null || (ResolveEffectiveDebugMode() == enabled && settings.DebugModeOverride.HasValue))
                return;
            settings.DebugModeOverride = enabled;
            Play(confirmSound);
            RefreshAboutControls();
            CommitChange();
            if (enabled && showEnabledNotice)
                ShowAboutModal(aboutDebugNoticeDialogRoot);
        }

        private void OpenExperimentalFeaturesDialog()
        {
            Play(confirmSound);
            RefreshAboutControls();
            ShowAboutModal(aboutExperimentalDialogRoot);
        }

        private void ToggleExperimentalVrCamera()
        {
            if (settings == null) return;
            settings.EnableExperimentalVrCamera = !settings.EnableExperimentalVrCamera;
            Play(confirmSound);
            RefreshAboutControls();
            CommitChange();
        }

        public void RefreshAboutControls()
        {
            if (settings == null) return;
            var debugEnabled = ResolveEffectiveDebugMode();
            if (aboutVersionValueLabel != null)
            {
                var version = string.IsNullOrWhiteSpace(Application.version) ? "1.0.0" : Application.version;
                aboutVersionValueLabel.text = version;
            }
            if (aboutResourceValueLabel != null)
            {
                var resStatus = LovePlusOfflineContent.GetInstalledResourceStatus(Application.persistentDataPath);
                var verStr = string.IsNullOrWhiteSpace(resStatus.ContentVersion) ? "本地" : "v" + resStatus.ContentVersion;
                var patchStr = resStatus.AppliedPatchCount > 0 ? $" (+{resStatus.AppliedPatchCount})" : "";
                var arrow = navigationHost == LovePlusGameSettingsHost.Title && OpenResourceManagementHandler != null ? " ›" : "";
                aboutResourceValueLabel.text = verStr + patchStr + arrow;
            }
            if (aboutDebugModeItem != null)
            {
                aboutDebugModeItem.Selected = debugEnabled;
            }
#if UNITY_ANDROID || UNITY_IOS || UNITY_EDITOR
            RefreshDeveloperToolsVisibility();
#endif
            ApplyToggleStatusPillStyle(aboutDebugPillBg, aboutDebugPillLabel, debugEnabled);
            var vrCameraEnabled = settings.EnableExperimentalVrCamera;
            if (aboutExperimentalHintLabel != null)
            {
                aboutExperimentalHintLabel.text = vrCameraEnabled ? "已开启 1 项 ›" : "管理开关 ›";
                aboutExperimentalHintLabel.color = vrCameraEnabled ? AboutAccentInk : AboutSubtleInk;
            }
            if (aboutExperimentalVrCameraItem != null)
            {
                aboutExperimentalVrCameraItem.Selected = vrCameraEnabled;
            }
            ApplyToggleStatusPillStyle(aboutExperimentalVrCameraPillBg, aboutExperimentalVrCameraPillLabel, vrCameraEnabled);

            if (aboutExportIncludeSaveItem != null)
            {
                aboutExportIncludeSaveItem.Selected = exportLogsIncludeSaveData;
            }
            ApplyToggleStatusPillStyle(aboutExportIncludeSavePillBg, aboutExportIncludeSavePillLabel, exportLogsIncludeSaveData);
            RefreshExportLogsSummaryLabels();
        }

        private void OnAboutResourcePackClicked()
        {
            if (navigationHost == LovePlusGameSettingsHost.Title && OpenResourceManagementHandler != null)
            {
                Play(confirmSound);
                OpenResourceManagementHandler();
                return;
            }
            Play(cursorSound);
            ShowAboutInlineNotice("请先保存进度并返回标题页「数据管理」更新或覆盖资源");
        }

        private void OpenRepositoryUrl()
        {
            Play(confirmSound);
            LaunchExternalUrl(GitHubRepositoryUrl);
            ShowAboutInlineNotice("已在浏览器中打开 GitHub 开源仓库");
        }

        private void ShowAboutModal(GameObject targetDialog)
        {
            if (aboutDialogModal == null || targetDialog == null) return;
            if (aboutBugDialogRoot != null) aboutBugDialogRoot.SetActive(targetDialog == aboutBugDialogRoot);
            if (aboutCreditsDialogRoot != null) aboutCreditsDialogRoot.SetActive(targetDialog == aboutCreditsDialogRoot);
            if (aboutKnownIssuesDialogRoot != null) aboutKnownIssuesDialogRoot.SetActive(targetDialog == aboutKnownIssuesDialogRoot);
            if (aboutDisclaimerDialogRoot != null) aboutDisclaimerDialogRoot.SetActive(targetDialog == aboutDisclaimerDialogRoot);
            if (aboutDebugNoticeDialogRoot != null) aboutDebugNoticeDialogRoot.SetActive(targetDialog == aboutDebugNoticeDialogRoot);
            if (aboutExperimentalDialogRoot != null) aboutExperimentalDialogRoot.SetActive(targetDialog == aboutExperimentalDialogRoot);
            if (aboutExportLogsDialogRoot != null) aboutExportLogsDialogRoot.SetActive(targetDialog == aboutExportLogsDialogRoot);
            if (aboutExportProgressDialog != null) aboutExportProgressDialog.gameObject.SetActive(targetDialog == aboutExportProgressDialog.gameObject);
            aboutDialogModal.gameObject.SetActive(true);
            aboutDialogModal.SetAsLastSibling();
        }

        private void PromptBugReportConfirmation()
        {
            Play(confirmSound);
            ShowAboutModal(aboutBugDialogRoot);
        }

        private void OpenCreditsDialog()
        {
            Play(confirmSound);
            RebuildCreditsContentIfNeeded();
            ShowAboutModal(aboutCreditsDialogRoot);
            ResetCreditsScrollToTop();

            if (Application.isPlaying && isActiveAndEnabled &&
                ContributorsMarkdownProvider == null &&
                !remoteContributorsFetchAttempted && !remoteContributorsFetchRunning)
            {
                StartCoroutine(TryRefreshContributorsFromGitHubCoroutine());
            }
        }

        private void ResetCreditsScrollToTop()
        {
            if (aboutCreditsScroll == null || aboutCreditsScroll.content == null) return;
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(aboutCreditsScroll.content);
            aboutCreditsScroll.StopMovement();
            aboutCreditsScroll.verticalNormalizedPosition = 1f;
        }

        private IEnumerator TryRefreshContributorsFromGitHubCoroutine()
        {
            remoteContributorsFetchRunning = true;
            remoteContributorsFetchAttempted = true;
            try
            {
                foreach (var url in new[] { GitHubContributorsRawMainUrl, GitHubContributorsRawDevelopUrl })
                {
                    using (var request = UnityWebRequest.Get(url))
                    {
                        request.timeout = 4;
                        yield return request.SendWebRequest();
                        if (request.result != UnityWebRequest.Result.Success)
                            continue;

                        var body = request.downloadHandler?.text;
                        if (string.IsNullOrWhiteSpace(body))
                            continue;

                        var parsed = ParseContributorsMarkdown(body);
                        if (parsed.Count == 0 || parsed[0].Names.Count == 0)
                            continue;

                        cachedRemoteContributorsMarkdown = body;
                        if (IsCreditsDialogVisible)
                        {
                            RebuildCreditsContentIfNeeded(force: true);
                            ResetCreditsScrollToTop();
                        }
                        yield break;
                    }
                }
            }
            finally
            {
                remoteContributorsFetchRunning = false;
            }
        }

        private void OpenContributorsDocUrl()
        {
            Play(confirmSound);
            LaunchExternalUrl(GitHubContributorsDocUrl);
            ShowAboutInlineNotice("已在浏览器中打开 GitHub 贡献者名单");
        }

        private void OpenKnownIssuesDialog()
        {
            Play(confirmSound);
            if (aboutKnownIssuesBodyText != null)
                aboutKnownIssuesBodyText.text = LoadKnownIssuesDisplayText();
            ShowAboutModal(aboutKnownIssuesDialogRoot);
            if (aboutKnownIssuesScroll != null && aboutKnownIssuesScroll.content != null)
            {
                Canvas.ForceUpdateCanvases();
                LayoutRebuilder.ForceRebuildLayoutImmediate(aboutKnownIssuesScroll.content);
                aboutKnownIssuesScroll.StopMovement();
                aboutKnownIssuesScroll.verticalNormalizedPosition = 1f;
            }
        }

        public static string LoadKnownIssuesDisplayText()
        {
            string raw = null;
#if UNITY_EDITOR
            try
            {
                var docsFile = Path.GetFullPath(Path.Combine(Application.dataPath, "..", KnownIssuesDocsRelativePath));
                if (File.Exists(docsFile))
                    raw = File.ReadAllText(docsFile, Encoding.UTF8);
            }
            catch
            {
                raw = null;
            }
#endif
            if (string.IsNullOrWhiteSpace(raw))
            {
                var asset = LovePlusResources.Load<TextAsset>(KnownIssuesResourceName) ??
                            Resources.Load<TextAsset>(KnownIssuesResourceName);
                raw = asset != null ? asset.text : null;
            }
            if (string.IsNullOrWhiteSpace(raw))
                return "暂无已知问题记录。";

            return raw.Replace("\r\n", "\n")
                .Replace("\r", "\n")
                .Replace("• ", "•\u00A0")
                .Trim();
        }

        private void OpenDisclaimerDialog()
        {
            Play(confirmSound);
            ShowAboutModal(aboutDisclaimerDialogRoot);
            if (aboutDisclaimerScroll != null && aboutDisclaimerScroll.content != null)
            {
                Canvas.ForceUpdateCanvases();
                LayoutRebuilder.ForceRebuildLayoutImmediate(aboutDisclaimerScroll.content);
                aboutDisclaimerScroll.StopMovement();
                aboutDisclaimerScroll.verticalNormalizedPosition = 1f;
            }
        }

        private void ConfirmCopyAndOpenBugReport()
        {
            Play(confirmSound);
            DismissAboutDialogImmediately();
            var report = BuildEffectiveBugReport();
            try
            {
                if (ClipboardWriteHandler != null)
                    ClipboardWriteHandler(report);
                else
                    GUIUtility.systemCopyBuffer = report;

                ShowAboutInlineNotice("已复制诊断信息到剪贴板，正在打开 GitHub…");
                LaunchExternalUrl(GitHubBugReportUrl);
            }
            catch (Exception error)
            {
                ShowAboutInlineNotice("复制剪贴板失败：" + error.Message, isWarning: true);
            }
        }

        private void CancelAboutDialog()
        {
            if (isExportingDiagnosticArchive) return;
            Play(cancelSound);
            DismissAboutDialogImmediately();
        }

        private void DismissAboutDialogImmediately()
        {
            if (isExportingDiagnosticArchive) return;
            if (aboutBugDialogRoot != null) aboutBugDialogRoot.SetActive(false);
            if (aboutCreditsDialogRoot != null) aboutCreditsDialogRoot.SetActive(false);
            if (aboutKnownIssuesDialogRoot != null) aboutKnownIssuesDialogRoot.SetActive(false);
            if (aboutDisclaimerDialogRoot != null) aboutDisclaimerDialogRoot.SetActive(false);
            if (aboutDebugNoticeDialogRoot != null) aboutDebugNoticeDialogRoot.SetActive(false);
            if (aboutExperimentalDialogRoot != null) aboutExperimentalDialogRoot.SetActive(false);
            if (aboutExportLogsDialogRoot != null) aboutExportLogsDialogRoot.SetActive(false);
            if (aboutExportProgressDialog != null) aboutExportProgressDialog.gameObject.SetActive(false);
            if (aboutDialogModal != null) aboutDialogModal.gameObject.SetActive(false);
        }

        private void ShowAboutInlineNotice(string message, bool isWarning = false)
        {
            if (aboutFeedbackNoticeLabel == null) return;
            aboutFeedbackNoticeLabel.text = message ?? string.Empty;
            aboutFeedbackNoticeLabel.color = isWarning
                ? new Color32(177, 103, 33, 255)
                : AboutAccentInk;
            aboutFeedbackNoticeLabel.gameObject.SetActive(!string.IsNullOrWhiteSpace(message));
        }

        private void LaunchExternalUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return;
            if (OpenExternalUrlHandler != null)
                OpenExternalUrlHandler(url);
            else
                Application.OpenURL(url);
        }

        private string BuildEffectiveBugReport()
        {
            var provided = BugReportProvider?.Invoke();
            if (!string.IsNullOrWhiteSpace(provided)) return provided;

            var sb = new StringBuilder();
            var defaultDebug = DefaultDebugEnvironmentProvider?.Invoke() ?? LovePlusGameSettingsState.IsDefaultDebugEnvironment();
            sb.AppendLine("=== nlpp-mobile Bug 诊断报告 ===");
            sb.AppendLine($"时间: {DateTime.Now:yyyy-MM-dd HH:mm:ss zzz}");
            sb.AppendLine($"版本: v{Application.version} | Unity {Application.unityVersion} | 构建={(defaultDebug ? "Debug" : "Release")} | 调试模式={(ResolveEffectiveDebugMode() ? "开启" : "关闭")}");
            sb.AppendLine($"设备: {SystemInfo.deviceModel} | 系统: {SystemInfo.operatingSystem} ({Application.platform})");
            sb.AppendLine($"屏幕: {Screen.width}x{Screen.height} | SafeArea: {Screen.safeArea.x:0},{Screen.safeArea.y:0},{Screen.safeArea.width:0}x{Screen.safeArea.height:0}");
            sb.AppendLine($"设置入口: {navigationHost}");
            sb.AppendLine();
            sb.AppendLine("=== 最新运行日志 ===");
            sb.AppendLine(LovePlusDiagnosticLogBuffer.FormatRecentLogs());
            return sb.ToString().TrimEnd();
        }

        private void BackFromAboutPage()
        {
            if (isExportingDiagnosticArchive)
                return;
            if (IsAboutModalVisible)
            {
                CancelAboutDialog();
                return;
            }
            if (aboutFromHost)
            {
                Close();
            }
            else
            {
                CloseSubpage();
                Play(cancelSound);
            }
        }

        private LovePlusDiagnosticLogService ResolveDiagnosticLogService() =>
            DiagnosticLogServiceProvider != null
                ? DiagnosticLogServiceProvider()
                : LovePlusDiagnosticLogger.ActiveService;

        private static string ResolveDefaultDiagnosticSaveDirectory()
        {
            var persistent = Application.persistentDataPath;
            var mobileSaves = Path.Combine(persistent, "LovePlusSaves");
            if (Directory.Exists(mobileSaves)) return mobileSaves;
            var legacySaves = Path.Combine(persistent, "saves");
            return Directory.Exists(legacySaves) ? legacySaves : mobileSaves;
        }

        private void RefreshExportLogsSummaryLabels()
        {
            var svc = DiagnosticLogServiceProvider != null
                ? DiagnosticLogServiceProvider()
                : LovePlusDiagnosticLogger.RuntimeService;
            if (svc == null)
            {
                if (aboutExportLogsHintLabel != null)
                {
                    aboutExportLogsHintLabel.text = "保存至手机 ›";
                    aboutExportLogsHintLabel.color = AboutSubtleInk;
                }
                if (aboutExportLogsStatsLabel != null)
                    aboutExportLogsStatsLabel.text = "诊断日志服务准备就绪（上限 20 MB）";
                return;
            }

            var stats = svc.GetStorageStats();
            var hasAbnormal = stats.RecoveredPreviousAbnormalExit || stats.AbnormalFileCount > 0;
            if (aboutExportLogsHintLabel != null)
            {
                aboutExportLogsHintLabel.text = hasAbnormal ? "含异常记录 ›" : "保存至手机 ›";
                aboutExportLogsHintLabel.color = hasAbnormal ? new Color32(177, 103, 33, 255) : AboutSubtleInk;
            }
            if (aboutExportLogsStatsLabel != null)
            {
                var line1 = $"已记录 {stats.TotalFileCount} 个日志文件（{LovePlusDiagnosticArchiveExporter.FormatBytes(stats.TotalBytes)} / {LovePlusDiagnosticArchiveExporter.FormatBytes(stats.MaxTotalBytes)}）";
                aboutExportLogsStatsLabel.text = hasAbnormal
                    ? line1 + $"\n含 {Math.Max(1, stats.AbnormalFileCount)} 份异常/崩溃保留记录"
                    : line1;
                aboutExportLogsStatsLabel.color = hasAbnormal ? new Color32(177, 103, 33, 255) : AboutAccentInk;
            }
        }

        private void OpenExportLogsDialog()
        {
            if (isExportingDiagnosticArchive) return;
            Play(confirmSound);
            RefreshAboutControls();
            ShowAboutModal(aboutExportLogsDialogRoot);
        }

        private void ToggleExportIncludeSaveData()
        {
            if (isExportingDiagnosticArchive) return;
            exportLogsIncludeSaveData = !exportLogsIncludeSaveData;
            Play(confirmSound);
            RefreshAboutControls();
        }

        private void StartExportDiagnosticLogs()
        {
            if (isExportingDiagnosticArchive) return;
            Play(confirmSound);
            if (Application.isPlaying && isActiveAndEnabled)
            {
                StartCoroutine(ExportDiagnosticLogsCoroutine());
            }
            else
            {
                var routine = ExportDiagnosticLogsCoroutine();
                while (routine.MoveNext())
                {
                    // Drain async Task wait in headless EditMode tests without hanging.
                }
            }
        }

        internal IEnumerator CreateExportDiagnosticLogsCoroutineForTests() => ExportDiagnosticLogsCoroutine();

        private IEnumerator ExportDiagnosticLogsCoroutine()
        {
            if (isExportingDiagnosticArchive) yield break;
            isExportingDiagnosticArchive = true;
            CleanupPendingDiagnosticExportTemp();

            if (aboutExportProgressDialog != null)
            {
                aboutExportProgressDialog.ShowLoading("正在准备诊断数据…\n已完成 0%");
                ShowAboutModal(aboutExportProgressDialog.gameObject);
            }

            // Yield one frame so the progress modal & spinner render before any preparation starts.
            yield return null;

            string summaryReport;
            string saveRoot;
            string activeSlot;
            LovePlusDiagnosticLogService logService;
            try
            {
                PrepareSaveStoreForExportHandler?.Invoke();
                summaryReport = BuildEffectiveBugReport();
                saveRoot = SaveDirectoryProvider != null
                    ? SaveDirectoryProvider()
                    : ResolveDefaultDiagnosticSaveDirectory();
                activeSlot = ActiveSaveSlotProvider?.Invoke();
                logService = ResolveDiagnosticLogService();
            }
            catch (Exception prepError)
            {
                FinishDiagnosticExportWithFailure("准备诊断数据时出错：" + prepError.Message);
                yield break;
            }

            var appVer = string.IsNullOrWhiteSpace(Application.version) ? "1.0.0" : Application.version;
            var safeVer = appVer.Replace('/', '-').Replace('\\', '-').Replace(' ', '_');
            var exportFileName = $"NLPP-Diag-{safeVer}-{DateTime.Now:yyyyMMdd-HHmmss}.zip";
            var tempBase = Application.temporaryCachePath;
            if (string.IsNullOrWhiteSpace(tempBase))
                tempBase = Path.GetTempPath();
            var tempDir = Path.Combine(tempBase, "nlpp-diag-export-" + Guid.NewGuid().ToString("N"));
            var tempZipPath = Path.Combine(tempDir, exportFileName);
            pendingDiagnosticExportTempDir = tempDir;
            pendingDiagnosticExportFileName = exportFileName;

            var includeSaves = exportLogsIncludeSaveData;
            volatileStageText = "正在压缩运行日志…";
            volatilePercent = 2;
            var displayedPercent = -1;
            string displayedStage = null;

            var packTask = LovePlusDiagnosticArchiveExporter.CreateArchiveAsync(
                logService,
                tempZipPath,
                summaryReport,
                includeSaves,
                saveRoot,
                activeSlot,
                progress =>
                {
                    volatileStageText = progress.Stage;
                    volatilePercent = progress.Percent;
                });

            while (!packTask.IsCompleted)
            {
                var curPct = volatilePercent;
                var curStage = volatileStageText;
                if (aboutExportProgressDialog != null &&
                    aboutExportProgressDialog.MessageLabel != null &&
                    (curPct != displayedPercent || !string.Equals(curStage, displayedStage, StringComparison.Ordinal)))
                {
                    displayedPercent = curPct;
                    displayedStage = curStage;
                    aboutExportProgressDialog.MessageLabel.text = $"{curStage}\n已完成 {curPct}%";
                }
                yield return null;
            }

            if (packTask.IsFaulted || packTask.IsCanceled)
            {
                var baseErr = packTask.Exception?.GetBaseException();
                LovePlusDiagnosticLogger.Error("DIAG", "打包诊断日志 ZIP 失败: " + baseErr?.Message, baseErr?.StackTrace);
                FinishDiagnosticExportWithFailure("压缩日志文件失败，请检查手机剩余空间后重试。");
                yield break;
            }

            var result = packTask.Result;
            if (aboutExportProgressDialog != null && aboutExportProgressDialog.MessageLabel != null)
            {
                aboutExportProgressDialog.MessageLabel.text =
                    $"压缩完成（{LovePlusDiagnosticArchiveExporter.FormatBytes(result.ArchiveBytes)}）\n请在系统界面选择保存位置…";
            }
            yield return null;

            if (DiagnosticArchiveSaveHandler != null)
            {
                try
                {
                    DiagnosticArchiveSaveHandler(
                        result.ArchivePath,
                        result.ArchiveFileName,
                        OnDiagnosticArchiveExported,
                        OnDiagnosticArchiveExportError);
                }
                catch (Exception handlerError)
                {
                    FinishDiagnosticExportWithFailure("导出保存失败：" + handlerError.Message);
                }
                yield break;
            }

            SaveDiagnosticArchiveToPlatformStorage(result.ArchivePath, result.ArchiveFileName);
        }

        private volatile string volatileStageText;
        private volatile int volatilePercent;

        private void SaveDiagnosticArchiveToPlatformStorage(string tempZipPath, string exportFileName)
        {
            try
            {
                LovePlusDiagnosticLogger.NotifySystemModalOpen(true, "ExportDiagnosticZip");
#if UNITY_EDITOR
                var savePath = UnityEditor.EditorUtility.SaveFilePanel("导出诊断日志包 (.zip)", "", exportFileName, "zip");
                LovePlusDiagnosticLogger.NotifySystemModalOpen(false, "ExportDiagnosticZip");
                if (string.IsNullOrWhiteSpace(savePath))
                {
                    OnDiagnosticArchiveExported(string.Empty);
                }
                else
                {
                    File.Copy(tempZipPath, savePath, overwrite: true);
                    OnDiagnosticArchiveExported("ok");
                }
#elif UNITY_ANDROID
                var receiver = EnsureDiagnosticExportReceiver();
                using (var picker = new AndroidJavaClass("dev.loveplus.content.LocalSavePicker"))
                {
                    picker.CallStatic("exportZip", receiver.gameObject.name, tempZipPath, exportFileName);
                }
#elif UNITY_IOS
                var receiver = EnsureDiagnosticExportReceiver();
                lp_save_export(receiver.gameObject.name, tempZipPath);
#else
                var fallbackDir = Path.Combine(Application.persistentDataPath, "exports");
                Directory.CreateDirectory(fallbackDir);
                var destPath = Path.Combine(fallbackDir, exportFileName);
                File.Copy(tempZipPath, destPath, overwrite: true);
                LovePlusDiagnosticLogger.NotifySystemModalOpen(false, "ExportDiagnosticZip");
                OnDiagnosticArchiveExported("ok");
#endif
            }
            catch (Exception error)
            {
                LovePlusDiagnosticLogger.NotifySystemModalOpen(false, "ExportDiagnosticZip");
                FinishDiagnosticExportWithFailure("无法打开系统文件保存器：" + error.Message);
            }
        }

        private DiagnosticExportFileReceiver EnsureDiagnosticExportReceiver()
        {
            if (diagnosticExportReceiver != null) return diagnosticExportReceiver;
            var go = new GameObject("LovePlusDiagExportReceiver_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            go.transform.SetParent(transform, false);
            diagnosticExportReceiver = go.AddComponent<DiagnosticExportFileReceiver>();
            diagnosticExportReceiver.ExportCompleted = OnDiagnosticArchiveExported;
            diagnosticExportReceiver.ExportError = OnDiagnosticArchiveExportError;
            return diagnosticExportReceiver;
        }

        private void OnDiagnosticArchiveExported(string status)
        {
            LovePlusDiagnosticLogger.NotifySystemModalOpen(false, "ExportDiagnosticZip");
            var exportedName = pendingDiagnosticExportFileName;
            CleanupPendingDiagnosticExportTemp();
            isExportingDiagnosticArchive = false;

            if (string.IsNullOrWhiteSpace(status))
            {
                DismissAboutDialogImmediately();
                ShowAboutInlineNotice("已取消导出诊断日志");
                return;
            }

            LovePlusDiagnosticLogger.Info("DIAG", $"用户成功导出诊断日志包: {exportedName} (includeSave={exportLogsIncludeSaveData})");
            if (aboutExportProgressDialog != null)
            {
                ShowAboutModal(aboutExportProgressDialog.gameObject);
                aboutExportProgressDialog.ShowAcknowledgement(
                    $"诊断日志包已保存至手机：\n{exportedName}",
                    () =>
                    {
                        Play(confirmSound);
                        DismissAboutDialogImmediately();
                        ShowAboutInlineNotice("已导出诊断日志：" + exportedName);
                    },
                    label: "O K");
            }
            else
            {
                DismissAboutDialogImmediately();
                ShowAboutInlineNotice("已导出诊断日志：" + exportedName);
            }
        }

        private void OnDiagnosticArchiveExportError(string errorMessage)
        {
            LovePlusDiagnosticLogger.NotifySystemModalOpen(false, "ExportDiagnosticZip");
            FinishDiagnosticExportWithFailure(string.IsNullOrWhiteSpace(errorMessage)
                ? "保存诊断日志失败，请检查剩余空间与存储权限。"
                : errorMessage);
        }

        private void FinishDiagnosticExportWithFailure(string message)
        {
            CleanupPendingDiagnosticExportTemp();
            isExportingDiagnosticArchive = false;
            if (aboutExportProgressDialog != null)
            {
                ShowAboutModal(aboutExportProgressDialog.gameObject);
                aboutExportProgressDialog.ShowAcknowledgement(
                    message ?? "导出诊断日志失败。",
                    () =>
                    {
                        Play(cancelSound);
                        DismissAboutDialogImmediately();
                        ShowAboutInlineNotice(message ?? "导出诊断日志失败", isWarning: true);
                    },
                    label: "O K");
            }
            else
            {
                DismissAboutDialogImmediately();
                ShowAboutInlineNotice(message ?? "导出诊断日志失败", isWarning: true);
            }
        }

        private void CleanupPendingDiagnosticExportTemp()
        {
            var dir = pendingDiagnosticExportTempDir;
            pendingDiagnosticExportTempDir = null;
            if (string.IsNullOrWhiteSpace(dir)) return;
            try
            {
                if (Directory.Exists(dir))
                    Directory.Delete(dir, recursive: true);
            }
            catch
            {
                // Best-effort cleanup of temp export staging folder.
            }
        }

        private sealed class DiagnosticExportFileReceiver : MonoBehaviour
        {
            public Action<string> ExportCompleted;
            public Action<string> ExportError;

            [UnityEngine.Scripting.Preserve]
            public void OnSaveExported(string status) => ExportCompleted?.Invoke(status ?? string.Empty);

            [UnityEngine.Scripting.Preserve]
            public void OnSaveExportError(string error) => ExportError?.Invoke(error ?? "保存诊断日志失败。");
        }
    }
}
