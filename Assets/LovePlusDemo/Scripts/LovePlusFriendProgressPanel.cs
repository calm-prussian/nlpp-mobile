using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Unified Friend & Lover Mode Debug modal with full-screen backdrop,
    /// live sbin/object banner, fast-forward to choice, room-only parameter editor,
    /// diagnostics, and one-tap bug reporting.</summary>
    public sealed class LovePlusFriendProgressPanel : MonoBehaviour
    {
        private const string DefaultNotice = "只读快照 · 绿色已满足 / 橙色未满足 / 灰色未知";
        private const string DefaultLoverNotice = "恋人调试 · 房间页可修改参数并刷新，剧情中支持快进";
        private static readonly string[] AbilityNames = { "运动", "知识", "感性", "魅力" };

        private Font uiFont;
        private Text titleLabel;
        private RectTransform scriptBannerRect;
        private Image scriptBannerBg;
        private Text scriptBanner;
        private Button fastForwardButton;
        private Text fastForwardLabel;
        private Button copyReportButton;
        private Button refreshProgressButton;
        private Button applyProgressButton;
        private Button finishDebugTestButton;
        private Button closeProgressButton;

        private readonly Button[] girls = new Button[3];
        private GameObject loverIdentityBar;
        private Text loverIdentityText;

        private readonly Button[] pages = new Button[4];
        private readonly Text[] pageLabels = new Text[4];

        private Text summary, context, body, notice;
        private RectTransform progressFill, capMark;
        private ScrollRect scroll;
        private RectTransform bodyTextRect;
        private RectTransform editorContentRect;
        private RectTransform editorTopAnchor;

        // Session delegates & state
        private bool loverMode;
        private Func<int, LovePlusFriendProgressDebug> captureFriend;
        private Func<LovePlusLoverDebugData> captureLover;
        private Action fastForwardAction;
        private Func<LovePlusRoomDebugEditRequest, string> applyRoomEdits;
        private Action finishDebugTestAction;
        private Action closed;

        private LovePlusFriendProgressDebug friendData;
        private LovePlusLoverDebugData loverData;
        private LovePlusRoomDebugEditRequest draft;
        private int girl, page;

        public bool IsVisible => gameObject.activeSelf;
        public bool IsLoverMode => loverMode;
        public string VisibleBody => body.text;
        public string ScriptBannerText => scriptBanner.text;
        public bool FastForwardVisible => fastForwardButton != null && fastForwardButton.gameObject.activeSelf;
        public bool FastForwardInteractable => fastForwardButton != null && fastForwardButton.interactable;

        public static LovePlusFriendProgressPanel Create(Transform parent, Canvas owner, Font font)
        {
            var root = Rect(parent, "Friend Progress Debug Window", Vector2.zero, Vector2.zero);
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.offsetMin = root.offsetMax = Vector2.zero;

            // Full-screen shadow backdrop above HUD/status bars and subpage overlays.
            var overlay = root.gameObject.AddComponent<Canvas>();
            overlay.overrideSorting = true;
            overlay.sortingOrder = (owner != null ? owner.sortingOrder : 10) + 10;
            root.gameObject.AddComponent<GraphicRaycaster>();
            var backdrop = root.gameObject.AddComponent<Image>();
            backdrop.color = new Color(0f, 0f, 0f, 0.58f);
            backdrop.raycastTarget = true;

            var panel = root.gameObject.AddComponent<LovePlusFriendProgressPanel>();
            panel.uiFont = font;

            var safe = Rect(root, "Friend Progress Safe Area", Vector2.zero, Vector2.zero);
            safe.anchorMin = Vector2.zero;
            safe.anchorMax = Vector2.one;
            safe.offsetMin = safe.offsetMax = Vector2.zero;
            safe.gameObject.AddComponent<LovePlusSafeArea>();

            var frame = LovePlusWindowFrame.Create(safe, "Friend Progress Frame", LovePlusWindowStyle.TelephonePlus,
                Vector2.zero, new Vector2(232, 392));
            frame.raycastTarget = true;

            panel.titleLabel = Label(frame.transform, font, "Title", "朋友模式 · DEBUG", 12,
                new Vector2(0, 178), new Vector2(214, 18));

            panel.scriptBannerRect = Rect(frame.transform, "Active Script Banner", new Vector2(0, 158), new Vector2(212, 18));
            panel.scriptBannerBg = panel.scriptBannerRect.gameObject.AddComponent<Image>();
            panel.scriptBannerBg.color = new Color32(238, 244, 245, 255);
            panel.scriptBannerBg.raycastTarget = false;
            panel.scriptBanner = Label(panel.scriptBannerRect, font, "Active Script Text", "", 8,
                Vector2.zero, new Vector2(204, 16));
            panel.scriptBanner.resizeTextForBestFit = true;
            panel.scriptBanner.resizeTextMinSize = 6;
            panel.scriptBanner.resizeTextMaxSize = 8;

            panel.fastForwardButton = LovePlusPillButton.Create(frame.transform, font, "Fast Forward Scenario", "快进",
                new Vector2(81, 158), panel.TriggerFastForward, new Vector2(50, 21));
            panel.fastForwardLabel = panel.fastForwardButton.GetComponentInChildren<Text>();
            panel.fastForwardButton.gameObject.SetActive(false);

            for (var i = 0; i < 3; i++)
            {
                var index = i;
                panel.girls[i] = LovePlusPillButton.Create(frame.transform, font, "Progress Girl " + i,
                    new[] { "爱花", "凛子", "宁宁" }[i], new Vector2((i - 1) * 70, 134),
                    () => { panel.girl = index; panel.draft = null; panel.Refresh(); }, new Vector2(65, 22));
            }

            var identityRect = Rect(frame.transform, "Lover Identity Bar", new Vector2(0, 134), new Vector2(212, 20));
            identityRect.gameObject.AddComponent<Image>().color = new Color32(246, 236, 242, 255);
            panel.loverIdentityText = Label(identityRect, font, "Lover Identity Text", "", 9,
                Vector2.zero, new Vector2(204, 18));
            panel.loverIdentityText.color = new Color32(118, 44, 82, 255);
            panel.loverIdentityBar = identityRect.gameObject;
            panel.loverIdentityBar.SetActive(false);

            panel.summary = Label(frame.transform, font, "Progress Summary", "", 9,
                new Vector2(0, 108), new Vector2(212, 24));
            var track = Rect(frame.transform, "Affection Progress Track", new Vector2(0, 91), new Vector2(208, 5));
            track.gameObject.AddComponent<Image>().color = new Color32(215, 226, 227, 255);
            panel.progressFill = Rect(track, "Affection Value", Vector2.zero, Vector2.zero);
            panel.progressFill.anchorMin = Vector2.zero;
            panel.progressFill.anchorMax = Vector2.one;
            panel.progressFill.offsetMin = panel.progressFill.offsetMax = Vector2.zero;
            panel.progressFill.gameObject.AddComponent<Image>().color = new Color32(40, 151, 147, 255);
            panel.capMark = Rect(track, "Current Story Cap", Vector2.zero, new Vector2(2, 11));
            panel.capMark.gameObject.AddComponent<Image>().color = new Color32(204, 120, 47, 255);

            panel.context = Label(frame.transform, font, "Progress Context", "", 7,
                new Vector2(0, 74), new Vector2(214, 21));

            for (var i = 0; i < 4; i++)
            {
                var index = i;
                panel.pages[i] = LovePlusPillButton.Create(frame.transform, font, "Progress Page " + i,
                    new[] { "攻略阶段", "当前状态", "调试修改", "异常·上报" }[i],
                    new Vector2(-81 + i * 54, 49),
                    () => { panel.page = index; panel.Render(); }, new Vector2(51, 22));
                panel.pageLabels[i] = panel.pages[i].GetComponentInChildren<Text>();
            }

            var bodyFrame = LovePlusWindowFrame.Create(frame.transform, "Progress Details", LovePlusWindowStyle.ItemPanel,
                new Vector2(0, -46), new Vector2(224, 158));
            panel.scroll = bodyFrame.CreateVerticalScroll(0);
            panel.bodyTextRect = panel.scroll.content;
            panel.body = panel.bodyTextRect.gameObject.AddComponent<Text>();
            LovePlusFonts.Bind(panel.body, font);
            panel.body.fontSize = 8;
            panel.body.lineSpacing = 1.18f;
            panel.body.color = new Color32(36, 47, 50, 255);
            panel.body.supportRichText = true;
            panel.body.raycastTarget = false;
            panel.body.horizontalOverflow = HorizontalWrapMode.Wrap;
            panel.body.verticalOverflow = VerticalWrapMode.Overflow;
            panel.body.alignment = TextAnchor.UpperLeft;
            panel.body.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            panel.editorContentRect = Rect(panel.scroll.viewport, "Debug Interactive Content", Vector2.zero, Vector2.zero);
            panel.editorContentRect.anchorMin = new Vector2(0, 1);
            panel.editorContentRect.anchorMax = Vector2.one;
            panel.editorContentRect.pivot = new Vector2(0.5f, 1f);
            panel.editorTopAnchor = Rect(panel.editorContentRect, "Debug Interactive Top Anchor", Vector2.zero, Vector2.zero);
            panel.editorTopAnchor.anchorMin = new Vector2(0.5f, 1f);
            panel.editorTopAnchor.anchorMax = new Vector2(0.5f, 1f);
            panel.editorTopAnchor.pivot = new Vector2(0.5f, 1f);
            panel.editorContentRect.gameObject.SetActive(false);

            panel.copyReportButton = LovePlusPillButton.Create(frame.transform, font, "Copy Report", "复制报告", new Vector2(-70, -148),
                panel.CopyBugReport, new Vector2(66, 24));
            panel.refreshProgressButton = LovePlusPillButton.Create(frame.transform, font, "Refresh Progress", "刷新", new Vector2(0, -148),
                () => { panel.draft = null; panel.Refresh(); }, new Vector2(66, 24));
            panel.applyProgressButton = LovePlusPillButton.Create(frame.transform, font, "Apply Room Debug Edits", "应用", new Vector2(27, -148),
                panel.TriggerApplyRoomEdits, new Vector2(51, 24));
            panel.applyProgressButton.gameObject.SetActive(false);
            panel.finishDebugTestButton = LovePlusPillButton.Create(frame.transform, font, "Date Travel Debug Finish", "结束测试", new Vector2(27, -148),
                panel.TriggerFinishDebugTest, new Vector2(50, 24));
            panel.finishDebugTestButton.gameObject.SetActive(false);
            panel.closeProgressButton = LovePlusPillButton.Create(frame.transform, font, "Close Progress", "关闭", new Vector2(70, -148),
                panel.Hide, new Vector2(66, 24));

            panel.notice = Label(frame.transform, font, "Read Only Notice", DefaultNotice, 6,
                new Vector2(0, -175), new Vector2(214, 16));
            panel.notice.resizeTextForBestFit = true;
            panel.notice.resizeTextMinSize = 5;
            panel.notice.resizeTextMaxSize = 6;

            root.gameObject.SetActive(false);
            return panel;
        }

        public void Show(
            Func<int, LovePlusFriendProgressDebug> provider,
            int selectedGirl,
            Action onClosed,
            Action onFastForward = null,
            Func<LovePlusRoomDebugEditRequest, string> onApplyEdits = null)
        {
            loverMode = false;
            captureFriend = provider ?? throw new ArgumentNullException(nameof(provider));
            captureLover = null;
            fastForwardAction = onFastForward;
            applyRoomEdits = onApplyEdits;
            finishDebugTestAction = null;
            girl = selectedGirl;
            page = 0;
            draft = null;
            closed = onClosed;
            RefreshFooterButtons();
            ResetNotice();
            transform.SetAsLastSibling();
            gameObject.SetActive(true);
            Refresh();
        }

        public void ShowLover(
            Func<LovePlusLoverDebugData> provider,
            Action onClosed,
            Action onFastForward = null,
            Func<LovePlusRoomDebugEditRequest, string> onApplyEdits = null,
            Action onFinishDateTravelDebug = null)
        {
            loverMode = true;
            captureFriend = null;
            captureLover = provider ?? throw new ArgumentNullException(nameof(provider));
            fastForwardAction = onFastForward;
            applyRoomEdits = onApplyEdits;
            finishDebugTestAction = onFinishDateTravelDebug;
            page = 0;
            draft = null;
            closed = onClosed;
            RefreshFooterButtons();
            ResetNotice();
            transform.SetAsLastSibling();
            gameObject.SetActive(true);
            Refresh();
        }

        public void Hide()
        {
            if (!IsVisible) return;
            gameObject.SetActive(false);
            captureFriend = null;
            captureLover = null;
            fastForwardAction = null;
            applyRoomEdits = null;
            finishDebugTestAction = null;
            RefreshFooterButtons();
            friendData = null;
            loverData = null;
            draft = null;
            var callback = closed;
            closed = null;
            callback?.Invoke();
        }

        private void ResetNotice()
        {
            notice.text = loverMode ? DefaultLoverNotice : DefaultNotice;
            notice.color = new Color32(36, 47, 50, 255);
        }

        private void SetNotice(string message, Color32 color)
        {
            notice.text = message;
            notice.color = color;
        }

        private void Refresh()
        {
            try
            {
                if (loverMode)
                {
                    if (captureLover == null) return;
                    loverData = captureLover();
                    friendData = null;
                }
                else
                {
                    if (captureFriend == null) return;
                    friendData = captureFriend(girl);
                    loverData = null;
                }
                Render();
            }
            catch (Exception error)
            {
                summary.text = "状态检查暂不可用";
                ShowRichText("未能读取完整规则／状态：\n" + Escape(error.Message));
                Debug.LogWarning("LOVEPLUS_DEBUG_PANEL_FAILED: " + error);
            }
        }

        private void TriggerFastForward()
        {
            if (fastForwardAction == null) return;
            fastForwardAction();
        }

        private void TriggerApplyRoomEdits()
        {
            if (draft == null || applyRoomEdits == null) return;
            var error = applyRoomEdits.Invoke(draft);
            if (!string.IsNullOrEmpty(error))
                SetNotice(error, new Color32(177, 103, 33, 255));
        }

        private void TriggerFinishDebugTest()
        {
            var action = finishDebugTestAction;
            if (action == null) return;
            Hide();
            action();
        }

        private void RefreshFooterButtons()
        {
            if (copyReportButton == null || refreshProgressButton == null ||
                applyProgressButton == null || finishDebugTestButton == null || closeProgressButton == null)
                return;
            var onEditPage = (loverMode && page == 1) || (!loverMode && page == 2);
            var rt = loverMode ? loverData?.RuntimeInfo : friendData?.RuntimeInfo;
            var canEdit = rt?.CanEditInRoom == true && applyRoomEdits != null;
            var hasFinish = finishDebugTestAction != null;

            applyProgressButton.gameObject.SetActive(onEditPage);
            applyProgressButton.interactable = canEdit;
            finishDebugTestButton.gameObject.SetActive(hasFinish);

            if (onEditPage && hasFinish)
            {
                PlaceFooterButton(copyReportButton, -86f, 41f);
                PlaceFooterButton(refreshProgressButton, -43f, 41f);
                PlaceFooterButton(applyProgressButton, 0f, 41f);
                PlaceFooterButton(finishDebugTestButton, 43f, 41f);
                PlaceFooterButton(closeProgressButton, 86f, 41f);
            }
            else if (onEditPage)
            {
                PlaceFooterButton(copyReportButton, -81f, 51f);
                PlaceFooterButton(refreshProgressButton, -27f, 51f);
                PlaceFooterButton(applyProgressButton, 27f, 51f);
                PlaceFooterButton(closeProgressButton, 81f, 51f);
            }
            else if (hasFinish)
            {
                PlaceFooterButton(copyReportButton, -81f, 51f);
                PlaceFooterButton(refreshProgressButton, -27f, 51f);
                PlaceFooterButton(finishDebugTestButton, 27f, 51f);
                PlaceFooterButton(closeProgressButton, 81f, 51f);
            }
            else
            {
                PlaceFooterButton(copyReportButton, -70f, 66f);
                PlaceFooterButton(refreshProgressButton, 0f, 66f);
                PlaceFooterButton(closeProgressButton, 70f, 66f);
            }
        }

        private static void PlaceFooterButton(Button button, float x, float width)
        {
            var rect = (RectTransform)button.transform;
            rect.anchoredPosition = new Vector2(x, -148f);
            rect.sizeDelta = new Vector2(width, 24f);
            var text = button.GetComponentInChildren<Text>();
            if (text != null)
            {
                text.resizeTextForBestFit = true;
                text.resizeTextMinSize = 6;
                text.resizeTextMaxSize = 10;
            }
        }

        private void CopyBugReport()
        {
            var report = loverMode ? loverData?.BuildBugReportText() : friendData?.BuildBugReportText();
            if (string.IsNullOrEmpty(report)) return;
            try
            {
                GUIUtility.systemCopyBuffer = report;
                SetNotice("已复制完整诊断报告到剪贴板", new Color32(37, 135, 125, 255));
            }
            catch (Exception error)
            {
                SetNotice("复制失败：" + error.Message, new Color32(177, 103, 33, 255));
            }
        }

        private void Render()
        {
            if (loverMode) RenderLover();
            else RenderFriend();
        }

        private void RenderScriptBanner(LovePlusFriendProgressRuntimeInfo rt, long revision)
        {
            if (rt != null && rt.IsPlayingScenario)
            {
                var hasError = !string.IsNullOrEmpty(rt.VmError) ||
                    string.Equals(rt.VmStatus, "Faulted", StringComparison.OrdinalIgnoreCase);
                scriptBannerBg.color = hasError
                    ? new Color32(252, 232, 230, 255)
                    : new Color32(226, 245, 243, 255);
                scriptBanner.color = hasError
                    ? new Color32(168, 42, 42, 255)
                    : new Color32(21, 98, 92, 255);

                scriptBannerRect.anchoredPosition = new Vector2(-27, 158);
                scriptBannerRect.sizeDelta = new Vector2(158, 18);
                scriptBanner.rectTransform.sizeDelta = new Vector2(152, 16);

                var scriptDisplay = rt.CallChain != null && rt.CallChain.Length > 1
                    ? string.Join(" → ", rt.CallChain)
                    : rt.FormatScriptHeadline();
                var waitTag = !string.IsNullOrEmpty(rt.PendingTicketKind) ? $" · {rt.PendingTicketKind}" : "";
                scriptBanner.text = $"▶ {scriptDisplay}{waitTag}";

                fastForwardButton.gameObject.SetActive(true);
                fastForwardButton.interactable = rt.CanFastForward && fastForwardAction != null;
                if (fastForwardLabel != null)
                    fastForwardLabel.text = rt.CanFastForward ? "快进▶" : "选择中";
            }
            else
            {
                scriptBannerBg.color = new Color32(240, 244, 246, 255);
                scriptBanner.color = new Color32(66, 80, 84, 255);
                scriptBannerRect.anchoredPosition = new Vector2(0, 158);
                scriptBannerRect.sizeDelta = new Vector2(212, 18);
                scriptBanner.rectTransform.sizeDelta = new Vector2(204, 16);

                var screen = rt?.ScreenLabel ?? "非剧情画面";
                var slot = !string.IsNullOrEmpty(rt?.SaveSlot) ? $" · {rt.SaveSlot} #{revision}" : "";
                scriptBanner.text = $"当前画面：{screen}{slot}";
                fastForwardButton.gameObject.SetActive(false);
            }
        }

        private void ConfigureHeaderMode(bool isLover)
        {
            for (var i = 0; i < 3; i++) girls[i].gameObject.SetActive(!isLover);
            loverIdentityBar.SetActive(isLover);
            if (isLover)
            {
                if (page >= 3) page = 0;
                var labels = new[] { "女友总览", "调试修改", "异常·上报" };
                for (var i = 0; i < 3; i++)
                {
                    pages[i].gameObject.SetActive(true);
                    var rect = (RectTransform)pages[i].transform;
                    rect.anchoredPosition = new Vector2((i - 1) * 71f, 49f);
                    rect.sizeDelta = new Vector2(68f, 22f);
                    pageLabels[i].text = labels[i];
                    pages[i].interactable = i != page;
                }
                pages[3].gameObject.SetActive(false);
            }
            else
            {
                var labels = new[] { "攻略阶段", "当前状态", "调试修改", "异常·上报" };
                for (var i = 0; i < 4; i++)
                {
                    pages[i].gameObject.SetActive(true);
                    var rect = (RectTransform)pages[i].transform;
                    rect.anchoredPosition = new Vector2(-81f + i * 54f, 49f);
                    rect.sizeDelta = new Vector2(51f, 22f);
                    pageLabels[i].text = labels[i];
                    pages[i].interactable = i != page;
                }
            }
            RefreshFooterButtons();
        }

        private void RenderFriend()
        {
            if (friendData == null) return;
            titleLabel.text = "朋友模式 · DEBUG";
            ConfigureHeaderMode(false);
            for (var i = 0; i < 3; i++) girls[i].interactable = i != girl;
            RenderScriptBanner(friendData.RuntimeInfo, friendData.Snapshot.save_revision);

            var relation = friendData.Relationship;
            var type = LovePlusFriendModeNativeRules.ConditionRelationshipMode((uint)girl, relation.character_type);
            var typeLabel = type >= 0 && type <= 2 ? "TYPE-" + (char)('A' + type) : $"原性格{relation.character_type}";
            summary.text = $"好感 {relation.native_candidate_score} / 上限 {relation.affection_cap}　主线 {relation.affection_stage}/18\n" +
                $"心情 {relation.feeling}(Lv{relation.feeling_level})　{typeLabel}　{(relation.encountered ? "已认识" : "未认识")}";

            var max = Math.Max(1, friendData.Caps.Max());
            progressFill.anchorMax = new Vector2(Mathf.Clamp01((float)relation.native_candidate_score / max), 1);
            capMark.gameObject.SetActive(true);
            capMark.anchorMin = capMark.anchorMax = new Vector2(Mathf.Clamp01((float)relation.affection_cap / max), .5f);
            capMark.anchoredPosition = Vector2.zero;

            var anomalyCount = friendData.Anomalies.Count(a => a.Severity != LovePlusFriendProgressSeverity.Info);
            var anomalyHint = anomalyCount > 0 ? $" · <color=#b16721>{anomalyCount}项注意</color>" : "";
            context.text = $"{friendData.ContextLabel}{anomalyHint}\n条件按此快照判断；满足资格仍需日程调度并选中";

            if (page == 2)
            {
                EnsureFriendDraft();
                RenderInteractiveRoomEditor();
                return;
            }

            var text = new StringBuilder();
            if (page == 0) RenderFriendProgressionRoute(text);
            else if (page == 1) RenderFriendRuntimeStatus(text);
            else RenderFriendDiagnosticsAndReport(text);
            ShowRichText(text.ToString());
        }

        private void RenderLover()
        {
            if (loverData == null) return;
            titleLabel.text = $"恋人模式 · DEBUG ({loverData.ModeTag})";
            ConfigureHeaderMode(true);
            RenderScriptBanner(loverData.RuntimeInfo, loverData.RuntimeInfo?.SaveRevision ?? 0);

            loverIdentityText.text = $"{loverData.GirlName} · {loverData.TypeLabel} · 交往第 {loverData.RelationshipDays} 天";
            summary.text = $"好感 {loverData.Friendship} (Rank {loverData.FriendshipRank})　心情 {loverData.Feeling} (Lv{loverData.FeelingLevel})\n" +
                $"金钱 {(loverData.HasWallet ? loverData.WalletBalance.ToString("N0") : "-")}　行动力 {loverData.ActiveEffective}/{loverData.ActiveMaximum}";

            progressFill.anchorMax = new Vector2(Mathf.Clamp01(loverData.Feeling / 255f), 1);
            capMark.gameObject.SetActive(false);

            var anomalyCount = loverData.Anomalies.Count(a => a.Severity != LovePlusFriendProgressSeverity.Info);
            var anomalyHint = anomalyCount > 0 ? $" · <color=#b16721>{anomalyCount}项注意</color>" : "";
            if (loverData.IsSkipMode)
            {
                context.text = $"Skip 第{loverData.SkipDayOrdinal}日目 · {LovePlusFriendProgressDebug.DayName(loverData.SkipWeekday)} · {LovePlusFriendProgressDebug.SlotName(Math.Clamp(loverData.SkipSlot, 0, 3))}{anomalyHint}\n" +
                    $"基准日期 {loverData.GameClock:yyyy-MM-dd HH:mm}";
            }
            else
            {
                var offsetTag = Math.Abs(loverData.ClockOffset.TotalMinutes) >= 1
                    ? $"（偏移{(loverData.ClockOffset >= TimeSpan.Zero ? "+" : "-")}{Math.Abs((int)loverData.ClockOffset.TotalDays)}天{Math.Abs(loverData.ClockOffset.Hours)}时）"
                    : "（跟随手机）";
                context.text = $"游戏 {loverData.GameClock:yyyy-MM-dd HH:mm} {LovePlusFriendProgressDebug.DayName((int)loverData.GameClock.DayOfWeek)}{anomalyHint}\n" +
                    $"手机 {loverData.DeviceClock:yyyy-MM-dd HH:mm} {offsetTag}";
            }

            if (page == 1)
            {
                EnsureLoverDraft();
                RenderInteractiveRoomEditor();
                return;
            }

            var text = new StringBuilder();
            if (page == 0) RenderLoverOverview(text);
            else RenderLoverDiagnosticsAndReport(text);
            ShowRichText(text.ToString());
        }

        private void ShowRichText(string content)
        {
            editorContentRect.gameObject.SetActive(false);
            bodyTextRect.gameObject.SetActive(true);
            scroll.content = bodyTextRect;
            body.text = content;
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(bodyTextRect);
            scroll.StopMovement();
            scroll.verticalNormalizedPosition = 1;
        }

        private void BeginInteractiveContent()
        {
            bodyTextRect.gameObject.SetActive(false);
            editorContentRect.gameObject.SetActive(true);
            scroll.content = editorContentRect;
            for (var i = editorTopAnchor.childCount - 1; i >= 0; i--)
            {
                var child = editorTopAnchor.GetChild(i);
                child.gameObject.SetActive(false);
                child.SetParent(null, false);
                Destroy(child.gameObject);
            }
        }

        private void FinishInteractiveContent(float totalHeight, bool keepScroll = false)
        {
            var prev = scroll.verticalNormalizedPosition;
            editorContentRect.sizeDelta = new Vector2(0, Mathf.Max(140f, totalHeight));
            Canvas.ForceUpdateCanvases();
            scroll.StopMovement();
            scroll.verticalNormalizedPosition = keepScroll ? Mathf.Clamp01(prev) : 1f;
        }

        private void EnsureFriendDraft()
        {
            if (draft != null && !draft.IsLoverMode && draft.Girl == girl) return;
            var snap = friendData.Snapshot;
            var rel = friendData.Relationship;
            draft = new LovePlusRoomDebugEditRequest
            {
                IsLoverMode = false,
                IsSkipMode = false,
                Girl = girl,
                Abilities = snap.abilities.Select(a => a.value).ToArray(),
                CharacterType = rel.character_type,
                Affection = rel.native_candidate_score,
                Feeling = rel.feeling,
                FriendDay = snap.game_day,
                FriendDayPart = snap.day_part,
                FriendOriginalDate = new DateTime(snap.original_year, snap.original_month, snap.original_day),
                FriendDayKind = friendData.DayKind
            };
        }

        private void EnsureLoverDraft()
        {
            if (draft != null && draft.IsLoverMode && draft.IsSkipMode == loverData.IsSkipMode) return;
            draft = new LovePlusRoomDebugEditRequest
            {
                IsLoverMode = true,
                IsSkipMode = loverData.IsSkipMode,
                Girl = loverData.GirlId,
                Abilities = (int[])loverData.Abilities.Clone(),
                CharacterType = loverData.CharacterType,
                Affection = loverData.Friendship,
                Feeling = loverData.Feeling,
                Money = loverData.HasWallet ? loverData.WalletBalance : (int?)null,
                ActiveEnergy = loverData.ActiveMaximum > 0 ? loverData.ActiveCurrent : (int?)null,
                LoverClock = null,
                FollowDeviceClock = false,
                SkipWeekday = null,
                SkipSlot = null
            };
        }

        private void RenderInteractiveRoomEditor(bool preserveScroll = false)
        {
            BeginInteractiveContent();
            var rt = loverMode ? loverData.RuntimeInfo : friendData.RuntimeInfo;
            var canEdit = rt?.CanEditInRoom == true && applyRoomEdits != null;
            float y = -8f;

            if (!canEdit)
            {
                var warnBg = Rect(editorTopAnchor, "Edit Locked Banner", new Vector2(0, y - 14), new Vector2(186, 28));
                warnBg.gameObject.AddComponent<Image>().color = new Color32(253, 241, 224, 255);
                var warnText = Label(warnBg, uiFont, "Edit Locked Text",
                    $"仅房间页可修改\n{rt?.EditDisabledReason ?? "请先回到房间页"}", 7, Vector2.zero, new Vector2(178, 26));
                warnText.color = new Color32(168, 92, 24, 255);
                y -= 36f;
            }

            void RedrawKeepScroll() => RenderInteractiveRoomEditor(preserveScroll: true);

            // 1. Four Abilities (Both Friend & Lover Mode)
            y = AddSectionTitle(y, "【四种属性（0–255）】");
            for (var axis = 0; axis < 4; axis++)
            {
                var idx = axis;
                var val = draft.Abilities[idx];
                var hearts = LovePlusAbilityDisplay.GetHeartCount(val);
                y = AddLabeledStepperRow(y, canEdit, $"{AbilityNames[idx]} {val}({hearts}心)",
                    new (string, string, Action)[]
                    {
                        ($"Edit Abil {idx} -50", "-50", () => { draft.Abilities[idx] = Mathf.Clamp(val - 50, 0, 255); RedrawKeepScroll(); }),
                        ($"Edit Abil {idx} -10", "-10", () => { draft.Abilities[idx] = Mathf.Clamp(val - 10, 0, 255); RedrawKeepScroll(); }),
                        ($"Edit Abil {idx} +10", "+10", () => { draft.Abilities[idx] = Mathf.Clamp(val + 10, 0, 255); RedrawKeepScroll(); }),
                        ($"Edit Abil {idx} +50", "+50", () => { draft.Abilities[idx] = Mathf.Clamp(val + 50, 0, 255); RedrawKeepScroll(); })
                    });
            }
            y = AddButtonRow(y, canEdit, new (string, string, Action)[]
            {
                ("Edit Abil All+50", "全属性+50", () => { for (var a = 0; a < 4; a++) draft.Abilities[a] = Mathf.Clamp(draft.Abilities[a] + 50, 0, 255); RedrawKeepScroll(); }),
                ("Edit Abil AllMax", "全满255", () => { for (var a = 0; a < 4; a++) draft.Abilities[a] = 255; RedrawKeepScroll(); }),
                ("Edit Abil AllZero", "全清0", () => { for (var a = 0; a < 4; a++) draft.Abilities[a] = 0; RedrawKeepScroll(); })
            });

            // 3. Girl Character Type
            y -= 4f;
            var girlName = loverMode ? loverData.GirlName : friendData.GirlName;
            y = AddSectionTitle(y, $"【{girlName} 性格类型】");
            var typeItems = new (string, string, Action)[4];
            for (var t = 0; t < 4; t++)
            {
                var rawType = t;
                var mode = LovePlusFriendModeNativeRules.ConditionRelationshipMode((uint)draft.Girl, rawType);
                var letter = mode >= 0 && mode <= 2 ? ((char)('A' + mode)).ToString() : "?";
                typeItems[t] = ($"Edit Type {rawType}", $"{rawType}({letter})", () =>
                {
                    draft.CharacterType = rawType;
                    RedrawKeepScroll();
                });
            }
            y = AddButtonRow(y, canEdit, typeItems, activeIndex: draft.CharacterType);

            // 4. Affection & Feeling
            y -= 4f;
            y = AddSectionTitle(y, $"【{girlName} 好感度与心情】");
            if (loverMode)
            {
                y = AddValuePill(y, $"好感度：{draft.Affection} (Rank {LovePlusFriendModeNativeRules.RelationshipRank(draft.Affection)})");
                y = AddButtonRow(y, canEdit, new (string, string, Action)[]
                {
                    ("Edit Aff -500", "-500", () => { draft.Affection = Mathf.Clamp(draft.Affection - 500, 0, 0x183b2); RedrawKeepScroll(); }),
                    ("Edit Aff -100", "-100", () => { draft.Affection = Mathf.Clamp(draft.Affection - 100, 0, 0x183b2); RedrawKeepScroll(); }),
                    ("Edit Aff +100", "+100", () => { draft.Affection = Mathf.Clamp(draft.Affection + 100, 0, 0x183b2); RedrawKeepScroll(); }),
                    ("Edit Aff +1000", "+1000", () => { draft.Affection = Mathf.Clamp(draft.Affection + 1000, 0, 0x183b2); RedrawKeepScroll(); })
                });
            }
            else
            {
                var cap = friendData.Relationship.affection_cap;
                y = AddValuePill(y, $"候选好感：{draft.Affection}（当前上限 {cap}）");
                y = AddButtonRow(y, canEdit, new (string, string, Action)[]
                {
                    ("Edit Aff -10", "-10", () => { draft.Affection = Mathf.Clamp(draft.Affection - 10, 0, 999); RedrawKeepScroll(); }),
                    ("Edit Aff +10", "+10", () => { draft.Affection = Mathf.Clamp(draft.Affection + 10, 0, 999); RedrawKeepScroll(); }),
                    ("Edit Aff Cap", "达上限", () => { draft.Affection = cap; RedrawKeepScroll(); }),
                    ("Edit Aff 250", "250", () => { draft.Affection = 250; RedrawKeepScroll(); })
                });
            }

            y = AddLabeledStepperRow(y, canEdit, $"心情 {draft.Feeling}",
                new (string, string, Action)[]
                {
                    ("Edit Feel -30", "-30", () => { draft.Feeling = Mathf.Clamp(draft.Feeling - 30, 0, 255); RedrawKeepScroll(); }),
                    ("Edit Feel +30", "+30", () => { draft.Feeling = Mathf.Clamp(draft.Feeling + 30, 0, 255); RedrawKeepScroll(); }),
                    ("Edit Feel 128", "128", () => { draft.Feeling = 128; RedrawKeepScroll(); }),
                    ("Edit Feel 255", "满255", () => { draft.Feeling = 255; RedrawKeepScroll(); })
                });

            // 5. Money & Energy (Lover Mode ONLY)
            if (loverMode && (draft.Money.HasValue || draft.ActiveEnergy.HasValue))
            {
                y -= 4f;
                y = AddSectionTitle(y, "【金钱与行动力】");
                if (draft.Money.HasValue)
                {
                    y = AddValuePill(y, $"金钱：{draft.Money.Value:N0}");
                    y = AddButtonRow(y, canEdit, new (string, string, Action)[]
                    {
                        ("Edit Money -1k", "-1千", () => { draft.Money = Mathf.Clamp(draft.Money.Value - 1000, 0, 100000000); RedrawKeepScroll(); }),
                        ("Edit Money +1k", "+1千", () => { draft.Money = Mathf.Clamp(draft.Money.Value + 1000, 0, 100000000); RedrawKeepScroll(); }),
                        ("Edit Money +10k", "+1万", () => { draft.Money = Mathf.Clamp(draft.Money.Value + 10000, 0, 100000000); RedrawKeepScroll(); }),
                        ("Edit Money +100k", "+10万", () => { draft.Money = Mathf.Clamp(draft.Money.Value + 100000, 0, 100000000); RedrawKeepScroll(); })
                    });
                }
                if (draft.ActiveEnergy.HasValue)
                {
                    var maxEnergy = Math.Max(1, loverData.ActiveMaximum);
                    y = AddLabeledStepperRow(y, canEdit, $"行动 {draft.ActiveEnergy}/{maxEnergy}",
                        new (string, string, Action)[]
                        {
                            ("Edit Energy -5", "-5", () => { draft.ActiveEnergy = Mathf.Clamp(draft.ActiveEnergy.Value - 5, 0, maxEnergy); RedrawKeepScroll(); }),
                            ("Edit Energy +5", "+5", () => { draft.ActiveEnergy = Mathf.Clamp(draft.ActiveEnergy.Value + 5, 0, maxEnergy); RedrawKeepScroll(); }),
                            ("Edit Energy Max", "补满", () => { draft.ActiveEnergy = maxEnergy; RedrawKeepScroll(); })
                        });
                }
            }

            FinishInteractiveContent(-y + 6f, preserveScroll);
        }

        private float AddSectionTitle(float y, string title)
        {
            var label = Label(editorTopAnchor, uiFont, "Section " + title, title, 8,
                new Vector2(0, y - 7), new Vector2(188, 14));
            label.alignment = TextAnchor.MiddleLeft;
            label.fontStyle = FontStyle.Bold;
            label.color = new Color32(36, 47, 50, 255);
            return y - 17f;
        }

        private float AddValuePill(float y, string value)
        {
            var bg = Rect(editorTopAnchor, "Value Pill", new Vector2(0, y - 9), new Vector2(188, 17));
            bg.gameObject.AddComponent<Image>().color = new Color32(236, 245, 245, 255);
            var text = Label(bg, uiFont, "Value Text", value, 8, Vector2.zero, new Vector2(182, 15));
            text.color = new Color32(21, 98, 92, 255);
            text.fontStyle = FontStyle.Bold;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 6;
            text.resizeTextMaxSize = 8;
            return y - 21f;
        }

        private float AddButtonRow(float y, bool interactable, (string name, string label, Action click)[] items, int activeIndex = -1)
        {
            var count = items.Length;
            const float gap = 2f;
            var width = (188f - gap * (count - 1)) / count;
            var startX = -94f + width * 0.5f;
            for (var i = 0; i < count; i++)
            {
                var btn = LovePlusPillButton.Create(editorTopAnchor, uiFont, items[i].name, items[i].label,
                    new Vector2(startX + i * (width + gap), y - 10.5f), items[i].click, new Vector2(width, 21));
                btn.interactable = interactable && i != activeIndex;
                var txt = btn.GetComponentInChildren<Text>();
                if (txt != null)
                {
                    txt.resizeTextForBestFit = true;
                    txt.resizeTextMinSize = 5;
                    txt.resizeTextMaxSize = 7;
                }
            }
            return y - 24f;
        }

        private float AddLabeledStepperRow(float y, bool interactable, string caption, (string name, string label, Action click)[] items)
        {
            var lbl = Label(editorTopAnchor, uiFont, "Row Label", caption, 7,
                new Vector2(-62, y - 10), new Vector2(64, 18));
            lbl.alignment = TextAnchor.MiddleLeft;
            lbl.resizeTextForBestFit = true;
            lbl.resizeTextMinSize = 5;
            lbl.resizeTextMaxSize = 7;

            var count = items.Length;
            const float gap = 2f;
            const float areaWidth = 122f;
            var width = (areaWidth - gap * (count - 1)) / count;
            var startX = -28f + width * 0.5f;
            for (var i = 0; i < count; i++)
            {
                var btn = LovePlusPillButton.Create(editorTopAnchor, uiFont, items[i].name, items[i].label,
                    new Vector2(startX + i * (width + gap), y - 10), items[i].click, new Vector2(width, 20));
                btn.interactable = interactable;
                var txt = btn.GetComponentInChildren<Text>();
                if (txt != null)
                {
                    txt.resizeTextForBestFit = true;
                    txt.resizeTextMinSize = 5;
                    txt.resizeTextMaxSize = 7;
                }
            }
            return y - 23f;
        }

        private void RenderFriendProgressionRoute(StringBuilder text)
        {
            var relation = friendData.Relationship;

            if (relation.affection_stage < 18)
            {
                var next = friendData.Stages[relation.affection_stage];
                var nextRoutes = next.Events.Count > 0
                    ? string.Join(" / ", next.Events.Select(e => e.DisplayRoute).Distinct())
                    : "无直接STAT入口";
                text.AppendLine($"<b>【当前进度】</b>主线 {relation.affection_stage}/18 → 下一目标：<b>阶段 {next.Stage}</b>（{Escape(nextRoutes)}，上限 {next.Cap}）");
                if (relation.native_candidate_score >= relation.affection_cap)
                    text.AppendLine("<color=#b16721>▲ 好感已达当前上限；继续加好感无法越过剧情锁，请先触发下方下一阶段。</color>");
            }
            else if (!friendData.DreamCompleted)
                text.AppendLine("<b>【当前进度】</b>主线 18/18 已完成 → 下一目标：<b>梦境（睡觉触发）</b>");
            else if (!friendData.AfterDreamCompleted)
                text.AppendLine("<b>【当前进度】</b>梦境已完成 → 下一目标：<b>梦后前置剧情</b>");
            else
                text.AppendLine("<b>【当前进度】</b>梦后前置已完成 → 下一目标：<b>告白结局</b>");

            if (friendData.HasPendingForcedDate)
                text.AppendLine("<color=#25877d>★ 当前已有待执行强制约会（下个休校日/周日触发）</color>");

            text.AppendLine("\n<b>【完整攻略路线（阶段1 → 告白）】</b>");
            text.AppendLine("<color=#727b80>最高已置位阶段决定好感上限；同阶段多标记为任一，越过分支可能未置位。</color>");

            foreach (var stage in friendData.Stages)
            {
                var tags = new List<string>();
                if (stage.Stage == 1) tags.Add("初次相识");
                if (stage.UnlocksEarlyMail) tags.Add("早期联系");
                if (stage.UnlocksLateMail) tags.Add("后期联系");
                if (stage.HasDateInvitation) tags.Add("含约会邀请");
                var tagText = tags.Count > 0 ? "[" + string.Join("·", tags) + "]" : "";

                var statusMark = stage.Written
                    ? "<color=#25877d>●</color>"
                    : stage.IsNextStage
                        ? "<color=#b16721>▶</color>"
                        : "<color=#727b80>○</color>";

                var routeSummary = stage.Events.Count > 0
                    ? string.Join(" / ", stage.Events.Select(e => e.DisplayRoute).Distinct())
                    : "无直接STAT入口";

                if (stage.IsNextStage)
                {
                    text.AppendLine($"\n{statusMark} <b>阶段 {stage.Stage}</b>（上限{stage.Cap}）<color=#b16721>[下一步]</color>{Escape(tagText)}");
                    text.AppendLine($"  <color=#727b80>标记 [{stage.FlagsLabel}]</color>");
                    Events(text, stage.Events, compactHeader: true);
                }
                else
                {
                    var minScore = stage.Events.Count > 0 ? stage.Events.Min(e => e.MinimumScore) : 0;
                    var stateSuffix = stage.Written
                        ? " <color=#25877d>已达成</color>"
                        : stage.Events.Any(e => e.IsOfferedToday)
                            ? " <color=#25877d>今日日程已提供</color>"
                            : stage.Events.Any(e => e.Qualified)
                                ? " <color=#25877d>条件满足</color>"
                                : minScore > 0 ? $" 门槛{minScore}" : "";
                    text.AppendLine($"{statusMark} <b>阶段 {stage.Stage}</b>（上限{stage.Cap}）{Escape(tagText)} · <b>{Escape(routeSummary)}</b>{stateSuffix}");

                    if (!stage.Written && stage.HasDateInvitation)
                        Events(text, stage.Events, compactHeader: true);
                }
            }

            text.AppendLine("\n<b>【终盘：梦境 → 梦后 → 告白】</b>");
            var dreamMark = friendData.DreamCompleted
                ? "<color=#25877d>● 已完成</color>"
                : relation.affection_stage >= 18 ? "<color=#b16721>▶ 下一步</color>" : "<color=#727b80>○ 未达成</color>";
            text.AppendLine($"\n{dreamMark} <b>梦境</b>（睡觉资格查询）");
            if (friendData.DreamCompleted) AppendCompactEventRoutes(text, friendData.Dreams);
            else Events(text, friendData.Dreams, compactHeader: true);

            var afterMark = friendData.AfterDreamCompleted
                ? "<color=#25877d>● 已完成</color>"
                : friendData.DreamCompleted ? "<color=#b16721>▶ 下一步</color>" : "<color=#727b80>○ 未达成</color>";
            text.AppendLine($"\n{afterMark} <b>梦后前置</b>");
            if (friendData.AfterDreamCompleted) AppendCompactEventRoutes(text, friendData.AfterDream);
            else Events(text, friendData.AfterDream, compactHeader: true);

            var declMark = friendData.Snapshot.lover_girl == girl
                ? "<color=#25877d>● 已成恋人</color>"
                : friendData.AfterDreamCompleted ? "<color=#b16721>▶ 可告白</color>" : "<color=#727b80>○ 未达成</color>";
            text.AppendLine($"\n{declMark} <b>告白结局</b>（当前性格／保存类型）");
            Events(text, friendData.Declarations, compactHeader: true);

            text.AppendLine("\n<color=#727b80>提示：Feeling心情与好感相互独立；心情满值不能替代好感或前置剧情。</color>");
        }

        private void RenderFriendRuntimeStatus(StringBuilder text)
        {
            var snap = friendData.Snapshot;
            var rt = friendData.RuntimeInfo;

            AppendScenarioRuntimeBlock(text, rt, snap.save_revision, snap.story_phase, snap.friend_mode_phase, snap.active_event_id);
            text.AppendLine($"原版日期：{snap.original_year:0000}-{snap.original_month:00}-{snap.original_day:00}（第{friendData.Day}天 {LovePlusFriendProgressDebug.DayName(friendData.DayKind)}）");

            text.AppendLine("\n<b>【玩家四维能力】</b>");
            text.AppendLine(string.Join("　", snap.abilities.Select(a =>
            {
                var hearts = LovePlusAbilityDisplay.GetHeartCount(a.value);
                var delta = a.last_delta != 0 ? $"({(a.last_delta > 0 ? "+" : "")}{a.last_delta})" : "";
                return $"{a.name} <b>{a.value}</b>({hearts}心){delta}";
            })));

            var rel = friendData.Relationship;
            text.AppendLine($"\n<b>【{friendData.GirlName} 详细状态】</b>");
            text.AppendLine($"候选好感 {rel.native_candidate_score}（同分顺位 {rel.native_tie_break_score}）· 条件阶段 {rel.condition_relationship_stage}");
            text.AppendLine($"Friendship {rel.friendship}(Rank {rel.friendship_rank}) · Tokimeki {rel.tokimeki} · 评价 {rel.evaluation}");
            text.AppendLine($"相见次数 {rel.encounter_count} · 已读邮件 {rel.mail_read_count} · 通话 {rel.telephone_call_count}");
            var pts = rel.character_type_points != null && rel.character_type_points.Length > 0
                ? string.Join("/", rel.character_type_points) : "-";
            text.AppendLine($"性格 raw={rel.character_type}（自然={rel.natural_character_type}，倾向={rel.wanted_character_type}，切换={rel.character_type_change_state}）点数 [{pts}]");
            text.AppendLine($"联系解锁={(rel.contact_unlocked ? "已开" : "未开")} · 资格={rel.mail_qualification_kind} · 通知={(rel.mail_contact_notified ? "已" : "未")} · 发信菜单={(rel.mail_menu_enabled ? "开" : "关")}");
            text.AppendLine($"联系邮件：446={(rel.mail_446_received ? "已收" : "未收")} · 448={(rel.mail_448_received ? "已收" : "未收")} · 强制约会={(friendData.HasPendingForcedDate ? "待执行" : "无")}");

            text.AppendLine("\n<b>【今日日程候选与命中】</b>");
            if (snap.schedule_candidates.Length == 0)
            {
                text.AppendLine("当前没有今日日程候选。");
            }
            else
            {
                for (var s = 0; s < 4; s++)
                {
                    var items = snap.schedule_candidates.Where(c => c.slot == s).ToArray();
                    if (items.Length == 0) continue;
                    text.AppendLine($"<b>{LovePlusFriendProgressDebug.SlotName(s)}</b>：");
                    foreach (var c in items)
                    {
                        var mark = c.committed ? "<color=#25877d>★已选</color>" : "<color=#727b80>·候选</color>";
                        var action = LovePlusFriendProgressDebug.ActionName((byte)c.category);
                        var route = string.IsNullOrEmpty(c.token) ? "" : " → <b>" + Escape(friendData.ResolveTokenHexLabel(c.token)) + "</b>";
                        var who = c.heroine >= 0 && c.heroine < 3 ? $" ({new[] { "爱花", "凛子", "宁宁" }[c.heroine]})" : "";
                        text.AppendLine($"  {mark} {Escape(action)}{route}{who} <color=#727b80>[{Escape(c.source)}]</color>");
                    }
                }
            }

            text.AppendLine("\n<b>【邮件与 ToDo 任务】</b>");
            text.AppendLine($"收件箱 {snap.mailbox_count}（未读 {snap.unread_mail_count}）· 待发队列 {snap.pending_mail.Length} · 通话记录 {snap.telephone_history_count}");
            text.AppendLine($"邮件回调 +10={snap.mail_callback_value_10} / +1c={snap.mail_callback_value_1c} · 任务点数 {snap.quest_points}");
            foreach (var q in snap.quests)
            {
                var deadline = q.has_deadline ? $" · 期限差 {q.deadline_difference}天" : "";
                text.AppendLine($"  Quest #{q.quest_id}：{Escape(q.state_name)}（进度 {q.current_action_count}{deadline}）");
            }

            AppendRecentChanges(text, snap.observed_changes);
        }

        private void RenderLoverOverview(StringBuilder text)
        {
            var rt = loverData.RuntimeInfo;
            AppendScenarioRuntimeBlock(text, rt, rt?.SaveRevision ?? 0, loverData.ModeTag, "LoverMode", rt?.ActiveEventId);

            text.AppendLine("\n<b>【女友核心状态】</b>");
            text.AppendLine($"女友：<b>{Escape(loverData.GirlName)}</b> · 性格：{Escape(loverData.TypeLabel)}");
            text.AppendLine($"交往开始：{loverData.RelationshipStartedDate?.ToString("yyyy-MM-dd") ?? "-"}（第 {loverData.RelationshipDays} 天）");
            text.AppendLine($"好感度：<b>{loverData.Friendship}</b> (Rank {loverData.FriendshipRank}) · 心情：<b>{loverData.Feeling}</b> (Lv{loverData.FeelingLevel})");
            text.AppendLine($"金钱：<b>{(loverData.HasWallet ? loverData.WalletBalance.ToString("N0") : "无")}</b> · 行动力：<b>{loverData.ActiveEffective}/{loverData.ActiveMaximum}</b>");
            text.AppendLine($"房间状态：{(loverData.RoomLightOff ? "已熄灯" : "正常照明")} · 模式：{loverData.ModeTag}");

            text.AppendLine("\n<b>【玩家四维能力】</b>");
            text.AppendLine(string.Join("　", Enumerable.Range(0, 4).Select(i =>
                $"{AbilityNames[i]} <b>{loverData.Abilities[i]}</b>({LovePlusAbilityDisplay.GetHeartCount(loverData.Abilities[i])}心)")));

            text.AppendLine("\n<b>【约会约定列表】</b>");
            if (loverData.Appointments.Length == 0)
                text.AppendLine("<color=#727b80>当前没有进行中的约会约定。</color>");
            else
            {
                foreach (var a in loverData.Appointments)
                    text.AppendLine($"•约定 {a.Index + 1}：{a.Date:yyyy-MM-dd HH:mm} · 地点 {a.Spot} · 状态 {a.Status}");
            }

            AppendRecentChanges(text, rt?.ObservedChanges);
        }

        private void RenderFriendDiagnosticsAndReport(StringBuilder text)
        {
            AppendAnomaliesBlock(text, "【朋友模式自动体检】", friendData.Anomalies);
            AppendReportInstructions(text);
            text.AppendLine("\n<b>【上报摘要预览】</b>");
            text.AppendLine(Escape(friendData.BuildBugReportText()));
        }

        private void RenderLoverDiagnosticsAndReport(StringBuilder text)
        {
            AppendAnomaliesBlock(text, "【恋人模式自动体检】", loverData.Anomalies);
            AppendReportInstructions(text);
            text.AppendLine("\n<b>【上报摘要预览】</b>");
            text.AppendLine(Escape(loverData.BuildBugReportText()));
        }

        private static void AppendScenarioRuntimeBlock(
            StringBuilder text,
            LovePlusFriendProgressRuntimeInfo rt,
            long revision,
            string phaseA,
            string phaseB,
            string activeEventId)
        {
            text.AppendLine("<b>【当前运行与剧情定位】</b>");
            text.AppendLine($"存档：{Escape(rt?.SaveSlot ?? "?")} (rev {revision}) · 画面：{Escape(rt?.ScreenLabel ?? "?")}");
            text.AppendLine($"阶段：{Escape(phaseA)} · {Escape(phaseB)}");
            if (rt != null && rt.IsPlayingScenario)
            {
                text.AppendLine($"<color=#25877d><b>当前脚本：{Escape(rt.FormatScriptHeadline())}</b></color>");
                if (rt.CallChain != null && rt.CallChain.Length > 1)
                    text.AppendLine($"调用链：{Escape(string.Join(" → ", rt.CallChain))}");
                if (!string.IsNullOrEmpty(rt.CurrentRouteToken))
                    text.AppendLine($"路由Token：{Escape(rt.CurrentRouteToken)}");
                if (!string.IsNullOrEmpty(activeEventId))
                    text.AppendLine($"活动事件：{Escape(activeEventId)}");
                text.AppendLine($"VM状态：{Escape(rt.VmStatus ?? "?")} · 已执行步数：{rt.ExecutedSteps}");
                if (!string.IsNullOrEmpty(rt.PendingTicketKind))
                    text.AppendLine($"等待票据：{Escape(rt.PendingTicketKind)} #{rt.PendingTicketPayload} ({Escape(rt.PendingTicketLabel ?? "")})");
                if (!string.IsNullOrEmpty(rt.VmError))
                    text.AppendLine($"<color=#a82a2a>VM错误：{Escape(rt.VmError)}</color>");
            }
            else
            {
                text.AppendLine("当前未播放剧情脚本。");
                if (!string.IsNullOrEmpty(activeEventId))
                    text.AppendLine($"活动事件：{Escape(activeEventId)}");
            }
        }

        private static void AppendRecentChanges(StringBuilder text, LovePlusFriendModeDebugChange[] changes)
        {
            text.AppendLine("\n<b>【最近状态变更（最多15条）】</b>");
            if (changes == null || changes.Length == 0)
            {
                text.AppendLine("<color=#727b80>本次会话尚无记录的状态变更。</color>");
                return;
            }
            foreach (var ch in changes.Reverse().Take(15))
            {
                var origin = !string.IsNullOrEmpty(ch.script_owner)
                    ? StripPrefix(ch.script_owner) + "/object" + ch.script_object
                    : (ch.host_writer ?? ch.source);
                var delta = ch.has_numeric_delta ? $" ({(ch.numeric_delta >= 0 ? "+" : "")}{ch.numeric_delta})" : "";
                text.AppendLine($"#{ch.sequence} <color=#25877d>[{Escape(origin)}]</color> {Escape(ch.path)}: {Escape(ch.before)} → {Escape(ch.after)}{Escape(delta)}");
            }
        }

        private static void AppendAnomaliesBlock(StringBuilder text, string heading, IReadOnlyList<LovePlusFriendProgressAnomaly> anomalies)
        {
            text.AppendLine($"<b>{heading}</b>");
            if (anomalies == null || anomalies.Count == 0)
            {
                text.AppendLine("<color=#25877d>● 未发现明显卡死或状态异常。</color>");
                return;
            }
            foreach (var item in anomalies)
            {
                var (color, badge) = item.Severity switch
                {
                    LovePlusFriendProgressSeverity.Error => ("a82a2a", "错误"),
                    LovePlusFriendProgressSeverity.Warning => ("b16721", "注意"),
                    _ => ("25877d", "提示")
                };
                text.AppendLine($"<color=#{color}>[{badge}] <b>{Escape(item.Title)}</b></color>");
                text.AppendLine($"  {Escape(item.Detail)}");
            }
        }

        private void AppendReportInstructions(StringBuilder text)
        {
            text.AppendLine("\n<b>【问题上报说明】</b>");
            text.AppendLine("点下方<b>「复制报告」</b>可一键复制纯文本诊断摘要（含当前sbin/object、属性/进度、体检结果与最近变更），直接粘贴发群或提单。");
        }

        private static void AppendCompactEventRoutes(StringBuilder text, IReadOnlyList<LovePlusFriendProgressEvent> events)
        {
            if (events.Count == 0) { text.AppendLine("  无对应路径"); return; }
            text.AppendLine($"  脚本：<b>{Escape(string.Join(" / ", events.Select(e => e.DisplayRoute).Distinct()))}</b>");
        }

        private static void Events(StringBuilder text, IReadOnlyList<LovePlusFriendProgressEvent> events, bool compactHeader = false)
        {
            if (events.Count == 0)
            {
                text.AppendLine("当前性格下未找到已核对的对应路径；不推测缺失规则。");
                return;
            }
            foreach (var ev in events)
            {
                var dateTag = ev.IsDateInvitation ? " <color=#25877d>[含约会邀请]</color>" : "";
                text.AppendLine((compactHeader ? "" : "\n") + $"<b>{Escape(ev.DisplayRoute)}</b>{dateTag}");
                text.AppendLine($"最低好感 {ev.MinimumScore} · {(ev.Qualified ? "<color=#25877d>当前条件满足</color>" : "<color=#b16721>当前尚未全部满足</color>")}");
                text.AppendLine(Escape(ev.Offered));
                for (var i = 0; i < ev.Alternatives.Count; i++)
                {
                    if (ev.Alternatives.Count > 1) text.AppendLine($"条件路径 {i + 1}（满足任一条即可）");
                    foreach (var check in ev.Alternatives[i])
                    {
                        var color = check.Satisfied == true ? "25877d" : check.Satisfied == false ? "b16721" : "727b80";
                        var mark = check.Satisfied == true ? "已" : check.Satisfied == false ? "缺" : "?";
                        text.AppendLine($"<color=#{color}>[{mark}] {Escape(check.Label)}</color>");
                    }
                }
            }
        }

        private static string StripPrefix(string value)
        {
            const string prefix = "lp2:script:";
            return value != null && value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                ? value.Substring(prefix.Length) : value;
        }

        private static string Escape(string value) =>
            string.IsNullOrEmpty(value) ? "" : value.Replace("<", "＜").Replace(">", "＞");

        private static RectTransform Rect(Transform parent, string name, Vector2 position, Vector2 size)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        private static Text Label(Transform parent, Font font, string name, string text, int size, Vector2 at, Vector2 dimensions)
        {
            var label = Rect(parent, name, at, dimensions).gameObject.AddComponent<Text>();
            LovePlusFonts.Bind(label, font);
            label.fontSize = size;
            label.text = text;
            label.raycastTarget = false;
            label.color = new Color32(36, 47, 50, 255);
            label.alignment = TextAnchor.MiddleCenter;
            return label;
        }
    }
}
