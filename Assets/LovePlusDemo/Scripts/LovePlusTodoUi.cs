using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>
    /// Portrait reconstruction of MenuQuestTop, MenuQuestList,
    /// MenuQuestHistory, MenuQuestInfo and My Data status pages.
    /// </summary>
    public sealed class LovePlusTodoUi : MonoBehaviour
    {
        private const string TodoResourceRoot = "LovePlusDemo/UI/Todo/";
        private const string MyroomResourceRoot = "LovePlusDemo/UI/Myroom/";
        private const uint AchievementViewedBase = 0x4c740000;
        private const float HeaderHeight = 22f;
        private static readonly Color Ink = new Color(0.16f, 0.17f, 0.18f, 1f);
        private static readonly Color Cyan = new Color(0.18f, 0.88f, 0.91f, 1f);
        private static readonly Color Gray = new Color(0.62f, 0.68f, 0.69f, 1f);
        private static readonly Color DetailLabel = new Color32(0xD8, 0xD8, 0xD8, 0xFF);
        private static readonly Color DetailBorder = new Color32(0xAA, 0xAA, 0xAA, 0xFF);
        private static Sprite proceduralLockedHeartSprite;
        private static Sprite proceduralUnlockedHeartSprite;

        private GameObject ownerRoot;
        private Font font;
        private Func<ScenarioGameState> stateProvider;
        private Func<int> gameDayProvider;
        private Func<int> relationshipDaysProvider;
        private Action returnToRoom;
        private Action persistSeenState;
        private Action<uint> playSound;
        private Func<bool> loverMenusAvailable;
        private Action openInventory;
        private Action openCamera;
        private Func<bool> inventoryHasNew;
        private Func<bool> cameraHasNew;
        private Func<int?> walletBalanceProvider;
        private Func<int> loverGirlProvider;
        private Func<LovePlusLoverItemInventory> loverInventoryProvider;
        private Func<int> photoCountProvider;
        private Func<int?> loverFriendshipProvider;
        private Func<DateTime> loverClockProvider;
        private Func<Func<LovePlusFriendConditionPredicate, bool>> loverConditionEvaluatorFactory;
        private IReadOnlyList<int> cachedLoverAvailableIds = Array.Empty<int>();
        private readonly HashSet<int> sessionNewlyOfferedLoverIds = new HashSet<int>();
        private readonly Queue<string> pendingLoverTodoNotices = new Queue<string>();
        private GameObject loverOverviewPanel;
        private Text loverOverviewTitle;
        private Text loverOverviewDeadline;
        private Text loverOverviewDescription;
        private RectTransform activeTodoMenuButtonRect;
        private RectTransform historyTodoMenuButtonRect;
        private RectTransform detailCloseRect;
        private GameObject detailReserveButton;
        private Text detailTitleText;
        private Text detailDeadlineLabelText;
        private Text detailDeadlineText;
        private Text detailDescriptionText;
        private bool detailListDirty;
        private GameObject todoNoticeOverlay;
        private LovePlusInformationDialog todoNoticeDialog;
        private Text statusCategory;
        private Text statusMoney;

        private GameObject mainPage;
        private GameObject todoMenuPage;
        private GameObject activePage;
        private GameObject historyPage;
        private GameObject statusPage;
        private GameObject detailOverlay;
        private LovePlusFirstTutorialDialog tutorial;
        private RectTransform activeContent;
        private RectTransform historyContent;
        private RectTransform statusContent;
        private GameObject statusUnlockOverlay;
        private LovePlusInformationDialog statusUnlockDialog;
        private Text statusUnlockBody;
        private Text historyPoints;
        private readonly List<GameObject> pageStack = new List<GameObject>();
        private readonly List<(GameObject Badge, Func<bool> Visible)> newBadges =
            new List<(GameObject, Func<bool>)>();

        public bool IsVisible => ownerRoot != null && ownerRoot.activeSelf;
        public bool HasNewMyData => HasNewTodo() || HasNewAchievement() || HasNewInventory() || HasNewCamera();

        public void Initialize(
            GameObject root,
            Font uiFont,
            Func<ScenarioGameState> currentState,
            Func<int> currentGameDay,
            Func<int> relationshipDays,
            Action onReturnToRoom,
            Action onPersistSeenState,
            Action<uint> onPlaySound = null)
        {
            ownerRoot = root ?? throw new ArgumentNullException(nameof(root));
            font = uiFont ?? throw new ArgumentNullException(nameof(uiFont));
            stateProvider = currentState ?? throw new ArgumentNullException(nameof(currentState));
            gameDayProvider = currentGameDay ?? throw new ArgumentNullException(nameof(currentGameDay));
            relationshipDaysProvider = relationshipDays ?? throw new ArgumentNullException(nameof(relationshipDays));
            returnToRoom = onReturnToRoom ?? throw new ArgumentNullException(nameof(onReturnToRoom));
            persistSeenState = onPersistSeenState;
            playSound = onPlaySound;

            mainPage = CreatePage("ToDo Main Page", "我的数据");
            todoMenuPage = CreatePage("ToDo Overview Page", "ToDo一览");
            activePage = CreatePage("ToDo Active Page", "ToDo列表");
            historyPage = CreatePage("ToDo History Page", "ToDo历史");
            statusPage = CreatePage("Achievement Status Page", "状 态");

            BuildMainPage();
            BuildTodoMenuPage();
            activeContent = BuildListPage(activePage, false, out _);
            historyContent = BuildListPage(historyPage, true, out historyPoints);
            BuildStatusPage();
            BuildDetailOverlay();
            BuildTodoNoticeOverlay();
            HideImmediately();
        }

        public void ConfigureLoverMenus(Func<bool> available, Action inventory, Action camera,
            Func<int?> walletBalance = null, Func<bool> newInventory = null, Func<bool> newCamera = null,
            Func<int> loverGirl = null, Func<LovePlusLoverItemInventory> loverInventory = null, Func<int> photoCount = null,
            Func<int?> loverFriendship = null)
        {
            loverMenusAvailable = available;
            openInventory = inventory;
            openCamera = camera;
            walletBalanceProvider = walletBalance;
            inventoryHasNew = newInventory;
            cameraHasNew = newCamera;
            loverGirlProvider = loverGirl;
            loverInventoryProvider = loverInventory;
            photoCountProvider = photoCount;
            loverFriendshipProvider = loverFriendship;
        }

        public void ConfigureLoverTodos(
            Func<DateTime> currentClock,
            Func<Func<LovePlusFriendConditionPredicate, bool>> conditionEvaluatorFactory)
        {
            loverClockProvider = currentClock;
            loverConditionEvaluatorFactory = conditionEvaluatorFactory;
        }

        private bool IsLoverMode => loverMenusAvailable?.Invoke() == true;
        private int CurrentLoverGirl => loverGirlProvider != null ? loverGirlProvider() : -1;
        private DateTime CurrentLoverClock => loverClockProvider != null ? loverClockProvider() : DateTime.Now;
        private Func<LovePlusFriendConditionPredicate, bool> CreateLoverConditionEvaluator() =>
            loverConditionEvaluatorFactory?.Invoke();

        public void ShowMainMenu(LovePlusPersistentSession friendTutorialSlot = null)
        {
            ownerRoot.SetActive(true);
            var showCollections = loverMenusAvailable?.Invoke() == true;
            mainPage.transform.Find("Inventory Button").gameObject.SetActive(showCollections);
            mainPage.transform.Find("Camera Button").gameObject.SetActive(showCollections);
            var count = showCollections ? 4 : 2;
            ((RectTransform)mainPage.transform.Find("ToDo List Button")).anchoredPosition = LovePlusOptionMenuItem.PatternedRowPosition(0, count);
            ((RectTransform)mainPage.transform.Find("Status Button")).anchoredPosition = LovePlusOptionMenuItem.PatternedRowPosition(1, count);
            ShowPage(mainPage);
            tutorial?.Dispose();
            tutorial = LovePlusFirstTutorialDialog.ShowTodo(ownerRoot.transform, font, friendTutorialSlot, playSound);
        }

        public void HideImmediately()
        {
            tutorial?.Dispose();
            tutorial = null;
            pendingLoverTodoNotices.Clear();
            if (todoNoticeOverlay != null)
            {
                todoNoticeOverlay.SetActive(false);
            }
            if (detailOverlay != null)
            {
                detailOverlay.SetActive(false);
            }
            if (ownerRoot != null)
            {
                ownerRoot.SetActive(false);
            }
        }

        private void BuildMainPage()
        {
            AddMenuButton(mainPage.transform, "ToDo List Button", "ToDo列表", 0, 4, OpenTodoOverviewPage, HasNewTodo);
            AddMenuButton(mainPage.transform, "Status Button", "状态", 1, 4, () =>
            {
                RebuildStatusList(enablePendingSpecialItems: true);
                ShowPage(statusPage);
            }, HasNewAchievement);
            AddMenuButton(mainPage.transform, "Inventory Button", "物品列表", 2, 4, () =>
            {
                HideImmediately(); openInventory?.Invoke();
            }, HasNewInventory);
            AddMenuButton(mainPage.transform, "Camera Button", "我的相机", 3, 4, () =>
            {
                HideImmediately(); openCamera?.Invoke();
            }, HasNewCamera);
            AddBackButton(mainPage.transform, () =>
            {
                mainPage.transform.Find("Header")?.SetAsLastSibling();
                LovePlusMenuSlide.Play<LovePlusOptionMenuItem>((RectTransform)mainPage.transform, () =>
                {
                    HideImmediately();
                    returnToRoom();
                });
            });
        }

        private void BuildTodoMenuPage()
        {
            // FUN_003bf1b4 (Lover Mode MenuQuestTop): mounts the top-screen Pts_QuePnl_o02
            // quest info panel above the two menu buttons ONLY when a Lover ToDo has
            // noticeState > 1 (reserved or in-progress), and hides it completely otherwise.
            var panel = AddDetailPanel(
                "Lover Current ToDo Panel", todoMenuPage.transform,
                new Vector2(0f, 52f), new Vector2(218f, 158f), Color.white, 3f);
            loverOverviewPanel = panel.gameObject;
            AddDetailPanel(
                "Overview Title Backing", panel.transform,
                new Vector2(0f, 52f), new Vector2(188f, 30f),
                DetailLabel, 2f);
            loverOverviewTitle = AddText(
                "Overview Title", panel.transform, string.Empty, 11, Ink,
                new Vector2(0f, 52f), new Vector2(180f, 28f), TextAnchor.MiddleCenter);
            AddDetailPanel(
                "Overview Deadline Backing", panel.transform,
                new Vector2(0f, 20f), new Vector2(188f, 24f),
                Color.white, 2f);
            AddDetailPanel(
                "Overview Deadline Label Backing", panel.transform,
                new Vector2(-67f, 20f), new Vector2(42f, 15f),
                DetailLabel, 1f);
            AddText(
                "Overview Deadline Label", panel.transform, "期限", 9, Ink,
                new Vector2(-67f, 21f), new Vector2(36f, 13f), TextAnchor.MiddleLeft);
            loverOverviewDeadline = AddText(
                "Overview Deadline", panel.transform, string.Empty, 10, Ink,
                new Vector2(30f, 20f), new Vector2(120f, 20f), TextAnchor.MiddleCenter);
            AddDetailPanel(
                "Overview Condition Backing", panel.transform,
                new Vector2(0f, -33f), new Vector2(188f, 74f),
                Color.white, 2f);
            AddDetailPanel(
                "Overview Condition Label Backing", panel.transform,
                new Vector2(-67f, -9f), new Vector2(42f, 15f),
                DetailLabel, 1f);
            AddText(
                "Overview Condition Label", panel.transform, "成功条件", 9, Ink,
                new Vector2(-67f, -8f), new Vector2(36f, 13f), TextAnchor.MiddleLeft);
            loverOverviewDescription = AddText(
                "Overview Description", panel.transform, string.Empty, 9, Ink,
                new Vector2(0f, -43f), new Vector2(174f, 44f), TextAnchor.UpperLeft);
            loverOverviewDescription.horizontalOverflow = HorizontalWrapMode.Wrap;
            loverOverviewDescription.verticalOverflow = VerticalWrapMode.Truncate;
            loverOverviewPanel.SetActive(false);

            AddMenuButton(todoMenuPage.transform, "Active ToDo Button", "ToDo列表", 0, 2, () =>
            {
                RebuildTodoList(false);
                ShowPage(activePage);
            }, HasNewActiveTodo);
            AddMenuButton(todoMenuPage.transform, "History ToDo Button", "ToDo记录", 1, 2, () =>
            {
                RebuildTodoList(true);
                ShowPage(historyPage);
            }, HasNewHistoryTodo);
            activeTodoMenuButtonRect = (RectTransform)todoMenuPage.transform.Find("Active ToDo Button");
            historyTodoMenuButtonRect = (RectTransform)todoMenuPage.transform.Find("History ToDo Button");
            AddBackButton(todoMenuPage.transform, () => ShowPage(mainPage));
        }

        private void OpenTodoOverviewPage()
        {
            pendingLoverTodoNotices.Clear();
            if (IsLoverMode)
            {
                var girl = CurrentLoverGirl;
                if (girl >= 0 && girl <= 2)
                {
                    var state = stateProvider();
                    var clock = CurrentLoverClock;
                    var sync = LovePlusLoverTodoRuntime.PrepareMenuOpen(
                        state, girl, clock, CreateLoverConditionEvaluator());
                    cachedLoverAvailableIds = sync.AvailableQuestIds;
                    sessionNewlyOfferedLoverIds.Clear();
                    foreach (var id in sync.NewlyOfferedQuestIds)
                    {
                        sessionNewlyOfferedLoverIds.Add(id);
                    }
                    if (sync.Mutated)
                    {
                        persistSeenState?.Invoke();
                    }
                    // FUN_003bff2c + FUN_003c1ac8 (DAT_007c482c[0..4] -> 0xb200 entries 12..16):
                    if (LovePlusLoverTodoRuntime.TryFindCurrentOrReserved(state, girl, clock, out var activeTodo) &&
                        activeTodo.LoverNoticeState == 3 &&
                        activeTodo.DeadlineDate.HasValue &&
                        IsWithin24Hours(activeTodo.DeadlineDate.Value, clock))
                    {
                        pendingLoverTodoNotices.Enqueue(
                            ResolveLoverTodoPopupText(4, activeTodo.Definition.Title));
                    }
                    foreach (var expired in sync.ExpiredQuestIds)
                    {
                        pendingLoverTodoNotices.Enqueue(
                            ResolveLoverTodoPopupText(5, LovePlusTodoCatalog.ResolveNativeTitle(expired)));
                    }
                    foreach (var completed in sync.CompletedNoticeQuestIds)
                    {
                        pendingLoverTodoNotices.Enqueue(
                            ResolveLoverTodoPopupText(
                                6,
                                LovePlusTodoCatalog.ResolveNativeTitle(completed),
                                LovePlusLoverTodoRuntime.PointsForQuest(completed).ToString()));
                    }
                    if (sync.NewlyOfferedQuestIds.Count > 0)
                    {
                        pendingLoverTodoNotices.Enqueue(ResolveLoverTodoPopupText(7));
                    }
                    foreach (var cancelled in sync.CancelledReservedQuestIds)
                    {
                        pendingLoverTodoNotices.Enqueue(
                            ResolveLoverTodoPopupText(8, LovePlusTodoCatalog.ResolveNativeTitle(cancelled)));
                    }
                }
            }
            RefreshLoverOverviewPanel();
            ShowPage(todoMenuPage);
            ShowNextPendingTodoNotice();
        }

        private static bool IsWithin24Hours(DateTime deadlineDate, DateTime now)
        {
            // FUN_006024f4(year, month, day) represents the start of deadlineDate (00:00),
            // or end-of-day comparison within <= 1 day (FUN_003c404c).
            var remaining = deadlineDate.Date.AddDays(1) - now;
            return remaining > TimeSpan.Zero && remaining <= TimeSpan.FromDays(1);
        }

        private void RefreshLoverOverviewPanel()
        {
            if (loverOverviewPanel == null) return;
            var showUpperPanel = IsLoverMode &&
                                 CurrentLoverGirl >= 0 &&
                                 CurrentLoverGirl <= 2 &&
                                 LovePlusLoverTodoRuntime.TryFindCurrentOrReserved(
                                     stateProvider(), CurrentLoverGirl, CurrentLoverClock, out var current);
            loverOverviewPanel.SetActive(showUpperPanel);
            if (showUpperPanel &&
                LovePlusLoverTodoRuntime.TryFindCurrentOrReserved(
                    stateProvider(), CurrentLoverGirl, CurrentLoverClock, out var active))
            {
                loverOverviewTitle.text = active.Definition.Title;
                loverOverviewDeadline.text = FormatDeadline(active);
                loverOverviewDescription.text = active.Definition.Description;
                if (activeTodoMenuButtonRect != null)
                {
                    activeTodoMenuButtonRect.anchoredPosition = new Vector2(0f, -56f);
                }
                if (historyTodoMenuButtonRect != null)
                {
                    historyTodoMenuButtonRect.anchoredPosition = new Vector2(0f, -102f);
                }
            }
            else
            {
                if (activeTodoMenuButtonRect != null)
                {
                    activeTodoMenuButtonRect.anchoredPosition = LovePlusOptionMenuItem.PatternedRowPosition(0, 2);
                }
                if (historyTodoMenuButtonRect != null)
                {
                    historyTodoMenuButtonRect.anchoredPosition = LovePlusOptionMenuItem.PatternedRowPosition(1, 2);
                }
            }
        }

        private RectTransform BuildListPage(
            GameObject page,
            bool history,
            out Text pointsText)
        {
            pointsText = null;
            var style = history ? LovePlusWindowStyle.TelephoneDialog : LovePlusWindowStyle.InventoryPatternRounded;
            var panel = LovePlusWindowFrame.Create(page.transform,
                history ? "History Grid Panel" : "Active Grid Panel", style, Vector2.zero).rectTransform;
            Stretch(panel);
            panel.offsetMin = new Vector2(9, 40);
            panel.offsetMax = new Vector2(-9, -56);
            if (history)
            {
                pointsText = panel.GetComponent<LovePlusWindowFrame>().CreateDialogTitle(font, string.Empty);
                pointsText.fontSize = pointsText.resizeTextMaxSize = 11;
            }
            var viewportObject = CreateRectObject("Viewport", panel);
            var viewport = (RectTransform)viewportObject.transform;
            Stretch(viewport);
            viewport.offsetMin = new Vector2(6, 6);
            viewport.offsetMax = new Vector2(-6, history ? -38 : -6);
            viewportObject.AddComponent<RectMask2D>();

            var contentObject = CreateRectObject("Content", viewport);
            var content = contentObject.GetComponent<RectTransform>();
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = new Vector2(0f, 1f);
            var layout = contentObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(2, 2, 4, 4);
            layout.spacing = 4f;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlHeight = false;
            layout.childControlWidth = false;
            layout.childForceExpandHeight = false;
            layout.childForceExpandWidth = false;
            var fitter = contentObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var scroll = panel.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 16f;

            AddBackButton(page.transform, () => ShowPage(todoMenuPage));
            return content;
        }

        private void BuildStatusPage()
        {
            var categoryPanel = AddDetailPanel(
                "Achievement Category", statusPage.transform,
                new Vector2(0f, 104f), new Vector2(216f, 30f),
                Color.white, 3f, 3f);
            categoryPanel.gameObject.AddComponent<CanvasGroup>().alpha = 0.65f;
            categoryPanel.rectTransform.anchorMin = categoryPanel.rectTransform.anchorMax = new Vector2(.5f, 1);
            categoryPanel.rectTransform.anchoredPosition = new Vector2(0, -70);
            statusCategory = AddText(
                "Category Text", statusPage.transform, "Friend Part", 11, Ink,
                new Vector2(0f, 105f), new Vector2(160f, 26f), TextAnchor.MiddleCenter);
            statusCategory.fontStyle = FontStyle.Bold;
            statusCategory.rectTransform.anchorMin = statusCategory.rectTransform.anchorMax = new Vector2(.5f, 1);
            statusCategory.rectTransform.anchoredPosition = new Vector2(0, -70);
            statusMoney = AddText("Money Value", statusPage.transform, string.Empty, 14,
                new Color32(63, 141, 208, 255), new Vector2(60f, 105f), new Vector2(82f, 26f), TextAnchor.MiddleRight);
            statusMoney.resizeTextForBestFit = true;
            statusMoney.rectTransform.anchorMin = statusMoney.rectTransform.anchorMax = new Vector2(.5f, 1);
            statusMoney.rectTransform.anchoredPosition = new Vector2(60, -70);
            statusMoney.resizeTextMinSize = 10;
            statusMoney.resizeTextMaxSize = 14;
            statusMoney.gameObject.SetActive(false);

            var panel = LovePlusWindowFrame.Create(statusPage.transform, "Achievement Grid Panel",
                LovePlusWindowStyle.InventoryPatternRounded, Vector2.zero).rectTransform;
            Stretch(panel);
            panel.offsetMin = new Vector2(9, 44);
            panel.offsetMax = new Vector2(-9, -88);
            var viewportObject = CreateRectObject("Viewport", panel.transform);
            var viewport = viewportObject.GetComponent<RectTransform>();
            Stretch(viewport);
            viewport.offsetMin = new Vector2(6, 6);
            viewport.offsetMax = new Vector2(-6, -6);
            viewportObject.AddComponent<RectMask2D>();
            var contentObject = CreateRectObject("Content", viewport);
            statusContent = contentObject.GetComponent<RectTransform>();
            statusContent.anchorMin = new Vector2(0f, 1f);
            statusContent.anchorMax = new Vector2(1f, 1f);
            statusContent.pivot = new Vector2(0.5f, 1f);
            statusContent.anchoredPosition = Vector2.zero;
            statusContent.sizeDelta = new Vector2(0f, 1f);
            var layout = contentObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(2, 2, 4, 4);
            layout.spacing = 4f;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlHeight = false;
            layout.childControlWidth = false;
            layout.childForceExpandHeight = false;
            layout.childForceExpandWidth = false;
            var fitter = contentObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var scroll = panel.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = statusContent;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 16f;
            AddBackButton(statusPage.transform, () => ShowPage(mainPage));

            statusUnlockOverlay = CreateRectObject("Achievement Unlock Overlay", statusPage.transform);
            Stretch(statusUnlockOverlay.GetComponent<RectTransform>());
            statusUnlockOverlay.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.42f);
            statusUnlockDialog = LovePlusInformationDialog.Create(statusUnlockOverlay.transform, font,
                "Achievement Unlock Dialog", Vector2.zero, "I N F O R M A T I O N", "成就特典解锁");
            statusUnlockDialog.ConfirmButton.name = "Unlock Confirm Button";
            statusUnlockBody = statusUnlockDialog.MessageLabel;
            statusUnlockOverlay.SetActive(false);
        }

        private void BuildDetailOverlay()
        {
            detailOverlay = CreateRectObject("ToDo Detail Overlay", ownerRoot.transform);
            Stretch(detailOverlay.GetComponent<RectTransform>());
            var dim = detailOverlay.AddComponent<Image>();
            dim.color = new Color(0f, 0f, 0f, 0.18f);
            var dismiss = detailOverlay.AddComponent<Button>();
            dismiss.transition = Selectable.Transition.None;
            dismiss.onClick.AddListener(CloseDetail);

            var panel = AddDetailPanel(
                "Detail Panel", detailOverlay.transform,
                new Vector2(0f, 2f), new Vector2(218f, 222f), Color.white, 3f);
            var blocker = panel.gameObject.AddComponent<Button>();
            blocker.transition = Selectable.Transition.None;
            blocker.onClick.AddListener(() => { });
            AddDetailPanel(
                "Detail Title Backing", panel.transform,
                new Vector2(0f, 76f), new Vector2(188f, 34f),
                DetailLabel, 2f);
            detailTitleText = AddText(
                "Detail Title", panel.transform, string.Empty, 11, Ink,
                new Vector2(0f, 76f), new Vector2(180f, 32f), TextAnchor.MiddleCenter);
            AddDetailPanel(
                "Deadline Backing", panel.transform,
                new Vector2(0f, 40f), new Vector2(188f, 28f),
                Color.white, 2f);
            AddDetailPanel(
                "Deadline Label Backing", panel.transform,
                new Vector2(-67f, 40f), new Vector2(42f, 16f),
                DetailLabel, 1f);
            detailDeadlineLabelText = AddText(
                "Deadline Label", panel.transform, "期限", 9, Ink,
                new Vector2(-67f, 41f), new Vector2(36f, 14f), TextAnchor.MiddleLeft);
            detailDeadlineText = AddText(
                "Detail Deadline", panel.transform, string.Empty, 10, Ink,
                new Vector2(30f, 40f), new Vector2(120f, 22f), TextAnchor.MiddleCenter);
            AddDetailPanel(
                "Condition Backing", panel.transform,
                new Vector2(0f, -22f), new Vector2(188f, 92f),
                Color.white, 2f);
            AddDetailPanel(
                "Condition Label Backing", panel.transform,
                new Vector2(-67f, 10f), new Vector2(42f, 16f),
                DetailLabel, 1f);
            AddText(
                "Condition Label", panel.transform, "成功条件", 9, Ink,
                new Vector2(-67f, 11f), new Vector2(36f, 14f), TextAnchor.MiddleLeft);
            var description = AddText(
                "Detail Description", panel.transform, string.Empty, 9, Ink,
                new Vector2(0f, -35f), new Vector2(174f, 56f), TextAnchor.UpperLeft);
            description.horizontalOverflow = HorizontalWrapMode.Wrap;
            description.verticalOverflow = VerticalWrapMode.Truncate;
            detailDescriptionText = description;
            AddDetailReserveButton(panel.transform);
            AddDetailCloseButton(panel.transform);
            detailOverlay.SetActive(false);
        }

        private void BuildTodoNoticeOverlay()
        {
            todoNoticeOverlay = CreateRectObject("ToDo Notice Overlay", ownerRoot.transform);
            Stretch(todoNoticeOverlay.GetComponent<RectTransform>());
            todoNoticeOverlay.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.42f);
            todoNoticeDialog = LovePlusInformationDialog.Create(todoNoticeOverlay.transform, font,
                "ToDo Notice Dialog", Vector2.zero);
            todoNoticeDialog.ConfigureSysPopupSounds(playSound);
            todoNoticeDialog.ConfirmButton.name = "ToDo Notice Confirm Button";
            todoNoticeDialog.CancelButton.name = "ToDo Notice Cancel Button";
            todoNoticeOverlay.SetActive(false);
        }

        // FUN_00295fa4(DAT_008bfa7c, 2, index, ...): 0xb200 category 2 base = 8 (entries 8..16).
        private static string ResolveLoverTodoPopupText(int index, string arg0 = "", string arg1 = "")
        {
            string template = null;
            var catalog = LovePlusFriendMailTextCatalog.TryLoadFromResources();
            if (catalog != null)
            {
                try
                {
                    template = catalog.Resolve(0xb200, 8 + index);
                }
                catch
                {
                    template = null;
                }
            }
            if (string.IsNullOrEmpty(template))
            {
                template = index switch
                {
                    0 => "要开始此ToDo吗？",
                    1 => "已接受ToDo指令。",
                    2 => "当前此ToDo正在执行中。",
                    3 => "「%s」\n正在执行中，因此无法开始此ToDo。",
                    4 => "「%s」\n即将到期。",
                    5 => "「%s」\n已过期。",
                    6 => "「%s」\n获得了%s ToDo点数！",
                    7 => "ToDo列表已更新。",
                    8 => "「%s」\n已被取消。",
                    _ => string.Empty
                };
            }
            return ReplaceSequentialStringPlaceholders(template, arg0 ?? string.Empty, arg1 ?? string.Empty);
        }

        private static string ReplaceSequentialStringPlaceholders(string template, params string[] args)
        {
            if (string.IsNullOrEmpty(template) || args == null || args.Length == 0)
            {
                return template ?? string.Empty;
            }
            var result = template;
            for (var i = 0; i < args.Length; i++)
            {
                var pos = result.IndexOf("%s", StringComparison.Ordinal);
                if (pos < 0) break;
                result = result.Substring(0, pos) + (args[i] ?? string.Empty) + result.Substring(pos + 2);
            }
            return result;
        }

        private void ShowNextPendingTodoNotice()
        {
            if (todoNoticeOverlay == null || todoNoticeDialog == null) return;
            if (pendingLoverTodoNotices.Count == 0)
            {
                todoNoticeOverlay.SetActive(false);
                return;
            }
            var message = pendingLoverTodoNotices.Dequeue();
            todoNoticeOverlay.SetActive(true);
            todoNoticeOverlay.transform.SetAsLastSibling();
            todoNoticeDialog.ShowAcknowledgement(message, () =>
            {
                PlayConfirm();
                ShowNextPendingTodoNotice();
            }, "确定");
        }

        private void ShowSingleTodoNotice(string message, Action onClosed = null)
        {
            if (todoNoticeOverlay == null || todoNoticeDialog == null || string.IsNullOrEmpty(message))
            {
                onClosed?.Invoke();
                return;
            }
            todoNoticeOverlay.SetActive(true);
            todoNoticeOverlay.transform.SetAsLastSibling();
            todoNoticeDialog.ShowAcknowledgement(message, () =>
            {
                PlayConfirm();
                todoNoticeOverlay.SetActive(false);
                onClosed?.Invoke();
            }, "确定");
        }

        private void RebuildTodoList(bool history)
        {
            var content = history ? historyContent : activeContent;
            ClearChildren(content);
            var state = stateProvider();
            IReadOnlyList<LovePlusTodoSnapshot> items;
            if (IsLoverMode)
            {
                var girl = CurrentLoverGirl;
                if (history)
                {
                    items = LovePlusLoverTodoRuntime.History(state, girl);
                }
                else
                {
                    var evaluator = CreateLoverConditionEvaluator();
                    if (evaluator != null)
                    {
                        cachedLoverAvailableIds = LovePlusLoverTodoRuntime.EvaluateAvailableQuestIds(
                            state, girl, evaluator);
                    }
                    else if (cachedLoverAvailableIds.Count == 0 && girl >= 0 && girl <= 2)
                    {
                        cachedLoverAvailableIds = LovePlusLoverTodoRuntime.SyncHomeState(
                            state, girl, CurrentLoverClock).AvailableQuestIds;
                    }
                    items = LovePlusLoverTodoRuntime.AvailableList(
                        state, girl, CurrentLoverClock, cachedLoverAvailableIds, sessionNewlyOfferedLoverIds);
                }
            }
            else
            {
                var day = Math.Max(0, gameDayProvider());
                items = history
                    ? LovePlusTodoCatalog.History(state, day)
                    : LovePlusTodoCatalog.Active(state, day);
            }
            if (historyPoints != null)
            {
                historyPoints.text = $"获得的ToDo积分：<b><color=#26BFE4>{LovePlusFriendQuestState.ReadQuestPoints(state):0000}</color></b> p";
                historyPoints.supportRichText = true;
            }
            foreach (var item in items)
            {
                CreateTodoRow(content, item);
            }
        }

        private void CreateTodoRow(Transform parent, LovePlusTodoSnapshot item)
        {
            var isReservedOrActive = IsLoverMode && (item.LoverNoticeState == 2 || item.LoverNoticeState == 3);
            var row = CreateRectObject($"ToDo {item.Definition.QuestId}", parent);
            SetRect(row.GetComponent<RectTransform>(), Vector2.zero, new Vector2(202f, 44f));
            row.AddComponent<LayoutElement>().preferredHeight = 44f;
            var baseSprite = LoadSprite("Quest_Btn02_base");
            var baseImage = row.AddComponent<Image>();
            baseImage.sprite = baseSprite;
            baseImage.type = baseSprite != null ? Image.Type.Simple : Image.Type.Sliced;
            baseImage.color = Color.white;
            baseImage.preserveAspect = baseSprite != null;
            var selected = AddImage(
                "Selected", row.transform, LoadSprite("Quest_Btn02_On"),
                Vector2.zero, new Vector2(202f, 44f));
            selected.color = Cyan;
            // FUN_002ec054 + Pts_QueBtn_02_Tag_Act02.bclan: Lover Mode reserved/in-progress rows
            // keep Pic_Btn02_On active and use Quest_Icon_03 instead of invented text tags.
            selected.gameObject.SetActive(isReservedOrActive);
            AddImage(
                "Quest Icon", row.transform,
                LoadSprite(isReservedOrActive ? "Quest_Icon_03" : "Quest_Icon_00"),
                new Vector2(-80f, 0f), new Vector2(25f, 25f)).raycastTarget = false;
            if (item.Definition.FaceIndex >= 1 && item.Definition.FaceIndex <= 3)
            {
                AddImage(
                    "Heroine Face", row.transform,
                    LoadSprite($"Quest_Face_0{item.Definition.FaceIndex}"),
                    new Vector2(-80f, 1.5f), new Vector2(34f, 36f)).raycastTarget = false;
            }
            AddText(
                "ToDo Title", row.transform, item.Definition.Title, 9, Ink,
                new Vector2(20f, 0f), new Vector2(150f, 34f), TextAnchor.MiddleCenter);
            if (item.IsNew)
            {
                AddNewBadge(row.transform, new Vector2(73, 14));
            }
            var button = row.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(() =>
            {
                // The original list updates the upper detail when a new row is selected.
                playSound?.Invoke(0x01000319u);
                for (var i = 0; i < parent.childCount; i++)
                {
                    var sibling = parent.GetChild(i);
                    var siblingSelected = sibling.Find("Selected");
                    if (siblingSelected != null)
                    {
                        var keepActive = sibling == row.transform ||
                                         sibling.Find("Quest Icon")?.GetComponent<Image>()?.sprite?.name == "Quest_Icon_03";
                        siblingSelected.gameObject.SetActive(keepActive);
                    }
                }
                selected.gameObject.SetActive(true);
                ShowDetail(item, row);
            });
        }

        private LovePlusTodoSnapshot currentDetailItem;

        private void ShowDetail(LovePlusTodoSnapshot item, GameObject row = null)
        {
            currentDetailItem = item;
            var state = stateProvider();
            if (IsLoverMode && item.Lifecycle == LovePlusTodoLifecycle.Active && item.LoverNoticeState > 0)
            {
                if (sessionNewlyOfferedLoverIds.Remove(item.Definition.QuestId))
                {
                    row?.transform.Find("New Badge")?.gameObject.SetActive(false);
                    RefreshNewBadges();
                }
            }
            else if (LovePlusTodoCatalog.TryMarkSeen(state, item))
            {
                row?.transform.Find("New Badge")?.gameObject.SetActive(false);
                RefreshNewBadges();
                persistSeenState?.Invoke();
            }
            (detailTitleText ?? FindText(detailOverlay.transform, "Detail Title")).text = item.Definition.Title;
            (detailDeadlineLabelText ?? FindText(detailOverlay.transform, "Deadline Label")).text =
                item.Lifecycle == LovePlusTodoLifecycle.Active ? "期限" : "达成日期";
            (detailDeadlineText ?? FindText(detailOverlay.transform, "Detail Deadline")).text = FormatDeadline(item);
            (detailDescriptionText ?? FindText(detailOverlay.transform, "Detail Description")).text = item.Definition.Description;
            ConfigureDetailButtons(item);
            detailOverlay.SetActive(true);
            detailOverlay.transform.SetAsLastSibling();
        }

        private void ConfigureDetailButtons(LovePlusTodoSnapshot item)
        {
            var canShowReserve = IsLoverMode &&
                                 item.Lifecycle == LovePlusTodoLifecycle.Active &&
                                 item.LoverNoticeState >= 1;
            if (detailReserveButton != null)
            {
                detailReserveButton.SetActive(canShowReserve);
            }
            if (detailCloseRect != null)
            {
                SetRect(
                    detailCloseRect,
                    canShowReserve ? new Vector2(48f, -94f) : new Vector2(0f, -94f),
                    canShowReserve ? new Vector2(86f, 25f) : new Vector2(92f, 25f));
            }
        }

        private void RequestReserveCurrentDetail()
        {
            var item = currentDetailItem;
            if (item == null || !IsLoverMode) return;
            var state = stateProvider();
            var girl = CurrentLoverGirl;
            var now = CurrentLoverClock;
            // FUN_003c0ed8 -> FUN_003c1920 (0xb200 entries 8..11):
            if (item.LoverNoticeState == 2 || item.LoverNoticeState == 3)
            {
                ShowSingleTodoNotice(ResolveLoverTodoPopupText(2));
                return;
            }
            if (LovePlusLoverTodoRuntime.TryFindCurrentOrReserved(state, girl, now, out var existing))
            {
                var message = existing.Definition.QuestId == item.Definition.QuestId
                    ? ResolveLoverTodoPopupText(2)
                    : ResolveLoverTodoPopupText(3, existing.Definition.Title);
                ShowSingleTodoNotice(message);
                return;
            }
            if (todoNoticeOverlay == null || todoNoticeDialog == null) return;
            todoNoticeOverlay.SetActive(true);
            todoNoticeOverlay.transform.SetAsLastSibling();
            todoNoticeDialog.ShowConfirmation(
                ResolveLoverTodoPopupText(0),
                () =>
                {
                    PlayConfirm();
                    todoNoticeOverlay.SetActive(false);
                    if (LovePlusLoverTodoRuntime.TryReserve(state, girl, item.Definition.QuestId, now, out var error))
                    {
                        sessionNewlyOfferedLoverIds.Remove(item.Definition.QuestId);
                        detailListDirty = true;
                        persistSeenState?.Invoke();
                        RefreshLoverOverviewPanel();
                        RefreshNewBadges();
                        CloseDetail();
                        ShowSingleTodoNotice(ResolveLoverTodoPopupText(1));
                    }
                    else
                    {
                        ShowSingleTodoNotice(error);
                    }
                },
                () =>
                {
                    playSound?.Invoke(0x0100031bu);
                    todoNoticeOverlay.SetActive(false);
                },
                "是", "否");
        }

        private static string FormatDeadline(LovePlusTodoSnapshot item)
        {
            if (item.Lifecycle != LovePlusTodoLifecycle.Active)
            {
                switch (item.Lifecycle)
                {
                    case LovePlusTodoLifecycle.Finished:
                        // FUN_006ce104 (param_4 == 0 -> 0x6ce218 "%d月 %d日" or "----------")
                        return item.CompletionDate.HasValue
                            ? $"{item.CompletionDate.Value.Month}月 {item.CompletionDate.Value.Day}日"
                            : "────────";
                    case LovePlusTodoLifecycle.Failed: return "未达成";
                    case LovePlusTodoLifecycle.Cancelled: return "已取消";
                }
            }
            if (item.LoverNoticeState == 3)
            {
                // FUN_006ce104 (param_4 == 1 -> 0x6ce208 "%d月 %d 日" or "----------")
                return item.DeadlineDate.HasValue
                    ? $"{item.DeadlineDate.Value.Month}月 {item.DeadlineDate.Value.Day} 日"
                    : "────────";
            }
            if (item.LoverNoticeState == 1 || item.LoverNoticeState == 2)
            {
                // FUN_006ce104: before 576 questStart sets local_3b != 0, *param_2 = '\0'.
                return string.Empty;
            }
            if (!item.DeadlineDifference.HasValue)
            {
                return "────────";
            }
            return item.DeadlineDifference.Value >= 0
                ? $"还有 {item.DeadlineDifference.Value} 天"
                : "期限已过";
        }

        private void CloseDetail()
        {
            currentDetailItem = null;
            detailOverlay.SetActive(false);
            RefreshLoverOverviewPanel();
            if (!detailListDirty) return;
            detailListDirty = false;
            if (activePage.activeSelf)
            {
                RebuildTodoList(false);
            }
            else if (historyPage.activeSelf)
            {
                RebuildTodoList(true);
            }
        }

        private void RebuildStatusList(bool enablePendingSpecialItems = false)
        {
            var lover = loverMenusAvailable?.Invoke() == true;
            statusCategory.text = lover ? "持有金钱：" : "Friend Part";
            statusCategory.alignment = lover ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter;
            statusCategory.rectTransform.anchoredPosition = new Vector2(lover ? -45f : 0f, -70f);
            statusCategory.rectTransform.sizeDelta = new Vector2(lover ? 112f : 160f, 26f);
            statusMoney.gameObject.SetActive(lover);
            statusMoney.text = lover
                ? walletBalanceProvider?.Invoke()?.ToString("N0", CultureInfo.InvariantCulture) ?? "—"
                : string.Empty;
            statusPage.transform.Find("Achievement Category").GetComponent<CanvasGroup>().alpha = lover ? 1f : .65f;
            ClearChildren(statusContent);
            var state = stateProvider();
            var relationshipDays = Math.Max(0, relationshipDaysProvider());
            if (enablePendingSpecialItems)
            {
                var specialItems = new LovePlusLoverSpecialItemState(state);
                var girlId = loverGirlProvider != null ? loverGirlProvider() : -1;
                var synced = specialItems.SyncOfflineAchievements(relationshipDays, girlId,
                    loverInventoryProvider?.Invoke(), photoCountProvider != null ? photoCountProvider() : -1,
                    loverFriendshipProvider?.Invoke(),
                    lover ? walletBalanceProvider?.Invoke() : null);
                var enabledItems = specialItems.EnablePendingNewItems(girlId);
                if (synced.Length > 0 || enabledItems.Length > 0)
                {
                    persistSeenState?.Invoke();
                    if (enabledItems.Length > 0 && statusUnlockOverlay != null && statusUnlockDialog != null)
                    {
                        var lines = enabledItems.Take(4).Select(LovePlusLoverSpecialItemState.DescribeReward).ToList();
                        if (enabledItems.Length > 4) lines.Add($"……等共 {enabledItems.Length} 项特典");
                        statusUnlockOverlay.SetActive(true);
                        statusUnlockOverlay.transform.SetAsLastSibling();
                        statusUnlockDialog.ShowAcknowledgement(string.Join("\n", lines), () =>
                        {
                            PlayConfirm();
                            statusUnlockOverlay.SetActive(false);
                        }, "确定");
                    }
                    RefreshNewBadges();
                }
                else if (statusUnlockOverlay != null)
                {
                    statusUnlockOverlay.SetActive(false);
                }
            }
            foreach (var achievement in LovePlusAchievementCatalog.All)
            {
                var unlocked = LovePlusAchievementCatalog.IsUnlocked(
                    achievement, state, relationshipDays);
                if (unlocked) state.WriteNativeValue(AchievementViewedBase + (uint)achievement.Number, 1);
                var row = CreateRectObject($"Achievement {achievement.Number:000}", statusContent);
                SetRect(row.GetComponent<RectTransform>(), Vector2.zero, new Vector2(202f, 44f));
                row.AddComponent<LayoutElement>().preferredHeight = 44f;
                var sprite = LoadSprite("Quest_Btn02_base");
                var image = row.AddComponent<Image>();
                image.sprite = sprite;
                image.color = Color.white;
                image.preserveAspect = true;
                // The circle's visible bounds are (2, 2)-(39, 39), not the
                // texture's left edge. Coordinates here use the source's top-left.
                const float rowSpriteScale = 202f / 208f;
                var circleCenter = new Vector2(
                    -101f + 20.5f * rowSpriteScale, 0.5f * rowSpriteScale);
                // Lyt_Scd_Result.bclyt Pic_Heart (25x19): Scd_Result_Icon_Heat02 (pink dotted heart)
                // when unlocked, Scd_Result_Icon_Heat01 (gray dotted heart) when locked.
                var heart = AddImage(
                    "Achievement Heart", row.transform, LoadAchievementHeartSprite(unlocked),
                    circleCenter, new Vector2(25f, 19f));
                heart.color = Color.white;
                heart.raycastTarget = false;
                var number = AddText(
                    "Achievement Number", row.transform, achievement.Number.ToString("000"),
                    9, Ink,
                    circleCenter, new Vector2(34f, 34f), TextAnchor.MiddleCenter);
                number.fontStyle = FontStyle.Bold;
                var condition = AddText(
                    "Achievement Condition", row.transform, achievement.GetDisplayText(unlocked),
                    9, unlocked ? Ink : new Color32(170, 170, 170, 255),
                    new Vector2(20f, 0f), new Vector2(150f, 39f), TextAnchor.MiddleLeft);
                condition.lineSpacing = 0.95f;
                condition.horizontalOverflow = HorizontalWrapMode.Wrap;
                condition.verticalOverflow = VerticalWrapMode.Truncate;
            }
        }

        private GameObject CreatePage(string name, string caption)
        {
            var page = CreateRectObject(name, ownerRoot.transform);
            Stretch(page.GetComponent<RectTransform>());
            var header = CreateRectObject("Header", page.transform);
            var headerRect = header.GetComponent<RectTransform>();
            headerRect.anchorMin = new Vector2(0f, 1f);
            headerRect.anchorMax = new Vector2(1f, 1f);
            headerRect.pivot = new Vector2(0.5f, 1f);
            headerRect.anchoredPosition = Vector2.zero;
            headerRect.sizeDelta = new Vector2(0f, HeaderHeight);
            var headerImage = header.AddComponent<Image>();
            headerImage.color = Color.white;
            headerImage.raycastTarget = false;

            var pattern = AddImage(
                "Header Pattern", header.transform,
                LovePlus.Content.LovePlusResources.Load<Sprite>(MyroomResourceRoot + "common_BG_top240_00"),
                Vector2.zero, new Vector2(240f, HeaderHeight));
            pattern.preserveAspect = false;
            pattern.raycastTarget = false;
            pattern.gameObject.AddComponent<LovePlusSpriteFrameAnimation>().Initialize(
                pattern,
                new[]
                {
                    MyroomResourceRoot + "common_BG_top240_00",
                    MyroomResourceRoot + "common_BG_top240_01",
                    MyroomResourceRoot + "common_BG_top240_02",
                    MyroomResourceRoot + "common_BG_top240_03",
                    MyroomResourceRoot + "common_BG_top240_04"
                },
                1.5f);
            var clipboardSprite = LovePlus.Content.LovePlusResources.Load<Sprite>("LovePlusDemo/UI/RoomIconRedraw/common_icon_MYdata_RGBA4")
                ?? LovePlus.Content.LovePlusResources.Load<Sprite>(MyroomResourceRoot + "common_icon_MYdata_RGBA4");
            var clipboardIcon = AddImage(
                "Clipboard Icon", header.transform,
                clipboardSprite,
                new Vector2(-103f, -6f), new Vector2(40f, 40f));
            clipboardIcon.preserveAspect = true;
            LovePlusMyroomHeaderLayout.PlaceIcon(clipboardIcon.rectTransform,
                LovePlusMyroomHeaderLayout.IconSize("MYdata"), "MYdata");
            var title = AddText("Header Title", header.transform, caption, 14, Ink,
                Vector2.zero, new Vector2(170f, 20f), TextAnchor.MiddleCenter);
            LovePlusMyroomHeaderLayout.StyleCaption(title);
            pageStack.Add(page);
            return page;
        }

        private void AddMenuButton(
            Transform parent,
            string name,
            string label,
            int index,
            int count,
            Action onClick,
            Func<bool> showNew)
        {
            var button = LovePlusOptionMenuItem.CreatePatterned(parent, font, name, label,
                LovePlusOptionMenuItem.PatternedRowPosition(index, count), () =>
                {
                    if (LovePlusMenuSlide.IsPlaying(parent)) return;
                    PlayConfirm();
                    parent.Find("Header").SetAsLastSibling();
                    LovePlusMenuSlide.Play<LovePlusOptionMenuItem>((RectTransform)parent, onClick);
                });
            BindSelectionSound(button);
            if (showNew != null)
            {
                var badge = AddNewBadge(button.transform, new Vector2(72, 15));
                newBadges.Add((badge.gameObject, showNew));
            }
        }

        private static Image AddNewBadge(Transform parent, Vector2 position)
        {
            var rect = (RectTransform)CreateRectObject("New Badge", parent).transform;
            SetRect(rect, position, new Vector2(25, 12));
            var badge = rect.gameObject.AddComponent<LovePlusHighDefinitionUiImage>();
            badge.sprite = LovePlus.Content.LovePlusResources.Load<Sprite>(MyroomResourceRoot + "common_icon_new_RGBA4");
            badge.raycastTarget = false;
            return badge;
        }

        private void RefreshNewBadges()
        {
            foreach (var (badge, visible) in newBadges) badge.SetActive(visible());
        }

        private bool HasNewTodo() => IsLoverMode
            ? LovePlusLoverTodoRuntime.HasNew(
                stateProvider(), CurrentLoverGirl, CurrentLoverClock, CreateLoverConditionEvaluator())
            : LovePlusTodoCatalog.HasNew(stateProvider(), Math.Max(0, gameDayProvider()));

        private bool HasNewActiveTodo() => IsLoverMode
            ? sessionNewlyOfferedLoverIds.Count > 0
            : LovePlusTodoCatalog.Active(stateProvider(), Math.Max(0, gameDayProvider())).Any(item => item.IsNew);

        private bool HasNewHistoryTodo() => IsLoverMode
            ? LovePlusLoverTodoRuntime.History(stateProvider(), CurrentLoverGirl).Any(item => item.IsNew)
            : LovePlusTodoCatalog.History(stateProvider(), Math.Max(0, gameDayProvider())).Any(item => item.IsNew);

        private bool HasNewAchievement()
        {
            var state = stateProvider();
            var specialItems = new LovePlusLoverSpecialItemState(state);
            if (specialItems.IsAvailable && specialItems.Notification) return true;
            var days = Math.Max(0, relationshipDaysProvider());
            return LovePlusAchievementCatalog.All.Any(achievement =>
                state.ReadNativeValue(AchievementViewedBase + (uint)achievement.Number) == 0 &&
                LovePlusAchievementCatalog.IsUnlocked(achievement, state, days));
        }

        private bool HasNewInventory() => loverMenusAvailable?.Invoke() == true && inventoryHasNew?.Invoke() == true;
        private bool HasNewCamera() => loverMenusAvailable?.Invoke() == true && cameraHasNew?.Invoke() == true;

        private void AddBackButton(Transform parent, Action onClick)
        {
            var button = LovePlusMyroomBackButton.Create(parent, font, () =>
            {
                if (LovePlusMenuSlide.IsPlaying(parent)) return;
                playSound?.Invoke(0x0100031bu);
                onClick();
            });
            BindSelectionSound(button);
        }

        private void BindSelectionSound(Button button) =>
            LovePlusButtonPressSound.Bind(button, () => playSound?.Invoke(0x01000319u));

        private Image AddRoundedPanel(
            string name,
            Transform parent,
            Vector2 position,
            Vector2 size,
            Color color,
            float radius)
        {
            var panel = CreateRectObject(name, parent);
            SetRect(panel.GetComponent<RectTransform>(), position, size);
            var graphic = panel.AddComponent<Image>();
            graphic.color = color;
            graphic.type = Image.Type.Simple;
            return graphic;
        }

        private LovePlusRoundedRectGraphic AddDetailPanel(
            string name,
            Transform parent,
            Vector2 position,
            Vector2 size,
            Color fill,
            float borderWidth,
            float radius = 2f)
        {
            // A custom Graphic needs an explicit CanvasRenderer; Image adds
            // one automatically, but MaskableGraphic does not.
            var panel = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer),
                typeof(LovePlusRoundedRectGraphic));
            panel.transform.SetParent(parent, false);
            SetRect((RectTransform)panel.transform, position, size);
            var border = panel.GetComponent<LovePlusRoundedRectGraphic>();
            border.color = DetailBorder;
            border.Configure(radius);

            var interior = new GameObject("Fill", typeof(RectTransform), typeof(CanvasRenderer),
                typeof(LovePlusRoundedRectGraphic));
            interior.transform.SetParent(panel.transform, false);
            var rect = (RectTransform)interior.transform;
            Stretch(rect);
            rect.offsetMin = Vector2.one * borderWidth;
            rect.offsetMax = -Vector2.one * borderWidth;
            var background = interior.GetComponent<LovePlusRoundedRectGraphic>();
            background.color = fill;
            background.Configure(Mathf.Max(0f, radius - borderWidth));
            background.raycastTarget = false;
            return border;
        }

        private void AddDetailReserveButton(Transform parent)
        {
            var face = AddDetailPanel(
                "Reserve Detail", parent,
                new Vector2(-48f, -94f), new Vector2(86f, 25f),
                new Color32(234, 251, 253, 255), 2f);
            detailReserveButton = face.gameObject;
            AddText(
                "Label", face.transform, "确定", 10, Ink,
                Vector2.zero, new Vector2(80f, 23f), TextAnchor.MiddleCenter).raycastTarget = false;
            var button = face.gameObject.AddComponent<Button>();
            button.targetGraphic = face.transform.Find("Fill").GetComponent<Graphic>();
            button.transition = Selectable.Transition.ColorTint;
            button.colors = new ColorBlock
            {
                normalColor = Color.white,
                highlightedColor = new Color(0.90f, 1f, 1f, 1f),
                pressedColor = new Color(0.73f, 0.95f, 0.96f, 1f),
                selectedColor = Color.white,
                disabledColor = new Color(0.75f, 0.75f, 0.75f, 1f),
                colorMultiplier = 1f,
                fadeDuration = 0.08f
            };
            button.onClick.AddListener(() =>
            {
                PlayConfirm();
                RequestReserveCurrentDetail();
            });
            detailReserveButton.SetActive(false);
        }

        private void AddDetailCloseButton(Transform parent)
        {
            var face = AddDetailPanel(
                "Close Detail", parent,
                new Vector2(0f, -94f), new Vector2(92f, 25f),
                Color.white, 2f);
            detailCloseRect = face.rectTransform;
            AddText(
                "Label", face.transform, "关闭", 10, Ink,
                Vector2.zero, new Vector2(86f, 23f), TextAnchor.MiddleCenter).raycastTarget = false;
            var button = face.gameObject.AddComponent<Button>();
            button.targetGraphic = face.transform.Find("Fill").GetComponent<Graphic>();
            button.transition = Selectable.Transition.ColorTint;
            button.colors = new ColorBlock
            {
                normalColor = Color.white,
                highlightedColor = new Color(0.90f, 1f, 1f, 1f),
                pressedColor = new Color(0.73f, 0.95f, 0.96f, 1f),
                selectedColor = Color.white,
                disabledColor = new Color(0.75f, 0.75f, 0.75f, 1f),
                colorMultiplier = 1f,
                fadeDuration = 0.08f
            };
            button.onClick.AddListener(CloseDetail);
        }

        private Text AddText(
            string name,
            Transform parent,
            string value,
            int size,
            Color color,
            Vector2 position,
            Vector2 dimensions,
            TextAnchor alignment)
        {
            var gameObject = CreateRectObject(name, parent);
            SetRect(gameObject.GetComponent<RectTransform>(), position, dimensions);
            var text = gameObject.AddComponent<Text>();
            LovePlusFonts.Bind(text, font);
            text.text = value;
            text.fontSize = size;
            text.color = color;
            text.alignment = alignment;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }

        private void AddTextButton(
            Transform parent,
            string name,
            string label,
            Vector2 position,
            Vector2 size,
            int fontSize,
            Action onClick)
        {
            var image = AddRoundedPanel(
                name, parent, position, size,
                new Color(1f, 1f, 1f, 0.06f), 4f);
            AddText("Label", image.transform, label, fontSize, Ink,
                Vector2.zero, size, TextAnchor.MiddleCenter).raycastTarget = false;
            var button = image.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.ColorTint;
            button.onClick.AddListener(() => onClick());
        }

        private static Image AddImage(
            string name,
            Transform parent,
            Sprite sprite,
            Vector2 position,
            Vector2 size)
        {
            var gameObject = CreateRectObject(name, parent);
            SetRect(gameObject.GetComponent<RectTransform>(), position, size);
            var image = gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.color = sprite != null ? Color.white : new Color(1f, 1f, 1f, 0f);
            image.preserveAspect = sprite != null;
            return image;
        }

        private Sprite LoadSprite(string name) =>
            LovePlus.Content.LovePlusResources.Load<Sprite>(TodoResourceRoot + name);

        private Sprite LoadAchievementHeartSprite(bool unlocked)
        {
            var native = LoadSprite(unlocked ? "Scd_Result_Icon_Heat02" : "Scd_Result_Icon_Heat01");
            if (native != null) return native;
            return unlocked
                ? (proceduralUnlockedHeartSprite ??= CreateDottedAchievementHeartSprite(true))
                : (proceduralLockedHeartSprite ??= CreateDottedAchievementHeartSprite(false));
        }

        // Fallback for packs built before Scd_Result_Icon_Heat01/02 were staged:
        // reproduces the 25x19 13-dot heart (5x4 matrix) from Package_05245/ScdStatus.
        private static Sprite CreateDottedAchievementHeartSprite(bool unlocked)
        {
            const int scale = 4;
            const int width = 25 * scale;
            const int height = 19 * scale;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = unlocked ? "Scd_Result_Icon_Heat02_Procedural" : "Scd_Result_Icon_Heat01_Procedural",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var pixels = new Color32[width * height];
            var core = unlocked ? new Color(1f, 0.40f, 0.40f, 1f) : new Color(0.73f, 0.73f, 0.73f, 1f);
            var halo = unlocked ? new Color(1f, 0.70f, 0.70f, 1f) : new Color(0.88f, 0.88f, 0.88f, 1f);
            var dots = new[]
            {
                new Vector2(2.5f, 2.5f), new Vector2(7.5f, 2.5f), new Vector2(17.5f, 2.5f), new Vector2(22.5f, 2.5f),
                new Vector2(2.5f, 7.2f), new Vector2(7.5f, 7.2f), new Vector2(12.5f, 7.2f), new Vector2(17.5f, 7.2f), new Vector2(22.5f, 7.2f),
                new Vector2(7.5f, 11.9f), new Vector2(12.5f, 11.9f), new Vector2(17.5f, 11.9f),
                new Vector2(12.5f, 16.5f)
            };
            const float innerRadius = 1.25f;
            const float outerRadius = 2.30f;
            for (var py = 0; py < height; py++)
            {
                var topY = 19f - (py + 0.5f) / scale;
                for (var px = 0; px < width; px++)
                {
                    var x = (px + 0.5f) / scale;
                    var bestIntensity = 0f;
                    for (var i = 0; i < dots.Length; i++)
                    {
                        var dx = x - dots[i].x;
                        var dy = topY - dots[i].y;
                        var dist = Mathf.Sqrt(dx * dx + dy * dy);
                        if (dist >= outerRadius) continue;
                        var t = dist <= innerRadius
                            ? 1f
                            : 1f - Mathf.SmoothStep(0f, 1f, (dist - innerRadius) / (outerRadius - innerRadius));
                        if (t > bestIntensity) bestIntensity = t;
                    }
                    if (bestIntensity > 0.004f)
                    {
                        var tint = Color.Lerp(halo, core, Mathf.Pow(bestIntensity, 0.7f));
                        tint.a = Mathf.Clamp01(bestIntensity * 1.15f);
                        pixels[py * width + px] = tint;
                    }
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, false);
            return Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), scale);
        }

        private static Text FindText(Transform root, string name)
        {
            var texts = root.GetComponentsInChildren<Text>(true);
            return texts.First(value => value.name == name);
        }

        private static void ClearChildren(Transform parent)
        {
            for (var index = parent.childCount - 1; index >= 0; index--)
            {
                var child = parent.GetChild(index).gameObject;
                child.SetActive(false);
                if (Application.isPlaying) Destroy(child);
                else DestroyImmediate(child);
            }
        }

        private void ShowPage(GameObject page)
        {
            if (detailOverlay != null)
            {
                detailOverlay.SetActive(false);
            }
            if (page == todoMenuPage)
            {
                RefreshLoverOverviewPanel();
            }
            RefreshNewBadges();
            foreach (var candidate in pageStack)
            {
                candidate.SetActive(candidate == page);
            }
        }

        private void PlayConfirm() => playSound?.Invoke(0x0100031au);

        private static GameObject CreateRectObject(string name, Transform parent)
        {
            var gameObject = new GameObject(name, typeof(RectTransform));
            gameObject.transform.SetParent(parent, false);
            return gameObject;
        }

        private static void SetRect(RectTransform rect, Vector2 position, Vector2 size)
        {
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }
    }
}
