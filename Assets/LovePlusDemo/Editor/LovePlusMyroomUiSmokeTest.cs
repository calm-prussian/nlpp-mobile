using System;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using System.IO;
using LovePlus.Scenario;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusMyroomUiSmokeTest
    {
        [MenuItem("LovePlus/Verify Myroom Icon And Save UI")]
        public static void RunFromMenu()
        {
            RunAll();
            EditorUtility.DisplayDialog("LovePlus", "Myroom UI passed.", "OK");
        }

        public static void RunFromCommandLine()
        {
            try
            {
                RunAll();
                Debug.Log("LOVEPLUS_MYROOM_SAVE_UI_OK");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        public static void RunTelephoneFromCommandLine()
        {
            try
            {
                VerifyTelephoneRing();
                VerifyCollectiveMenuExit();
                VerifyPrimaryReleaseRestores();
                VerifyCompactIconInteraction();
                VerifyOriginalMenuSoundEvents();
                VerifyDisabledInteraction();
                Debug.Log("LOVEPLUS_MYROOM_TELEPHONE_UI_OK");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        public static void RunScheduleFromCommandLine()
        {
            VerifyInitialScheduleCanConfirm(false);
            VerifyInitialScheduleCanConfirm(true);
            VerifyScheduleEventMarker();
            VerifyScheduleCarouselOrder();
            Debug.Log("LOVEPLUS_MYROOM_SCHEDULE_UI_OK");
        }

        public static void RunButtonSoundsFromCommandLine()
        {
            VerifyOriginalMenuSoundEvents();
            VerifySaveDialog();
            Debug.Log("LOVEPLUS_MYROOM_BUTTON_SOUNDS_OK");
        }

        private static void RunAll()
        {
            VerifyInitialScheduleCanConfirm(false);
            VerifyInitialScheduleCanConfirm(true);
            VerifyScheduleEventMarker();
            VerifySchedulePageFidelity();
            VerifyScheduleCarouselOrder();
            VerifyOriginalMainMenuGeometry();
            VerifyCollectiveMenuExit();
            VerifyPrimaryReleaseRestores();
            VerifyTelephoneRing();
            VerifyCompactIconInteraction();
            VerifyOriginalMenuSoundEvents();
            VerifyDisabledInteraction();
            VerifyUnavailableRoomEntries();
            VerifySaveDialog();
        }

        public static void CaptureDisabledFromCommandLine()
        {
            RunAll();
            VerifyUnavailableRoomEntries(true);
        }

        public static void CaptureRoomOutlineFromCommandLine()
        {
            try
            {
                VerifyUnavailableRoomEntries(true);
                Debug.Log("LOVEPLUS_ROOM_MENU_ART_OK");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        private static void VerifyOriginalMenuSoundEvents()
        {
            foreach (var compact in new[] { false, true })
            {
                var fixture = new GameObject("Myroom Sound Event Fixture", typeof(RectTransform));
                try
                {
                    var sounds = new List<uint>();
                    var confirmations = 0;
                    var animator = fixture.AddComponent<LovePlusMyroomButtonAnimator>();
                    animator.Initialize(compact ? "main_pts_btn04_0_tag" : "main_pts_btn00_0_tag",
                        () => confirmations++, compact, true);
                    animator.ConfigureSounds(sounds.Add);
                    animator.OnPointerDown(null);
                    animator.OnPointerExit(null);
                    animator.OnPointerUp(null);
                    Require(sounds.SequenceEqual(new uint[] { 0x01000319 }) && confirmations == 0,
                        "A cancelled Myroom press must only play the original cursor sound.");
                    sounds.Clear();
                    animator.OnPointerDown(null);
                    animator.OnPointerUp(null);
                    animator.OnPointerClick(null);
                    Require(sounds.SequenceEqual(new uint[] { 0x01000319, 0x0100031a }) && confirmations == 1,
                        "Myroom press and accepted release must play separate original sounds.");
                    sounds.Clear();
                    animator.Interactable = false;
                    animator.OnPointerDown(null);
                    animator.OnPointerUp(null);
                    animator.OnPointerClick(null);
                    Require(sounds.Count == 0 && confirmations == 1,
                        "Disabled Myroom controls must remain silent.");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(fixture);
                }
            }
        }

        private static void VerifyUnavailableRoomEntries(bool capture = false)
        {
            var host = new GameObject("Room Availability Fixture");
            host.SetActive(false);
            var canvasObject = new GameObject("Room Availability Canvas", typeof(Canvas));
            Camera camera = null;
            RenderTexture target = null;
            Texture2D screenshot = null;
            var previousTarget = RenderTexture.active;
            try
            {
                var bootstrap = host.AddComponent<LovePlusDemoBootstrap>();
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                typeof(LovePlusDemoBootstrap).GetField("canvas", flags)
                    .SetValue(bootstrap, canvasObject.GetComponent<Canvas>());
                typeof(LovePlusDemoBootstrap).GetField("uiFont", flags)
                    .SetValue(bootstrap, LovePlus.Content.LovePlusResources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular"));
                var canvas = canvasObject.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace;
                const float logicalHeight = 240f * 1008f / 456f;
                ((RectTransform)canvas.transform).sizeDelta = new Vector2(240f, logicalHeight);
                if (capture)
                {
                    canvas.scaleFactor = 1216f / 240f;
                    var background = new GameObject("Review Room Background", typeof(RectTransform), typeof(RawImage));
                    background.transform.SetParent(canvas.transform, false);
                    var backgroundRect = (RectTransform)background.transform;
                    backgroundRect.anchorMin = Vector2.zero;
                    backgroundRect.anchorMax = Vector2.one;
                    backgroundRect.sizeDelta = Vector2.zero;
                    background.GetComponent<RawImage>().texture = LovePlus.Content.LovePlusResources.Load<Texture2D>(
                        "LovePlusDemo/HighDefinition/Backgrounds/bg_0001_00");
                    background.AddComponent<LovePlusTextureCover>().Configure(new Rect(0, 0, 1, 1));
                }
                typeof(LovePlusDemoBootstrap).GetMethod("CreateRoomScreen", flags).Invoke(bootstrap, null);
                var room = (GameObject)typeof(LovePlusDemoBootstrap).GetField("roomRoot", flags).GetValue(bootstrap);
                room.SetActive(true);
                var telephone = typeof(LovePlusDemoBootstrap).GetField("roomTelephoneBar", flags).GetValue(bootstrap);
                var telephoneAvailability = telephone.GetType().GetProperty("Interactable");
                telephoneAvailability.SetValue(telephone, false);
                var disabled = new[] { "Room Bar main_btn02", "Room Icon btn04", "Room Icon btn05", "Room Icon btn06",
                    "Room Icon btn10", "Room Icon btn11" };
                foreach (var animator in room.GetComponentsInChildren<LovePlusMyroomButtonAnimator>(true))
                {
                    Require(animator.Interactable != disabled.Contains(animator.name),
                        "Room entry availability must match its implemented destination: " + animator.name);
                    var shared = animator.GetComponentInChildren<LovePlusIconMenuItem>();
                    if (shared != null)
                    {
                        Require(!animator.PressOnlyInteraction && shared.Label.fontSize == 14,
                            "Friend Home main menu must use the Lover Home row style.");
                        VerifyRoomMenuTint(shared, animator.Interactable);
                        if (!animator.Interactable)
                        {
                            telephoneAvailability.SetValue(telephone, true);
                            VerifyRoomMenuTint(shared, true);
                            telephoneAvailability.SetValue(telephone, false);
                            room.SetActive(false);
                            room.SetActive(true);
                            VerifyRoomMenuTint(shared, false);
                        }
                        continue;
                    }
                    animator.Advance(1f);
                    if (!animator.Interactable)
                    {
                        animator.OnPointerClick(null);
                        animator.OnPointerExit(null);
                        var face = animator.GetComponentsInChildren<Image>().First(image => image.name.EndsWith("_0") && image.name.StartsWith("main_pic_"));
                        Require(face.color == (Color)new Color32(128, 128, 128, 255),
                            "Unavailable room entries must remain native gray: " + animator.name);
                    }
                }
                if (!capture) return;
                var menu = room.GetComponentsInChildren<RectTransform>().Where(rect =>
                    rect.name.StartsWith("Room Bar main_btn", StringComparison.Ordinal))
                    .OrderBy(rect => rect.name).ToArray();
                Require(menu.Length == 3 && Mathf.Approximately(menu[0].anchoredPosition.y - menu[1].anchoredPosition.y, 50f) &&
                    Mathf.Approximately(menu[1].anchoredPosition.y - menu[2].anchoredPosition.y, 50f),
                    "Room menu rows must be positioned at the requested 50-unit pitch.");
                var icons = room.GetComponentsInChildren<Image>()
                    .Where(icon => icon.transform.parent?.parent?.name.StartsWith("Room Icon ") == true &&
                        icon.name.StartsWith("main_pic_")).ToArray();
                Require(icons.Length == 8 && icons.All(icon => icon.sprite != null &&
                    icon.sprite.texture.width == 512 && icon.sprite.texture.height == 512 &&
                    icon.material == Graphic.defaultGraphicMaterial),
                    "The eight compact room icons must use the approved sprites with baked white borders.");
                foreach (var icon in icons) VerifyRoomIconPixels(icon.sprite.texture);
                camera = new GameObject("Room Capture Camera", typeof(Camera)).GetComponent<Camera>();
                camera.orthographic = true;
                camera.orthographicSize = logicalHeight * 0.5f;
                camera.transform.position = new Vector3(0f, 0f, -10f);
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.gray;
                camera.cullingMask = 1 << 30;
                foreach (var rect in canvasObject.GetComponentsInChildren<Transform>(true)) rect.gameObject.layer = 30;
                canvas.worldCamera = camera;
                const int captureWidth = 1216, captureHeight = 2688;
                target = new RenderTexture(captureWidth, captureHeight, 24);
                camera.targetTexture = target;
                Canvas.ForceUpdateCanvases();
                camera.Render();
                RenderTexture.active = target;
                screenshot = new Texture2D(captureWidth, captureHeight, TextureFormat.RGBA32, false);
                screenshot.ReadPixels(new Rect(0, 0, captureWidth, captureHeight), 0, 0);
                screenshot.Apply();
                Directory.CreateDirectory("Builds/Validation");
                File.WriteAllBytes("Builds/Validation/myroom-disabled.png", screenshot.EncodeToPNG());
                foreach (var icon in icons)
                {
                    var animator = icon.GetComponentInParent<LovePlusMyroomButtonAnimator>();
                    animator.Interactable = true;
                    animator.Advance(1f);
                }
                foreach (var name in new[] { "Room Icon btn05", "Room Icon btn07" })
                    typeof(LovePlusDemoBootstrap).GetMethod("SetRoomNew", flags)
                        .Invoke(bootstrap, new object[] { room.transform, name, true });
                var mailNotification = room.GetComponentsInChildren<LovePlusHomeMenuNotification>()
                    .First(notification => notification.name == "Shared Icon Menu" && notification.transform.parent.name == "Room Bar main_btn01");
                mailNotification.Attention = true;
                foreach (var child in canvasObject.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = 30;
                Canvas.ForceUpdateCanvases();
                var badges = room.GetComponentsInChildren<LovePlusHighDefinitionUiImage>()
                    .Where(image => image.name == "NEW" && image.gameObject.activeInHierarchy).ToArray();
                Require(badges.Length >= 3 && badges.All(image => image.mainTexture.width == 544 && image.mainTexture.height == 256),
                    "Shared menu and compact icons must sample the embedded HD NEW badge without changing their original Sprite geometry.");
                camera.Render();
                screenshot.ReadPixels(new Rect(0, 0, captureWidth, captureHeight), 0, 0);
                screenshot.Apply();
                File.WriteAllBytes("Builds/Validation/myroom-approved-icons.png", screenshot.EncodeToPNG());
                WriteDetail("Builds/Validation/room-icons-detail.png", new Rect(0, 150, captureWidth, 650));

                // Exercise the public factory without the room wrapper, so
                // geometry and availability cannot depend on a room-only fix.
                room.SetActive(false);
                var font = (Font)typeof(LovePlusDemoBootstrap).GetField("uiFont", flags).GetValue(bootstrap);
                var labels = new[] { "日 程", "邮 件", "电 话" };
                var roomItems = menu.Select(row => row.GetComponentInChildren<LovePlusIconMenuItem>(true)).ToArray();
                for (var i = 0; i < labels.Length; i++)
                {
                    var texture = roomItems[i].IconTransform.GetComponent<RawImage>().texture;
                    var item = LovePlusIconMenuItem.Create(canvas.transform, font, "Shared Menu Review " + i,
                        labels[i], texture, new Vector2(0, 62 - LovePlusIconMenuItem.ReferenceRowSpacing * i), null);
                    item.interactable = i != 2;
                    VerifyRoomMenuTint(item, i != 2);
                }
                foreach (var child in canvasObject.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = 30;
                Canvas.ForceUpdateCanvases();
                camera.Render();
                screenshot.ReadPixels(new Rect(0, 0, captureWidth, captureHeight), 0, 0);
                screenshot.Apply();
                File.WriteAllBytes("Builds/Validation/shared-icon-menu.png", screenshot.EncodeToPNG());
                WriteDetail("Builds/Validation/shared-icon-menu-detail.png", new Rect(0, 920, captureWidth, 1000));
                Debug.Log("LOVEPLUS_MYROOM_DISABLED_CAPTURED");

                void WriteDetail(string path, Rect area)
                {
                    var detail = new Texture2D((int)area.width, (int)area.height, TextureFormat.RGBA32, false);
                    try
                    {
                        detail.ReadPixels(area, 0, 0);
                        detail.Apply();
                        File.WriteAllBytes(path, detail.EncodeToPNG());
                    }
                    finally { UnityEngine.Object.DestroyImmediate(detail); }
                }
            }
            finally
            {
                RenderTexture.active = previousTarget;
                if (screenshot != null) UnityEngine.Object.DestroyImmediate(screenshot);
                if (camera != null) UnityEngine.Object.DestroyImmediate(camera.gameObject);
                if (target != null) UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(canvasObject);
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        private static void VerifyRoomIconPixels(Texture2D texture)
        {
            var sample = texture.name switch
            {
                "common_icon_calender_RGBA4" => new Vector2Int(383, 169), // Clock face.
                "common_icon_map_RGBA4" => new Vector2Int(369, 450), // Pin outline.
                "common_icon_MYdata_RGBA4" => new Vector2Int(250, 429), // Clipboard clip.
                "common_icon_save_RGBA4" => new Vector2Int(91, 366), // Card casing.
                _ => new Vector2Int(-1, -1)
            };
            if (sample.x < 0) return;
            var previous = RenderTexture.active;
            var target = RenderTexture.GetTemporary(512, 512, 0, RenderTextureFormat.ARGB32);
            var pixels = new Texture2D(512, 512, TextureFormat.RGBA32, false);
            try
            {
                Graphics.Blit(texture, target);
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 512, 512), 0, 0);
                pixels.Apply();
                var color = pixels.GetPixel(sample.x, sample.y);
                Require(color.a > .99f && (texture.name == "common_icon_calender_RGBA4" || color.r < .6f),
                    "The approved clock/pin/clip/casing was lost while extracting " + texture.name);
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.DestroyImmediate(pixels);
            }
        }

        private static void VerifyRoomMenuTint(LovePlusIconMenuItem item, bool available)
        {
            var visual = item.transform.Find("Icon Menu Visual");
            var tint = available ? Color.white : (Color)new Color32(128, 128, 128, 255);
            Require(item.IsInteractable() == available && visual.GetComponent<CanvasGroup>().alpha == 1 &&
                visual.GetComponentsInChildren<Graphic>(true).All(graphic => graphic.canvasRenderer.GetColor() == tint),
                "Room menu must keep its opacity and apply the native availability tint: " + item.Label.text);
        }

        private static void VerifyDisabledInteraction()
        {
            foreach (var compact in new[] { false, true })
            {
                var root = new GameObject("Disabled Myroom Regression", typeof(RectTransform));
                try
                {
                    var token = compact ? "btn04" : "btn02";
                    var pane = new GameObject($"main_pic_{token}_0", typeof(RectTransform), typeof(Image));
                    pane.transform.SetParent(root.transform, false);
                    var image = pane.GetComponent<Image>();
                    var confirmations = 0;
                    var animator = root.AddComponent<LovePlusMyroomButtonAnimator>();
                    animator.Initialize($"main_pts_{token}_0_tag", () => confirmations++, pressOnly: compact);
                    animator.RegisterPane(pane.name, (RectTransform)pane.transform, image);
                    animator.Interactable = false;
                    animator.Advance(1f);
                    Require(Mathf.Abs(image.color.r - 128f / 255f) < 0.01f && image.color.a == 1f,
                        "Disabled room controls must use native half-bright RGB, not transparency");
                    animator.OnPointerDown(null);
                    animator.OnPointerUp(null);
                    animator.OnPointerClick(null);
                    animator.OnPointerExit(null);
                    Require(confirmations == 0 && Mathf.Abs(image.color.r - 128f / 255f) < 0.01f,
                        "Disabled room controls must reject clicks and remain gray after pointer exit");
                    root.SetActive(false);
                    root.SetActive(true);
                    animator.ResetVisual();
                    animator.Advance(1f);
                    Require(Mathf.Abs(image.color.r - 128f / 255f) < 0.01f,
                        "Reopening a room must preserve the disabled appearance");
                    animator.Interactable = true;
                    animator.Advance(1f);
                    Require(image.color == Color.white, "Available room controls must recover native full brightness");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(root);
                }
            }
        }

        private static void VerifyScheduleEventMarker()
        {
            var root = new GameObject("Schedule Event Marker Regression");
            root.SetActive(false);
            try
            {
                var bootstrap = root.AddComponent<LovePlusDemoBootstrap>();
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                void Set(string name, object value) => typeof(LovePlusDemoBootstrap)
                    .GetField(name, flags).SetValue(bootstrap, value);
                object Get(string name) => typeof(LovePlusDemoBootstrap)
                    .GetField(name, flags).GetValue(bootstrap);
                void Invoke(string name, params object[] args) => typeof(LovePlusDemoBootstrap)
                    .GetMethod(name, flags).Invoke(bootstrap, args);
                var canvasObject = new GameObject("Canvas", typeof(Canvas));
                canvasObject.transform.SetParent(root.transform, false);
                Set("canvas", canvasObject.GetComponent<Canvas>());
                Set("safeAreaRoot", CreateHost("Safe Area", canvasObject.transform).transform);
                Set("uiFont", LovePlus.Content.LovePlusResources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular"));
                var content = LovePlusStoryModeDemoContent.Create();
                var persistent = new LovePlusPersistentSession(new LovePlusJsonSaveStore(
                    Path.Combine(Path.GetTempPath(), "loveplus-marker-" + Guid.NewGuid().ToString("N"))));
                persistent.ScenarioState.WriteBitFlag(0x94000002u, 1);
                var session = new LovePlusStoryModeSession(
                    persistent.Progression, persistent.ScenarioState,
                    persistent.StoryMode, content);
                session.BeginOpening();
                var schedule = session.CompleteOpeningAndBuildSchedule(0);
                var rinko = schedule.Slots
                    .SelectMany(slot => slot.Candidates.Select((candidate, index) =>
                        new { slot, candidate, index }))
                    .First(value =>
                        value.candidate.Source == LovePlusScheduleCandidateSource.Normal &&
                        value.candidate.Action.Category == 0x0d &&
                        value.candidate.EventState.HeroineIndex == 1);
                var precedingIndex =
                    (rinko.index + rinko.slot.Candidates.Count - 1) %
                    rinko.slot.Candidates.Count;
                session.CommitCandidate(rinko.slot.Slot, precedingIndex);
                Set("persistentSession", persistent);
                Set("storyModeSession", session);
                Set("storyModeContent", content);
                Invoke("CreateDailyScreen");
                Invoke("RefreshStoryScheduleUi", -1, 0);

                var selectedPlayers =
                    (LovePlusStoryScheduleIconPlayer[])Get("storySlotIconPlayers");
                var nextPlayers =
                    (LovePlusStoryScheduleIconPlayer[])Get("storySlotNextIconPlayers");
                var selectedFace = selectedPlayers[rinko.slot.Slot].transform
                    .Find("Event Face")?.GetComponent<Image>();
                var nextFace = nextPlayers[rinko.slot.Slot].transform
                    .Find("Event Face")?.GetComponent<Image>();
                Require(
                    nextFace != null && nextFace.gameObject.activeSelf &&
                    nextFace.sprite != null &&
                    nextFace.sprite.name == "Scd_TimeLine_FaceIcon_Q",
                    "An unselected first-appearance candidate must retain its original +0xe8 question marker");
                Require(
                    selectedFace != null && !selectedFace.gameObject.activeSelf,
                    "A candidate without an event must not borrow the neighbouring marker");

                session.CommitCandidate(rinko.slot.Slot, rinko.index);
                Invoke("RefreshStoryScheduleUi", -1, 0);
                var faceRect = (RectTransform)selectedFace.transform;
                var iconRect = (RectTransform)selectedPlayers[rinko.slot.Slot].transform;
                Require(
                    selectedFace.gameObject.activeSelf &&
                    selectedFace.sprite != null &&
                    selectedFace.sprite.name == "Scd_TimeLine_FaceIcon_Q",
                    "The selected first-appearance action must retain Q while its real heroine remains Rinko");
                Require(
                    faceRect.anchoredPosition == new Vector2(8f, -9f) &&
                    faceRect.sizeDelta == new Vector2(16.5f, 18f) &&
                    Mathf.Abs(faceRect.anchoredPosition.x) + faceRect.sizeDelta.x * 0.5f <=
                        iconRect.sizeDelta.x * 0.5f &&
                    Mathf.Abs(faceRect.anchoredPosition.y) + faceRect.sizeDelta.y * 0.5f <=
                        iconRect.sizeDelta.y * 0.5f,
                    "The marker must be smaller than and fully contained inside its action icon");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static void VerifyInitialScheduleCanConfirm(bool partiallySelected)
        {
            var root = new GameObject("Initial Schedule Regression");
            root.SetActive(false);
            try
            {
                var bootstrap = root.AddComponent<LovePlusDemoBootstrap>();
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                void Set(string name, object value) => typeof(LovePlusDemoBootstrap)
                    .GetField(name, flags).SetValue(bootstrap, value);
                object Get(string name) => typeof(LovePlusDemoBootstrap)
                    .GetField(name, flags).GetValue(bootstrap);
                void Invoke(string name, params object[] args) => typeof(LovePlusDemoBootstrap)
                    .GetMethod(name, flags).Invoke(bootstrap, args);
                var canvasObject = new GameObject("Canvas", typeof(Canvas));
                canvasObject.transform.SetParent(root.transform, false);
                Set("canvas", canvasObject.GetComponent<Canvas>());
                Set("safeAreaRoot", CreateHost("Safe Area", canvasObject.transform).transform);
                Set("uiFont", LovePlus.Content.LovePlusResources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular"));
                var content = new LovePlusScheduleContent(
                    new[] { CreateScheduleAction(0x0b), CreateScheduleAction(0x07) },
                    Array.Empty<LovePlusStoryEventCondition>());
                // Isolated, never saved: do not read or modify the user's slots.
                var persistent = new LovePlusPersistentSession(new LovePlusJsonSaveStore(
                    Path.Combine(Path.GetTempPath(), "loveplus-schedule-" + Guid.NewGuid().ToString("N"))));
                var session = new LovePlusStoryModeSession(persistent.Progression,
                    persistent.ScenarioState, persistent.StoryMode, content);
                session.BeginOpening();
                var schedule = session.CompleteOpeningAndBuildSchedule(0);
                if (partiallySelected)
                {
                    session.CommitCandidate(1, 1);
                }
                Set("persistentSession", persistent);
                Set("storyModeSession", session);
                Set("storyModeContent", content);
                Invoke("CreateDailyScreen");
                Invoke("RefreshStoryScheduleUi", -1, 0);
                var confirm = (Button)Get("storyScheduleConfirmButton");
                Require(confirm.interactable,
                    "Initial four displayed schedules must enable Decide without moving a carousel");
                Require(schedule.Slots.All(slot => slot.CommittedIndex ==
                        (partiallySelected && slot.Slot == 1 ? 1 : 0)),
                    "Initial displayed candidates must be the actual selected candidates");
                Invoke("RefreshStoryScheduleUi", -1, 0);
                Require(schedule.Slots[1].CommittedIndex == (partiallySelected ? 1 : 0),
                    "Reopening/refreshing planning must preserve an explicit selection");
                session.ConfirmSchedule();
                Require(persistent.StoryMode.Phase == LovePlusStoryModePhase.ReadyToExecute,
                    "Displayed default choices must pass real schedule confirmation");
                Invoke("RefreshStoryScheduleUi", -1, 0);
                Require(!confirm.interactable, "Execution must not allow a second confirmation");
                Require(session.ExecuteNextSlot().Slot == 0,
                    "Confirmed defaults must start the first scheduled action");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static LovePlusNormalActionDefinition CreateScheduleAction(byte category)
        {
            return new LovePlusNormalActionDefinition("default-" + category, "日程",
                new LovePlusScheduleAction(category), Array.Empty<int>(), new[] { 0, 1, 2, 3 },
                new[] { 100, 0, 0, 0, 0 },
                Enumerable.Range(0, 5).Select(_ => (IReadOnlyList<int>)new[] { 1, 0, 0, 0 }).ToArray(),
                LovePlusStoryContentStatus.Verified, "initial schedule regression fixture");
        }

        private static void VerifySchedulePageFidelity()
        {
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Static;
            var type = typeof(LovePlusDemoBootstrap);
            float Constant(string name)
            {
                var field = type.GetField(name, flags);
                return field != null
                    ? Convert.ToSingle(field.GetRawConstantValue())
                    : float.NaN;
            }

            Require(
                Mathf.Approximately(Constant("ScheduleHeaderHeight"), 22f),
                "Schedule header was not reduced by eight pixels");
            Require(
                Mathf.Approximately(Constant("ScheduleRowWidth"), 224f) &&
                Mathf.Approximately(Constant("ScheduleRowHeight"), 60f) &&
                Mathf.Approximately(Constant("ScheduleRowGap"), 3f),
                "Schedule rows do not retain native 224x60 art with the shared 3px gap");
            Require(
                Mathf.Approximately(Constant("ScheduleFooterTabWidth"), 72f) &&
                Mathf.Approximately(Constant("ScheduleFooterTabHeight"), 27f) &&
                Mathf.Approximately(
                    Constant("ScheduleFooterTabWidth") / 80f,
                    Constant("ScheduleFooterTabHeight") / 30f) &&
                Mathf.Approximately(Constant("ScheduleFooterGlyphCoverWidth"), 36f) &&
                Mathf.Approximately(Constant("ScheduleFooterGlyphCoverHeight"), 15f) &&
                Mathf.Approximately(Constant("ScheduleFooterLabelFontSize"), 10f),
                "Schedule footer tabs are not compact native-aspect plates");
            var footerGlyphCenter = type.GetMethod(
                "ScheduleFooterGlyphCenter", flags);
            Require(
                footerGlyphCenter != null &&
                (Vector2)footerGlyphCenter.Invoke(null, new object[] { true }) ==
                new Vector2(-5.4f, 0.9f) &&
                (Vector2)footerGlyphCenter.Invoke(null, new object[] { false }) ==
                new Vector2(5.4f, 0.9f),
                "Schedule footer labels do not use symmetric text placement");
            Require(
                Mathf.Approximately(Constant("StoryAbilityMeterWidth"), 116f) &&
                Mathf.Approximately(Constant("StoryAbilityMeterHeight"), 38f) &&
                Mathf.Approximately(Constant("StoryAbilityMeterScale"), 1f) &&
                Mathf.Approximately(Constant("StoryAbilityGridGap"), 0f) &&
                Mathf.Approximately(Constant("StoryAbilityPanelWidth"), 232f) &&
                Mathf.Approximately(Constant("StoryAbilityPanelHeight"), 84f) &&
                Mathf.Approximately(
                    Constant("StoryAbilityPanelVerticalPadding"), 4f) &&
                Mathf.Approximately(Constant("StoryAbilityBlockTopPadding"), 36f) &&
                Mathf.Approximately(Constant("StoryAbilityBorderThickness"), 2f) &&
                Mathf.Approximately(Constant("StoryAbilityBorderRed"), 169f) &&
                Mathf.Approximately(Constant("StoryAbilityBorderGreen"), 169f) &&
                Mathf.Approximately(Constant("StoryAbilityBorderBlue"), 169f),
                "Ability meters do not use the bordered 2x2 card geometry");
            Require(
                Mathf.Approximately(Constant("StoryAbilityIconSize"), 30f) &&
                Mathf.Approximately(Constant("StoryAbilityIconX"), -37f) &&
                Mathf.Approximately(Constant("StoryAbilityIconY"), 0f) &&
                Mathf.Approximately(Constant("StoryAbilityTrackCenterX"), 17f) &&
                Mathf.Approximately(Constant("StoryAbilityTrackCenterY"), 5.5f) &&
                Mathf.Approximately(Constant("StoryAbilityTrackWidth"), 70f) &&
                Mathf.Approximately(Constant("StoryAbilityTrackBorderHeight"), 7f) &&
                Mathf.Approximately(Constant("StoryAbilityTrackHeight"), 4f),
                "Ability icon and gauge do not fit their compact card columns");
            Require(
                Mathf.Approximately(Constant("StoryAbilityHeartRowCenterX"), 17f) &&
                Mathf.Approximately(Constant("StoryAbilityHeartRowCenterY"), -5.5f) &&
                Mathf.Approximately(Constant("StoryAbilityHeartRowWidth"), 70f) &&
                Mathf.Approximately(Constant("StoryAbilityHeartRowHeight"), 7f) &&
                Mathf.Approximately(Constant("StoryAbilityHeartWidth"), 8f) &&
                Mathf.Approximately(Constant("StoryAbilityHeartHeight"), 7f) &&
                Mathf.Approximately(Constant("StoryAbilityFirstHeartCenterX"), -27.5f) &&
                Mathf.Approximately(Constant("AbilityHeartCount"), 6f),
                "Each ability must instantiate six original heart parts below the gauge");
            Require(
                Mathf.Approximately(Constant("StoryAbilityIndicatorX"), 34.3f) &&
                Mathf.Approximately(Constant("StoryAbilityIndicatorY"), 13.5f) &&
                Mathf.Approximately(Constant("StoryAbilityIndicatorScale"), 0.6f) &&
                Mathf.Approximately(
                    Constant("StoryAbilityTrackCenterX") +
                    Constant("StoryAbilityTrackWidth") * 0.5f -
                    (Constant("StoryAbilityIndicatorX") +
                    54f * Constant("StoryAbilityIndicatorScale") * 0.5f),
                    1.5f) &&
                Mathf.Abs(
                    Constant("StoryAbilityIndicatorY") -
                    14f * Constant("StoryAbilityIndicatorScale") * 0.5f -
                    (Constant("StoryAbilityTrackCenterY") +
                    Constant("StoryAbilityTrackBorderHeight") * 0.5f) -
                    0.3f) < 0.001f,
                "Ability UP/DOWN marker is not padded against the card edge");
            Require(
                Mathf.Approximately(
                    Constant("StoryAbilityMeterHeight") -
                    Constant("StoryAbilityIconSize"),
                    8f) &&
                Mathf.Approximately(
                    Constant("StoryAbilityPanelHeight") -
                    Constant("StoryAbilityMeterHeight") * 2f,
                    Constant("StoryAbilityPanelVerticalPadding") * 2f),
                "Ability rows are not vertically compact");
            Require(
                Mathf.Approximately(
                    Constant("StoryAbilityIconX") -
                    Constant("StoryAbilityIconSize") * 0.5f +
                    Constant("StoryAbilityMeterWidth") * 0.5f,
                    6f) &&
                Mathf.Approximately(
                    Constant("StoryAbilityMeterWidth") * 0.5f -
                    (Constant("StoryAbilityTrackCenterX") +
                    Constant("StoryAbilityTrackWidth") * 0.5f),
                    6f) &&
                Mathf.Approximately(
                    Constant("StoryAbilityTrackCenterX") -
                    Constant("StoryAbilityTrackWidth") * 0.5f -
                    (Constant("StoryAbilityIconX") +
                    Constant("StoryAbilityIconSize") * 0.5f),
                    4f),
                "Ability columns do not have balanced outer and inner padding");
            Require(
                Mathf.Approximately(
                    Constant("StoryAbilityHeartRowCenterX") +
                    Constant("StoryAbilityFirstHeartCenterX") +
                    (Constant("AbilityHeartCount") - 1f) * Constant("StoryAbilityHeartStep") * 0.5f,
                    Constant("StoryAbilityTrackCenterX")),
                "The six-heart row is not centred below the gauge");
            Require(
                Constant("StoryAbilityMeterHeight") * 0.5f +
                Constant("StoryAbilityIndicatorY") +
                12f * Constant("StoryAbilityIndicatorScale") <=
                Constant("StoryAbilityPanelHeight") * 0.5f,
                "Ability UP/DOWN marker escapes the unified panel");
            Require(
                Mathf.Approximately(
                    Constant("StoryAbilityTrackCenterY") +
                    Constant("StoryAbilityTrackBorderHeight") * 0.5f +
                    Constant("StoryAbilityHeartRowCenterY") -
                    Constant("StoryAbilityHeartHeight") * 0.5f,
                    0f),
                "The gauge and heart row are not centred against the icon");
            Require(
                Mathf.Approximately(
                    (240f -
                    (Constant("StoryAbilityMeterWidth") * 2f +
                    Constant("StoryAbilityGridGap"))) * 0.5f,
                    4f),
                "The 2x2 ability grid does not preserve four-pixel side padding");
            var roundedRectType = type.Assembly.GetType(
                "LovePlus.Demo.LovePlusRoundedRectGraphic");
            Require(
                Mathf.Approximately(Constant("StoryAbilityCornerRadius"), 6f) &&
                Mathf.Approximately(Constant("StoryAbilityInnerCornerRadius"), 4f) &&
                roundedRectType != null &&
                typeof(MaskableGraphic).IsAssignableFrom(
                    roundedRectType),
                "Ability cards do not use crisp nested rounded geometry");
            var markerRoot = new GameObject(
                "Ability Marker Smoke Test", typeof(RectTransform));
            try
            {
                var marker = markerRoot.AddComponent<LovePlusScheduleUpIndicator>();
                marker.SetDirection(true);
                var markerText = markerRoot.GetComponentInChildren<Text>(true);
                Require(
                    markerText != null && markerText.text == "UP" &&
                    markerText.font != null &&
                    markerText.verticalOverflow == VerticalWrapMode.Overflow,
                    "Ability UP/DOWN marker text is missing or clipped");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(markerRoot);
            }
            var abilityIcons = new[]
            {
                LovePlus.Content.LovePlusResources.Load<Sprite>(
                    "LovePlusDemo/UI/Schedule/B_M_Spot_Sel_Status_Mv"),
                LovePlus.Content.LovePlusResources.Load<Sprite>(
                    "LovePlusDemo/UI/Schedule/B_M_Spot_Sel_Status_Kw"),
                LovePlus.Content.LovePlusResources.Load<Sprite>(
                    "LovePlusDemo/UI/Schedule/B_M_Spot_Sel_Status_Sn"),
                LovePlus.Content.LovePlusResources.Load<Sprite>(
                    "LovePlusDemo/UI/Schedule/B_M_Spot_Sel_Status_Cm")
            };
            Require(
                abilityIcons.All(icon =>
                    icon != null &&
                    icon.texture.width == 40 &&
                    icon.texture.height == 40),
                "The supplied 40x40 ability status icons are missing");
            Require(
                Shader.Find("LovePlus/UI Alpha Tint") != null,
                "Ability icon/heart alpha-tint shader is missing");
            Require(
                LovePlus.Content.LovePlusResources.Load<AudioClip>(
                    "LovePlusDemo/Audio/Title/SAR_SE_SYS_CURSOL") != null &&
                LovePlus.Content.LovePlusResources.Load<AudioClip>(
                    "LovePlusDemo/Audio/Myroom/SAR_SE_SYS_KETTEI") != null &&
                LovePlus.Content.LovePlusResources.Load<AudioClip>(
                    "LovePlusDemo/Audio/FileSelect/SAR_SE_SYS_CANCEL") != null,
                "Schedule's code.bin CURSOL/KETTEI/CANCEL system sounds are missing");
            var footerTabs = new[]
            {
                LovePlus.Content.LovePlusResources.Load<Sprite>(
                    "LovePlusDemo/UI/Myroom/common_modoru_RGBA4"),
                LovePlus.Content.LovePlusResources.Load<Sprite>(
                    "LovePlusDemo/UI/Schedule/C_Com_icon_Confirm")
            };
            Require(
                footerTabs.All(tab =>
                    tab != null &&
                    tab.texture.width == 80 &&
                    tab.texture.height == 30),
                "Schedule footer does not use two original 80x30 backgrounds");
        }

        private static void VerifyScheduleCarouselOrder()
        {
            Require(
                LovePlusScheduleCarousel.ResolveCandidateIndices(3, 0)
                    .SequenceEqual(new[] { -1, 2, 0, 1, -1 }),
                "three-choice carousel is not C A B");
            Require(
                LovePlusScheduleCarousel.ResolveCandidateIndices(3, 1)
                    .SequenceEqual(new[] { -1, 0, 1, 2, -1 }),
                "three-choice left move is not A B C");
            Require(
                LovePlusScheduleCarousel.ResolveCandidateIndices(4, 0)
                    .SequenceEqual(new[] { -1, 3, 0, 1, 2 }) &&
                LovePlusScheduleCarousel.ResolveCandidateIndices(4, 1)
                    .SequenceEqual(new[] { -1, 0, 1, 2, 3 }),
                "four-choice carousel does not keep its unique C A B D ordering");
            Require(
                LovePlusScheduleCarousel.ResolveCandidateIndices(5, 0)
                    .SequenceEqual(new[] { 3, 4, 0, 1, 2 }) &&
                LovePlusScheduleCarousel.ResolveCandidateIndices(5, 1)
                    .SequenceEqual(new[] { 4, 0, 1, 2, 3 }),
                "five-choice carousel does not rotate E C A B D to C A B D E");

            var root = new GameObject("Schedule Carousel Test", typeof(RectTransform));
            try
            {
                var carousel = root.AddComponent<LovePlusScheduleCarousel>();
                var rects = new RectTransform[LovePlusScheduleCarousel.VisualSlotCount];
                for (var index = 0; index < rects.Length; index++)
                {
                    var slot = new GameObject(
                        $"Slot {index}", typeof(RectTransform), typeof(CanvasGroup));
                    slot.transform.SetParent(root.transform, false);
                    rects[index] = (RectTransform)slot.transform;
                    rects[index].anchoredPosition = new Vector2(index * 10f, 0f);
                    carousel.Register(index, rects[index], slot.GetComponent<CanvasGroup>());
                }
                carousel.SetVisibleSlots(new[] { 0, 1, 2, 3, 4 });
                carousel.Play(1);
                Require(
                    rects[1].anchoredPosition == new Vector2(20f, 0f) &&
                    rects[2].anchoredPosition == new Vector2(30f, 0f),
                    "left arrow does not begin with A moving left and B moving to center");
                carousel.Advance(LovePlusScheduleCarousel.TransitionDuration);
                Require(
                    rects.Select((rect, index) =>
                            rect.anchoredPosition == new Vector2(index * 10f, 0f))
                        .All(value => value),
                    "Schedule carousel does not settle into its new visual slots");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static void VerifyOriginalMainMenuGeometry()
        {
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Static;
            var type = typeof(LovePlusDemoBootstrap);
            var spacing = (float)type.GetField("MyroomMainBarSpacing", flags)
                .GetRawConstantValue();
            var circleSize = (float)type.GetField("MyroomMainBarCircleSize", flags)
                .GetRawConstantValue();
            var contentScale = (float)type.GetField("MyroomMainBarContentScale", flags)
                .GetRawConstantValue();
            var exitSpeed = (float)type.GetField("MyroomMainMenuExitSpeed", flags)
                .GetRawConstantValue();
            Require(
                Mathf.Approximately(spacing, 50f),
                "Myroom main-menu pitch must use the requested 50-unit layout.");
            Require(
                Mathf.Approximately(circleSize, 60f),
                "Myroom main-menu circle does not use the original 60px geometry");
            Require(
                Mathf.Approximately(contentScale, 0.86f) &&
                Mathf.Approximately(exitSpeed, 1.2f),
                "Myroom menu content is not reduced or its exit is not accelerated");
            Require(
                LovePlus.Content.LovePlusResources.Load<Sprite>(
                    "LovePlusDemo/UI/Myroom/main_icon_plus_RGBA4_NEW") != null,
                "original Myroom main-menu decoration is missing");
            Require(
                LovePlus.Content.LovePlusResources.Load<AudioClip>(
                    "LovePlusDemo/Audio/Myroom/SAR_SE_SYS_KETTEI") != null,
                "original 0x0100031A Myroom confirmation sound is missing");
        }

        private static void VerifyCompactIconInteraction()
        {
            var root = new GameObject("Icon Animator Test", typeof(RectTransform));
            try
            {
                var icon = new GameObject("main_anm_btn04_0", typeof(RectTransform));
                icon.transform.SetParent(root.transform, false);
                var rect = (RectTransform)icon.transform;
                rect.localScale = Vector3.one;
                var confirmed = 0;
                var animator = root.AddComponent<LovePlusMyroomButtonAnimator>();
                animator.Initialize(
                    "main_pts_btn04_0_tag",
                    () => confirmed++,
                    pressOnly: true);
                animator.RegisterPane(icon.name, rect, null);

                animator.OnPointerDown(null);
                Require(
                    animator.PressOnlyInteraction &&
                    rect.localScale == new Vector3(1.2f, 1.2f, 1f),
                    "compact Myroom icon does not enlarge while held");
                animator.OnPointerUp(null);
                Require(
                    rect.localScale == Vector3.one,
                    "compact Myroom icon does not restore on release");
                animator.OnPointerDown(null);
                animator.OnPointerExit(null);
                Require(
                    rect.localScale == Vector3.one,
                    "compact Myroom icon does not restore after pointer exit");
                animator.OnPointerDown(null);
                animator.OnPointerClick(null);
                Require(
                    confirmed == 1 && rect.localScale == Vector3.one,
                    "compact Myroom icon does not restore before confirming");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static void VerifyCollectiveMenuExit()
        {
            var root = new GameObject("Collective Exit Test", typeof(RectTransform));
            try
            {
                var transition = new LovePlusMyroomMenuTransition();
                var animators = new LovePlusMyroomButtonAnimator[11];
                for (var index = 0; index < 3; index++)
                {
                    var button = $"btn{index:00}";
                    animators[index] = CreateAnimationProbe(
                        root.transform,
                        $"main_pts_{button}_0_tag",
                        $"main_anm_{button}_0");
                    transition.RegisterMainBar(animators[index]);
                }

                var compactButtons = new[]
                {
                    "btn04", "btn05", "btn06", "btn07",
                    "btn09", "btn11", "btn10", "btn08"
                };
                for (var index = 0; index < compactButtons.Length; index++)
                {
                    var button = compactButtons[index];
                    var animatorIndex = index + 3;
                    animators[animatorIndex] = CreateAnimationProbe(
                        root.transform,
                        $"main_pts_{button}_0_tag",
                        $"main_anm_{button}_0");
                    transition.RegisterCompactIcon(animators[animatorIndex]);
                }

                // Telephone is commonly disabled in the original room, but
                // its gray bar must still leave with the other two bars.
                animators[2].Interactable = false;

                var completed = 0;
                Require(
                    transition.Play(() => completed++),
                    "collective Myroom exit could not start");
                Require(
                    transition.IsPlaying && completed == 0 &&
                    animators.Take(3).All(animator => animator.IsPlaying) &&
                    animators.Skip(3).All(animator => !animator.gameObject.activeSelf),
                    "primary bars do not exit while compact icons hide immediately");

                animators[0].Advance(1f);
                Require(
                    completed == 0 && transition.IsPlaying,
                    "collective exit completes before the second and third bars");
                animators[1].Advance(1f);
                Require(
                    completed == 0 && transition.IsPlaying,
                    "collective exit completes before the third bar");
                animators[2].Advance(1f);
                Require(
                    completed == 1 && !transition.IsPlaying,
                    "collective exit does not complete after all three bars");

                transition.Reset();
                Require(
                    !transition.IsPlaying &&
                    animators.Where((_, index) => index != 2)
                        .All(animator => !animator.IsPlaying),
                    "collective Myroom exit does not reset cleanly");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static void VerifyTelephoneRing()
        {
            var root = new GameObject("Telephone Ring Test", typeof(RectTransform));
            var holder = new GameObject("Telephone Builder"); holder.SetActive(false);
            try
            {
                var host = holder.AddComponent<LovePlusDemoBootstrap>();
                typeof(LovePlusDemoBootstrap).GetMethod("CreateLoverHomeTelephoneBar", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(host, new object[] { root.transform, Vector2.zero });
                var item = root.GetComponentInChildren<LovePlusIconMenuItem>();
                var notice = item.GetComponent<LovePlusHomeMenuNotification>();
                Require(item.Label.text == "电 话" && item.IconTransform.GetComponent<LovePlusHighDefinitionUiRawImage>().texture != null,
                    "Telephone must use the shared component and mapped icon.");
                notice.Attention = true;
                foreach (var angle in new[] { 10f, 0f, -10f, 0f, 10f })
                {
                    notice.Advance(5f / (60f * LovePlusHomeMenuNotification.ShakeSpeed));
                    Require(Mathf.Abs(Mathf.DeltaAngle(item.IconTransform.localEulerAngles.z, angle)) < .02f,
                        "Telephone ring diverged from original act03.");
                }
                notice.OnPointerDown(null); notice.OnPointerExit(null); notice.OnPointerUp(null);
                Require(notice.IsPlaying, "Cancelled press lost the pending ring.");
                item.interactable = false; notice.Advance(0);
                Require(!notice.IsPlaying && Mathf.Abs(Mathf.DeltaAngle(item.IconTransform.localEulerAngles.z, 0)) < .02f,
                    "Disabled telephone retained rotation.");
                VerifyRoomMenuTint(item, false);
                item.interactable = true;
                Require(notice.IsPlaying, "Re-enabled phone lost its ring.");
                VerifyRoomMenuTint(item, true);
                var animator = root.GetComponentInChildren<LovePlusMyroomButtonAnimator>();
                var exits = 0;
                Require(animator.PlayExitForTransition(() => exits++), "Shared telephone blocked original collective exit.");
                animator.Advance(1);
                Require(exits == 1, "Shared telephone departure did not complete.");
                animator.ResetVisual();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root); UnityEngine.Object.DestroyImmediate(holder);
            }
        }

        private static void VerifyPrimaryReleaseRestores()
        {
            var eventSystemObject = new GameObject(
                "Primary Release Event System", typeof(EventSystem));
            var root = new GameObject("Primary Release Test", typeof(RectTransform));
            try
            {
                var touch = new GameObject("Touch", typeof(RectTransform));
                touch.transform.SetParent(root.transform, false);
                var pane = new GameObject(
                    "main_anm_btn00_0", typeof(RectTransform));
                pane.transform.SetParent(root.transform, false);
                var circle = new GameObject(
                    "main_pic_btn00_3", typeof(RectTransform), typeof(Image));
                circle.transform.SetParent(pane.transform, false);
                var circleImage = circle.GetComponent<Image>();
                var normalSprite = LovePlus.Content.LovePlusResources.Load<Sprite>(
                    "LovePlusDemo/UI/Myroom/main_flame01_RGBA4");
                var pressedSprite = LovePlus.Content.LovePlusResources.Load<Sprite>(
                    "LovePlusDemo/UI/Myroom/main_flame02_RGBA4");
                circleImage.sprite = normalSprite;
                var animator = root.AddComponent<LovePlusMyroomButtonAnimator>();
                animator.Initialize("main_pts_btn00_0_tag", null);
                animator.RegisterPane(pane.name, (RectTransform)pane.transform, null);
                animator.RegisterPane(
                    circle.name, (RectTransform)circle.transform, circleImage);
                animator.RegisterTexture("main_flame01_RGBA4", normalSprite);
                animator.RegisterTexture("main_flame02_RGBA4", pressedSprite);
                var pointer = new PointerEventData(eventSystemObject.GetComponent<EventSystem>())
                {
                    pointerCurrentRaycast = new RaycastResult { gameObject = touch }
                };

                animator.OnPointerDown(pointer);
                Require(animator.IsPlaying, "primary press act did not start");
                animator.Advance(1f / 60f);
                Require(
                    circleImage.sprite == pressedSprite,
                    "schedule press did not apply its cyan CLTP sprite");
                animator.OnPointerExit(pointer);
                animator.OnPointerUp(pointer);
                Require(
                    !animator.IsPlaying && circleImage.sprite == normalSprite,
                    "schedule CLTP sprite remains cyan after drag and release");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(eventSystemObject);
            }
        }

        private static LovePlusMyroomButtonAnimator CreateAnimationProbe(
            Transform parent,
            string animationBase,
            string paneName)
        {
            var host = new GameObject(animationBase, typeof(RectTransform));
            host.transform.SetParent(parent, false);
            var pane = new GameObject(paneName, typeof(RectTransform));
            pane.transform.SetParent(host.transform, false);
            var animator = host.AddComponent<LovePlusMyroomButtonAnimator>();
            animator.Initialize(animationBase, null);
            animator.RegisterPane(paneName, (RectTransform)pane.transform, null);
            return animator;
        }

        private static void VerifySaveDialog()
        {
            foreach (var resource in new[]
                     {
                         "C_Com_Win01",
                         "C_Com_Win_Btn_No_Off",
                         "C_Com_Win_Btn_No_Press",
                         "C_Com_Win_Btn_Yes_Off",
                         "C_Com_Win_Btn_Yes_Press",
                         "C_Com_Win01_Obj01"
                     })
            {
                Require(
                    LovePlus.Content.LovePlusResources.Load<Sprite>("LovePlusDemo/UI/SysPopup/" + resource) != null,
                    $"Package_05249 SysPopup texture is missing: {resource}");
            }

            GameObject canvas = null;
            GameObject componentHost = null;
            try
            {
                canvas = new GameObject("Myroom Save Test Canvas", typeof(Canvas));
                var content = CreateHost("Test Room Content", canvas.transform);
                var topBar = CreateHost("Test Room Top Bar", canvas.transform);
                var statusBar = CreateHost("Test Room Status Bar", canvas.transform);
                componentHost = new GameObject("Myroom Save Test Host");
                var saves = 0;
                var titleReturns = 0;
                var sounds = new List<uint>();
                var dialog = componentHost.AddComponent<LovePlusMyroomSaveDialog>();
                var font = LovePlus.Content.LovePlusResources.Load<Font>(
                    "LovePlusDemo/Fonts/NotoSansCJKjp-Regular") ??
                    Resources.GetBuiltinResource<Font>("Arial.ttf");
                dialog.Initialize(
                    canvas.transform,
                    font,
                    () =>
                    {
                        saves++;
                        return true;
                    },
                    () => titleReturns++,
                    sounds.Add,
                    content,
                    topBar,
                    statusBar);

                var window = RequireTransform(canvas, "Myroom Save Window")
                    .GetComponent<LovePlusInformationDialog>();
                var noButton = RequireTransform(canvas, "Myroom Save No Button")
                    .GetComponent<LovePlusStandardButton>();
                var yesButton = RequireTransform(canvas, "Myroom Save Yes Button")
                    .GetComponent<LovePlusStandardButton>();
                var indicator = RequireTransform(canvas, "Myroom Save Indicator")
                    .GetComponent<LovePlusLoadingSpinner>();
                Require(window != null && indicator != null &&
                    window.rectTransform.sizeDelta == LovePlusInformationDialog.ReferenceSize &&
                    window.CancelButton == noButton && window.ConfirmButton == yesButton &&
                    window.MessageLabel.fontSize == 12 && noButton.Label.fontSize == 12 && yesButton.Label.fontSize == 12,
                    "Save popup must use the public information dialog and its common actions/loading indicator");

                dialog.Show();
                Require(
                    dialog.Stage == LovePlusMyroomSaveDialogStage.SaveConfirmation &&
                    dialog.IsVisible &&
                    !content.activeSelf && !topBar.activeSelf && !statusBar.activeSelf &&
                    RequireTransform(canvas, "Myroom Save Message")
                        .GetComponent<Text>().text == "要保存存档吗？" &&
                    RequireTransform(canvas, "Myroom Save Message")
                        .GetComponent<Text>().fontStyle == FontStyle.Normal,
                    "first save prompt does not hide room chrome or show its question");
                ExecuteEvents.Execute(noButton.gameObject, new PointerEventData(null), ExecuteEvents.pointerDownHandler);
                Require(sounds.SequenceEqual(new[] { 0x01000319u }), "SysPopup No press must play CURSOL");
                noButton.onClick.Invoke();
                Require(sounds.SequenceEqual(new[] { 0x01000319u, 0x0100031au }), "SysPopup No must accept with KETTEI");
                Require(
                    !dialog.IsVisible && content.activeSelf && topBar.activeSelf &&
                    statusBar.activeSelf && saves == 0,
                    "cancelling the first prompt does not restore Myroom");

                dialog.Show();
                ExecuteEvents.Execute(yesButton.gameObject, new PointerEventData(null), ExecuteEvents.pointerDownHandler);
                yesButton.onClick.Invoke();
                Require(sounds.SequenceEqual(new[] { 0x01000319u, 0x0100031au, 0x01000319u, 0x0100031au }),
                    "SysPopup Yes must play CURSOL and accept with KETTEI");
                Require(
                    dialog.Stage == LovePlusMyroomSaveDialogStage.ReturnConfirmation &&
                    RequireTransform(canvas, "Myroom Save Message")
                        .GetComponent<Text>().text.Contains("返回标题画面"),
                    "second prompt does not ask whether to return to Title");
                noButton.onClick.Invoke();
                Require(
                    !dialog.IsVisible && saves == 1 && titleReturns == 0 &&
                    content.activeSelf,
                    "save-and-stay path does not persist and restore Myroom");

                dialog.Show();
                yesButton.onClick.Invoke();
                yesButton.onClick.Invoke();
                Require(
                    !dialog.IsVisible && saves == 2 && titleReturns == 1,
                    "save-and-return path does not persist before returning to Title");
                var confirmed = 0; var cancelled = 0;
                dialog.ShowConfirmation("进入 Skip 模式吗？", () => confirmed++, () => cancelled++);
                noButton.onClick.Invoke(); noButton.onClick.Invoke();
                Require(confirmed == 0 && cancelled == 1 && saves == 2 && !dialog.IsVisible && content.activeSelf,
                    "Reusable confirmation cancel changed save state or fired twice.");
                dialog.ShowConfirmation("进入 Skip 模式吗？", () => confirmed++);
                yesButton.onClick.Invoke(); yesButton.onClick.Invoke();
                Require(confirmed == 1 && saves == 2 && !dialog.IsVisible && content.activeSelf,
                    "Reusable confirmation did not release its hosts/callback before dispatch.");
                dialog.ShowConfirmation("取消旧请求", () => confirmed++);
                dialog.HideImmediately();
                dialog.Show(); noButton.onClick.Invoke();
                Require(confirmed == 1 && saves == 2, "A stale external confirmation leaked into the save flow.");
            }
            finally
            {
                if (componentHost != null)
                {
                    UnityEngine.Object.DestroyImmediate(componentHost);
                }
                if (canvas != null)
                {
                    UnityEngine.Object.DestroyImmediate(canvas);
                }
            }
        }

        private static GameObject CreateHost(string name, Transform parent)
        {
            var result = new GameObject(name, typeof(RectTransform));
            result.transform.SetParent(parent, false);
            return result;
        }

        private static Transform RequireTransform(GameObject root, string name)
        {
            var result = root.GetComponentsInChildren<Transform>(true)
                .FirstOrDefault(value => value.name == name);
            return result ?? throw new UnityException($"Missing transform: {name}");
        }

        private static void Require(bool condition, string message)
        {
            if (!condition)
            {
                throw new UnityException(message);
            }
        }
    }
}
