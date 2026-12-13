using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static bool testStoryPhotography;
        private static readonly DateTime storyPhotographyClock = new DateTime(2026, 10, 30, 10, 0, 0);
        private static ScenarioRuntime storyPhotographyRuntime;
        private static ScenarioAsyncTicket storyPhotographyTicket;
        private static int storyPhotographySteps;
        private static Quaternion storyPhotographyBase;
        private static int storyPhotographyInitialFilm;
        private static long storyPhotographyStartRevision;
        private static double storyPhotographyOpenDeadline;
        private static bool storyPhotographyLoadingCancelled;
        private static bool storyPhotographySawFullPreview;
        private static bool testCameraTestMenu;
        private static bool testDebugFromTitle;
        private static bool testInteractionDebugMenu;
        private static int interactionDebugGirl;
        private static byte[] interactionDebugSaveBefore;
        private static Vector2 interactionKissPoint;
        private static int interactionContactMotions;
        private static int interactionCharges;
        private static int interactionSpentHearts;
        private static bool interactionDebugFailTouch;
        private static bool interactionDebugFailRomantic;
        private static bool interactionDebugFillTouch;
        private static bool interactionDebugFillKisses;
        private static LovePlusRenewalTouchOwner interactionTouch;
        private static bool interactionSawKissMask;
        private static bool interactionRepeatedTouchHeld;
        private static LovePlusRenewalTutorialRomanticSession interactionRomantic;
        private static LovePlusRenewalUiInputDriver interactionDrag;
        private static bool interactionKissOpened;
        private static LovePlusPersistentSession cameraTestLive;
        private static long cameraTestLiveRevision;
        private static float cameraTestInitialFov;
        private static float? storyPhotographyThumbnailArrivedAt;

        public static void RunStoryPhotographyFromCommandLine()
        {
            Run(false);
            testStoryPhotography = true;
            storyPhotographyLoadingCancelled = false;
            storyPhotographySawFullPreview = false;
            testCameraTestMenu = false;
            testDebugFromTitle = false;
            testInteractionDebugMenu = false;
            storyPhotographyThumbnailArrivedAt = null;
        }

        public static void RunStoryCameraTestMenuFromCommandLine()
        {
            RunStoryPhotographyFromCommandLine();
            testCameraTestMenu = true;
        }

        public static void RunTitleCameraTestMenuFromCommandLine()
        {
            RunStoryCameraTestMenuFromCommandLine();
            testDebugFromTitle = true;
        }

        public static void RunTitleInteractionTestMenuFromCommandLine()
        {
            RunMyroomInteractionTestMenuFromCommandLine();
            testDebugFromTitle = true;
        }

        public static void RunMyroomInteractionTestMenuFromCommandLine()
        {
            VerifyStrokePreviewAgainstLiveGauge();
            RunStoryPhotographyFromCommandLine();
            testCameraTestMenu = testInteractionDebugMenu = true;
            interactionDebugGirl = int.Parse(Environment.GetEnvironmentVariable("LOVEPLUS_MYROOM_INTERACTION_GIRL") ?? "0");
            Require(interactionDebugGirl is >= 0 and < 3, "Invalid interaction debug girl.");
            interactionDebugFailTouch = Environment.GetEnvironmentVariable("LOVEPLUS_MYROOM_INTERACTION_FAIL_TOUCH") == "1";
            interactionDebugFailRomantic = Environment.GetEnvironmentVariable("LOVEPLUS_MYROOM_INTERACTION_FAIL_TOUCH") == "2";
            var interactionMode = Environment.GetEnvironmentVariable("LOVEPLUS_MYROOM_INTERACTION_FAIL_TOUCH");
            interactionDebugFillKisses = interactionMode == "4";
            interactionDebugFillTouch = interactionMode == "3" || interactionDebugFillKisses;
            interactionContactMotions = interactionCharges = interactionSpentHearts = 0;
            interactionTouch = null;
            interactionSawKissMask = false;
            interactionRepeatedTouchHeld = false;
            interactionRomantic = null;
            interactionDrag = null;
            interactionKissOpened = false;
        }

        private static void BeginStoryPhotographyProof(LovePlusPersistentSession live)
        {
            typeof(LovePlusDemoBootstrap).GetField("loverEditorClock", Private)
                .SetValue(host, (Func<DateTime>)(() => storyPhotographyClock));
            Call("RecreateStoryModeSession");
            var scheduler = Get<LovePlusStoryModeSession>("storyModeSession");
            if (testCameraTestMenu)
            {
                if (testInteractionDebugMenu)
                    interactionDebugSaveBefore = File.ReadAllBytes(Path.Combine(output, "saves", live.SlotName + ".json"));
                else
                {
                    Require(live.GrantCameraTestAccessories(storyPhotographyClock) > 0 &&
                        live.GrantCameraTestAccessories(storyPhotographyClock) == 0, "Accessory grant was not complete and idempotent.");
                    var equipmentState = ScenarioGameState.FromSnapshot(live.ScenarioState.CaptureSnapshot());
                    var equipment = new LovePlusCameraWork(equipmentState).BuildLoadout(new LovePlusLoverSharedStock(
                        equipmentState, live.Progression.LoverMode.Inventory));
                    Require(equipment.Choices.Sum(items => items.Length) == 62, "Grant did not unlock every selectable camera item.");
                    var baseline = LovePlusSaveCodec.Capture(live.Progression, live.ScenarioState, live.Revision, storyMode: live.StoryMode);
                    live.SaveCameraEquipment(new[] { -1, 24, -1, -1, -1 }, baseline);
                }
                cameraTestLive = live;
                cameraTestLiveRevision = live.Revision;
                storyPhotographyOpenDeadline = UnityEditor.EditorApplication.timeSinceStartup + (testInteractionDebugMenu ? 150 : 45);
                Call("SetPrimaryPanelsInactive", false);
                if (testDebugFromTitle) Call("ShowTitleOptions");
                else Call("ShowLoverSettingsMenu", false);
                return;
            }
            var stock = new LovePlusLoverSharedStock(live.ScenarioState, live.Progression.LoverMode.Inventory);
            stock.Acquire(0, 0, storyPhotographyClock);
            stock.Acquire(0, 14, storyPhotographyClock);
            var planning = new LovePlusLoverSchedulePlanningSession(live.Progression, live.ScenarioState,
                scheduler.LoverCurrentDay, (state, plan) =>
                {
                    var rows = new IReadOnlyList<LovePlusLoverScheduleCandidate>[4];
                    for (var slot = 0; slot < 4; slot++)
                        rows[slot] = new[] { new LovePlusLoverScheduleCandidate(slot == 0 ? (byte)12 : (byte)0) };
                    return rows;
                });
            Require(planning.TryCommit(null, null, out _), "Classroom schedule fixture could not commit its plan.");
            // The captured dialogue's retail object is the test's explicit
            // event selector. The actual live checkpoint/driver load it.
            Require(scheduler.TryBeginDueLoverAction(storyPhotographyClock,
                (state, day, slot, time) => new LovePlusLoverScheduleEvent(3, 1, 0x1400610000000000ul, time),
                out var selected, out _), "Classroom action did not start.");
            Call("StartScheduledStoryEvent", selected);
            storyPhotographyStartRevision = live.Revision;
            File.Copy(Path.Combine(output, "saves", live.SlotName + ".json"),
                Path.Combine(output, "story-camera-device-slot.json"));
            storyPhotographyOpenDeadline = UnityEditor.EditorApplication.timeSinceStartup + 25;
        }

        private static void TickStoryPhotographyProof(LovePlusPersistentSession live)
        {
            var runtime = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
            Require(runtime?.Status != ScenarioRuntimeStatus.Faulted, "Classroom runtime failed: " + runtime?.Error);
            var open = Get<Button>("storyPhotographyButton");
            var view = Get<GameObject>("loverPhotographyRoot");
            var owner = Get<LovePlusLoverScheduledSkinshipSession>("scheduledInteraction")?.Photography;
            var camera = Get<Camera>("worldCamera");
            if (testCameraTestMenu) { TickCameraTestMenu(cameraTestLive, view, owner, camera); return; }
            var album = new LovePlusPhotoAlbum(Path.Combine(output, "saves", "photographs"));
            if (stage == 1)
            {
                if (open == null || !open.gameObject.activeInHierarchy)
                {
                    var actor = Get<LovePlusExternalModelCommandSession>("scenarioFashionSession");
                    var screen = Get<UnityScenarioScreenSink>("screenPresentation");
                    Require(UnityEditor.EditorApplication.timeSinceStartup < storyPhotographyOpenDeadline,
                        $"Camera button unavailable: owner={owner != null}/{owner?.CanOpenStoryView}, mode={Get<object>("activePlayMode")}, " +
                        $"ticket={runtime?.PendingTicket}, route={runtime?.CurrentScenarioObject?.route?.Key:x16}, " +
                        $"dialogue={Get<GameObject>("dialogueRoot").activeInHierarchy}/{Get<Button>("dialogueAdvanceButton").interactable}, " +
                        $"actor={actor.HasVisiblePublishedAppearance}/{actor.IsAppearanceLoading}, fade={screen.IsFading}/{screen.OverlayAlpha}, " +
                        $"menu={screen.SubMenuDepth}, startup={Get<LovePlusStartupSequenceController>("startupSequence").IsLoading}, " +
                        $"renewalPause={Get<bool>("loverRenewalPaused")}, checkpoint={live.HasScheduledEventCheckpoint}.");
                    return;
                }
                Require(runtime.CurrentScenarioObject.route.Key == 0x1400610000000000ul && runtime.ObjectIndex == 0,
                    "The production camera button appeared outside the captured classroom object.");
                storyPhotographyRuntime = runtime;
                storyPhotographyTicket = runtime.PendingTicket;
                storyPhotographySteps = runtime.ExecutedSteps;
                storyPhotographyBase = camera.transform.rotation;
                var entry = (Image)open.targetGraphic;
                Require(entry.sprite.rect.size == new Vector2(192, 160) &&
                    open.spriteState.pressedSprite.rect.size == entry.sprite.rect.size &&
                    entry.rectTransform.anchorMax.x == 1 && entry.rectTransform.anchoredPosition.x == -2,
                    "Story camera entry did not use the larger right-aligned art in both states.");
                Capture("story-camera-dialogue");
                if (!TryClick(open)) return;
                if (!storyPhotographyLoadingCancelled)
                {
                    view = Get<GameObject>("loverPhotographyRoot");
                    var buttons = view.GetComponentsInChildren<Button>();
                    Require(!owner.IsReady && !buttons.Single(button => button.name == "Photography Shutter").interactable,
                        "The camera published its shutter while still preparing the live renderer.");
                    Require(TryClick(buttons.Single(button => button.name == "Photography Finish")) &&
                        !owner.IsStoryView && ReferenceEquals(runtime.PendingTicket, storyPhotographyTicket) &&
                        Get<GameObject>("dialogueRoot").activeSelf && album.Read().Count == 0,
                        "Putting away the camera while loading did not restore the exact dialogue.");
                    storyPhotographyLoadingCancelled = true;
                }
                else stage = 2;
                return;
            }
            if (stage == 2 || stage == 4)
            {
                if (view == null || !view.activeInHierarchy || owner?.IsReady != true ||
                    view.GetComponent<CanvasGroup>()?.blocksRaycasts != true) return;
                Require(ReferenceEquals(runtime.PendingTicket, storyPhotographyTicket) &&
                    runtime.ExecutedSteps == storyPhotographySteps && !Get<GameObject>("dialogueRoot").activeSelf,
                    "Story photography replaced or advanced the original dialogue.");
                Require(owner.IsStoryView && owner.Remaining == owner.Capacity, "Opening the camera spent film.");
                if (stage == 2)
                {
                    var shutter = view.GetComponentsInChildren<Button>().Single(button => button.name == "Photography Shutter");
                    var finish = view.GetComponentsInChildren<Button>().Single(button => button.name == "Photography Finish");
                    Require(((Image)shutter.targetGraphic).sprite.name == "Btn_R_a" &&
                        shutter.spriteState.pressedSprite.name == "Btn_R_b" &&
                        shutter.spriteState.disabledSprite.name == "Btn_R_c" &&
                        ((Image)finish.targetGraphic).sprite.name == "Btn_simau_a" &&
                        finish.spriteState.pressedSprite.name == "Btn_simau_b",
                        "Story camera did not bind the original-named HD button states.");
                    var film = Get<Text>("storyPhotographyFilm");
                    var capacity = Get<Text>("storyPhotographyFilmCapacity");
                    var slash = view.transform.Find("Camera Film Slash").GetComponent<Text>();
                    var filter = Get<Text>("storyPhotographyFilter");
                    var marker = (RectTransform)view.transform.Find("Camera zoom marker");
                    var track = (RectTransform)view.transform.Find("Camera zoom track");
                    Require(marker.anchoredPosition.y == -120 && track.anchoredPosition.y == -81,
                        "Story camera did not lower the initial marker independently of the track.");
                    Require(view.transform.Find("Camera Card Capacity") == null &&
                        film.text == owner.Remaining.ToString() && film.color == (Color)new Color32(255, 87, 81, 255) &&
                        slash.text == "/" && capacity.text == owner.Capacity.ToString() && capacity.color == Color.white &&
                        film.rectTransform.anchoredPosition.y > slash.rectTransform.anchoredPosition.y &&
                        slash.rectTransform.anchoredPosition.y > capacity.rectTransform.anchoredPosition.y && filter.text == "无相机滤镜",
                        "Story camera film and filter labels are not live localized text.");
                    var nextFilter = view.GetComponentsInChildren<Button>().Single(button => button.name == "Camera Filter Next");
                    foreach (var expected in new[] { "柔焦 · 强", "复古 · 浅棕", "无相机滤镜" })
                        Require(TryClick(nextFilter) && filter.text == expected,
                            "Story camera did not cycle the actual owned filters with Chinese names.");
                    storyPhotographyInitialFilm = owner.Remaining;
                    var neutralRotation = camera.transform.rotation;
                    var backdrop = camera.transform.Find("Recovered LovePlus Background");
                    var neutralBackdropRotation = backdrop.rotation;
                    var neutralBackdropPosition = backdrop.position;
                    var ring = view.transform.Find("Focus ring").GetComponent<Image>();
                    var frame = view.transform.Find("Focus frame").GetComponent<Image>();
                    var pulse = view.transform.Find("Focus locking ring").GetComponent<Image>();
                    var deskGravity = new Vector3(-.06f, .15f, -9.81f);
                    void Sample(Vector3 gravity, int frames = 1, Vector3 rate = default)
                    {
                        for (var i = 0; i < frames; i++) Call("ApplyStoryPhotographyDirection", gravity, rate, 1f / 60f);
                    }

                    Sample(deskGravity);
                    Require(Quaternion.Angle(camera.transform.rotation, neutralRotation) < .1f &&
                        ring.sprite.name == "Camera_Pnt02" && frame.sprite.name == "Camera_Tgt01" && !pulse.enabled,
                        "The viewfinder did not open centered and green.");
                    Require(view.GetComponentsInChildren<LovePlusPhotographyViewDrag>().Single().name == "Camera zoom track touch",
                        "Touch drag can still steer the story camera outside the zoom rail.");
                    var rail = view.GetComponentsInChildren<LovePlusPhotographyViewDrag>().Single();
                    rail.Drag(new Vector2(0, .10f));
                    Call("RefreshStoryPhotographyHud");
                    Require(marker.anchoredPosition.y > -115f, "The rail thumb did not follow the distance with no optical lens.");
                    rail.Drag(new Vector2(0, -.10f));
                    Call("RefreshStoryPhotographyHud");


                    var tilted = Quaternion.AngleAxis(15f, Vector3.right) * deskGravity;
                    for (var degrees = 3; degrees <= 15; degrees += 3)
                        Sample(Quaternion.AngleAxis(degrees, Vector3.right) * deskGravity);
                    var redOffset = frame.rectTransform.anchoredPosition.magnitude;
                    Require(redOffset > 1f && ring.rectTransform.anchoredPosition == Vector2.zero &&
                        ring.sprite.name == "Camera_Pnt03" && frame.sprite.name == "Camera_Tgt02",
                        "A device tilt did not turn both markers red and displace only the square.");
                    Capture("story-camera-motion-red");
                    void SampleWithNoise(int index) =>
                        Sample(Quaternion.AngleAxis(index % 2 == 0 ? -.1f : .1f, Vector3.right) * tilted,
                            rate: new Vector3(.13f, 0, 0));
                    for (var i = 0; i < 4; i++) SampleWithNoise(i);
                    Require(frame.rectTransform.anchoredPosition.magnitude < redOffset &&
                        frame.rectTransform.anchoredPosition != Vector2.zero && frame.sprite.name == "Camera_Tgt02",
                        "The square did not start returning promptly with small sensor noise.");
                    for (var i = 4; i < 12 && !pulse.enabled; i++) SampleWithNoise(i);
                    Require(ring.sprite.name == "Camera_Pnt01" && frame.sprite.name == "Camera_Tgt00" && pulse.enabled &&
                        frame.rectTransform.anchoredPosition == Vector2.zero && ring.rectTransform.anchoredPosition == Vector2.zero &&
                        ring.rectTransform.localScale == Vector3.one && pulse.rectTransform.localScale.x >= 1.7f,
                        "Centering did not start a white lock and a larger green ring within 200 ms.");
                    var pulseStart = pulse.rectTransform.localScale.x;
                    Capture("story-camera-motion-lock");
                    Sample(tilted, 6);
                    Require(pulse.enabled && pulse.rectTransform.localScale.x < pulseStart &&
                        pulse.rectTransform.localScale.x > 1f && ring.sprite.name == "Camera_Pnt01",
                        "The outer green ring did not shrink while the fixed inner ring stayed white.");
                    Sample(tilted, 40);
                    var smallTilt = Quaternion.Angle(camera.transform.rotation, neutralRotation);
                    Require(smallTilt > .8f && smallTilt < 1.6f &&
                        frame.rectTransform.anchoredPosition == Vector2.zero &&
                        ring.sprite.name == "Camera_Pnt02" && frame.sprite.name == "Camera_Tgt01" && !pulse.enabled &&
                        ring.rectTransform.anchoredPosition == Vector2.zero && ring.rectTransform.localScale == Vector3.one,
                        "A phone held at a new angle did not settle green with reduced camera pitch.");
                    Require(Quaternion.Angle(backdrop.rotation, neutralBackdropRotation) < .12f &&
                        Vector3.Distance(backdrop.position, neutralBackdropPosition) < .02f &&
                        Quaternion.Angle(backdrop.localRotation, Quaternion.Inverse(camera.transform.rotation) *
                            neutralBackdropRotation) < .12f,
                        "The static backdrop followed the view instead of keeping its scene orientation.");
                    Capture("story-camera-motion-settled");
                    foreach (var axis in new[] { Vector3.right, Vector3.up })
                    {
                        Sample(Quaternion.AngleAxis(75f, axis) * deskGravity, 40);
                        var largeTilt = Quaternion.Angle(camera.transform.rotation, neutralRotation);
                        Require(largeTilt > 1f && largeTilt <= (axis == Vector3.right ? 2.25f : 3.25f) &&
                            Quaternion.Angle(backdrop.rotation, neutralBackdropRotation) < .12f,
                            "A large tilt escaped the axis limit or disconnected the backdrop.");
                    }
                    Sample(new Vector3(-.04f, .15f, -9.81f), 40);
                    Require(Quaternion.Angle(camera.transform.rotation, neutralRotation) < .1f &&
                        backdrop.localPosition.x == 0 && backdrop.localPosition.y == 0,
                        "Returning to the opening tilt did not restore the scene and camera.");
                    Sample(deskGravity, rate: new Vector3(0, .5f, 0));
                    Require(frame.sprite.name == "Camera_Tgt02" && frame.rectTransform.anchoredPosition != Vector2.zero,
                        "The gyro did not drive the reticle when gravity alone could not see the rotation.");
                    Sample(deskGravity, 35);
                    Capture("story-camera-preview");
                    Sample(tilted, 20);
                    if (TryClick(view.GetComponentsInChildren<Button>().Single(button => button.name == "Photography Finish")))
                        stage = 3;
                }
                else
                {
                    var newBaseline = camera.transform.rotation;
                    var upright = new Vector3(0f, -9.81f, 0f);
                    Call("ApplyStoryPhotographyDirection", upright, Vector3.zero, 1f / 60f);
                    Require(Quaternion.Angle(camera.transform.rotation, newBaseline) < .1f,
                        "Reopening the viewfinder retained the previous gravity baseline.");
                    for (var i = 0; i < 24; i++)
                        Call("ApplyStoryPhotographyDirection", upright, new Vector3(0, .8f, 0), 1f / 60f);
                    var yaw = Quaternion.Angle(camera.transform.rotation, newBaseline);
                    Require(yaw > .6f && yaw <= 3.25f,
                        "An upright left/right turn was invisible to the actual camera.");
                    for (var i = 0; i < 90; i++)
                        Call("ApplyStoryPhotographyDirection", upright, Vector3.zero, 1f / 60f);
                    Require(Quaternion.Angle(camera.transform.rotation, newBaseline) < .1f,
                        "The upright turn left persistent heading drift.");
                    var shutter = view.GetComponentsInChildren<Button>().Single(button => button.name == "Photography Shutter");
                    if (!TryClick(shutter)) return;
                    Require(album.Read().Count == 0 && !view.GetComponent<CanvasGroup>().interactable,
                        "Story shutter did not wait for the frame and file commit.");
                    shutter.onClick.Invoke();
                    storyPhotographyOpenDeadline = UnityEditor.EditorApplication.timeSinceStartup + 20;
                    stage = 5;
                }
                return;
            }
            if (stage == 3)
            {
                if (view != null && view.activeInHierarchy) return;
                Require(album.Read().Count == 0, "Putting away the camera created an image.");
                Require(ReferenceEquals(runtime.PendingTicket, storyPhotographyTicket) &&
                    Get<GameObject>("dialogueRoot").activeSelf, "Putting away the camera did not restore the same line.");
                Require(Quaternion.Angle(camera.transform.rotation, storyPhotographyBase) < .1f,
                    "Putting away the camera retained the changed viewing angle.");
                var backdrop = camera.transform.Find("Recovered LovePlus Background");
                Require(backdrop.localPosition.x == 0 && backdrop.localPosition.y == 0,
                    "Putting away the camera retained a tilted backdrop.");
                if (open != null && open.gameObject.activeInHierarchy && TryClick(open)) stage = 4;
                return;
            }
            if (stage == 5)
            {
                Require(UnityEditor.EditorApplication.timeSinceStartup < storyPhotographyOpenDeadline,
                    "The accepted photograph did not finish storage and return to the dialogue.");
                var photo = Get<RawImage>("storyPhotographyThumbnail");
                if (photo != null && photo.enabled)
                {
                    var size = photo.rectTransform.rect.size;
                    Require(!photo.raycastTarget && Mathf.Abs(size.x / size.y -
                        (float)photo.texture.width / photo.texture.height) < .01f,
                        "The preview blocked touch or changed the photo's aspect ratio.");
                    if (size.x > 100f) storyPhotographySawFullPreview = true;
                    if (size.x <= 54.01f && size.y <= 68.01f)
                    {
                        Require(photo.rectTransform.anchoredPosition.x < 20f &&
                            photo.rectTransform.anchoredPosition.y < 25f,
                            "The photo did not land in the lower-left corner.");
                        storyPhotographyThumbnailArrivedAt ??= Time.realtimeSinceStartup;
                    }
                }
                if (album.Read().Count != 1 || Get<Coroutine>("storyPhotographyCapture") != null) return;
                Require(view != null && view.activeInHierarchy && view.GetComponent<CanvasGroup>().interactable &&
                    ReferenceEquals(runtime.PendingTicket, storyPhotographyTicket) && owner.Remaining == storyPhotographyInitialFilm - 1 &&
                    Get<Text>("storyPhotographyFilm").text == (storyPhotographyInitialFilm - 1).ToString() &&
                    Get<Text>("storyPhotographyFilmCapacity").text == owner.Capacity.ToString(),
                    "The first photo did not re-enable the same viewfinder.");
                Require(storyPhotographySawFullPreview && storyPhotographyThumbnailArrivedAt.HasValue && photo != null && photo.enabled,
                    "The captured image did not shrink and stay visible after saving.");
                Capture("story-camera-saved-continue");
                stage = 55;
                return;
            }
            if (stage == 55)
            {
                Require(UnityEditor.EditorApplication.timeSinceStartup < storyPhotographyOpenDeadline &&
                    view != null && view.activeInHierarchy, "The viewfinder closed or the thumbnail did not retire.");
                if (Get<RawImage>("storyPhotographyThumbnail") != null) return;
                Require(Time.realtimeSinceStartup - storyPhotographyThumbnailArrivedAt.Value >= 2.45f &&
                    Get<Texture2D>("storyPhotographyThumbnailTexture") == null,
                    "The corner photo was removed too early or retained its texture.");
                if (TryClick(view.GetComponentsInChildren<Button>().Single(button => button.name == "Photography Shutter"))) stage = 56;
                return;
            }
            if (stage == 56)
            {
                Require(UnityEditor.EditorApplication.timeSinceStartup < storyPhotographyOpenDeadline &&
                    view != null && view.activeInHierarchy, "The second photo left the viewfinder or failed to save.");
                if (album.Read().Count != 2 || Get<Coroutine>("storyPhotographyCapture") != null) return;
                Require(owner.Remaining == storyPhotographyInitialFilm - 2 &&
                    album.Read().All(entry => entry.Record.source == "original-story-camera"),
                    "A second shutter did not save one more photo and spend one film.");
                if (TryClick(view.GetComponentsInChildren<Button>().Single(button => button.name == "Photography Finish"))) stage = 6;
                return;
            }
            if (stage == 6)
            {
                if (view != null && view.activeInHierarchy) return;
                Require(ReferenceEquals(runtime, storyPhotographyRuntime) && ReferenceEquals(runtime.PendingTicket, storyPhotographyTicket) &&
                    runtime.ExecutedSteps == storyPhotographySteps && owner.Remaining == storyPhotographyInitialFilm - 2,
                    "Manually putting the camera away changed the dialogue or film state.");
                if (TryClick(Get<Button>("dialogueAdvanceButton")) && !ReferenceEquals(runtime.PendingTicket, storyPhotographyTicket))
                    stage = 7;
                return;
            }
            if (stage == 7 && storyPhotographyRuntime.Status == ScenarioRuntimeStatus.Completed &&
                storyPhotographyRuntime.ExecutedSteps > storyPhotographySteps && live.Revision > storyPhotographyStartRevision)
            {
                Require(album.Read().Count == 2 && album.Read().All(entry => entry.IsAvailable) && Get<GameObject>("loverPhotographyRoot") == null,
                    "Ending the original script lost the photo or retained camera UI.");
                stage = 8;
                storyPhotographyOpenDeadline = UnityEditor.EditorApplication.timeSinceStartup + 35;
            }
            if (stage == 8)
            {
                Require(UnityEditor.EditorApplication.timeSinceStartup < storyPhotographyOpenDeadline,
                    "Lover Home did not return after the scheduled classroom event.");
                var home = Get<GameObject>("loverHomeRoot");
                if (home != null && home.activeInHierarchy)
                {
                    if (LovePlusMyroomUiInput.TryClick(Get<Canvas>("canvas"), "Room Icon btn10")) stage = 9;
                }
                else if (runtime?.PendingTicket?.Kind == ScenarioTicketKind.Dialogue)
                {
                    var notice = Get<ScenarioAsyncTicket>("loverAllowanceNoticeTicket");
                    var advance = ReferenceEquals(runtime.PendingTicket, notice)
                        ? Get<Canvas>("canvas").GetComponentsInChildren<Button>().SingleOrDefault(button => button.name == "Myroom Save Yes Button")
                        : Get<Button>("dialogueAdvanceButton");
                    if (advance == null) return;
                    if (advance.isActiveAndEnabled && advance.IsInteractable()) TryClick(advance);
                }
                return;
            }
            if (stage == 9)
            {
                var albumView = Get<LovePlusPhotoAlbumView>("albumView");
                if (albumView == null || !albumView.gameObject.activeInHierarchy) return;
                var photo = albumView.GetComponentsInChildren<RawImage>()
                    .FirstOrDefault(image => image.name == "Photo Image" && image.texture != null);
                if (photo == null) return;
                var record = album.Read().First().Record;
                Require(record.girl == 0 && photo.texture.width == record.width && photo.texture.height == record.height,
                    "Lover Home album did not decode the saved classroom picture.");
                Capture("story-camera-album");
                Debug.Log("LOVEPLUS_STORY_PHOTOGRAPHY_OK");
                Finish();
            }
        }

        private static void TickCameraTestMenu(LovePlusPersistentSession live, GameObject view,
            LovePlusPhotographySession owner, Camera camera)
        {
            Require(UnityEditor.EditorApplication.timeSinceStartup < storyPhotographyOpenDeadline,
                "Myroom test menu did not complete at stage " + stage + ".");
            if (testDebugFromTitle && Get<bool>("titleSettingsTransitionBusy")) return;
            var canvas = Get<Canvas>("canvas");
            bool ClickMenuButton(string name)
            {
                var button = canvas.GetComponentsInChildren<Button>().SingleOrDefault(value => value.name == name);
                return button != null && TryClick(button);
            }
            if (stage == 1)
            {
                if (ClickMenuButton(testDebugFromTitle ? "Title Debug Menu" : "Lover UI Debug Settings")) stage = 2;
                return;
            }
            if (testInteractionDebugMenu) { TickInteractionDebugMenu(live, ClickMenuButton); return; }
            if (stage == 2)
            {
                if (ClickMenuButton("Debug Camera Test")) stage = 3;
                return;
            }
            if (stage == 3)
            {
                if (view == null || owner?.IsReady != true || view.GetComponent<CanvasGroup>()?.blocksRaycasts != true) return;
                Require(!ReferenceEquals(live, Get<LovePlusPersistentSession>("persistentSession")) &&
                    owner.Girl == live.Progression.LoverMode.GirlId, "Camera test did not open the selected girlfriend on a private save.");
                var battery = view.GetComponentsInChildren<Button>().Single(button => button.name == "电量：真机");
                var sound = view.GetComponentsInChildren<Button>().Single(button => button.name == "声音：实测");
                var batteryIcon = view.transform.Find("Camera battery").GetComponent<Image>();
                var soundIcon = view.transform.Find("Camera zoom sound").GetComponent<Image>();
                for (var i = 0; i < 5; i++)
                {
                    Require(TryClick(sound) && soundIcon.sprite.name == $"silent{i:00}", "Camera test did not select the sound sprite.");
                    if (i < 4)
                        Require(TryClick(battery) && batteryIcon.enabled && batteryIcon.sprite.name == $"denchi{i:00}",
                            "Camera test did not select the battery sprite.");
                }
                Require(TryClick(sound) && Get<int?>("cameraTestNoticeLevel") == null,
                    "Camera test did not restore actual sound detection.");
                cameraTestInitialFov = camera.fieldOfView;
                view.GetComponentsInChildren<LovePlusPhotographyViewDrag>().Single().Drag(new Vector2(0, .12f));
                stage = 4;
                return;
            }
            if (stage == 4)
            {
                if (view == null || camera.fieldOfView >= cameraTestInitialFov - .1f) return;
                var marker = (RectTransform)view.transform.Find("Camera zoom marker");
                if (marker.anchoredPosition.y <= -115f) return;
                Capture("story-camera-test-menu");
                if (TryClick(view.GetComponentsInChildren<Button>().Single(button => button.name == "Photography Finish"))) stage = 5;
                return;
            }
            if (stage == 5)
            {
                Require(ReferenceEquals(live, Get<LovePlusPersistentSession>("persistentSession")) &&
                    live.Revision == cameraTestLiveRevision && !live.HasScheduledEventCheckpoint,
                    "Camera test did not restore the unmodified live progress.");
                if (testDebugFromTitle)
                    Require(Get<LovePlusGameSettingsOverlay>("settingsOverlay").IsVisible &&
                        Get<GameObject>("titleOptionsRoot").activeSelf == false,
                        "Title camera exit did not restore its debug overlay.");
                Debug.Log(testDebugFromTitle ? "LOVEPLUS_TITLE_CAMERA_TEST_MENU_OK" : "LOVEPLUS_CAMERA_TEST_MENU_OK");
                Finish();
            }
        }

        private static void TickInteractionDebugMenu(LovePlusPersistentSession live, Func<string, bool> click)
        {
            if (stage == 2)
            {
                var menu = Get<Canvas>("canvas").GetComponentsInChildren<Button>();
                Require(!menu.Any(button => button.name == "Debug Romantic Test" || button.name == "Debug Kiss Test"),
                    "The standalone interaction entries were still visible.");
                if (click("Debug Interaction Test")) stage = 9;
                return;
            }
            if (stage == 9)
            {
                var menu = Get<Canvas>("canvas").GetComponentsInChildren<Button>();
                Require(Enumerable.Range(0, 3).All(girl => menu.Any(button => button.name == $"Debug Interaction Girl {girl}")) &&
                    ReferenceEquals(live, Get<LovePlusPersistentSession>("persistentSession")),
                    "Choosing the interaction test should show all three heroines before starting a session.");
                Capture("myroom-interaction-girl-picker");
                Require(click("Debug Interaction Girls Back"), "The heroine picker did not return.");
                stage = 91;
                return;
            }
            if (stage == 91)
            {
                if (!click("Debug Interaction Test")) return;
                stage = 92;
                return;
            }
            if (stage == 92)
            {
                if (!click($"Debug Interaction Girl {interactionDebugGirl}")) return;
                stage = 10;
                return;
            }
            if (stage == 10)
            {
                var touch = Get<LovePlusRenewalTouchOwner>("loverRenewalTouch");
                var overlay = Get<RawImage>("myroomHitArea");
                if (touch?.AcceptsInput != true || overlay?.enabled != true ||
                    !Get<byte[]>("myroomHitGain").Any(gain => gain > 0)) return;
                Require(Get<LovePlusRenewalTutorialRomanticSession>("loverRenewalRomantic") == null &&
                    Get<GameObject>("myroomDebugFinishRomantic") == null &&
                    Get<LovePlusRenewalFeedbackUi>("loverRenewalFeedback").GetComponentsInChildren<RectTransform>()
                        .Any(rect => rect.name == "manl_pts_btn23_0" && rect.localScale.x > .42f) &&
                    Get<LovePlusRenewalFeedbackUi>("loverRenewalFeedback").GetComponentsInChildren<Text>().Length == 0,
                    "The shortcut did not start at the original light-touch gate.");
                VerifyMyroomHitMask(LovePlusRenewalSkinshipStage.Touch);
                var feedback = Get<LovePlusRenewalFeedbackUi>("loverRenewalFeedback");
                var parts = feedback.GetComponentsInChildren<RectTransform>(true);
                Require(!parts.Any(rect => rect.name == "Sight indicator backing") &&
                    parts.Count(rect => rect.name == "sk_pts_t_num" && rect.localScale.x == .69f && rect.anchoredPosition.y == 10) == 5 &&
                    parts.Single(rect => rect.name == "Retail emotion gauge").localScale.x == .25f,
                    "First-stage HUD lost its compact stars or shared heart size.");
                Require(Get<LovePlusLoverSkinshipHost>("loverRenewalHost").Lover.GirlId == interactionDebugGirl &&
                    live.Progression.LoverMode.GirlId == 0, "The heroine choice did not stay in the temporary test session.");
                var line = new SceneDialogueLine();
                typeof(SceneDialogueLine).GetProperty(nameof(SceneDialogueLine.Text)).SetValue(line, "现在开始测试。");
                Call("ShowLoverRenewalDialogue", line);
                var subtitle = Get<Text>("loverRenewalSubtitle");
                var outline = (Color32)subtitle.GetComponent<Outline>().effectColor;
                Require(subtitle.alignment == TextAnchor.LowerCenter && subtitle.rectTransform.anchorMax.y == 0 &&
                    outline.Equals((Color32)new[] { new Color(.38f, .72f, .94f), new Color(.35f, .78f, .68f),
                        new Color(.94f, .55f, .62f) }[interactionDebugGirl]),
                    "The subtitle did not use the selected heroine's save accent at the bottom.");
                Debug.Log($"LOVEPLUS_MYROOM_INTERACTION_GIRL_OK girl={interactionDebugGirl}");
                var approved = Resources.LoadAll<Texture2D>(LovePlusRenewalFeedbackUi.ArtRoot.TrimEnd('/'));
                Require(approved.Length == 63 && approved.Any(texture => texture.name == "skinship_obj_00" && texture.height == 2048),
                    "The 62 reviewed textures or the derived heart mask are missing.");
                VerifyRenewalArtwork(feedback, "skinship_obj_touch", 128);
                VerifyRenewalArtwork(feedback, "skinship_obj_gauge01", 1024);
                var liquid = feedback.GetComponentsInChildren<RectTransform>(true).Single(rect => rect.name == "sk_pts_gauge");
                Require(liquid.parent.GetComponent<Mask>() != null && liquid.anchorMin == ((RectTransform)liquid.parent).pivot,
                    "The live heart fill is not anchored to the original mask.");
                Debug.Log("LOVEPLUS_RENEWAL_HD_TOUCH_OK");
                var toggle = Get<Button>("myroomHitAreaToggle");
                Capture("myroom-touch-hit-mask");
                subtitle.gameObject.SetActive(false);
                toggle.onClick.Invoke();
                if (interactionDebugGirl != 0)
                {
                    Require(click("结束测试"), "The alternate heroine test could not be exited.");
                    stage = 14;
                    return;
                }
                Require(!overlay.enabled && toggle.GetComponentInChildren<Text>().text == "得分区：关",
                    "The debug mask could not be hidden.");
                toggle.onClick.Invoke();
                interactionTouch = touch;
                if (interactionDebugFillTouch)
                {
                    Require(click("满心进阶段2") && touch.Score == LovePlusRenewalParameters.At(0x208) &&
                        touch.Snapshot.Attempts == 0 && Get<GameObject>("myroomDebugFinishTouch") == null,
                        "The debug control did not fill the original Touch score.");
                }
                else if (interactionDebugFailTouch)
                    Get<UnityRenewalSkinshipInput>("loverRenewalInput").SetEditorSamples(true);
                else interactionDrag = new LovePlusRenewalUiInputDriver(host, Capture, preferRomanticScoringRegions: !interactionDebugFailRomantic);
                stage = 11;
                return;
            }
            if (stage == 11)
            {
                var romantic = Get<LovePlusRenewalTutorialRomanticSession>("loverRenewalRomantic");
                var input = Get<UnityRenewalSkinshipInput>("loverRenewalInput");
                if (interactionDebugFailTouch)
                {
                    Require(romantic == null && Get<LovePlusRenewalTutorialKissSession>("loverRenewalKiss") == null,
                        "The debug shortcut bypassed an unsuccessful Touch.");
                    if (!interactionTouch.IsComplete)
                    {
                        var point = Vector2.zero;
                        if (!interactionRepeatedTouchHeld && interactionTouch.AcceptsInput &&
                            Get<LovePlusLoverSkinshipHost>("loverRenewalHost").PersonEyes == 0)
                        {
                            var rect = Get<Camera>("worldCamera").pixelRect;
                            for (var y = rect.yMin + 4; point == Vector2.zero && y < rect.yMax; y += 8)
                            for (var x = rect.xMin + 4; x < rect.xMax; x += 8)
                            {
                                var candidate = new Vector2(x, y);
                                if (input.ResolveEditorRegion(candidate) != 1) continue;
                                point = candidate;
                                break;
                            }
                        }
                        if (point != Vector2.zero && interactionTouch.Snapshot.Attempts == 2)
                            Require(!interactionTouch.WouldGainScore(1, 0), "The third tap on the same part was still recommended.");
                        input.FeedEditorSample(point != Vector2.zero, interactionRepeatedTouchHeld, point);
                        interactionRepeatedTouchHeld = point != Vector2.zero;
                        return;
                    }
                    Require(interactionTouch.Result == 1 && interactionTouch.Snapshot.Attempts >= 3,
                        "Three real taps to the same part did not fail Touch.");
                    var retry = Get<GameObject>("myroomDebugRetry");
                    if (retry == null) return;
                    var runtime = Get<ScenarioRuntimeDriver>("scenarioDriver").Runtime;
                    Require(click("再试一次") && Get<ScenarioRuntimeDriver>("scenarioDriver").Runtime == runtime &&
                        Get<LovePlusRenewalTouchOwner>("loverRenewalTouch") != interactionTouch &&
                        Get<LovePlusRenewalTouchOwner>("loverRenewalTouch").Snapshot.Attempts == 0,
                        "Touch retry did not start a new round in the same scenario.");
                    Debug.Log("LOVEPLUS_MYROOM_TOUCH_FAILURE_OK");
                    Require(click("结束测试"), "The restarted round could not be exited.");
                    stage = 14;
                    return;
                }
                Require(!interactionTouch.IsComplete || interactionTouch.Result == 2, "The actual Touch input failed: " +
                    interactionTouch.Snapshot.Attempts + " attempts, " + interactionTouch.Snapshot.SavedScore + " saved score.");
                interactionDrag?.Tick();
                if (input?.Active != true || romantic?.NativeState != 1 ||
                    !ReferenceEquals(Get<LovePlusRenewalCollisionResolver>("myroomHitAreaResolver"),
                        Get<LovePlusRenewalCollisionResolver>("loverRenewalCollision")) ||
                    !Get<byte[]>("myroomHitGain").Any(gain => gain > 0)) return;
                var interaction = Get<LovePlusLoverSkinshipHost>("loverRenewalHost");
                Require(interaction.Lover.GirlId == live.Progression.LoverMode.GirlId &&
                    !ReferenceEquals(live, Get<LovePlusPersistentSession>("persistentSession")) &&
                    interactionTouch.IsComplete && interactionTouch.Result == 2 && interaction.TouchScore >= 100 &&
                    romantic is LovePlusRenewalOrdinaryRomanticSession && romantic.Kisses == 0 &&
                    romantic.DurationSeconds == LovePlusRenewalParameters.At(0x2bc) &&
                    Get<LovePlusRenewalTutorialKissSession>("loverRenewalKiss") == null,
                    "The shortcut did not open ordinary Romantic with an empty budget on the private save.");
                VerifyMyroomHitMask(LovePlusRenewalSkinshipStage.Romantic);
                var feedback = Get<LovePlusRenewalFeedbackUi>("loverRenewalFeedback");
                VerifyRenewalArtwork(feedback, "time_gauge_bar00", 32);
                var strips = feedback.GetComponentsInChildren<RectTransform>(true)
                    .Where(rect => rect.name is "time_gauge_bg02" or "time_gauge_wa_00" or "time_gauge_ba_01").ToArray();
                Require(strips.Length == 3 && strips.All(rect => rect.pivot == new Vector2(0, .5f)),
                    "A clock strip lost its original seam in the portrait layout.");
                Require(feedback.GetComponentsInChildren<Text>().Length == 0 &&
                    feedback.GetComponentsInChildren<RectTransform>().Single(rect => rect.name == "Retail emotion gauge").localScale.x == .25f,
                    "The Romantic HUD retained the reminder or the oversized heart gauge.");
                Debug.Log("LOVEPLUS_RENEWAL_HD_ROMANTIC_OK");
                Capture("myroom-romantic-hit-mask");
                Debug.Log("LOVEPLUS_MYROOM_TOUCH_HANDOFF_OK score=" + interaction.TouchScore);
                interactionRomantic = romantic;
                if (interactionDebugFillTouch)
                {
                    Require(interactionTouch.Snapshot.Attempts == 0 && interaction.TouchScore == LovePlusRenewalParameters.At(0x208) &&
                        Get<GameObject>("myroomDebugFinishTouch") == null,
                        "The debug fill did not use the normal scored handoff.");
                    Debug.Log("LOVEPLUS_MYROOM_TOUCH_FILL_OK");
                    if (interactionDebugFillKisses)
                    {
                        Require(click("满吻进阶段3") && romantic.Kisses == LovePlusRenewalTutorialRomanticSession.MaxKisses,
                            "The full-kiss debug button did not fill the actual round budget.");
                        stage = 18;
                    }
                    else
                    {
                        Require(click("结束测试"), "Could not exit the debug fill test.");
                        stage = 14;
                    }
                }
                else if (interactionDebugFailRomantic)
                {
                    Require(click("进入接吻"), "Could not finish the empty Romantic round.");
                    stage = 17;
                }
                else stage = 13;
                return;
            }
            if (stage == 18)
            {
                var kiss = Get<LovePlusRenewalTutorialKissSession>("loverRenewalKiss");
                if (kiss?.AcceptingInput != true) return;
                Require(interactionRomantic.Completed && interactionRomantic.FilledForPractice &&
                    kiss.Budget == LovePlusRenewalTutorialRomanticSession.MaxKisses && kiss.RemainingHearts == kiss.Budget &&
                    Get<GameObject>("myroomDebugFinishFullRomantic") == null,
                    "Kiss did not inherit the full test budget through the normal opening.");
                Capture("myroom-kiss-full-budget");
                Debug.Log("LOVEPLUS_MYROOM_KISS_FULL_BUDGET_OK");
                Require(click("结束测试"), "Could not exit the full-kiss test.");
                stage = 14;
                return;
            }
            if (stage == 17)
            {
                var input = Get<UnityRenewalSkinshipInput>("loverRenewalInput");
                if (input.Active) input.FeedEditorSample(false, false, Vector2.zero);
                var retry = Get<GameObject>("myroomDebugRetry");
                if (retry == null) return;
                Require(interactionRomantic.Completed && interactionRomantic.Kisses == 0 &&
                    Get<LovePlusRenewalTutorialKissSession>("loverRenewalKiss") == null,
                    "A Romantic round with zero kisses must offer retry without entering Kiss.");
                var runtime = Get<ScenarioRuntimeDriver>("scenarioDriver").Runtime;
                Require(click("再试一次") && Get<ScenarioRuntimeDriver>("scenarioDriver").Runtime == runtime &&
                    Get<LovePlusRenewalTouchOwner>("loverRenewalTouch").Snapshot.Attempts == 0,
                    "A zero-budget Romantic round did not restart Touch in the same scene.");
                Debug.Log("LOVEPLUS_MYROOM_ROMANTIC_RETRY_OK");
                Require(click("结束测试"), "Could not exit after the Romantic retry.");
                stage = 14;
                return;
            }
            if (stage == 13)
            {
                var kiss = Get<LovePlusRenewalTutorialKissSession>("loverRenewalKiss");
                var input = Get<UnityRenewalSkinshipInput>("loverRenewalInput");
                if (kiss == null)
                {
                    interactionDrag?.Tick();
                    if (interactionRomantic.NativeState == 1 && interactionRomantic.Kisses > 0)
                        click("进入接吻");
                    return;
                }
                if (!interactionKissOpened)
                {
                    interactionKissOpened = true;
                    var interaction = Get<LovePlusLoverSkinshipHost>("loverRenewalHost");
                    Require(interactionRomantic.Completed && kiss is LovePlusRenewalOrdinaryKissSession &&
                        kiss.Budget == interactionRomantic.Kisses && interaction.RomanticGauge == interactionRomantic.Gauge &&
                        kiss.Budget > 0,
                        "Kiss did not inherit the real completed Romantic result.");
                    Require(Get<GameObject>("myroomDebugFinishRomantic") == null,
                        "The Romantic advance button survived the handoff.");
                    Debug.Log("LOVEPLUS_MYROOM_INTERACTION_CARRY_OK hearts=" + kiss.Budget + " gauge=" + interaction.RomanticGauge);
                    input.SetEditorSamples(false);
                }
                if (!kiss.AcceptingInput) return;
                if (!interactionSawKissMask)
                {
                    if (!ReferenceEquals(Get<LovePlusRenewalCollisionResolver>("myroomHitAreaResolver"),
                        Get<LovePlusRenewalCollisionResolver>("loverRenewalCollision")) ||
                        !Get<byte[]>("myroomHitGain").Any(gain => gain > 0)) return;
                    VerifyMyroomHitMask(LovePlusRenewalSkinshipStage.Kiss);
                    interactionSawKissMask = true;
                }
                Capture("myroom-kiss-test");
                kiss.ContactMotionRequested += () => interactionContactMotions++;
                kiss.HeartChargeChanged += (_, charged) => { if (charged) interactionCharges++; };
                kiss.HeartSpent += (_, __) => interactionSpentHearts++;
                input.SetEditorSamples(true);
                input.FeedEditorSample(false, false, Vector2.zero);
                stage = 15;
                return;
            }
            if (stage == 15 || stage == 16)
            {
                var input = Get<UnityRenewalSkinshipInput>("loverRenewalInput");
                var kiss = Get<LovePlusRenewalTutorialKissSession>("loverRenewalKiss");
                if (stage == 16)
                {
                    if (input.Active) input.FeedEditorSample(false, false, interactionKissPoint);
                    var retry = Get<GameObject>("myroomDebugRetry");
                    Require(retry == null || kiss.Completed, "Kiss exited before the result voice finished.");
                    if (kiss.Budget > 1 && !kiss.AcceptingInput) return;
                    if (kiss.Budget == 1 && retry == null) return;
                    Debug.Log("LOVEPLUS_MYROOM_KISS_SETTLEMENT_OK");
                    if (retry == null)
                    {
                        input.SetEditorSamples(false);
                        if (click("结束测试")) stage = 14;
                    }
                    else if (TryClick(retry.GetComponentsInChildren<Button>().Single(button => button.name == "结束测试")))
                        stage = 14;
                    return;
                }
                var rect = Get<Camera>("worldCamera").pixelRect;
                bool AtMouth(Vector2 point) => input.ResolveEditorRegion(point) is 3 or 4;
                if (!AtMouth(interactionKissPoint))
                {
                    var found = false;
                    for (var y = rect.yMin + 4; !found && y < rect.yMax; y += 8)
                    for (var x = rect.xMin + 4; !found && x < rect.xMax; x += 8)
                    {
                        var point = new Vector2(x, y);
                        if (!AtMouth(point)) continue;
                        interactionKissPoint = point;
                        found = true;
                    }
                    if (!found) return;
                }
                input.FeedEditorSample(true, false, interactionKissPoint);
                if (interactionSpentHearts == 1)
                {
                    Require(interactionContactMotions == 1 && interactionCharges == 1 && kiss.AttemptCount == 1 && kiss.RemainingHearts == kiss.Budget - 1,
                        "A held mouth hit did not play the contact cue, charge once, and spend exactly one heart.");
                    VerifyRenewalArtwork(Get<LovePlusRenewalFeedbackUi>("loverRenewalFeedback"), "kiss_h_icon_00", 192);
                    VerifyRenewalArtwork(Get<LovePlusRenewalFeedbackUi>("loverRenewalFeedback"), "kiss_icon_00", 192);
                    VerifyRenewalArtwork(Get<LovePlusRenewalFeedbackUi>("loverRenewalFeedback"), "kiss_eff", 480);
                    Debug.Log("LOVEPLUS_RENEWAL_HD_KISS_OK");
                    Capture("myroom-kiss-feedback");
                    stage = 16;
                }
                return;
            }
            if (!ReferenceEquals(live, Get<LovePlusPersistentSession>("persistentSession"))) return;
            Require(live.Revision == cameraTestLiveRevision && !live.HasScheduledEventCheckpoint &&
                Get<UnityRenewalSkinshipInput>("loverRenewalInput")?.Active != true &&
                Get<RawImage>("myroomHitArea") == null && Get<Button>("myroomHitAreaToggle") == null &&
                File.ReadAllBytes(Path.Combine(output, "saves", live.SlotName + ".json")).SequenceEqual(interactionDebugSaveBefore),
                "Leaving the debug interaction did not restore the live slot or release touch input.");
            Require(stage == 14, "Unexpected interaction debug test phase.");
            if (testDebugFromTitle)
                Require(Get<LovePlusGameSettingsOverlay>("settingsOverlay").IsVisible,
                    "Title interaction exit lost its debug overlay.");
            Debug.Log(testDebugFromTitle ? "LOVEPLUS_TITLE_INTERACTION_TEST_MENU_OK" : "LOVEPLUS_MYROOM_INTERACTION_TEST_MENU_OK");
            Finish();
        }

        private static void VerifyMyroomHitMask(LovePlusRenewalSkinshipStage stage)
        {
            var overlay = Get<RawImage>("myroomHitArea");
            var texture = (Texture2D)overlay.texture;
            var camera = Get<Camera>("worldCamera");
            var resolver = Get<LovePlusRenewalCollisionResolver>("loverRenewalCollision");
            var input = Get<UnityRenewalSkinshipInput>("loverRenewalInput");
            var rect = camera.pixelRect;
            var regions = new byte[texture.width * texture.height];
            resolver.SampleDebugRegions(camera, stage, texture.width, texture.height, regions);
            var matches = 0;
            for (var y = 1; y < texture.height; y += 5)
            for (var x = 1; x < texture.width; x += 5)
            {
                var point = new Vector2(rect.x + (x + .5f) / texture.width * rect.width,
                    rect.y + (y + .5f) / texture.height * rect.height);
                var hit = input.ResolveEditorRegion(point);
                Require(hit == regions[y * texture.width + x], "The displayed region and pointer query disagreed.");
                if (hit != 0) matches++;
            }
            var pixels = texture.GetPixels32();
            var displayed = Get<byte[]>("myroomHitRegions");
            var gains = Get<byte[]>("myroomHitGain");
            var filtered = 0;
            var marked = 0;
            for (var i = 0; i < pixels.Length; i++)
            {
                var gain = gains[displayed[i]];
                Require((pixels[i].a != 0) == (gain > 0), "A non-scoring hit was painted or a scoring hit was missing.");
                if (gain > 0) marked++;
                else if (displayed[i] > 0) filtered++;
            }
            Require(overlay.enabled && !overlay.raycastTarget && matches > 0 &&
                pixels.Any(pixel => pixel.a == 0) && pixels.Any(pixel => pixel.r == 255 && pixel.a is > 0 and < 255) &&
                (stage != LovePlusRenewalSkinshipStage.Kiss || filtered > 0),
                "The debug mask did not filter hits according to the current scoring conditions.");
            Debug.Log("LOVEPLUS_MYROOM_HIT_MASK_OK stage=" + stage + " marked=" + marked + " filtered=" + filtered);
        }

        private static void VerifyRenewalArtwork(LovePlusRenewalFeedbackUi feedback, string name, int width)
        {
            Require(feedback.GetComponentsInChildren<Image>(true).Any(image =>
                image.sprite != null && image.sprite.texture.name == name && image.sprite.texture.width == width),
                "The original UI pane did not bind the approved artwork: " + name);
        }

        private static void VerifyStrokePreviewAgainstLiveGauge()
        {
            var voices = new LovePlusRenewalVoiceCatalog(LovePlusRenewalVoiceCatalog.OriginalInitialRandomState);
            var round = new LovePlusRenewalOrdinaryRomanticSession(0, 0, 3, voices);
            var effects = new List<(int act, int count)>();
            round.TouchEffectRequested += (act, count) => effects.Add((act, count));
            round.Step(0, false, 0, 0, true, false);
            const float step = .125f;
            var rng = voices.RandomState;
            var regions = new byte[] { 1, 2, 12, 9, 3, 6 };
            var fast = regions.First(region => round.StrokeGainPreview(region, step) == 2);
            Require(regions.Any(region => round.StrokeGainPreview(region, step) == 1) && rng == voices.RandomState,
                "Stroke preview lost a positive slower region or changed the live RNG.");
            round.Step(step, true, fast, 4, true, false); // region transition does not yet score
            var before = round.Gauge;
            round.Step(step, true, fast, 4, true, false);
            Require(round.Gauge > before && effects.Contains((4, 7)),
                "The recommended stroke did not increase the gauge or start the native seven-heart stream.");
            var capacity = (float[])typeof(LovePlusRenewalTutorialRomanticSession).GetField("capacity", Private).GetValue(round);
            var part = Enumerable.Range(1, 6).Single(index => LovePlusRenewalParameters.HitMask(fast) == 1u << index);
            capacity[part] = 7.5f;
            effects.Clear();
            round.Step(step, true, fast, 4, true, false);
            Require(!effects.Any(effect => effect.act == 3), "Landing exactly on the warning threshold emitted a purple heart.");
            capacity[part] = 7.25f;
            round.Step(step, true, fast, 4, true, false);
            Require(effects.Contains((3, 1)), "Crossing the warning threshold did not emit one purple heart.");
            for (var i = 0; i < 480 && round.StrokeGainPreview(fast, step) != 0; i++)
                round.Step(step, true, fast, 4, true, false);
            before = round.Gauge;
            Require(round.StrokeGainPreview(fast, step) == 0, "A depleted stroke still looked scoreable.");
            round.Step(step, true, fast, 4, true, false);
            Require(round.Gauge < before, "The preview stopped before a real capacity penalty.");
            for (var i = 0; i < 4 && !effects.Any(effect => effect.act == 5); i++)
                round.Step(step, true, fast, 4, true, false);
            Require(effects.Any(effect => effect.act == 5), "Overuse did not switch to the negative heart stream.");
            Debug.Log("LOVEPLUS_MYROOM_STROKE_PREVIEW_DEPLETION_OK");
        }

    }
}
