using System;
using System.Linq;
using System.Threading.Tasks;
using LovePlus.AI;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusNaturalDateUiSmokeTest
    {
        static bool dateMotionProof, checkHomeChat;
        static int homeChat, homeTurns;
        static int dateBeat;
        static uint[] dateIds;
        static uint dateBase, dateFace;
        static double dateDeadline;
        static LovePlusNativeMotionOwnerState dateOwner;
        static ScenarioAsyncTicket dateTicket;

        static void ConfigureDateDialogue(LovePlusPersistentSession persistent)
        {
            if (!dateMotionProof) return;
            var journal = new LovePlusCompanionJournal(output);
            var settings = new LovePlusCompanionOptions {
                Record = true, Online = true, Share = true, Tools = false,
                Model = "fixture", Url = "https://example.invalid/v1", Key = "fixture"
            };
            Set("companionJournal", journal);
            Set("companionOptions", settings);
            Call("BindCompanion");
            Require(persistent.TryLoad() && persistent.LocalContentId != null, "Date companion identity unavailable.");
            var id = journal.EnsureRoomId(persistent.SlotName, fixtureGirl, persistent.LocalContentId);
            settings.RoomLinks.Add(id);
            settings.DateChats.Add(id);
        }

        // The date writes its own weather before Home evaluates the clock again.
        // Validate both snapshots. Never refresh the player's state or skip any field.
        static void VerifyDateHomeWeather(LovePlusSaveDocument disk, LovePlusPersistentSession persistent)
        {
            var saved = disk.scenario_state.native_weather;
            Require(JsonConvert.SerializeObject(saved) == JsonConvert.SerializeObject(activeDate.State.CaptureNativeWeather()),
                "Stored weather differs from the completed date.");
            var scratch = new ScenarioGameState();
            scratch.RestoreNativeWeather(saved);
            var now = persistent.StoryMode.LoverCurrentDay.ObservedAt.Value;
            var calendar = new LovePlusLoverCalendar(persistent.StoryMode.Profile,
                persistent.Progression.ProfileConfessionDate, persistent.Progression.LoverMode.GirlId);
            Require(LovePlusLoverWeatherResolver.TryApply(scratch, now, calendar.ForcedSunny(now)),
                "Could not reproduce Home weather after the date.");
            disk.scenario_state.native_weather = scratch.CaptureNativeWeather();
            Debug.Log($"DATE_TEST_WEATHER saved={saved.weather} home={scratch.NativeWeather.weather}");
        }

        // The seated home close-up may have no safe body motions. Text and the original menu must still work.
        static bool CheckHomeChat(LovePlusLoverFreeTimePanel menu)
        {
            var free = Get<LovePlusLoverFreeTimeSession>("loverDateFreeTime");
            var player = Get<LovePlusExternalModelCommandSession>("scenarioFashionSession");
            var panel = Get<LovePlusAiPanel>("meetingPanel");
            if (homeChat == 0)
            {
                dateTicket = free.CreateAllWaitTicket();
                dateOwner = player.MotionOwner;
                dateBase = player.CurrentMotionSelector;
                Capture("home-chat-menu");
                menu.Root.GetComponentsInChildren<Button>().Single(b => b.name == "Chat during free time").onClick.Invoke();
                panel = Get<LovePlusAiPanel>("meetingPanel");
                Require(panel != null && !free.IsComplete(dateTicket), "Cannot open chat at home.");
                var chat = Get<LovePlusAiConversation>("meetingConversation");
                Require(chat.MotionMenu != null && chat.SharedMessages != null, "Missing shared conversation at home.");
                homeTurns = Get<LovePlusAiRoomLink>("meetingLink").Memory.ForGirl(fixtureGirl).floors.Count;
                chat.RoomReply = (request, trace, token) => Task.FromResult(new LovePlusAiReply {
                    text = "好呀，我去拿笔。", text_ja = "うん、ペンを取ってくるね。", expression = "face_005", gaze = "player"
                });
                panel.Input.text = "要一起学习吗？";
                panel.Root.GetComponentsInChildren<Button>().Single(b => b.name == "AI Send").onClick.Invoke();
                homeChat = 1;
                dateDeadline = EditorApplication.timeSinceStartup + 30;
                return true;
            }
            Require(panel != null && !free.IsComplete(dateTicket) && EditorApplication.timeSinceStartup < dateDeadline,
                "Lost menu or timed out at home.");
            if (panel.Busy) return true;
            var memory = Get<LovePlusAiRoomLink>("meetingLink").Memory;
            var floors = memory.ForGirl(fixtureGirl).floors;
            Require(panel.Transcript.Contains("好呀，我去拿笔。") && panel.Status == "" && panel.Input.interactable &&
                !memory.SaveFailed && floors.Count == homeTurns + 1 && floors.Last().channel == "约会",
                "Missing reply or unsaved chat at home: " + panel.Status);
            Capture("home-chat-reply");
            panel.Root.GetComponentsInChildren<Button>().Single(b => b.name == "AI Back").onClick.Invoke();
            Require(!free.IsComplete(dateTicket) && menu.Root.GetComponent<CanvasGroup>().alpha > 0 &&
                player.MotionOwner == dateOwner && player.CurrentMotionSelector == dateBase,
                "Chat disrupted the seated date.");
            Capture("home-chat-return");
            Debug.Log($"LOVEPLUS_HOME_DATE_CHAT_OK base={dateBase} mode={free.Request.Mode}");
            homeChat = 2;
            return true;
        }

        static bool CheckDateDialogue(LovePlusLoverFreeTimePanel menu)
        {
            if (!dateMotionProof) return false;
            if (checkHomeChat && homeChat < 2 && activeDate.Date.Stage == 27 &&
                Get<LovePlusLoverFreeTimeSession>("loverDateFreeTime")?.Request?.Mode == 8)
                return CheckHomeChat(menu);
            if (dateBeat == 3) return false;
            var player = Get<LovePlusExternalModelCommandSession>("scenarioFashionSession");
            var free = Get<LovePlusLoverFreeTimeSession>("loverDateFreeTime");
            var panel = Get<LovePlusAiPanel>("meetingPanel");
            if (dateBeat == 0)
            {
                if (player?.DateBodyReady(fixtureGirl) != true ||
                    !(bool)typeof(LovePlusDemoBootstrap).GetProperty("DateShotVisible", Private).GetValue(demo))
                    return false;
                dateBase = player.CurrentMotionSelector;
                var preview = new LovePlusDialogueMotions(fixtureGirl, player.MotionVariantFor(fixtureGirl),
                    dateBase, Array.Empty<string>(), id => player.DateClipAvailable(id, fixtureGirl));
                if (preview.Count < 2) return false;
                dateOwner = player.MotionOwner;
                dateFace = player.ActivePresentation.CurrentFaceSelector;
                dateTicket = free.CreateAllWaitTicket();
                Debug.Log($"DATE_TEST_ENTER base={dateBase} pool={preview.Count}");
                menu.Root.GetComponentsInChildren<Button>().Single(b => b.name == "Chat during free time").onClick.Invoke();
                panel = Get<LovePlusAiPanel>("meetingPanel");
                Require(panel != null && !free.IsComplete(dateTicket), "Chat consumed the date menu.");
                var chat = Get<LovePlusAiConversation>("meetingConversation");
                var offer = chat.MotionMenu;
                chat.MotionMenu = q => {
                    var menuNow = offer(q);
                    dateIds = menuNow.Keys.Take(2).ToArray();
                    return menuNow;
                };
                chat.RoomReply = (request, trace, token) => {
                    Require(dateIds.Length == 2 && request[0].content.Contains("约会") &&
                        request[0].content.Contains("gaze") && request[0].content.Contains("secondary_motion"),
                        "Date prompt/motion menu missing.");
                    return Task.FromResult(new LovePlusAiReply { text="好呀。", text_ja="うん。", expression="face_005",
                        gaze="player", motion=LovePlusAiPerformanceCatalog.MotionId(dateIds[0]),
                        secondary_motion=LovePlusAiPerformanceCatalog.MotionId(dateIds[1]) });
                };
                panel.Input.text = "做两个适合现在姿势的小动作吧。";
                panel.Root.GetComponentsInChildren<Button>().Single(b => b.name == "AI Send").onClick.Invoke();
                dateBeat = 1;
                dateDeadline = EditorApplication.timeSinceStartup + 30;
                return true;
            }
            Require(panel != null && !free.IsComplete(dateTicket), "Lost free-time ticket during chat.");
            Require(player.MotionOwner == dateOwner && player.CurrentMotionSelector == dateBase && !player.HasQueuedMotion,
                "AI changed scripted motion ownership.");
            Require(EditorApplication.timeSinceStartup < dateDeadline,
                $"Missing beat {dateBeat} active={player.DateMotionSelector} base={dateBase} busy={panel.Busy}");
            if (dateIds == null || player.DateMotionSelector != dateIds[dateBeat - 1] || player.DateMotionElapsed < .5f) return true;
            Require(player.ActivePresentation.CurrentFaceSelector == 5 && player.DateLookTarget == true, "Date expression was overwritten.");
            Capture("date-talk-" + dateBeat);
            Debug.Log($"DATE_TEST_PLAY beat={dateBeat} motion={player.DateMotionSelector} t={player.DateMotionElapsed}");
            if (++dateBeat < 3) return true;
            panel.Root.GetComponentsInChildren<Button>().Single(b => b.name == "AI Back").onClick.Invoke();
            Require(!free.IsComplete(dateTicket) && menu.Root.GetComponent<CanvasGroup>().alpha > 0 &&
                player.DateMotionSelector == null && player.DateLookTarget == null && player.MotionOwner == dateOwner &&
                player.ActivePresentation.CurrentFaceSelector == dateFace, "Date gesture leaked on exit.");
            Debug.Log("LOVEPLUS_DATE_DIALOGUE_OK");
            return true;
        }
    }
}
