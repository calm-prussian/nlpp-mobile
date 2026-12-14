using System;
using System.IO;
using System.Text;
using LovePlus.Content;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusGameSettingsOverlay
    {
        public const string GitHubRepositoryUrl = "https://github.com/dongxuan/nlpp-mobile";
        public const string GitHubBugReportUrl = "https://github.com/dongxuan/nlpp-mobile/issues/new?template=bug_report.yml";
        public const string KnownIssuesDocsRelativePath = "docs/known-issues.txt";
        public const string KnownIssuesResourceName = "LovePlusKnownIssues";

        private static readonly Vector2 AboutPanelSize = new Vector2(226f, 416f);
        private static readonly Color32 AboutTitleInk = new Color32(34, 54, 58, 255);
        private static readonly Color32 AboutSubtleInk = new Color32(96, 118, 122, 255);
        private static readonly Color32 AboutAccentInk = new Color32(28, 138, 134, 255);
        private static readonly Color32 AboutDividerColor = new Color32(200, 218, 219, 255);

        private GameObject aboutPageRoot;
        private RectTransform aboutPanelArea;
        private RectTransform aboutPanel;
        private Text aboutVersionValueLabel;
        private LovePlusOptionMenuItem aboutDebugModeItem;
        private LovePlusRoundedRectGraphic aboutDebugPillBg;
        private Text aboutDebugPillLabel;
        private Text aboutFeedbackNoticeLabel;

        // Shared TelephonePlus modal dialogs
        private RectTransform aboutDialogModal;
        private RectTransform aboutDialogArea;
        private GameObject aboutBugDialogRoot;
        private LovePlusStandardButton aboutBugCancelButton;
        private LovePlusStandardButton aboutBugConfirmButton;
        private GameObject aboutCreditsDialogRoot;
        private GameObject aboutKnownIssuesDialogRoot;
        private ScrollRect aboutKnownIssuesScroll;
        private Text aboutKnownIssuesBodyText;
        private GameObject aboutDisclaimerDialogRoot;
        private ScrollRect aboutDisclaimerScroll;
        private GameObject aboutDebugNoticeDialogRoot;

        private bool aboutFromHost;

        public Func<string> BugReportProvider { get; set; }
        public Action<string> OpenExternalUrlHandler { get; set; }
        public Action<string> ClipboardWriteHandler { get; set; }
        public Func<bool> DefaultDebugEnvironmentProvider { get; set; }

        public bool IsAboutVisible => aboutPageRoot != null && aboutPageRoot.activeInHierarchy;
        public bool IsAboutModalVisible => aboutDialogModal != null && aboutDialogModal.gameObject.activeInHierarchy;
        public bool IsBugReportDialogVisible => IsAboutModalVisible && aboutBugDialogRoot != null && aboutBugDialogRoot.activeSelf;
        public bool IsCreditsDialogVisible => IsAboutModalVisible && aboutCreditsDialogRoot != null && aboutCreditsDialogRoot.activeSelf;
        public bool IsKnownIssuesDialogVisible => IsAboutModalVisible && aboutKnownIssuesDialogRoot != null && aboutKnownIssuesDialogRoot.activeSelf;
        public bool IsDisclaimerDialogVisible => IsAboutModalVisible && aboutDisclaimerDialogRoot != null && aboutDisclaimerDialogRoot.activeSelf;
        public bool IsDebugNoticeDialogVisible => IsAboutModalVisible && aboutDebugNoticeDialogRoot != null && aboutDebugNoticeDialogRoot.activeSelf;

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
            LovePlusTitleBar.CreateScreen(aboutPageRoot.transform, font, "About Title Bar", "关于");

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
                new Vector2(0f, 183f), new Vector2(204f, 24f));
            titleLabel.resizeTextForBestFit = false;

            var accentBar = RoundedSurface(aboutPanel, "About Header Accent",
                new Vector2(0f, 167f), new Vector2(44f, 2.5f), 1.25f, new Color32(102, 206, 206, 220));
            accentBar.raycastTarget = false;
            AddSolidImage("About Header Divider", aboutPanel, AboutDividerColor,
                new Vector2(0f, 158f), new Vector2(198f, 1f));

            // 8 DataPlate items stacked cleanly inside the panel
            const float firstRowY = 132f;
            const float rowStep = 40f;
            const float rowWidth = 200f;
            const float rowHeight = 35f;

            // 1. 版本号
            var versionItem = CreateAboutDataPlateItem(
                aboutPanel, "About Version Item", "版本号",
                new Vector2(0f, firstRowY), rowWidth, rowHeight, null, interactive: false);
            aboutVersionValueLabel = AddDataPlateRightText(versionItem, "About Version Value",
                string.Empty, 11, FontStyle.Normal, AboutSubtleInk);

            // 2. 调试模式 ON/OFF
            aboutDebugModeItem = CreateAboutDataPlateItem(
                aboutPanel, "About Debug Mode Item", "调试模式",
                new Vector2(0f, firstRowY - rowStep * 1f), rowWidth, rowHeight,
                ToggleDebugMode, interactive: true);
            CreateDebugStatusPill(aboutDebugModeItem);

            // 3. 实验功能（暂时点击无用）
            var experimentalItem = CreateAboutDataPlateItem(
                aboutPanel, "About Experimental Item", "实验功能",
                new Vector2(0f, firstRowY - rowStep * 2f), rowWidth, rowHeight,
                null, interactive: false);
            AddDataPlateRightText(experimentalItem, "About Experimental Hint",
                "敬请期待", 10, FontStyle.Normal, new Color32(154, 166, 170, 255));

            // 4. 开源仓库
            var repoItem = CreateAboutDataPlateItem(
                aboutPanel, "About Open Repository", "开源仓库",
                new Vector2(0f, firstRowY - rowStep * 3f), rowWidth, rowHeight,
                OpenRepositoryUrl, interactive: true);
            AddDataPlateRightText(repoItem, "About Repo Hint",
                "GitHub ›", 10, FontStyle.Normal, AboutSubtleInk);

            // 5. 反馈
            var bugItem = CreateAboutDataPlateItem(
                aboutPanel, "About Report Bug", "反馈",
                new Vector2(0f, firstRowY - rowStep * 4f), rowWidth, rowHeight,
                PromptBugReportConfirmation, interactive: true);
            AddDataPlateRightText(bugItem, "About Bug Hint",
                "问题上报 ›", 10, FontStyle.Normal, AboutSubtleInk);

            // 6. 致谢
            var creditsItem = CreateAboutDataPlateItem(
                aboutPanel, "About Credits Item", "致谢",
                new Vector2(0f, firstRowY - rowStep * 5f), rowWidth, rowHeight,
                OpenCreditsDialog, interactive: true);
            AddDataPlateRightText(creditsItem, "About Credits Hint",
                "致谢名单 ›", 10, FontStyle.Normal, AboutSubtleInk);

            // 7. 已知问题
            var knownIssuesItem = CreateAboutDataPlateItem(
                aboutPanel, "About Known Issues Item", "已知问题",
                new Vector2(0f, firstRowY - rowStep * 6f), rowWidth, rowHeight,
                OpenKnownIssuesDialog, interactive: true);
            AddDataPlateRightText(knownIssuesItem, "About Known Issues Hint",
                "查看详情 ›", 10, FontStyle.Normal, AboutSubtleInk);

            // 8. 免责声明
            var disclaimerItem = CreateAboutDataPlateItem(
                aboutPanel, "About Disclaimer Item", "免责声明",
                new Vector2(0f, firstRowY - rowStep * 7f), rowWidth, rowHeight,
                OpenDisclaimerDialog, interactive: true);
            AddDataPlateRightText(disclaimerItem, "About Disclaimer Hint",
                "查看详情 ›", 10, FontStyle.Normal, AboutSubtleInk);

            aboutFeedbackNoticeLabel = CreateAboutLabel(aboutPanel, "About Feedback Notice", string.Empty,
                9, FontStyle.Normal, TextAnchor.MiddleCenter, AboutAccentInk,
                new Vector2(0f, -186f), new Vector2(198f, 18f));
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
                LovePlusWindowStyle.TelephonePlus, Vector2.zero, new Vector2(222f, 272f));
            frame.raycastTarget = true;
            aboutCreditsDialogRoot = frame.gameObject;

            CreateAboutLabel(frame.transform, "Credits Dialog Title", "致 谢",
                15, FontStyle.Bold, TextAnchor.MiddleCenter, AboutTitleInk,
                new Vector2(0f, 109f), new Vector2(194f, 22f));
            CreateAboutLabel(frame.transform, "Credits Dialog Subtitle", "SPECIAL THANKS",
                8, FontStyle.Bold, TextAnchor.MiddleCenter, AboutAccentInk,
                new Vector2(0f, 92f), new Vector2(194f, 14f));
            AddSolidImage("Credits Dialog Divider", frame.transform, AboutDividerColor,
                new Vector2(0f, 80f), new Vector2(188f, 1f));

            var contributors = new[] { "yseternal", "codex", "gemini" };
            const float startY = 48f;
            const float stepY = 38f;
            for (var i = 0; i < contributors.Length; i++)
            {
                var y = startY - i * stepY;
                var card = RoundedSurface(frame.transform, "Credit Card " + contributors[i],
                    new Vector2(0f, y), new Vector2(184f, 30f), 7f, new Color32(244, 251, 251, 255));
                card.ConfigureBorder(7f, 1.2f, new Color32(186, 224, 225, 255), 0.7f);

                CreateAboutLabel(card.transform, "Credit Accent Left", "✦",
                    9, FontStyle.Normal, TextAnchor.MiddleCenter, new Color32(82, 192, 194, 255),
                    new Vector2(-72f, 0f), new Vector2(18f, 22f));
                var nameLabel = CreateAboutLabel(card.transform, "Credit Name " + contributors[i], contributors[i],
                    13, FontStyle.Bold, TextAnchor.MiddleCenter, AboutTitleInk,
                    Vector2.zero, new Vector2(126f, 24f));
                nameLabel.resizeTextForBestFit = false;
                CreateAboutLabel(card.transform, "Credit Accent Right", "✦",
                    9, FontStyle.Normal, TextAnchor.MiddleCenter, new Color32(82, 192, 194, 255),
                    new Vector2(72f, 0f), new Vector2(18f, 22f));
            }

            CreateAboutLabel(frame.transform, "Credits Dialog Footer", "感谢每一位为本项目付出心血的贡献者",
                9, FontStyle.Normal, TextAnchor.MiddleCenter, AboutSubtleInk,
                new Vector2(0f, -64f), new Vector2(190f, 16f));

            var closeButton = LovePlusStandardButton.Create(frame.transform, font,
                "About Credits Close", "关闭", new Vector2(0f, -104f), new Vector2(114f, 34f),
                CancelAboutDialog);
            ConfigureDialogButton(closeButton);

            aboutCreditsDialogRoot.SetActive(false);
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

        public void RefreshAboutControls()
        {
            if (settings == null) return;
            var debugEnabled = ResolveEffectiveDebugMode();
            if (aboutVersionValueLabel != null)
            {
                var version = string.IsNullOrWhiteSpace(Application.version) ? "1.0.0" : Application.version;
                aboutVersionValueLabel.text = version;
            }
            if (aboutDebugModeItem != null)
            {
                aboutDebugModeItem.Selected = debugEnabled;
            }
            if (aboutDebugPillBg != null && aboutDebugPillLabel != null)
            {
                if (debugEnabled)
                {
                    aboutDebugPillBg.color = new Color32(226, 248, 247, 255);
                    aboutDebugPillBg.ConfigureBorder(10f, 1.2f, new Color32(72, 206, 206, 255), 0.7f);
                    aboutDebugPillLabel.text = "ON";
                    aboutDebugPillLabel.color = AboutAccentInk;
                }
                else
                {
                    aboutDebugPillBg.color = new Color32(238, 242, 243, 255);
                    aboutDebugPillBg.ConfigureBorder(10f, 1.2f, new Color32(194, 204, 206, 255), 0.7f);
                    aboutDebugPillLabel.text = "OFF";
                    aboutDebugPillLabel.color = new Color32(126, 138, 142, 255);
                }
            }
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
            ShowAboutModal(aboutCreditsDialogRoot);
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
            Play(cancelSound);
            DismissAboutDialogImmediately();
        }

        private void DismissAboutDialogImmediately()
        {
            if (aboutBugDialogRoot != null) aboutBugDialogRoot.SetActive(false);
            if (aboutCreditsDialogRoot != null) aboutCreditsDialogRoot.SetActive(false);
            if (aboutKnownIssuesDialogRoot != null) aboutKnownIssuesDialogRoot.SetActive(false);
            if (aboutDisclaimerDialogRoot != null) aboutDisclaimerDialogRoot.SetActive(false);
            if (aboutDebugNoticeDialogRoot != null) aboutDebugNoticeDialogRoot.SetActive(false);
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
    }
}
