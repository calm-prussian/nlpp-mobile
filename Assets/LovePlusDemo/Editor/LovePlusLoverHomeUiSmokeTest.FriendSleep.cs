using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static bool testFriendSleepTransition;
        private static string friendSleepSource;
        private static byte[] friendSleepSourceBytes;
        private static int friendSleepDay;
        private static Sprite friendSleepNightSprite;
        private static bool friendSleepPressed, friendSleepHelpAccepted, friendSleepDarkened, friendSleepCovered, friendSleepRevealed;
        private static bool testRtmSleepTransition, rtmSleepPressed, rtmSleepCovered;
        private static uint rtmSleepDay;
        private static DateTime rtmSleepClock;
        private static bool testFriendRoomAudio;
        private static readonly List<uint> friendRoomAudioCues = new List<uint>();
        private static long friendRoomAudioSaveRevision;
        private static double friendRoomAudioQuietUntil;
        private static Action friendRoomAudioRelease;

        public static void RunFriendRoomAudioFromCommandLine()
        {
            friendSleepSource = Environment.GetEnvironmentVariable("LOVEPLUS_FRIEND_SLEEP_ENTRY_SAVE") ??
                Path.Combine("build", "qa-nene-parity-20261111", "unity-day01-after-save.json");
            Require(File.Exists(friendSleepSource), "A completed Friend day save is required.");
            testFriendRoomAudio = true;
            Run(false);
        }

        private static void InitializeFriendRoomAudio(LovePlusPersistentSession persistent)
        {
            deadline = EditorApplication.timeSinceStartup + 90;
            LoadSleepFixture(persistent, File.ReadAllBytes(friendSleepSource));
            Require(persistent.StoryMode.Phase == LovePlusStoryModePhase.DayComplete,
                "The Friend fixture must be at the Sleep boundary.");
            Call("ShowRoom");
            Get<UnityScenarioAudioSink>("audioPresentation").PlaybackStarted += (bus, entry) =>
            {
                if (bus == ScenarioAudioBus.SoundEffect)
                    friendRoomAudioCues.Add(entry.selector);
            };
        }

        private static void TickFriendRoomAudio(LovePlusPersistentSession persistent)
        {
            const uint cursor = 0x01000319u, confirm = 0x0100031au, cancel = 0x0100031bu;
            var now = EditorApplication.timeSinceStartup;
            if (friendRoomAudioRelease != null)
            {
                if (now < friendRoomAudioQuietUntil) return;
                var release = friendRoomAudioRelease;
                friendRoomAudioRelease = null;
                release();
                // These three cues share a one-voice archive player. Give the
                // previous confirm/return time to finish before the next press.
                friendRoomAudioQuietUntil = now + 1.65;
                return;
            }
            if (now < friendRoomAudioQuietUntil) return;
            void Hold(Action release)
            {
                friendRoomAudioRelease = release;
                friendRoomAudioQuietUntil = now + .36;
            }

            var canvas = Get<Canvas>("canvas");
            var room = Get<GameObject>("roomRoot");
            var todo = Get<GameObject>("todoRoot");
            var mail = Get<LovePlusFriendMailUi>("friendMailUi");
            if (Get<LovePlusMyroomMenuTransition>("roomMenuTransition").IsPlaying) return;
            switch (stage)
            {
                case 1:
                    var disabledControls = new[] { "Room Bar main_btn02", "Room Icon btn04", "Room Icon btn05",
                        "Room Icon btn06", "Room Icon btn10", "Room Icon btn11" };
                    var roomControls = room.GetComponentsInChildren<LovePlusMyroomButtonAnimator>();
                    foreach (var name in disabledControls)
                    {
                        var disabled = roomControls.Single(control => control.name == name);
                        Require(!disabled.Interactable, "Friend room control must be disabled: " + name);
                        var pointer = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
                        var target = disabled.GetComponentInChildren<LovePlusIconMenuItem>()?.gameObject ?? disabled.gameObject;
                        ExecuteEvents.Execute(target, pointer, ExecuteEvents.pointerDownHandler);
                        ExecuteEvents.Execute(target, pointer, ExecuteEvents.pointerUpHandler);
                        ExecuteEvents.Execute(target, pointer, ExecuteEvents.pointerClickHandler);
                    }
                    LovePlusScenarioCapture.Capture(host, output, "friend-room-unavailable-controls", 608, 1344);
                    friendRoomAudioQuietUntil = EditorApplication.timeSinceStartup + .25;
                    stage++;
                    break;
                case 2:
                    Require(friendRoomAudioCues.Count == 0 && room.activeInHierarchy, "Disabled Friend room control responded.");
                    if (LovePlusMyroomUiInput.TryClick(canvas, "Room Icon btn07", Hold)) stage++;
                    break;
                case 3:
                    if (!todo.activeInHierarchy || friendRoomAudioCues.Count < 2) return;
                    Require(friendRoomAudioCues.SequenceEqual(new[] { cursor, confirm }), "Friend My Data entrance SE.");
                    if (TryClick(RoomSubpageButton(todo, "ToDo List Button"), Hold)) stage++;
                    break;
                case 4:
                    if (friendRoomAudioCues.Count < 4) return;
                    if (TryClick(RoomSubpageButton(todo, "Back Button"), Hold)) stage++;
                    break;
                case 5:
                    if (friendRoomAudioCues.Count < 6) return;
                    if (TryClick(RoomSubpageButton(todo, "Back Button"), Hold)) stage++;
                    break;
                case 6:
                    if (!room.activeInHierarchy || friendRoomAudioCues.Count < 8) return;
                    Require(friendRoomAudioCues.SequenceEqual(new[] { cursor, confirm, cursor, confirm, cursor, cancel, cursor, cancel }),
                        "Friend My Data and ToDo SE.");
                    friendRoomAudioSaveRevision = persistent.Revision;
                    if (LovePlusMyroomUiInput.TryClick(canvas, "Room Icon btn08", Hold)) stage++;
                    break;
                case 7:
                    if (Get<LovePlusMyroomSaveDialog>("roomSaveDialog").Stage != LovePlusMyroomSaveDialogStage.SaveConfirmation ||
                        friendRoomAudioCues.Count < 10) return;
                    var no = canvas.GetComponentsInChildren<Button>().Single(button => button.name == "Myroom Save No Button");
                    if (TryClick(no, Hold)) stage++;
                    break;
                case 8:
                    if (Get<LovePlusMyroomSaveDialog>("roomSaveDialog").IsVisible || friendRoomAudioCues.Count < 12) return;
                    Require(persistent.Revision == friendRoomAudioSaveRevision && room.activeInHierarchy,
                        "Cancelling Friend save changed the slot or failed to return to Room.");
                    Require(friendRoomAudioCues.Skip(8).SequenceEqual(new[] { cursor, confirm, cursor, confirm }),
                        "Friend Save No must emit CURSOL and KETTEI.");
                    if (LovePlusMyroomUiInput.TryClick(canvas, "Room Icon btn09", Hold)) stage++;
                    break;
                case 9:
                    if (!Get<LovePlusGameSettingsOverlay>("settingsOverlay").IsVisible || friendRoomAudioCues.Count < 14) return;
                    var back = canvas.GetComponentsInChildren<Button>().Single(button => button.name == "Settings Back Button");
                    if (TryClick(back, Hold)) stage++;
                    break;
                case 10:
                    if (!room.activeInHierarchy || friendRoomAudioCues.Count < 16) return;
                    Require(friendRoomAudioCues.Skip(12).SequenceEqual(new[] { cursor, confirm, cursor, cancel }),
                        "Friend Settings entry and back SE.");
                    if (LovePlusMyroomUiInput.TryClick(canvas, "Room Bar main_btn01", Hold)) stage++;
                    break;
                case 11:
                    if (!mail.gameObject.activeInHierarchy || friendRoomAudioCues.Count < 18) return;
                    Require(mail.CurrentPage == LovePlusFriendMailUi.Page.Menu, "Expected an empty Friend inbox fixture.");
                    if (TryClick(RoomSubpageButton(mail.gameObject, "Pts_MailBtn00"), Hold)) stage++;
                    break;
                case 12:
                    if (mail.CurrentPage != LovePlusFriendMailUi.Page.Inbox || friendRoomAudioCues.Count < 20) return;
                    if (TryClick(RoomSubpageButton(mail.gameObject, "返回"), Hold)) stage++;
                    break;
                case 13:
                    if (mail.CurrentPage != LovePlusFriendMailUi.Page.Menu || friendRoomAudioCues.Count < 22) return;
                    if (TryClick(RoomSubpageButton(mail.gameObject, "返回"), Hold)) stage++;
                    break;
                case 14:
                    if (!room.activeInHierarchy || friendRoomAudioCues.Count < 24) return;
                    Require(friendRoomAudioCues.Skip(16).SequenceEqual(new[] { cursor, confirm, cursor, confirm, cursor, cancel, cursor, cancel }),
                        "Friend Mail and Inbox SE.");
                    Debug.Log("LOVEPLUS_FRIEND_ROOM_AUDIO_OK " + string.Join(",", friendRoomAudioCues.Select(cue => cue.ToString("x8"))));
                    Finish();
                    break;
            }
        }

        public static void RunRtmSleepTransitionFromCommandLine()
        {
            testRtmSleepTransition = true;
            rtmSleepPressed = rtmSleepCovered = false;
            Run(false);
        }

        private static void InitializeRtmSleepTransition(LovePlusPersistentSession persistent)
        {
            var source = Environment.GetEnvironmentVariable("LOVEPLUS_RTM_SLEEP_ENTRY_SAVE");
            Require(File.Exists(source), "Set LOVEPLUS_RTM_SLEEP_ENTRY_SAVE to an idle Lover save.");
            LoadSleepFixture(persistent, File.ReadAllBytes(source));
            var lastSleep = persistent.Progression.LoverMode.CurrentSleep;
            Require(persistent.Progression.LoverMode.IsActive && (lastSleep == null || lastSleep.IsComplete),
                "The RTM fixture must have an idle Lover room.");
            rtmSleepClock = (lastSleep?.Date.Date ?? persistent.StoryMode.LoverCurrentDay.Date).AddHours(23).AddMinutes(8);
            var deviceTime = rtmSleepClock - LovePlusLoverClockSynchronizationState.ReadOffset(persistent.ScenarioState);
            typeof(LovePlusDemoBootstrap).GetField("loverEditorClock", Private)
                .SetValue(host, (Func<DateTime>)(() => deviceTime));
            Call("ShowLoverHome");
            rtmSleepDay = persistent.StoryMode.LoverCurrentDay.ElapsedDays;
        }

        private static void TickRtmSleepTransition(LovePlusPersistentSession persistent, GameObject home)
        {
            var transition = Get<Canvas>("canvas").GetComponent<LovePlusScreenTransition>();
            if (!rtmSleepPressed && home?.activeInHierarchy == true)
            {
                if (transition?.IsRunning == true) return;
                var button = Get<Button>("loverSleepButton");
                Require(button.gameObject.activeInHierarchy && button.IsInteractable() &&
                    button.GetComponentInChildren<Text>().text == "睡觉",
                    "The evening fixture did not offer the compact Sleep button.");
                Capture("rtm-before-sleep");
                if (TryClick(button)) rtmSleepPressed = true;
                return;
            }
            if (transition?.IsSleepTransition == true)
            {
                if (transition.transform.Find("Sleep Screen Transition").GetComponent<Image>().color == Color.black)
                    rtmSleepCovered = true;
                return;
            }
            var sleep = persistent.Progression.LoverMode.CurrentSleep;
            if (!rtmSleepPressed || sleep?.IsComplete != true || sleep.Date != rtmSleepClock || home?.activeInHierarchy != true)
            {
                TickActivities(persistent, home);
                return;
            }
            Require(rtmSleepCovered && persistent.StoryMode.LoverCurrentDay.ElapsedDays == rtmSleepDay &&
                persistent.StoryMode.LoverCurrentDay.ObservedAt == rtmSleepClock,
                "RTM sleep skipped the blackout or advanced the hardware day.");
            Debug.Log("LOVEPLUS_RTM_SLEEP_TRANSITION_OK: black cover, completed sleep and unchanged device day");
            Finish();
        }

        private static void LoadSleepFixture(LovePlusPersistentSession persistent, byte[] bytes)
        {
            var saves = Directory.CreateDirectory(Path.Combine(output, "saves"));
            File.WriteAllBytes(Path.Combine(saves.FullName, persistent.SlotName + ".json"), bytes);
            Require(persistent.TryLoad(), "The isolated sleep fixture did not load.");
            Call("RecreateStoryModeSession");
        }

        public static void RunFriendSleepTransitionFromCommandLine()
        {
            friendSleepSource = Environment.GetEnvironmentVariable("LOVEPLUS_FRIEND_SLEEP_ENTRY_SAVE");
            Require(File.Exists(friendSleepSource), "Set LOVEPLUS_FRIEND_SLEEP_ENTRY_SAVE to a completed Friend day.");
            testFriendSleepTransition = true;
            friendSleepPressed = friendSleepHelpAccepted = friendSleepDarkened = friendSleepCovered = friendSleepRevealed = false;
            Run(false);
        }

        private static void InitializeFriendSleepTransition(LovePlusPersistentSession persistent)
        {
            friendSleepSourceBytes = File.ReadAllBytes(friendSleepSource);
            LoadSleepFixture(persistent, friendSleepSourceBytes);
            Require(persistent.StoryMode.Phase == LovePlusStoryModePhase.DayComplete,
                "The Friend fixture did not load at the visible sleep boundary.");
            Require(persistent.Guide?.HasSeenHelp(10) != true, "The fixture has already seen Friend Sleep Help.");
            friendSleepDay = persistent.Progression.Calendar.Day;
            Call("ShowRoom");
            friendSleepNightSprite = Get<Image>("loverRoomBackdrop").sprite;
            Require(friendSleepNightSprite != null, "The night backdrop did not load.");
            CaptureSleepFrame("friend-sleep-night");
        }

        private static void TickFriendSleepTransition(LovePlusPersistentSession persistent)
        {
            var canvas = Get<Canvas>("canvas");
            var room = Get<GameObject>("roomRoot");
            var backdrop = Get<Image>("loverRoomBackdrop");
            var day = persistent.Progression.Calendar.Day;
            var menu = Get<LovePlusMyroomMenuTransition>("roomMenuTransition");
            if (!friendSleepPressed)
            {
                if (!LovePlusMyroomUiInput.TryClick(canvas, "Room Bar main_btn00")) return;
                Require(!menu.IsPlaying && day == friendSleepDay, "Sleep advanced before its first help.");
                friendSleepPressed = true;
                return;
            }
            if (!friendSleepHelpAccepted)
            {
                var help = room.GetComponentsInChildren<LovePlusInformationDialog>()
                    .SingleOrDefault(dialog => dialog.name == "Room Help 10");
                if (help == null) return;
                Require(help.MessageLabel.text.Contains("睡觉") && day == friendSleepDay,
                    "The first Sleep Help has the wrong message or day.");
                if (!TryClick(help.ConfirmButton)) return;
                Require(menu.IsPlaying, "Acknowledging Sleep Help did not start the collective menu exit.");
                friendSleepHelpAccepted = true;
                return;
            }
            if (menu.IsPlaying) return;

            var transition = canvas.GetComponent<LovePlusScreenTransition>();
            if (transition?.IsSleepTransition == true)
            {
                var cover = canvas.transform.Find("Sleep Screen Transition").GetComponent<Image>();
                var alpha = cover.color.a;
                Require(cover.color.r == 0 && cover.color.g == 0 && cover.color.b == 0 && cover.raycastTarget &&
                    cover.rectTransform.rect.size == ((RectTransform)canvas.transform).rect.size,
                    "The sleep fade must cover the entire viewport and intercept input.");
                if (day == friendSleepDay)
                {
                    Require(!room.activeInHierarchy && backdrop.gameObject.activeInHierarchy && backdrop.sprite == friendSleepNightSprite,
                        "The old room chrome remained visible or the background changed before blackout.");
                    if (!friendSleepDarkened && alpha >= .20f && alpha < .90f)
                    {
                        friendSleepDarkened = true;
                        CaptureSleepFrame("friend-sleep-dimming");
                    }
                }
                else if (alpha == 1f && !friendSleepCovered)
                {
                    Require(day == friendSleepDay + 1, "The black screen advanced the calendar more than once.");
                    friendSleepCovered = true;
                    CaptureSleepFrame("friend-sleep-black");
                }
                else if (!friendSleepRevealed && alpha > .10f && alpha < .90f)
                {
                    Require(room.activeInHierarchy && backdrop.sprite != friendSleepNightSprite,
                        "The morning room was not rendered before the fade-in.");
                    friendSleepRevealed = true;
                    CaptureSleepFrame("friend-sleep-morning-fade");
                }
                return;
            }

            Require(friendSleepDarkened && friendSleepCovered && friendSleepRevealed && room.activeInHierarchy &&
                day == friendSleepDay + 1 && persistent.Progression.Calendar.DayPart == 0 &&
                persistent.StoryMode.Phase == LovePlusStoryModePhase.Planning,
                "Sleep did not render the night, blackout and updated morning in order.");
            var store = new LovePlusJsonSaveStore(Path.Combine(output, "saves"));
            Require(LovePlusSaveCodec.Restore(store.Load(persistent.SlotName)).Progression.Calendar.Day == friendSleepDay,
                "Sleeping automatically saved the new Friend day.");
            Call("SaveFromUi");
            var restored = LovePlusSaveCodec.Restore(store.Load(persistent.SlotName));
            Require(restored.Progression.Calendar.Day == day && restored.StoryMode.CurrentDaySchedule.GameDay == day &&
                File.ReadAllBytes(friendSleepSource).SequenceEqual(friendSleepSourceBytes),
                "Manual save did not persist the new Friend day or the fixture was modified.");
            CaptureSleepFrame("friend-sleep-morning");
            Debug.Log("LOVEPLUS_FRIEND_SLEEP_TRANSITION_OK: night, black cover, morning and one persisted day advance");
            Finish();
        }

        private static void CaptureSleepFrame(string name)
        {
            foreach (var height in new[] { 1280, 1592 })
                LovePlusScenarioCapture.Capture(host, output, name + "-" + height, 720, height);
        }
    }
}
