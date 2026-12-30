using System;
using System.Collections;
using System.Threading.Tasks;
using LovePlus.Content;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusLoverTravelSession loverTravelSession;
        private LovePlusSaveDocument loverTravelBaseline;
        private LovePlusLoverDateTextScope loverTravelText;
        private LovePlusLoverPlayerNameSession loverTravelVoiceNames;
        private GameObject loverTravelRoot, loverTravelExit;
        private Text loverTravelStatus;
        private ScenarioHudWidgets travelHomeHud;
        private LovePlusHomeActionPanel travelHomeActionPanel;
        private DateTime loverTravelScriptClock;
        private ulong loverTravelToken;
        private bool loverTravelAdvancing, loverTravelGalleryPending, loverTravelTransitioning;

        private void ShowTravelResumePrompt()
        {
            SetPrimaryPanelsInactive(); HideLoverHome();
            characterRoot.SetActive(false); fullBleedBackdrop.SetActive(true);
            if (loverTravelRoot != null) { loverTravelRoot.SetActive(false); Destroy(loverTravelRoot); }
            loverTravelRoot = CreateSolidPanel("Travel Resume", safeAreaRoot, Paper);
            var page = loverTravelRoot;
            AddText("Title", page.transform, "旅行进行中", 18, Ink,
                new Vector2(0, 100), new Vector2(235, 50), TextAnchor.MiddleCenter);
            loverTravelStatus = AddText("Status", page.transform, "继续已保存的旅行行程。", 13, Ink,
                new Vector2(0, 30), new Vector2(235, 65), TextAnchor.MiddleCenter);
            CreateSizedTextButton(page.transform, "继续旅行", new Vector2(0, -50), new Vector2(200, 38), 12,
                WhileTravelPageCurrent(page, StartLoverTravel));
            CreateSizedTextButton(page.transform, "返回标题", new Vector2(0, -105), new Vector2(200, 36), 12,
                WhileTravelPageCurrent(page, () => { StopLoverTravel(); ShowTitle(); }));
        }
        private void StartLoverTravel()
        {
            if (loverTravelSession != null || loverTravelTransitioning) return;
            try
            {
                if (!EnsureScriptBankCatalogLoaded()) throw new InvalidOperationException("旅行剧情资源尚未就绪。");
                var now = LoverLocalNow;
                var active = persistentSession.ScenarioState.ReadU8Flag(0x0400083b) != 0;
                if (!active) ObserveLoverHomeClock();
                loverTravelBaseline = LovePlusSaveCodec.Capture(persistentSession.Progression,
                    persistentSession.ScenarioState, persistentSession.Revision, storyMode: persistentSession.StoryMode);
                loverTravelSession = active
                    ? LovePlusLoverTravelSession.Resume(persistentSession.ScenarioState, persistentSession.Progression,
                        persistentSession.StoryMode, now, LovePlusFriendConditionDatabase.LoadFromResources())
                    : new LovePlusLoverTravelSession(persistentSession.ScenarioState, persistentSession.Progression,
                        persistentSession.StoryMode, now, LovePlusFriendConditionDatabase.LoadFromResources(),
                        dateTravelDebugOriginal == null ? saveStore.LoadTravelGallery().Archive : null);
                //Original start task70 precedes TripHome initialization.
                if (!active && !PublishTravelBoundary("travel-departure", persistSlot: true)) return;
                if (!active && Application.isPlaying && dateTravelDebugOriginal == null && canvas != null)
                {
                    var transition = LovePlusScreenTransition.ForCanvas(canvas);
                    if (!transition.IsRunning)
                    {
                        var owner = loverTravelSession;
                        loverTravelTransitioning = true;
                        transition.Play(() =>
                        {
                            loverTravelTransitioning = false;
                            if (ReferenceEquals(loverTravelSession, owner) && !owner.IsDisposed)
                                OpenTravelHome(LoverLocalNow);
                        }, error =>
                        {
                            loverTravelTransitioning = false;
                            AbortTravel(error.ToString());
                        });
                        return;
                    }
                }
                OpenTravelHome(now);
            }
            catch (Exception error)
            {
                loverTravelTransitioning = false;
                StopLoverTravel();
                if (persistentSession.ScenarioState.ReadU8Flag(0x0400083b) != 0)
                {
                    ShowTravelResumePrompt();
                    loverTravelStatus.text = "旅行暂时无法继续：" + error.Message;
                }
                else
                {
                    ShowLoverHome();
                    loverHomeStatus.text = "旅行尚未开始：" + error.Message;
                }
                Debug.LogWarning("LOVEPLUS_TRAVEL_START: " + error);
            }
        }
        private void OpenTravelHome(DateTime now)
        {
            ForgetLoverHomeRecipeMenu();
            if (!loverTravelSession.HomeOpened)
            {
                PrepareProcessPersonEyesOwner(loverTravelSession);
                RetireHomeProcessPersonEyes();
                RetireAudioHomeMap();
                RetireHomeScenePresentation();
                var stagedApplication = applicationClock.Copy();
                var days = (now.Date - loverTravelSession.Story.LoverCurrentDay.CalendarObservedAt.Value.Date).Days;
                stagedApplication.ApplyPrelude(loverTravelSession.State, days);
                loverTravelSession.ObserveTravelClock(now);
                stagedApplication.ObserveDailyUpdate(days);
                applicationClock.Publish(stagedApplication);
                loverTravelSession.OpenHome(now);
            }
            else
            {
                var days = loverTravelSession.ObserveTravelClock(now);
                applicationClock.ObserveDailyUpdate(days);
            }
            //4c45f0 state5 copies this TripHome's section3 into its Map.
            ObserveAudioGlobalMapInstalled(loverTravelSession, loverTravelSession.State);
            HideLoverHome(); SetPrimaryPanelsInactive();
            characterRoot.SetActive(false);
            if (!loverTravelGalleryPending && !loverTravelSession.HasActiveScript && !loverTravelSession.IsReplay &&
                !loverTravelSession.ReturnCompleted && !loverTravelSession.ReturnNoticePending &&
                (loverTravelSession.CanBeginReturn ||
                 (loverTravelSession.Queue.FirstToken != 0 && loverTravelSession.Queue.RemainingSeconds(now) <= 0)))
            {
                if (dateTravelDebugOriginal != null && dateTravelDebugStarting) return;
                StartTravelEvent();
                return;
            }
            RenderTravelHome();
        }
        private bool PublishTravelBoundary(string reason, bool persistSlot = true)
        {
            if (!loverTravelGalleryPending)
            {
                if (persistentSession.Progression.IsAtEventBoundary) persistentSession.BeginEvent("lover-travel");
                persistentSession.PublishLoverTravelBoundary(loverTravelSession, loverTravelBaseline);
                RecreateStoryModeSession();
                loverTravelGalleryPending = true;
            }
            if (dateTravelDebugOriginal == null)
            {
                try
                {
                    var gallery = saveStore.LoadTravelGallery();
                    var snapshot = loverTravelSession.Archive.CaptureSnapshot();
                    var girl = loverTravelSession.Progression.LoverMode.GirlId;
                    var index = girl * LovePlusTravelGallery.SlotsPerGirl + loverTravelSession.ArchiveIndex;
                    if (reason == "travel-departure")
                    {
                        var shared = gallery.Archive.CaptureSnapshot();
                        shared.records[index] = snapshot.records[index];
                        gallery = new LovePlusTravelGallery(LovePlusLoverTravelState.Restore(shared), gallery.UnlockedByFlags, gallery.CollectedFlags);
                    }
                    else
                    {
                        var update = LovePlusLoverTravelState.CreateNew().CaptureSnapshot();
                        update.records[index] = snapshot.records[index];
                        gallery = gallery.Merge(update);
                    }
                    gallery.ObserveFlags(loverTravelSession.State);
                    saveStore.SaveTravelGallery(gallery);
                }
                catch (Exception error) when (error is System.IO.IOException || error is UnauthorizedAccessException || error is FormatException)
                {
                    RenderTravelHome("旅行回忆尚未写入。请重试保存后继续。");
                    Debug.LogWarning("LOVEPLUS_TRAVEL_GALLERY_SAVE_FAILED: " + error.Message);
                    return false;
                }
                if (persistSlot && !TrySavePersistentSession(reason))
                {
                    RenderTravelHome("旅行进度尚未写入。请重试保存后继续。");
                    return false;
                }
            }
            if (!loverTravelSession.ReturnCompleted)
            {
                loverTravelBaseline = LovePlusSaveCodec.Capture(persistentSession.Progression,
                    persistentSession.ScenarioState, persistentSession.Revision, storyMode: persistentSession.StoryMode);
            }
            loverTravelGalleryPending = false;
            return true;
        }

        private async Task<bool> PublishTravelReturnAsync(LovePlusLoverTravelSession session)
        {
            const string reason = "travel-return";
            if (!ReferenceEquals(session, loverTravelSession) || session.IsDisposed) return false;
            if (!loverTravelGalleryPending)
            {
                if (persistentSession.Progression.IsAtEventBoundary) persistentSession.BeginEvent("lover-travel");
                persistentSession.PublishLoverTravelBoundary(session, loverTravelBaseline);
                RecreateStoryModeSession();
                loverTravelGalleryPending = true;
            }
            if (dateTravelDebugOriginal == null)
            {
                try
                {
                    var store = saveStore;
                    var snapshot = session.Archive.CaptureSnapshot();
                    var girl = session.Progression.LoverMode.GirlId;
                    var index = girl * LovePlusTravelGallery.SlotsPerGirl + session.ArchiveIndex;
                    var update = LovePlusLoverTravelState.CreateNew().CaptureSnapshot();
                    update.records[index] = snapshot.records[index];
                    var gallery = await Task.Run(() => store.LoadTravelGallery());
                    if (this == null || !ReferenceEquals(session, loverTravelSession)) return false;
                    gallery = gallery.Merge(update);
                    gallery.ObserveFlags(session.State);
                    await Task.Run(() => store.SaveTravelGallery(gallery));
                }
                catch (Exception error) when (error is System.IO.IOException || error is UnauthorizedAccessException || error is FormatException)
                {
                    RenderTravelHome("旅行回忆尚未写入。请重试保存后继续。");
                    Debug.LogWarning("LOVEPLUS_TRAVEL_GALLERY_SAVE_FAILED: " + error.Message);
                    return false;
                }
                if (this == null || !ReferenceEquals(session, loverTravelSession)) return false;
                var live = persistentSession;
                if (IsMyroomDebugTest || profilePreviewOnly || !live.CanSave ||
                    live.StoryMode.Phase != LovePlusStoryModePhase.LoverHome)
                {
                    if (!TrySavePersistentSession(reason))
                    {
                        RenderTravelHome("旅行进度尚未写入。请重试保存后继续。");
                        return false;
                    }
                }
                else
                {
                    try
                    {
                        if (ShouldAllowDeveloperTools(Application.isEditor, Debug.isDebugBuild))
                            ObserveFriendModeDebugBoundary(LovePlusFriendModeDebugWriteSource.HostWrite(reason));
                        var pending = live.BeginIdleHomeSave(EnsureLoverCapsuleHomeGallery(), returnToTitle: false);
                        try { await pending.Write; }
                        finally { live.CompleteIdleHomeSave(pending); }
                        TrySyncEventGalleryProgress();
                        RefreshPersistentUi();
                        Debug.Log($"LOVEPLUS_MOBILE_SAVE_WRITTEN: reason={reason}, revision={live.Revision}");
                    }
                    catch (Exception error)
                    {
                        Debug.LogError($"LOVEPLUS_MOBILE_SAVE_FAILED: reason={reason}, error={error.Message}");
                        RenderTravelHome("旅行进度尚未写入。请重试保存后继续。");
                        return false;
                    }
                }
            }
            loverTravelGalleryPending = false;
            return true;
        }
        private const uint TravelHomeDefaultBgmSelector = 0x010002dfu; // 0x4c37f4 / 0x4c5c1c
        private const uint TravelHomeDefaultBackgroundSelector = 489u; // 0x4c380c / 0x4c5cf0
        internal Font UiFont => uiFont;

        private void ApplyTravelHomeBackdrop()
        {
            if (backgroundPresentation != null && backgroundPresentation.Current == null && loverTravelSession != null)
            {
                var flags = loverTravelSession.CanBeginReturn ? 0x40u : 0u;
                backgroundPresentation.SetBackground(TravelHomeDefaultBackgroundSelector, flags);
            }
            if (backgroundPresentation?.Current != null)
            {
                loverRoomShellRoot?.SetActive(false);
                fullBleedBackdrop.SetActive(false);
                backgroundPresentation.SetBackgroundVisible(true);
            }
            else
            {
                fullBleedBackdrop.SetActive(true);
                EnsureLoverRoomShell();
            }
        }

        private void RenderTravelHome(string message = null)
        {
            if (dateTravelDebugOriginal != null && loverTravelSession != null && loverTravelSession.HomeOpened &&
                !loverTravelSession.HasActiveScript && !loverTravelSession.CanBeginReturn && loverTravelSession.Queue.FirstToken == 0 &&
                loverTravelSession.State.ReadU8Flag(0x0400083c) < 2)
            {
                dateTravelDebugClock = dateTravelDebugClock.Date.AddDays(1).AddHours(8);
                loverTravelSession.ObserveTravelClock(dateTravelDebugClock);
            }
            if (dateTravelDebugOriginal != null && loverTravelSession != null && loverTravelSession.Queue.FirstToken != 0)
            {
                var due = dateTravelDebugClock.Date.AddSeconds(loverTravelSession.Queue.Entries[0].DueSeconds);
                if (due > dateTravelDebugClock) dateTravelDebugClock = due;
            }
            if (loverTravelExit != null) loverTravelExit.SetActive(false);
            if (loverTravelRoot != null) { loverTravelRoot.SetActive(false); Destroy(loverTravelRoot); loverTravelRoot = null; }
            // In Date/Travel debug tests, avoid flashing the intermediate TripHome
            // overlay when the next segment or return boundary is already due.
            if (dateTravelDebugOriginal != null && string.IsNullOrEmpty(message) && !loverTravelGalleryPending &&
                loverTravelSession != null && !loverTravelSession.HasActiveScript && !loverTravelSession.IsReplay &&
                !loverTravelSession.ReturnCompleted && !loverTravelSession.ReturnNoticePending)
            {
                if (dateTravelDebugStarting) return;
                if (loverTravelSession.CanBeginReturn ||
                    (loverTravelSession.Queue.FirstToken != 0 && loverTravelSession.Queue.RemainingSeconds(LoverLocalNow) <= 0))
                {
                    StartTravelEvent();
                    return;
                }
            }
            ResetTravelHomeScreenBoundary();
            ApplyTravelHomeBackdrop();
            audioPresentation?.PlayHomeMusic(TravelHomeDefaultBgmSelector);
            // Use the same full-canvas coordinates as Lover Home. Safe-area
            // chrome is independent of the room's menu and bottom icon slots.
            loverTravelRoot = CreateSolidPanel("Travel Home", canvas.transform, Color.clear);
            var page = loverTravelRoot;
            var session = loverTravelSession;
            var now = LoverLocalNow;
            var chrome = CreateRectObject("Travel Safe Area", page.transform);
            Stretch((RectTransform)chrome.transform);
            chrome.AddComponent<LovePlusSafeArea>();
            loverTravelStatus = AddText("Status", chrome.transform, message ?? "", 11, Ink,
                new Vector2(0, -85), new Vector2(230, 65), TextAnchor.MiddleCenter);
            var activityArea = CreateRectObject("Travel Activity Layout", page.transform);
            var menu = CreateRectObject("Travel Main Menu", page.transform);
            SetRect((RectTransform)menu.transform, Vector2.zero, new Vector2(240, 400));
            var currentAction = CreateRectObject("Travel Current Action Panel", menu.transform);
            SetRect((RectTransform)currentAction.transform, new Vector2(0, 130), new Vector2(220, 44));
            travelHomeActionPanel = currentAction.AddComponent<LovePlusHomeActionPanel>();
            travelHomeActionPanel.Initialize(uiFont);
            var grid = CreateRectObject("Travel Icon Grid", page.transform);
            SetBottomAnchoredRect((RectTransform)grid.transform, new Vector2(240, 96),
                ScenarioStatusBarHeight + LovePlusHomeMenuLayout.IconGridFooterPadding);
            page.AddComponent<LovePlusHomeMenuLayout>().Initialize((RectTransform)menu.transform,
                (RectTransform)activityArea.transform, (RectTransform)grid.transform);
            var sleep = AddTravelOvernightButton(page, menu.transform);
            sleep.interactable =
                !loverTravelGalleryPending && LovePlusLoverTravelOvernight.CanSleep(session, now);
            travelHomeHud = new ScenarioHudWidgets();
            var topBar = CreateOriginalTopBar(page.transform, travelHomeHud, TravelHomeCaption(session.Kind),
                out _, out _).gameObject;
            var footer = CreateOriginalStatusSurface(page.transform, "Travel Footer");
            RefreshLoverUiClock(travelHomeHud, now);
            RefreshTravelHomeActionPanel(session, now);
            bool SaveTravelSlot(bool returnToTitle)
            {
                if (!ReferenceEquals(page, loverTravelRoot) || !ReferenceEquals(session, loverTravelSession)) return false;
                var reason = returnToTitle ? "travel-save-and-return" : "travel-manual-save";
                if (!PublishTravelBoundary(reason, persistSlot: false)) return false;
                if (dateTravelDebugOriginal != null) return true;
                if (!TrySaveStoryBoundary(reason, returnToTitle)) return false;
                loverTravelBaseline = LovePlusSaveCodec.Capture(persistentSession.Progression,
                    persistentSession.ScenarioState, persistentSession.Revision, storyMode: persistentSession.StoryMode);
                return true;
            }
            var save = page.AddComponent<LovePlusMyroomSaveDialog>();
            save.Initialize(page.transform, uiFont,
                () => SaveTravelSlot(returnToTitle: false),
                WhileTravelPageCurrent(page, () => { if (FinishDateTravelDebugTest()) return; StopOriginalScenario(); ShowTitle(); }),
                PlayUiSoundEffect, menu, grid, topBar, footer);
            save.UseSaveAndReturn(() => SaveTravelSlot(returnToTitle: true));
            save.SaveWhileShowingProgress = returnToTitle => SaveTravelRoomAsync(page, session, returnToTitle);
            save.UseWhiteSaveTransition(canvas);
            void ResumeMenuClock()
            {
                if (ReferenceEquals(page, loverTravelRoot) && ReferenceEquals(session, loverTravelSession))
                    travelHomePollAt = Time.unscaledTime + .5f;
            }
            save.Closed += ResumeMenuClock;
            // Retain room slots 4/6/7: option, [hidden game], album, save.
            // The hidden first row and game slot do not collapse or recenter.
            CreateTravelRoomIcon(page, grid.transform, "Travel Settings", "option", 4,
                () =>
                {
                    CreateGameSettingsOverlay();
                    settingsOverlay.Show(LovePlusGameSettingsHost.Myroom, ResumeMenuClock, page);
                    settingsOverlay.ShowCategories();
                });
            CreateTravelRoomIcon(page, grid.transform, "Travel Album", "album", 6, () => OpenTravelPhotoAlbum(page));
            CreateTravelRoomIcon(page, grid.transform, "Travel Save", "save", 7, () => save.Show());
            if (loverTravelGalleryPending)
            {
                LovePlusTexturedButton.Create(page.transform, uiFont, "Travel Continue", "重试保存",
                    new Vector2(0, -28), new Vector2(140, 30), WhileTravelPageCurrent(page, StartTravelEvent), fontSize: 12);
            }
            page.transform.SetAsLastSibling();
            travelHomePollAt = Time.unscaledTime + .5f;
            travelHomeClockMinute = now.Ticks / TimeSpan.TicksPerMinute;
        }

        private void ResetTravelHomeScreenBoundary()
        {
            if (Application.isPlaying && !Application.isBatchMode &&
                dateTravelDebugOriginal == null && canvas != null && IsScreenFullyCovered())
            {
                var transition = LovePlusScreenTransition.ForCanvas(canvas);
                if (!transition.IsRunning)
                {
                    transition.Cover(0f, ResolveSeamlessScreenTransitionColor());
                    StartCoroutine(RevealTravelHomeAfterCover(transition, transition.Surface));
                }
            }
            ResetPortableScreenBoundary("travel-home");
        }

        private IEnumerator RevealTravelHomeAfterCover(LovePlusScreenTransition transition, Image cover)
        {
            while (transition != null && ReferenceEquals(transition.Surface, cover) && !transition.IsCovered)
                yield return null;
            if (transition == null || !ReferenceEquals(transition.Surface, cover)) yield break;
            while (transition != null && ReferenceEquals(transition.Surface, cover) &&
                   backgroundPresentation != null && backgroundPresentation.IsLoading)
                yield return null;
            if (transition == null || !ReferenceEquals(transition.Surface, cover)) yield break;
            transition.Finish(0.35f);
        }

        private static string TravelHomeCaption(int kind) =>
            kind == 1 ? "热海旅行" : kind == 2 ? "鬼怒川・日光" : kind == 3 ? "箱根旅行" : "旅　行";

        private void RefreshTravelHomeActionPanel(LovePlusLoverTravelSession session, DateTime now)
        {
            if (travelHomeActionPanel == null || session == null) return;
            if (session.Queue != null && session.Queue.FirstToken != 0)
            {
                var remainingSeconds = session.Queue.RemainingSeconds(now);
                var minutes = remainingSeconds == 0 ? 0 : (int)((remainingSeconds + 59) / 60);
                var due = now.Date.AddSeconds(session.Queue.Entries[0].DueSeconds);
                travelHomeActionPanel.Show($"下一段 {due:HH:mm}", 15,
                    $"剩余时间 {minutes / 60:D2}:{minutes % 60:D2}");
                return;
            }
            if (LovePlusLoverTravelOvernight.CanSleep(session, now))
            {
                travelHomeActionPanel.Show("可点击「睡觉」休息", 0);
                return;
            }
            travelHomeActionPanel.Hide();
        }

        private async Task<bool> SaveTravelRoomAsync(GameObject page, LovePlusLoverTravelSession session, bool returnToTitle)
        {
            if (!ReferenceEquals(page, loverTravelRoot) || !ReferenceEquals(session, loverTravelSession) || session.IsDisposed)
                return false;
            var reason = returnToTitle ? "travel-save-and-return" : "travel-manual-save";
            try
            {
                if (!PublishTravelBoundary(reason, persistSlot: false)) return false;
                if (dateTravelDebugOriginal != null) return true;
                var live = persistentSession;
                if (IsMyroomDebugTest || profilePreviewOnly || !live.CanSave ||
                    live.StoryMode.Phase != LovePlusStoryModePhase.LoverHome)
                {
                    if (!TrySaveStoryBoundary(reason, returnToTitle)) return false;
                }
                else
                {
                    if (ShouldAllowDeveloperTools(Application.isEditor, Debug.isDebugBuild))
                        ObserveFriendModeDebugBoundary(LovePlusFriendModeDebugWriteSource.HostWrite(reason));
                    var pending = live.BeginIdleHomeSave(EnsureLoverCapsuleHomeGallery(), returnToTitle);
                    try { await pending.Write; }
                    finally { live.CompleteIdleHomeSave(pending); }
                    TrySyncEventGalleryProgress();
                    RefreshPersistentUi();
                    Debug.Log($"LOVEPLUS_MOBILE_SAVE_WRITTEN: reason={reason}, revision={live.Revision}");
                }
                if (ReferenceEquals(session, loverTravelSession) && !session.IsDisposed)
                {
                    loverTravelBaseline = LovePlusSaveCodec.Capture(persistentSession.Progression,
                        persistentSession.ScenarioState, persistentSession.Revision, storyMode: persistentSession.StoryMode);
                }
                return true;
            }
            catch (Exception error)
            {
                Debug.LogError($"LOVEPLUS_MOBILE_SAVE_FAILED: reason={reason}, error={error.Message}");
                return false;
            }
        }

        private float travelHomePollAt;
        private long travelHomeClockMinute;

        private void UpdateTravelHome()
        {
            var session = loverTravelSession;
            var page = loverTravelRoot;
            if (session == null || page == null || page.name != "Travel Home" || !page.activeInHierarchy ||
                loverTravelGalleryPending || loverTravelTransitioning || travelOvernight != null || session.HasActiveScript || session.IsReplay ||
                session.ReturnCompleted || session.ReturnNoticePending ||
                settingsOverlay?.IsVisible == true || debugClockDialog?.IsVisible == true ||
                friendProgressPanel?.IsVisible == true ||
                page.GetComponent<LovePlusMyroomSaveDialog>()?.IsVisible == true ||
                Time.unscaledTime < travelHomePollAt) return;
            travelHomePollAt = Time.unscaledTime + .5f;
            try
            {
                var now = LoverLocalNow;
                var minute = now.Ticks / TimeSpan.TicksPerMinute;
                if (minute != travelHomeClockMinute)
                {
                    var days = session.ObserveTravelClock(now);
                    applicationClock.ObserveDailyUpdate(days);
                    travelHomeClockMinute = minute;
                    if (travelHomeHud != null) RefreshLoverUiClock(travelHomeHud, now);
                }
                RefreshTravelHomeActionPanel(session, now);
                var sleep = page.transform.Find("Travel Main Menu/Travel Sleep")?.GetComponent<Button>();
                if (sleep != null) sleep.interactable = LovePlusLoverTravelOvernight.CanSleep(session, now);
                if (session.CanBeginReturn || session.Queue.FirstToken != 0 && session.Queue.RemainingSeconds(now) <= 0)
                    StartTravelEvent();
            }
            catch (Exception error) { AbortTravel(error.ToString()); }
        }

        private void CreateTravelRoomIcon(GameObject page, Transform grid, string name, string iconName, int slot, Action action)
        {
            var root = CreateRectObject(name, grid);
            SetRect((RectTransform)root.transform, new Vector2(-83 + slot % 4 * 55, slot < 4 ? 24 : -24),
                new Vector2(MyroomIconButtonSize, MyroomIconButtonSize));
            var id = iconName == "option" ? 9 : iconName == "album" ? 10 : 8;
            var token = "btn" + id.ToString("00");
            var animator = root.AddComponent<LovePlusMyroomButtonAnimator>();
            animator.Initialize("main_pts_" + token + "_0_tag", WhileTravelPageCurrent(page, action), pressOnly: true);
            animator.ConfigureSounds(PlayUiSoundEffect);
            var anm = CreateRectObject("main_anm_" + token + "_0", root.transform);
            SetRect((RectTransform)anm.transform, Vector2.zero, new Vector2(MyroomIconButtonSize, MyroomIconButtonSize));
            var iconRoot = CreateRectObject("main_pic_" + token + "_0", anm.transform);
            SetRect((RectTransform)iconRoot.transform, Vector2.zero, Vector2.one * MyroomIconButtonSize);
            var icon = iconRoot.AddComponent<Image>();
            icon.sprite = LovePlusResources.Load<Sprite>($"LovePlusDemo/UI/RoomIconRedraw/common_icon_{iconName}_RGBA4")
                ?? LovePlusResources.Load<Sprite>($"LovePlusDemo/UI/Myroom/common_icon_{iconName}_RGBA4");
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            AddRoomTouchPane("Touch", root.transform, Vector2.zero, new Vector2(MyroomIconTouchSize, MyroomIconTouchSize));
            animator.RegisterPane(anm.name, (RectTransform)anm.transform, null);
            animator.RegisterPane(icon.name, (RectTransform)icon.transform, icon);
        }

        private void OpenTravelPhotoAlbum(GameObject page)
        {
            var session = loverTravelSession;
            page.SetActive(false);
            ShowLoverPhotoAlbum();
            albumReturnToHost = () =>
            {
                if (!ReferenceEquals(session, loverTravelSession) || page == null || !ReferenceEquals(page, loverTravelRoot)) return;
                StopLoverInventoryUi();
                ResetTravelHomeScreenBoundary();
                ApplyTravelHomeBackdrop();
                page.SetActive(true);
                travelHomePollAt = Time.unscaledTime + .5f;
            };
        }

        private Action WhileTravelPageCurrent(GameObject page, Action action) => () =>
        {
            if (ReferenceEquals(page, loverTravelRoot) && page != null && page.activeInHierarchy) action();
        };

        private void StartTravelEvent()
        {
            if (loverTravelTransitioning) return;
            if (loverTravelRoot != null && loverTravelRoot.activeInHierarchy &&
                Application.isPlaying && !Application.isBatchMode && dateTravelDebugOriginal == null &&
                canvas != null && !loverTravelGalleryPending && loverTravelSession != null &&
                !loverTravelSession.CanBeginReturn &&
                (screenPresentation == null || screenPresentation.OverlayAlpha < 0.01f))
            {
                var transition = LovePlusScreenTransition.ForCanvas(canvas);
                if (!transition.IsRunning)
                {
                    StartCoroutine(StartTravelEventWithWhiteCover(transition, loverTravelSession));
                    return;
                }
            }
            StartTravelEventCore();
        }

        private IEnumerator StartTravelEventWithWhiteCover(
            LovePlusScreenTransition transition,
            LovePlusLoverTravelSession expectedSession)
        {
            loverTravelTransitioning = true;
            try
            {
                transition.Cover(0.32f, LovePlusScreenTransition.TransitionColor.White);
                while (!transition.IsCovered)
                {
                    if (!ReferenceEquals(loverTravelSession, expectedSession) || expectedSession.IsDisposed)
                    {
                        transition.Cancel();
                        yield break;
                    }
                    yield return null;
                }
                screenPresentation?.CoverForScenarioEntry(1u);
                transition.Cancel();
            }
            finally
            {
                loverTravelTransitioning = false;
            }
            if (ReferenceEquals(loverTravelSession, expectedSession) && !expectedSession.IsDisposed)
                StartTravelEventCore();
        }

        private void StartTravelEventCore()
        {
            try
            {
                var session = loverTravelSession;
                if (loverTravelGalleryPending)
                {
                    if (!PublishTravelBoundary("travel-retry")) return;
                    if (session.ReturnCompleted) { StopLoverTravel(); ShowLoverHome(); return; }
                    OpenTravelHome(LoverLocalNow); return;
                }
                if (session.CanBeginReturn) { ShowTravelReturnNotice(); return; }
                loverTravelScriptClock = LoverLocalNow;
                loverTravelToken = session.DueToken(loverTravelScriptClock);
                if (loverTravelToken == 0) { RenderTravelHome(); return; }
                var route = LovePlusScenarioPlayerLoader.LoadRoute(scriptBankScan, scriptBankCatalog, loverTravelToken);
                var scene = new LovePlusDemoSceneDefinition("lover-travel", "lover-travel", route.Entry.sceneId,
                    route.ScenarioObject.index, route.Entry.script + ".scenario.json.gz", "旅行", "旅行",
                    presentsChoice: false, startsWithCharacter: false, includedInStoryRoute: false,
                    visibleInSceneSelect: false, openingCharacter: -1);
                loverTravelRoot?.SetActive(false);
                loverRoomShellRoot?.SetActive(false);
                StartScene(scene, DemoPlayMode.LoverTravel, (int)(loverTravelToken & 0xffff), "lover-travel", route);
            }
            catch (Exception error) { AbortTravel(error.ToString()); }
        }
        private void ConfigureTravelRuntime(NativeCommandRegistry commands)
        {
            if (activePlayMode != DemoPlayMode.LoverTravel || loverTravelSession == null) return;
            var session = loverTravelSession;
            var girl = (uint)session.Progression.LoverMode.GirlId;
            fashionPresentation.SelectScriptItemMaskOwner(session);
            fashionPresentation.ApplyTravelOutfit(girl, session.HomeOutfit);
            var replayProfile = session.IsReplay ? session.ReplayProfile : session.Story.Profile;
            loverTravelText = CreateLoverHomeTextScope();
            BindLoverCallingNameText(loverTravelText, session.State, session.Progression.LoverMode, replayProfile);
            loverTravelText.SetStageClock(LovePlusLoverDateStageRules.Clock.FromDateTime(loverTravelScriptClock));
            BindSceneCallingNameVoice(ref loverTravelVoiceNames, loverTravelText, session.State,
                session.Progression.LoverMode, replayProfile);
            session.ConfigureCommands(commands, loverTravelScriptClock, fashionPresentation.CaptureVisibleCoordinateAppearance,
                outfit => fashionPresentation.ApplyTravelOutfit(girl, outfit), fashionPresentation.IsCoordinateLocked,
                fashionPresentation.CaptureScriptQueryAppearance,
                appearance => fashionPresentation.ApplyLockedTravelReplayOutfit(girl, appearance));
            session.BindScript(scenarioDriver.Runtime, loverTravelToken, loverTravelScriptClock, backgroundPresentation);
            ConfigureTravelSkinshipRuntime(commands, session);
            ConfigureTravelMemorialGiftSelection(commands, session, loverTravelScriptClock);
            session.ConfigureSceneBackupCommands(commands,
                (camera, duration) => cameraPresentation.RestoreInteractionCamera(camera, duration),
                motion => scenarioFashionSession.PlayMotion(motion, false, new uint[] { 0, 1000, motion }), backgroundPresentation,
                travelDialogueCache, scenarioPresentation);
            session.ConfigurePhotography(commands, scenarioDriver.Runtime, cameraPresentation.SetPhotographyCamera,
                PrepareLoverPhotography, WaitForLoverPhotography, StopLoverPhotography, WaitForLoverPhotographyReady,
                backgroundPresentation.ResetPhotographyPositions, ApplyLoverPhotographyStudio,
                frame => PresentEventPhotograph(session.Photography, frame));
            session.ConfigureFood(commands, scenarioDriver.Runtime, loverTravelScriptClock, null,
                value => PresentTravelFood(value, true), value => PresentTravelFood(value, false), ShowTravelFoodMenu,
                () => unchecked((ulong)(Time.realtimeSinceStartupAsDouble * 1000000000.0)),
                selector => audioPresentation?.PlayFrameSynchronizedEffect(selector), loverTravelText.SetNativeSlot,
                createFoodMenuWait: CreateScenarioAllWaitTicketCore);
            session.FoodManager.BindRegisteredLoadWait(CreateRegisteredFoodLoadWait);
            session.FoodInput.BindReadinessPhase(loverFoodReadinessPhase);
            session.FoodInput.BindRegisteredWait(CreateRegisteredFoodInputWait);
            ConfigureTravelDreamRuntime(commands);
            ConfigureTravelStaffRoll(commands);
            scenarioDriver.Runtime.RejectGenericPortableCommands = true;
            commands.CompatibilityFallbackApplied += (_, fallback) => throw new NotSupportedException("旅行尚缺少原指令宿主：" + fallback.FunctionId);
            if (IsTravelGalleryPlaying || !session.IsReplay)
            {
                if (loverTravelExit != null) loverTravelExit.SetActive(false);
                return;
            }
            if (loverTravelExit != null) { Destroy(loverTravelExit); loverTravelExit = null; }
            loverTravelExit = new GameObject("Travel Exit", typeof(RectTransform));
            loverTravelExit.transform.SetParent(safeAreaRoot, false);
            LovePlusUiOverlayLayer.Apply(loverTravelExit, canvas);
            CreateSizedTextButton(loverTravelExit.transform, "退出回放",
                new Vector2(87, 192), new Vector2(76, 30), 11, () => ReturnFromTravelReplay());
            loverTravelExit.SetActive(true);
        }
        private bool TryCompleteTravel()
        {
            if (activePlayMode != DemoPlayMode.LoverTravel || loverTravelSession == null) return false;
            if (!loverTravelAdvancing) { loverTravelAdvancing = true; StartCoroutine(CompleteTravelEvent()); }
            return true;
        }
        private IEnumerator CompleteTravelEvent()
        {
            var session = loverTravelSession; var runtime = scenarioDriver.Runtime;
            yield return null;
            if (!ReferenceEquals(session, loverTravelSession) || !ReferenceEquals(runtime, scenarioDriver?.Runtime)) yield break;
            try
            {
                if (travelDreamDebugOriginal != null) { FinishTravelDreamDebugTest(); yield break; }
                if (voiceBlowDebugOriginal != null) { FinishVoiceBlowDebugTest(); yield break; }
                if (session.IsReplay) { ReturnFromTravelReplay(); yield break; }
                session.CompleteScript(LoverLocalNow);
                if (!PublishTravelBoundary("travel-script")) yield break;
                StopOriginalScenarioCore(false, true);
                OpenTravelHome(LoverLocalNow);
            }
            catch (Exception error) { AbortTravel(error.ToString()); }
            finally { loverTravelAdvancing = false; }
        }
        private void ShowTravelReturnNotice()
        {
            ResetPortableScreenBoundary("travel-return-notice");
            var session = loverTravelSession;
            session.BeginReturn();
            ApplyTravelHomeBackdrop();
            var text = LovePlusFriendMailTextCatalog.LoadFromResources().Resolve(0x1901,
                LovePlusLoverTravelReturn.CompletionNoticeTextIndex); //4c6164(3) ->295fa4
            if (loverTravelRoot != null) { loverTravelRoot.SetActive(false); Destroy(loverTravelRoot); }
            loverTravelRoot = CreateSolidPanel("Travel Return Notice", safeAreaRoot, Color.clear);
            LovePlusUiOverlayLayer.Apply(loverTravelRoot, canvas);
            var page = loverTravelRoot;
            var blocker = page.GetComponent<Image>();
            blocker.raycastTarget = true;
            var notice = LovePlusInformationDialog.Create(page.transform, uiFont, "Travel Completion", Vector2.zero);
            notice.ConfigureSysPopupSounds(PlayUiSoundEffect);
            notice.MessageLabel.name = "Original Notice";
            notice.ShowAcknowledgement(text, WhileTravelPageCurrent(page, () =>
            {
                if (!ReferenceEquals(session, loverTravelSession) || !session.ReturnNoticePending || loverTravelTransitioning)
                    return;
                try
                {
                    PlayUiSoundEffect(0x0100031au);
                    session.CompleteReturnNotice(true, true, false, true);
                    if (Application.isPlaying && dateTravelDebugOriginal == null && canvas != null)
                    {
                        notice.ConfirmButton.interactable = false;
                        loverTravelTransitioning = true;
                        StartCoroutine(CompleteTravelReturnWithWhiteTransition(session));
                        return;
                    }
                    if (!PublishTravelBoundary("travel-return", persistSlot: true)) return;
                    StopLoverTravel(); ShowLoverHome();
                }
                catch (Exception error) { AbortTravel(error.ToString()); }
            }));
        }

        private IEnumerator CompleteTravelReturnWithWhiteTransition(LovePlusLoverTravelSession session)
        {
            var transition = LovePlusScreenTransition.ForCanvas(canvas);
            if (transition.IsRunning) transition.Cancel();
            transition.Cover(.20f, LovePlusScreenTransition.TransitionColor.White);
            while (transition.IsRunning && !transition.IsCovered)
                yield return null;
            if (this == null || !ReferenceEquals(session, loverTravelSession))
            {
                loverTravelTransitioning = false;
                if (transition != null && transition.IsCovered) transition.Finish(.20f);
                yield break;
            }

            Task<bool> saveTask = null;
            Exception failure = null;
            try
            {
                saveTask = PublishTravelReturnAsync(session);
            }
            catch (Exception error)
            {
                failure = error;
            }
            if (saveTask != null)
            {
                while (!saveTask.IsCompleted) yield return null;
                if (saveTask.IsFaulted)
                    failure = saveTask.Exception?.GetBaseException() ?? saveTask.Exception;
            }

            if (this == null || !ReferenceEquals(session, loverTravelSession))
            {
                loverTravelTransitioning = false;
                if (transition != null && transition.IsCovered) transition.Finish(.20f);
                yield break;
            }

            if (failure != null)
            {
                loverTravelTransitioning = false;
                if (transition != null && transition.IsCovered) transition.Finish(.20f);
                AbortTravel(failure.ToString());
                yield break;
            }

            if (saveTask == null || !saveTask.Result)
            {
                loverTravelTransitioning = false;
                if (transition != null && transition.IsCovered) transition.Finish(.20f);
                yield break;
            }

            try
            {
                StopLoverTravel();
                ShowLoverHome();
            }
            catch (Exception error)
            {
                loverTravelTransitioning = false;
                if (transition != null && transition.IsCovered) transition.Finish(.20f);
                AbortTravel(error.ToString());
                yield break;
            }

            if (transition != null && transition.IsCovered)
                transition.Reveal(.26f, .12f);
        }

        private bool AbortTravel(string detail)
        {
            if (loverTravelSession == null) return false;
            if (travelDreamDebugOriginal != null)
            {
                FinishTravelDreamDebugTest(detail);
                return true;
            }
            if (voiceBlowDebugOriginal != null)
            {
                FinishVoiceBlowDebugTest(detail);
                return true;
            }
            if (loverTravelSession.IsReplay)
            {
                ReturnFromTravelReplay("这段旅行回放未能完成，原进度已保留。");
                Debug.LogWarning("LOVEPLUS_TRAVEL_REPLAY_ABORT: " + detail);
                return true;
            }
            persistentSession.AbortEvent(); StopOriginalScenario();
            if (persistentSession.ScenarioState.ReadU8Flag(0x0400083b) != 0)
            {
                ShowTravelResumePrompt();
                loverTravelStatus.text = "本段尚未完成，已保留上次保存的旅行进度。\n" + detail;
            }
            else
            {
                ShowLoverHome();
                loverHomeStatus.text = "旅行尚未完成。\n" + detail;
            }
            Debug.LogWarning("LOVEPLUS_TRAVEL_ABORT: " + detail); return true;
        }
        private void StopLoverTravel()
        {
            ResetPortableScreenBoundary("stop-travel");
            StopTravelOvernight();
            DisposeTravelSkinshipResources();
            albumReturnToHost = null;
            if (loverTravelSession != null && ReferenceEquals(itemSpriteHomeOwner, loverTravelSession)) RetireScenarioItemSprite();
            LovePlusProcessPersonEyesCommands.RetireOwner(loverTravelSession);
            RetireAudioGlobalMap(loverTravelSession);
            if (loverTravelSession != null) RetireHomeScenePresentation();
            if (ReferenceEquals(loverPhotography, loverTravelSession?.Photography) && loverPhotography != null)
                StopLoverPhotography();
            DisposeTravelDreamRuntime();
            RetireTravelCredits();
            DisposeTravelFood();
            loverTravelText?.Dispose(); loverTravelText = null;
            ReleaseSceneCallingNameVoice(ref loverTravelVoiceNames);
            if (loverTravelRoot != null) { loverTravelRoot.SetActive(false); Destroy(loverTravelRoot); }
            if (loverTravelExit != null) { loverTravelExit.SetActive(false); Destroy(loverTravelExit); }
            loverTravelSession?.Dispose(); loverTravelSession = null;
            loverTravelRoot = loverTravelExit = null; loverTravelStatus = null; loverTravelBaseline = null;
            travelHomeHud = null; travelHomeActionPanel = null;
            loverTravelAdvancing = loverTravelGalleryPending = loverTravelTransitioning = false;
        }

        private LovePlusTravelStaffRoll loverTravelCredits;
        private LovePlusCapsuleStaffRoll loverTravelPreface;

        private void ConfigureTravelStaffRoll(NativeCommandRegistry commands)
        {
            RetireTravelCredits();
            var runtime = scenarioDriver.Runtime;
            var text = LovePlusFriendMailTextCatalog.LoadFromResources();
            var session = loverTravelSession;
            var profile = session != null
                ? (session.IsReplay ? session.ReplayProfile : session.Story?.Profile)
                : null;
            var firstPerson = activeOpeningProfile?.FirstPersonStyle == 1 ? "僕" : "俺";
            var resolver = session != null && profile != null
                ? new LovePlusDialogueTextResolver(
                    SavedCallingNameProfile(session.State, session.Progression.LoverMode, profile, firstPerson))
                : dialogueTextResolver;
            void Fail(Exception error)
            {
                if (ReferenceEquals(scenarioDriver?.Runtime, runtime)) ShowScenarioFailure(error.ToString());
            }
            string ResolveCreditsText(ushort category, int index)
            {
                var value = text.Resolve(category, index);
                if (string.IsNullOrEmpty(value) || resolver == null) return value;
                if (value.IndexOf('▲') < 0 && value.IndexOf('▼') < 0 &&
                    value.IndexOf('●') < 0 && !value.Contains("○○○○○○○○", StringComparison.Ordinal))
                    return value;
                return resolver.Resolve(value, richText: false).Text;
            }
            loverTravelPreface = gameObject.AddComponent<LovePlusCapsuleStaffRoll>();
            loverTravelPreface.Configure(canvas, uiFont, text, commands, null, Fail, scenarioArtworkRoot, runtime,
                hardwarePosition: HardwarePosition, dialogueTextResolver: resolver);
            loverTravelCredits = gameObject.AddComponent<LovePlusTravelStaffRoll>();
            loverTravelCredits.Configure(runtime, commands, scenarioArtworkRoot, uiFont, ResolveCreditsText, Fail);
        }

        private void RetireTravelCredits()
        {
            if (loverTravelPreface != null)
            {
                loverTravelPreface.Retire();
                Destroy(loverTravelPreface);
                loverTravelPreface = null;
            }
            if (loverTravelCredits == null) return;
            loverTravelCredits.Retire();
            Destroy(loverTravelCredits);
            loverTravelCredits = null;
        }
    }
}
