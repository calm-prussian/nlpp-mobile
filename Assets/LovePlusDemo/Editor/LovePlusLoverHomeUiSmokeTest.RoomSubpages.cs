using UnityEngine.EventSystems;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Reflection;
using LovePlus.Scenario;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static bool testRoomSubpages;
        private static bool testRoomSurfaces;
        public static void RunRoomSurfacesFromCommandLine()
        {
            testRoomSurfaces = true;
            testRoomNavigationReuse = false;
            RunRoomSubpagesFromCommandLine();
        }
        private static bool testRoomNavigationReuse;
        private static bool testRoomInstantReturn;
        private static bool testRoomGridReturn;
        private static DateTime roomGridClock;
        private static readonly string[] GridEntrances =
        {
            "Room Icon btn04", "Room Icon btn05", "Room Icon btn06", "Room Icon btn07",
            "Room Icon btn09", "Room Icon btn11", "Room Icon btn10", "Room Icon btn04"
        };
        private static readonly string[] GridRoots =
        {
            "loverCalendarRoot", "loverWeatherWebRoot", "loverTownMapRoot", "todoRoot",
            "loverInventoryRoot", "loverInventoryRoot", "loverInventoryRoot", "loverCalendarRoot"
        };
        public static void RunRoomGridReturnFromCommandLine()
        {
            testRoomGridReturn = true;
            roomGridClock = RoomSubpagesClock;
            RunRoomSubpagesFromCommandLine();
        }
        public static void RunRoomInstantReturnFromCommandLine()
        {
            testRoomInstantReturn = true;
            RunRoomNavigationFromCommandLine();
        }
        private static bool roomNavigationCancelledLoading, roomNavigationCancelReturning;
        private static object roomNavigationModel;
        private static int roomNavigationSelector;
        public static void RunRoomNavigationFromCommandLine()
        {
            var asset = LovePlus.Content.LovePlusResources.Load<TextAsset>(LovePlusFriendConditionDatabase.ResourcePath);
            var bytes = asset.bytes;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (var index = 0; index < 20; index++) LovePlusFriendConditionDatabase.Parse(bytes);
            var parseMs = watch.Elapsed.TotalMilliseconds;
            var database = LovePlusFriendConditionDatabase.LoadFromResources();
            watch.Restart();
            for (var index = 0; index < 20; index++)
                Require(ReferenceEquals(database, LovePlusFriendConditionDatabase.LoadFromResources()),
                    "Navigation reparses the unchanged condition database.");
            Debug.Log("LOVEPLUS_ROOM_CONDITION_BENCHMARK: uncached20=" + parseMs.ToString("F2") +
                " cached20=" + watch.Elapsed.TotalMilliseconds.ToString("F2"));
            testRoomNavigationReuse = true;
            roomNavigationCancelledLoading = roomNavigationCancelReturning = false;
            RunRoomSubpagesFromCommandLine();
        }

        private static bool roomSubpagesReloaded, roomSubpagesPreviousHd;
        private static int roomSubpageIndex, roomSubpagePhase, roomSubpageSamples, roomSubpageActive;
        private static double roomSubpageReadyAt;
        private static Sprite roomSubpagesSprite;
        private static Image roomSubpagesImage;
        private static Vector2[] roomSubpagesImageCorners;
        private static object roomSubpagesMusicHandle;
        private static uint? roomSubpagesMusicSelector;
        private static int roomSubpagesAudioAdvances, roomSubpageAudioAdvancesAtOpen;
        private static double roomSubpagesLastAudioProgress, roomSubpageOpenedAt;
        private sealed class RoomSubpageAudioSample
        {
            public AudioClip Clip;
            public int Position;
            public double DspTime;
        }
        private static readonly Dictionary<AudioSource, RoomSubpageAudioSample> roomSubpagesAudioSamples =
            new Dictionary<AudioSource, RoomSubpageAudioSample>();
        private static readonly DateTime RoomSubpagesClock = new DateTime(2026, 10, 28, 11, 57, 0);
        private static readonly string[] AllRoomSubpageEntrances =
        {
            "Room Bar main_btn00", "Room Bar main_btn01", "Room Bar main_btn02",
            "Room Icon btn04", "Room Icon btn05", "Room Icon btn06", "Room Icon btn07",
            "Room Icon btn11", "Room Icon btn10", "Room Icon btn09", "Room Icon btn08",
            "Room Bar main_btn00", "Room Bar main_btn01", "Room Bar main_btn02", "Room Icon btn05"
        };
        private static readonly string[] AllRoomSubpageRoots =
        {
            "loverScheduleRoot", "loverNativeMailRoot", "loverTelephoneRoot", "loverCalendarRoot",
            "loverWeatherWebRoot", "loverTownMapRoot", "todoRoot", "loverInventoryRoot",
            "loverInventoryRoot", null, null,
            "loverScheduleRoot", "loverNativeMailRoot", "loverTelephoneRoot", "loverWeatherWebRoot"
        };

        private static readonly string[] NavigationEntrances =
        { "Room Bar main_btn00", "Room Bar main_btn01", "Room Bar main_btn02",
          "Room Bar main_btn00", "Room Bar main_btn01", "Room Bar main_btn02" };
        private static readonly string[] NavigationRoots =
        { "loverScheduleRoot", "loverNativeMailRoot", "loverTelephoneRoot",
          "loverScheduleRoot", "loverNativeMailRoot", "loverTelephoneRoot" };
        private static readonly string[] SurfaceEntrances =
        { "Room Bar main_btn00", "Room Bar main_btn01", "Room Bar main_btn02", "Room Icon btn04",
          "Room Icon btn05", "Room Icon btn06", "Room Icon btn07", "Room Bar main_btn00",
          "Room Bar main_btn01", "Room Bar main_btn02", "Room Icon btn04", "Room Icon btn05", "Room Icon btn06", "Room Icon btn07" };
        private static readonly string[] SurfaceRoots =
        { "loverScheduleRoot", "loverNativeMailRoot", "loverTelephoneRoot", "loverCalendarRoot",
          "loverWeatherWebRoot", "loverTownMapRoot", "todoRoot", "loverScheduleRoot", "loverNativeMailRoot",
          "loverTelephoneRoot", "loverCalendarRoot", "loverWeatherWebRoot", "loverTownMapRoot", "todoRoot" };
        private static string[] RoomSubpageEntrances => testRoomGridReturn ? GridEntrances : testRoomSurfaces ? SurfaceEntrances : testRoomNavigationReuse ? NavigationEntrances : AllRoomSubpageEntrances;
        private static string[] RoomSubpageRoots => testRoomGridReturn ? GridRoots : testRoomSurfaces ? SurfaceRoots : testRoomNavigationReuse ? NavigationRoots : AllRoomSubpageRoots;

        // Graphics and asynchronous resources are required. Omit -quit and
        // -nographics: the existing isolated Play Mode harness exits itself.
        public static void RunRoomSubpagesFromCommandLine()
        {
            testRoomSubpages = true;
            testHeaderVisual = false;
            testVersion12 = false;
            testMailV12 = false;
            roomSubpagesReloaded = false;
            roomSubpagesPreviousHd = LovePlusHighDefinitionUi.Enabled;
            roomSubpageIndex = roomSubpagePhase = roomSubpageSamples = 0;
            roomSubpageReadyAt = 0;
            roomSubpagesSprite = null;
            roomSubpagesImage = null;
            roomSubpagesImageCorners = null;
            roomSubpagesMusicHandle = null;
            roomSubpagesMusicSelector = null;
            roomSubpagesAudioAdvances = 0;
            roomSubpagesAudioSamples.Clear();
            Run(false);
        }

        private static void InitializeRoomSubpages(LovePlusPersistentSession persistent, LovePlusStoryModeSession scheduler)
        {
            typeof(LovePlusDemoBootstrap).GetField("loverEditorClock", Private)
                .SetValue(host, (Func<DateTime>)(() => testRoomGridReturn ? roomGridClock : RoomSubpagesClock));
            scheduler.InitializeLoverHome(enterHome: false, observedTime: RoomSubpagesClock);
            // Explicit presentation fixture: the normal first-use guide has
            // already been read. This does not claim natural gameplay unlocks.
            persistent.ScenarioState.WriteNativeValue(0x4c570110, 1);
        }

        private static void VerifyWatcherRow(GameObject page)
        {
            var rows = page.GetComponentsInChildren<LovePlusOptionMenuItem>();
            var watcher = rows.Single(row => row.name == "Towano Watcher");
            var local = rows.Single(row => row.name == "TOWANO.NET");
            Require(watcher.IsInteractable() && watcher.Label.color == local.Label.color &&
                watcher.targetGraphic.color == local.targetGraphic.color && watcher.targetGraphic.color.a == 1f,
                "Watcher label and frame must use the normal WEB row colors.");
            Require(watcher.GetComponent<Image>().raycastTarget, "Watcher must accept touches.");
            var visual = (RectTransform)watcher.transform.Find("Option Menu Visual");
            var pointer = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
            watcher.OnPointerDown(pointer);
            Require(visual.anchoredPosition != Vector2.zero, "Watcher must visibly depress.");
            watcher.OnPointerUp(pointer);
            watcher.OnPointerClick(pointer);
            Require(visual.anchoredPosition == Vector2.zero && !LovePlusMenuSlide.IsPlaying(page.transform),
                "Watcher must release without starting a page transition.");
            Require(page.activeInHierarchy && watcher.gameObject.activeInHierarchy && local.gameObject.activeInHierarchy,
                "Selecting the offline watcher must leave both WEB service rows in place.");
        }

        private static void TickRoomSubpages(LovePlusPersistentSession persistent)
        {
            var home = Get<GameObject>("loverHomeRoot");
            if (testLoverDebugControls && loverDebugStep > 0)
            {
                TickLoverDebugControls(persistent);
                return;
            }
            if (roomSubpagesSprite != null) AssertRoomSubpageContinuity();
            if (EditorApplication.timeSinceStartup < roomSubpageReadyAt) return;
            if (roomSubpagesSprite == null)
            {
                if (home == null || !home.activeInHierarchy)
                {
                    // Complete genuine first-Home interrupts through their real
                    // controls before measuring navigation; never inject results.
                    var runtime = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
                    Require(runtime?.Status != ScenarioRuntimeStatus.Faulted,
                        "Home entry interrupt failed: " + runtime?.Error);
                    var allowanceNotice = Get<ScenarioAsyncTicket>("loverAllowanceNoticeTicket");
                    if (allowanceNotice != null && ReferenceEquals(runtime?.PendingTicket, allowanceNotice))
                    {
                        TryClick(Get<Canvas>("canvas").GetComponentsInChildren<Button>()
                            .Single(button => button.name == "Myroom Save Yes Button"));
                        return;
                    }
                    if (runtime?.PendingTicket?.Kind == ScenarioTicketKind.Dialogue ||
                        runtime?.Status == ScenarioRuntimeStatus.Completed)
                    {
                        Call("OnScenarioAdvance");
                        roomSubpageReadyAt = EditorApplication.timeSinceStartup + .15;
                        return;
                    }
                    if (Get<bool>("titleLoading")) return;
                    if (!roomSubpagesReloaded && Get<GameObject>("titleRoot").activeInHierarchy)
                    {
                        roomSubpagesReloaded = true;
                        Call("StartOrContinueStory", true, true);
                    }
                    return;
                }
                var sd = Get<LovePlusHomeSdPresenter>("loverHomeSd");
                Require(sd != null && sd.LoadError == null, "Room submenu SD failed: " + sd?.LoadError);
                if (!sd.IsReady) return;
                if (testLoverDebugControls)
                {
                    NormalizeRoomSubpageViewport();
                    loverDebugStep = 1;
                    return;
                }
                roomNavigationModel = typeof(LovePlusHomeSdPresenter).GetField("model", Private).GetValue(sd);
                roomNavigationSelector = sd.ModelSelector;
                if (testRoomInstantReturn)
                {
                    Call("RememberLoverHomeMenu");
                    Require((bool)Call("CanResumeLoverHomeMenu", RoomSubpagesClock.AddSeconds(5)), "Unchanged browsing cannot resume Home.");
                    var entryMinute = typeof(LovePlusDemoBootstrap).GetField("loverHomeMenuClockMinute", Private);
                    var originalMinute = (long)entryMinute.GetValue(host);
                    entryMinute.SetValue(host, originalMinute - 1);
                    Require(!(bool)Call("CanResumeLoverHomeMenu", RoomSubpagesClock),
                        "Schedule entry advanced the clock but Back skipped its new observation.");
                    entryMinute.SetValue(host, originalMinute);
                    foreach (var time in new[] { RoomSubpagesClock.AddSeconds(-1), RoomSubpagesClock.AddMinutes(1), RoomSubpagesClock.AddHours(1), RoomSubpagesClock.AddDays(1) })
                        Require(!(bool)Call("CanResumeLoverHomeMenu", time), "Clock boundary bypassed the complete Home lifecycle.");
                    var store = typeof(LovePlusPersistentSession).GetField("store", Private).GetValue(persistent);
                    var directory = (string)store.GetType().GetField("rootDirectory", Private).GetValue(store);
                    Require(Path.GetFullPath(directory).StartsWith(output + Path.DirectorySeparatorChar), "Save failure probe must remain isolated.");
                    var blocked = Path.Combine(directory, persistent.SlotName + ".tmp");
                    Directory.CreateDirectory(blocked);
                    try
                    {
                        Require(!(bool)Call("TrySavePersistentSession", "room-resume-failure-probe"), "Injected save failure was accepted.");
                        Require(!(bool)Call("CanResumeLoverHomeMenu", RoomSubpagesClock), "A failed read-mail/settings save was skipped by Back.");
                    }
                    finally { Directory.Delete(blocked); }
                    Require((bool)Call("TrySavePersistentSession", "room-resume-failure-retry"), "Failed save cannot retry normally.");
                    Call("RememberLoverHomeMenu");
                    Require((bool)Call("CanResumeLoverHomeMenu", RoomSubpagesClock), "Successful retry retained the failure guard.");
                    var originalRevision = persistent.Revision;
                    persistent.Save();
                    Require(persistent.Revision == originalRevision + 1 && !(bool)Call("CanResumeLoverHomeMenu", RoomSubpagesClock),
                        "Committed business changes bypassed the complete Home continuation.");
                }
                NormalizeRoomSubpageViewport();
                roomSubpagesImage = Get<Canvas>("canvas").GetComponentsInChildren<Image>()
                    .Single(image => image.name == "Room Background (rotated source)");
                roomSubpagesSprite = roomSubpagesImage.sprite;
                roomSubpagesImageCorners = RoomSubpageViewportCorners(roomSubpagesImage.rectTransform);
                Require(roomSubpagesSprite != null, "Room submenu baseline has no room image.");
                var audio = Get<UnityScenarioAudioSink>("audioPresentation");
                roomSubpagesMusicSelector = audio.ActiveBackgroundMusicSelector;
                roomSubpagesMusicHandle = CurrentRoomMusicHandle(audio);
                Require(roomSubpagesMusicSelector.HasValue && roomSubpagesMusicHandle != null,
                    "Lover Home has no active BGM handle before opening its menus.");
                roomSubpagesLastAudioProgress = EditorApplication.timeSinceStartup;
                LovePlusHighDefinitionUi.SetEnabled(false);
                roomSubpageReadyAt = EditorApplication.timeSinceStartup + .5;
                CaptureVersion12("room-subpages-home");
                return;
            }

            if (roomSubpagePhase == 0)
            {
                Require(home != null && home.activeInHierarchy, "Submenu return did not restore Home.");
                if (roomSubpageIndex == (testRoomSurfaces ? SurfaceRoots.Length / 2 : testRoomNavigationReuse ? 3 : 11))
                {
                    LovePlusHighDefinitionUi.SetEnabled(true);
                    roomSubpageReadyAt = EditorApplication.timeSinceStartup + .5;
                    roomSubpagePhase = -1;
                    return;
                }
                OpenRoomSubpage(home);
                return;
            }
            if (roomSubpagePhase == -1)
            {
                OpenRoomSubpage(home);
                return;
            }
            if (roomSubpagePhase == 1)
            {
                var page = ActiveRoomSubpage();
                if (testRoomNavigationReuse && !roomNavigationCancelledLoading)
                {
                    if (Get<LovePlusMyroomMenuTransition>("roomMenuTransition").IsPlaying) return;
                    Require(page != null && page.name == "Lover Schedule Loading" &&
                        Get<LovePlusLoverSchedulePlanningSession>("loverPlanningSession") == null,
                        "Schedule blocks its first paint until all candidates are built.");
                    if (!TryClick(RoomSubpageButton(page, "Cancel"))) return;
                    if (testRoomInstantReturn)
                    {
                        AssertInstantRoomReturn();
                        CaptureVersion12("room-return-immediate");
                        var mail = home.GetComponentsInChildren<LovePlusMyroomButtonAnimator>()
                            .Single(item => item.name == "Room Bar main_btn01");
                        Require(ClickVersion12Native(mail), "The next menu cannot be tapped immediately after Back.");
                        roomNavigationCancelledLoading = roomNavigationCancelReturning = true;
                        roomSubpagePhase = 20;
                        roomSubpageReadyAt = EditorApplication.timeSinceStartup + .4;
                        return;
                    }
                    roomNavigationCancelledLoading = roomNavigationCancelReturning = true;
                    roomSubpagePhase = 2;
                    roomSubpageReadyAt = EditorApplication.timeSinceStartup + .4;
                    return;
                }
                Require(page != null && page.activeInHierarchy,
                    "Room native menu failed to open: " + RoomSubpageEntrances[roomSubpageIndex]);
                AssertRoomSubpageRoot(page);
                // A selector/handle alone does not prove output is advancing.
                // Allow asynchronous decoding to finish before the first sound.
                if (roomSubpagesAudioAdvances <= roomSubpageAudioAdvancesAtOpen)
                {
                    Require(EditorApplication.timeSinceStartup - roomSubpageOpenedAt < 8,
                        "Room BGM has no advancing AudioSource after entering " + page.name);
                    return;
                }
                Require(!Get<LovePlusMyroomMenuTransition>("roomMenuTransition").IsPlaying,
                    "Room transition never completed.");
                Require(!home.GetComponentsInChildren<LovePlusMyroomButtonAnimator>()
                    .Any(control => control.name.StartsWith("Room Icon ", StringComparison.Ordinal)),
                    "Home icon grid remains visible over a submenu.");
                if (RoomSubpageRoots[roomSubpageIndex] != null)
                    Require(RoomSubpageHasHeading(page),
                        "Room submenu has no visible page caption in its top bar.");
                CaptureVersion12("room-subpage-" + roomSubpageIndex.ToString("00"));
                if (RoomSubpageEntrances[roomSubpageIndex] == "Room Icon btn09")
                {
                    if (!TryClick(RoomSubpageButton(page, "Wallpaper Settings"))) return;
                    roomSubpagePhase = 21;
                    return;
                }
                if (testRoomSurfaces && RoomSubpageRoots[roomSubpageIndex] == "todoRoot")
                    ReviewRoomDataSubpages(page);
                if (testRoomSurfaces && RoomSubpageRoots[roomSubpageIndex] == "loverNativeMailRoot")
                {
                    Require(page.GetComponentsInChildren<LovePlusIconMenuItem>().Length == 3,
                        "Mail menu does not use three shared Telephone items.");
                    if (!TryClick(RoomSubpageButton(page, "Pts_MailBtn03"))) return;
                    roomSubpagePhase = 8;
                    roomSubpageReadyAt = EditorApplication.timeSinceStartup + .2;
                    return;
                }
                if (RoomSubpageRoots[roomSubpageIndex] == "loverWeatherWebRoot")
                {
                    Require(page.GetComponentsInChildren<Button>().Any(button => button.name == "TOWANO.NET"),
                        "WEB did not open its service selection page.");
                    Require(!page.GetComponentsInChildren<Transform>().Any(part =>
                        (part.name == "TOWANO.NET" && part.GetComponent<Button>() == null &&
                        part.GetComponent<RawImage>() != null) || part.name == "Web Earth"),
                        "WEB service selection incorrectly shows the TOWANO.NET content backdrop.");
                    if (!TryClick(RoomSubpageButton(page, "TOWANO.NET"))) return;
                    roomSubpagePhase = 3;
                    roomSubpageReadyAt = EditorApplication.timeSinceStartup + .5;
                    return;
                }
                if (!ReturnFromRoomSubpage(page)) return;
                roomSubpagePhase = 2;
                roomSubpageReadyAt = EditorApplication.timeSinceStartup + .5;
                return;
            }
            if (roomSubpagePhase >= 8 && roomSubpagePhase <= 11)
            {
                var page = ActiveRoomSubpage();
                if (roomSubpagePhase == 8)
                {
                    Require(page.GetComponentsInChildren<LovePlusOptionMenuItem>().Count(item =>
                        item.name.StartsWith("Ringtone Category ")) == 5,
                        "Mail categories do not use the reusable patterned option.");
                    CaptureVersion12("mail-categories-" + roomSubpageIndex);
                    if (!TryClick(RoomSubpageButton(page, "Ringtone Category 0"))) return;
                    roomSubpagePhase = 9;
                }
                else if (roomSubpagePhase == 9)
                {
                    Require(page.GetComponentsInChildren<LovePlusTexturedButton>().Any(button => button.name == "返回"),
                        "Mail subpage Back is not the common action component.");
                    CaptureVersion12("mail-ringtones-" + roomSubpageIndex);
                    if (!TryClick(RoomSubpageButton(page, "Ringtone 0"))) return;
                    Require(page.GetComponentsInChildren<LovePlusTexturedButton>().Any(button =>
                        button.name == "确认" && button.Label.text == "确定"), "Mail Confirm is not the shared action.");
                    if (!TryClick(RoomSubpageButton(page, "返回"))) return;
                    roomSubpagePhase = 10;
                }
                else if (roomSubpagePhase == 10)
                {
                    if (!TryClick(RoomSubpageButton(page, "返回"))) return;
                    roomSubpagePhase = 11;
                }
                else
                {
                    if (!ReturnFromRoomSubpage(page)) return;
                    roomSubpagePhase = 2;
                }
                roomSubpageReadyAt = EditorApplication.timeSinceStartup + .2;
                return;
            }
            if (roomSubpagePhase == 3)
            {
                var page = ActiveRoomSubpage();
                AssertRoomSubpageRoot(page);
                Require(page.GetComponentsInChildren<Transform>().Any(part => part.name == "Local Web Category 0"),
                    "TOWANO.NET service did not open its local categories.");
                CaptureVersion12("room-web-local-" + roomSubpageIndex);
                if (!TryClick(RoomSubpageButton(page, "Local Web Return"))) return;
                roomSubpagePhase = 4;
                roomSubpageReadyAt = EditorApplication.timeSinceStartup + .3;
                return;
            }
            if (roomSubpagePhase == 4)
            {
                var page = ActiveRoomSubpage();
                AssertRoomSubpageRoot(page);
                VerifyWatcherRow(page);
                if (!ReturnFromRoomSubpage(page)) return;
                roomSubpagePhase = 2;
                roomSubpageReadyAt = EditorApplication.timeSinceStartup + .5;
                return;
            }
            if (roomSubpagePhase == 5)
            {
                var page = ActiveRoomSubpage();
                AssertRoomSubpageRoot(page);
                if (!TryClick(RoomSubpageButton(page, "Local Web Return"))) return;
                roomSubpagePhase = 6;
                roomSubpageReadyAt = EditorApplication.timeSinceStartup + .3;
                return;
            }
            if (roomSubpagePhase == 6)
            {
                if (!ReturnFromRoomSubpage(ActiveRoomSubpage())) return;
                roomSubpagePhase = 2;
                roomSubpageReadyAt = EditorApplication.timeSinceStartup + .5;
                return;
            }

            if (roomSubpagePhase == 21 || roomSubpagePhase == 22)
            {
                var page = Get<GameObject>("loverInventoryRoot");
                if (LovePlusMenuSlide.IsPlaying(page.transform)) return;
                if (roomSubpagePhase == 21)
                {
                    CaptureVersion12("room-wallpaper-settings");
                    RoomSubpageButton(page, "Back Button").onClick.Invoke();
                    RoomSubpageButton(Get<GameObject>("loverInventoryRoot"), "Sound Display Settings").onClick.Invoke();
                    roomSubpagePhase = 22;
                    return;
                }
                var settings = Get<LovePlusGameSettingsOverlay>("settingsOverlay");
                Require(settings.IsVisible, "Sound/display page did not open after the slide.");
                CaptureVersion12("room-sound-display");
                settings.Close();
                if (!ReturnFromRoomSubpage(page)) return;
                roomSubpagePhase = 2;
                roomSubpageReadyAt = EditorApplication.timeSinceStartup + .5;
                return;
            }

            if (roomSubpagePhase == 20)
            {
                var mail = Get<GameObject>("loverNativeMailRoot");
                Require(mail != null && mail.activeInHierarchy,
                    "A stale Home continuation closed the immediately tapped mail page.");
                Require(TryClick(RoomSubpageButton(mail, "返回")), "Immediate mail page cannot return.");
                AssertInstantRoomReturn();
                roomSubpagePhase = 2;
                roomSubpageReadyAt = EditorApplication.timeSinceStartup + .4;
                return;
            }

            Require(home != null && home.activeInHierarchy, "Submenu cancel/return lost Home.");
            if (testRoomNavigationReuse)
            {
                var sd = Get<LovePlusHomeSdPresenter>("loverHomeSd");
                Require(sd != null && sd.LoadError == null, "Returning SD failed: " + sd?.LoadError);
                if (!sd.IsReady) return;
                var model = typeof(LovePlusHomeSdPresenter).GetField("model", Private).GetValue(sd);
                if (sd.ModelSelector == roomNavigationSelector)
                    Require(ReferenceEquals(model, roomNavigationModel),
                        "Returning from a room page re-imported the unchanged SD model: " + RoomSubpageEntrances[roomSubpageIndex]);
                roomNavigationModel = model;
                roomNavigationSelector = sd.ModelSelector;
            }
            Require(Get<LovePlusMyroomSaveDialog>("loverSaveDialog").Stage == LovePlusMyroomSaveDialogStage.Hidden,
                "Save cancellation left its dialog open.");
            Require(!Get<LovePlusGameSettingsOverlay>("settingsOverlay").IsVisible,
                "Settings return left its overlay open.");
            Require(home.GetComponentsInChildren<LovePlusMyroomButtonAnimator>()
                .Count(control => control.name.StartsWith("Room Icon ", StringComparison.Ordinal)) == 8,
                "Submenu return did not restore all eight Home icons.");
            Require(persistent.Progression.PlayerActive.Current == roomSubpageActive,
                "Room submenu browsing/cancellation charged action points.");
            if (roomNavigationCancelReturning)
            {
                Require(Get<GameObject>("loverScheduleRoot") == null &&
                    Get<LovePlusLoverSchedulePlanningSession>("loverPlanningSession") == null,
                    "Retired preparation reopened its page or published a stale planner.");
                roomNavigationCancelReturning = false;
                roomSubpagePhase = 0;
                roomSubpageReadyAt = EditorApplication.timeSinceStartup + .2;
                return;
            }
            Debug.Log("LOVEPLUS_ROOM_SUBPAGE_OK: " + roomSubpageIndex + " " + RoomSubpageEntrances[roomSubpageIndex]);
            roomSubpageIndex++;
            roomSubpagePhase = 0;
            roomSubpageReadyAt = EditorApplication.timeSinceStartup + .2;
            if (roomSubpageIndex < RoomSubpageEntrances.Length) return;
            CaptureVersion12("room-subpages-final-return");
            LovePlusHighDefinitionUi.SetEnabled(roomSubpagesPreviousHd);
            testRoomSubpages = false;
            Require(roomSubpagesAudioAdvances >= RoomSubpageEntrances.Length,
                "Room BGM never supplied enough advancing playback samples.");
            if (testRoomNavigationReuse)
                Debug.Log("LOVEPLUS_ROOM_NAVIGATION_OK: loadingCancellation=" + roomNavigationCancelledLoading +
                    " imports=" + Get<LovePlusHomeSdPresenter>("loverHomeSd").ModelImportCount);
            if (testRoomInstantReturn) Debug.Log("LOVEPLUS_ROOM_INSTANT_RETURN_OK: opaque, interactive, immediate retap, no redundant save");
            Debug.Log("LOVEPLUS_ROOM_SUBPAGES_OK: entries=" + RoomSubpageEntrances.Length +
                ", continuitySamples=" + roomSubpageSamples + ", audioAdvances=" + roomSubpagesAudioAdvances);
            Finish();
        }

        private static void OpenRoomSubpage(GameObject home)
        {
            var control = home.GetComponentsInChildren<LovePlusMyroomButtonAnimator>()
                .Single(candidate => candidate.name == RoomSubpageEntrances[roomSubpageIndex]);
            Require(control.Interactable, "Normal fixture cannot use " + control.name);
            roomSubpageActive = Get<LovePlusPersistentSession>("persistentSession").Progression.PlayerActive.Current;
            if (!ClickVersion12Native(control)) return;
            roomSubpageAudioAdvancesAtOpen = roomSubpagesAudioAdvances;
            roomSubpageOpenedAt = EditorApplication.timeSinceStartup;
            roomSubpagePhase = 1;
            roomSubpageReadyAt = testRoomNavigationReuse && !roomNavigationCancelledLoading
                ? 0 : EditorApplication.timeSinceStartup + 1.2;
        }

        private static GameObject ActiveRoomSubpage()
        {
            var field = RoomSubpageRoots[roomSubpageIndex];
            if (field != null) return Get<GameObject>(field);
            if (RoomSubpageEntrances[roomSubpageIndex] == "Room Icon btn09")
            {
                return Get<GameObject>("loverInventoryRoot");
            }
            return Get<Canvas>("canvas").rootCanvas.GetComponentsInChildren<Transform>()
                .SingleOrDefault(control => control.name == "Myroom Save Dialog")?.gameObject;
        }

        private static bool ReturnFromRoomSubpage(GameObject page)
        {
            var entry = RoomSubpageEntrances[roomSubpageIndex];
            var label = entry == "Room Bar main_btn00" ? "Cancel" :
                entry == "Room Icon btn05" ? "Local Web Return" :
                entry == "Room Icon btn06" ? "Town Map Back" :
                entry == "Room Icon btn10" || entry == "Room Icon btn11" ? "Back Button" :
                entry == "Room Icon btn04" || entry == "Room Icon btn07" || entry == "Room Bar main_btn02" ? "Back Button" :
                entry == "Room Icon btn09" ? "Back Button" :
                entry == "Room Icon btn08" ? "Myroom Save No Button" : "返回";
            var crossesMinute = testRoomGridReturn && roomSubpageIndex == GridRoots.Length - 1;
            if (crossesMinute) roomGridClock = RoomSubpagesClock.AddMinutes(1);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var owner = Get<LovePlusPersistentSession>("persistentSession");
            var revision = owner.Revision;
            var day = Get<LovePlusStoryModeSession>("storyModeSession").LoverCurrentDay;
            // Visiting ringtone settings can legitimately persist newly unlocked
            // tones. Only unchanged browsing is eligible for cached Home resume.
            var resume = entry.StartsWith("Room Bar ") && (bool)Call("CanResumeLoverHomeMenu", RoomSubpagesClock);
            var clicked = TryClick(RoomSubpageButton(page, label));
            if (clicked && testRoomGridReturn)
            {
                var currentDay = Get<LovePlusStoryModeSession>("storyModeSession").LoverCurrentDay;
                Debug.Log($"LOVEPLUS_ROOM_GRID_BACK: {entry}, ms={watch.Elapsed.TotalMilliseconds:F2}, " +
                    $"saves={owner.Revision - revision}, crossedMinute={crossesMinute}");
                AssertInstantRoomReturn();
                if (crossesMinute)
                {
                    Require(owner.Revision > revision && currentDay.ObservedAt == roomGridClock,
                        "Returning after the clock advanced did not commit the new clock.");
                }
                else
                {
                    Require(owner.Revision == revision && ReferenceEquals(day, currentDay),
                        "Read-only grid Back repeated clock settlement or saved: " + entry);
                }
                var sd = Get<LovePlusHomeSdPresenter>("loverHomeSd");
                Require(sd.ModelImportCount == 1, "Grid Back imported the SD model again.");
            }
            if (clicked && entry.StartsWith("Room Bar "))
            {
                Debug.Log("LOVEPLUS_ROOM_BACK_INPUT: " + entry + " ms=" + watch.Elapsed.TotalMilliseconds.ToString("F2"));
                AssertInstantRoomReturn();
                Require(!resume || (owner.Revision == revision && ReferenceEquals(day, Get<LovePlusStoryModeSession>("storyModeSession").LoverCurrentDay)),
                    "Child-menu Back unnecessarily re-entered the clock/save lifecycle.");
            }
            return clicked;
        }

        private static void AssertInstantRoomReturn()
        {
            var home = Get<GameObject>("loverHomeRoot");
            var menus = home.GetComponentsInChildren<LovePlusIconMenuItem>().Where(item => item.name == "Shared Icon Menu").ToArray();
            var unavailable = menus.Where(item => !item.IsInteractable()).Select(item => item.Label.text).ToArray();
            Require(home.activeInHierarchy && unavailable.Length == 0 && Get<LovePlusPersistentSession>("persistentSession").CanSave,
                "Returning Home shows disabled/faded menus: " + string.Join(",", unavailable));
            Require(menus.All(item => item.transform.Find("Icon Menu Visual").GetComponent<CanvasGroup>().alpha == 1),
                "Returning Home exposes a disabled-alpha frame.");
        }

        private static void ReviewRoomDataSubpages(GameObject page)
        {
            RoomSubpageButton(page, "ToDo List Button").onClick.Invoke();
            CaptureVersion12("room-todo-overview-" + roomSubpageIndex);
            RoomSubpageButton(page, "Back Button").onClick.Invoke();
            RoomSubpageButton(page, "Status Button").onClick.Invoke();
            var scroll = page.GetComponentsInChildren<ScrollRect>().Single();
            LovePlusScenarioCapture.Capture(host, output, "room-status-" + roomSubpageIndex, 720, 1592,
                verify: () => Require(scroll.viewport.rect.height > 350,
                    "Status list still uses its short fixed 3DS viewport on a long phone."));
            RoomSubpageButton(page, "Back Button").onClick.Invoke();
            RoomSubpageButton(page, "Inventory Button").onClick.Invoke();
            var inventory = Get<GameObject>("loverInventoryRoot");
            CaptureVersion12("room-inventory-" + roomSubpageIndex);
            RoomSubpageButton(inventory, "Back Button").onClick.Invoke();
        }

        private static Button RoomSubpageButton(GameObject page, string name)
        {
            Require(page != null && page.activeInHierarchy, "Missing active room page for " + name);
            var part = page.GetComponentsInChildren<Transform>().FirstOrDefault(candidate => candidate.name == name &&
                (candidate.GetComponent<Button>() != null || candidate.GetComponentInChildren<Button>() != null));
            Require(part != null, "Room page control missing: " + name + " in " + page.name);
            var button = part.GetComponent<Button>() ?? part.GetComponentInChildren<Button>();
            Require(button.IsInteractable(), "Room page control disabled: " + name);
            return button;
        }

        private static void AssertRoomSubpageRoot(GameObject page)
        {
            Require(page != null && page.activeInHierarchy, "Room child page disappeared.");
            var graphic = page.GetComponent<Graphic>();
            if (page.name == "Myroom Save Dialog")
            {
                Require(graphic != null && graphic.color == new Color(0, 0, 0, .25f),
                    "Save dialog must use the original room's dim overlay.");
                return;
            }
            Require(graphic == null || graphic.color.a < .01f,
                "Room child page paints an opaque full-screen background: " + page.name);
        }

        private static void AssertRoomSubpageContinuity()
        {
            roomSubpageSamples++;
            NormalizeRoomSubpageViewport();
            Require(Get<Canvas>("canvas").GetComponentsInChildren<Image>().Count(image =>
                image.name == "Room Background (rotated source)") == 1,
                "A first-level page owns an independent room background.");
            if (testRoomSurfaces)
                Require(!Get<Canvas>("canvas").GetComponentsInChildren<Text>().Any(text => text.text.Contains("读取中")),
                    "Schedule exposes a loading hint.");
            Require(roomSubpagesImage != null && roomSubpagesImage.gameObject.activeInHierarchy &&
                roomSubpagesImage.enabled && roomSubpagesImage.sprite == roomSubpagesSprite &&
                roomSubpagesImage.color.a > .99f,
                "Room backdrop vanished or changed during entry/return at " + roomSubpageIndex + "/" + roomSubpagePhase);
            var corners = RoomSubpageViewportCorners(roomSubpagesImage.rectTransform);
            Require(corners.Zip(roomSubpagesImageCorners, (current, original) => Vector2.Distance(current, original))
                .All(distance => distance < .003f),
                "Room backdrop moved/rescaled during entry/return at " + roomSubpageIndex + "/" + roomSubpagePhase);
            var audio = Get<UnityScenarioAudioSink>("audioPresentation");
            Require(audio.ActiveBackgroundMusicSelector == roomSubpagesMusicSelector &&
                ReferenceEquals(CurrentRoomMusicHandle(audio), roomSubpagesMusicHandle),
                "Room BGM stopped or restarted during entry/return at " + roomSubpageIndex + "/" + roomSubpagePhase);
            SampleRoomSubpageAudio();
        }

        private static bool RoomSubpageHasHeading(GameObject page)
        {
            var canvas = Get<Canvas>("canvas");
            if (canvas.GetComponentsInChildren<Image>().Any(image => image.enabled && image.sprite != null &&
                (image.name == "Room Page Title" || image.name == "Header Title"))) return true;
            if (canvas.GetComponentsInChildren<Text>().Any(text => text.enabled &&
                !string.IsNullOrWhiteSpace(text.text) &&
                ((text.name == "Scene Caption" && text.text.Replace(" ", "").Replace("　", "") != "自宅") ||
                text.name == "Header Title"))) return true;
            return RoomSubpageRoots[roomSubpageIndex] == "loverNativeMailRoot" &&
                page.GetComponentsInChildren<Text>().Any(text => text.enabled && text.text == "邮 件");
        }

        private static void NormalizeRoomSubpageViewport()
        {
            Get<Canvas>("canvas").GetComponent<CanvasScaler>().SendMessage("Update", SendMessageOptions.DontRequireReceiver);
            Call("UpdateTitleFullscreenLayout");
            Canvas.ForceUpdateCanvases();
        }

        private static Vector2[] RoomSubpageViewportCorners(RectTransform rect)
        {
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            var camera = Get<Canvas>("canvas").worldCamera;
            return corners.Select(corner => (Vector2)camera.WorldToViewportPoint(corner)).ToArray();
        }

        private static void SampleRoomSubpageAudio()
        {
            var sources = (IList)roomSubpagesMusicHandle.GetType().GetField("Sources").GetValue(roomSubpagesMusicHandle);
            var dspTime = AudioSettings.dspTime;
            foreach (var source in sources.Cast<AudioSource>().Where(source =>
                source != null && source.isPlaying && source.clip != null))
            {
                var position = source.timeSamples;
                if (!roomSubpagesAudioSamples.TryGetValue(source, out var previous) || previous.Clip != source.clip)
                {
                    roomSubpagesAudioSamples[source] = new RoomSubpageAudioSample
                    { Clip = source.clip, Position = position, DspTime = dspTime };
                    continue;
                }
                if (dspTime - previous.DspTime < .2) continue;
                // Natural loop wrap changes the sample index backwards. The
                // retained PlaybackGroup identity above detects song restarts.
                if (position != previous.Position)
                {
                    roomSubpagesAudioAdvances++;
                    roomSubpagesLastAudioProgress = EditorApplication.timeSinceStartup;
                }
                previous.Position = position;
                previous.DspTime = dspTime;
            }
            Require(EditorApplication.timeSinceStartup - roomSubpagesLastAudioProgress < 8,
                "Room BGM has no advancing AudioSource for eight seconds (audio output is required).");
        }

        private static object CurrentRoomMusicHandle(UnityScenarioAudioSink audio)
        {
            var groups = (IDictionary)typeof(UnityScenarioAudioSink).GetField("groups", Private).GetValue(audio);
            var music = (IList)groups[ScenarioAudioBus.BackgroundMusic];
            return music.Cast<object>().LastOrDefault(group =>
                !(bool)group.GetType().GetField("Stopped").GetValue(group));
        }
    }
}
