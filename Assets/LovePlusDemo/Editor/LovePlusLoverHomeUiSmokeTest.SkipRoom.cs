using System;
using Object = UnityEngine.Object;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static bool testSkipRoom;
        private static LovePlusHomeSdPresenter skipRoomPreviousSd;
        private static Vector2 skipRoomRtmMenuPosition;
        private static string skipRoomGridStyle;
        private static int skipRoomGeometryChecks;
        private static bool skipRoomReturnSettingsChecked;

        private static string settingsLegacySource;
        private static byte[] settingsSourceBytes;
        private static int legacySettingsStep;
        private static LovePlusSkipSession settingsSkipOwner;
        private static DateTime settingsDeviceClock;
        private static long settingsRevision;
        private static int settingsWhiteFrames, settingsTransitionCount;
        private static byte? selectedNightAction;

        public static void RunLegacySkipSettingsFromCommandLine()
        {
            settingsLegacySource = Environment.GetEnvironmentVariable("LOVEPLUS_LEGACY_SKIP_SAVE");
            Require(File.Exists(settingsLegacySource), "Set LOVEPLUS_LEGACY_SKIP_SAVE to a read-only Lover slot.");
            legacySettingsStep = 0;
            settingsSkipOwner = null;
            settingsWhiteFrames = settingsTransitionCount = 0;
            selectedNightAction = null;
            Run(false);
        }

        private static void InitializeLegacySkipSettings(LovePlusPersistentSession persistent)
        {
            settingsSourceBytes = File.ReadAllBytes(settingsLegacySource);
            var saves = Directory.CreateDirectory(Path.Combine(output, "saves"));
            File.WriteAllBytes(Path.Combine(saves.FullName, persistent.SlotName + ".json"), settingsSourceBytes);
            Require(persistent.TryLoad(), "Legacy slot copy did not load.");
            settingsDeviceClock = persistent.StoryMode.LoverCurrentDay.ObservedAt.Value;
            typeof(LovePlusDemoBootstrap).GetField("loverEditorClock", Private)
                .SetValue(host, (Func<DateTime>)(() => settingsDeviceClock));
            Require(!new LovePlusDownloadedSpotEventState(persistent.ScenarioState).TryReadAudioScheduleContext(0, out _),
                "Expected a legacy slot with missing Map source.");
            Call("RecreateStoryModeSession");
            Call("ShowLoverHome");
        }

        private static void TickLegacySkipSettings(LovePlusPersistentSession persistent)
        {
            var home = Get<GameObject>("loverHomeRoot");
            var ui = Get<Canvas>("canvas");
            Button Find(string name) => ui.GetComponentsInChildren<Button>().FirstOrDefault(button => button.name == name);
            bool Click(string name) => Find(name) is Button button && TryClick(button);
            var skip = Get<LovePlusSkipSession>("skipSession");
            var transition = ui.GetComponent<LovePlusScreenTransition>();
            if (transition?.IsRunning == true)
            {
                var cover = ui.transform.Find("White Screen Transition").GetComponent<Image>();
                var color = cover.color;
                Require(color.r == 1 && color.g == 1 && color.b == 1 && cover.transform.childCount == 0 &&
                    cover.raycastTarget && cover.rectTransform.rect.size == ((RectTransform)ui.transform).rect.size,
                    "The settings fade is not a full-screen, input-blocking plain white cover.");
                if (color.a == 1 && settingsWhiteFrames < settingsTransitionCount)
                {
                    settingsWhiteFrames++;
                    Capture("settings-covered-" + settingsWhiteFrames);
                }
                return;
            }

            bool ConfirmFade(string button)
            {
                var revision = persistent.Revision;
                if (!Click(button)) return false;
                Require(ui.GetComponent<LovePlusScreenTransition>().IsRunning &&
                    ReferenceEquals(persistent, Get<LovePlusPersistentSession>("persistentSession")) &&
                    persistent.Revision == revision, "Confirmation changed game owners before the white fade.");
                settingsTransitionCount++;
                return true;
            }

            TimeSpan SavedOffset()
            {
                var store = new LovePlusJsonSaveStore(Path.Combine(output, "saves"));
                var restored = LovePlusSaveCodec.Restore(store.Load(persistent.SlotName));
                return new LovePlusLoverClockSynchronizationState(restored.ScenarioState).Offset;
            }

            switch (legacySettingsStep)
            {
                case 0:
                    if (home?.activeInHierarchy != true) { TickActivities(persistent, home); return; }
                    if (ClickHomeButton("设置")) legacySettingsStep++;
                    break;
                case 1:
                    if (Click("Lover Mode Switch")) legacySettingsStep++;
                    break;
                case 2:
                    if (ConfirmFade("Myroom Save Yes Button")) legacySettingsStep++;
                    break;
                case 3:
                    if (skip != null && home.activeInHierarchy && LovePlusMyroomUiInput.TryClick(ui, "Room Bar main_btn00"))
                    { settingsSkipOwner = skip; legacySettingsStep++; }
                    break;
                case 4:
                    var schedule = Get<GameObject>("loverScheduleRoot");
                    if (schedule?.activeInHierarchy != true) return;
                    if (!selectedNightAction.HasValue)
                    {
                        var draft = Get<LovePlusSkipPlanState>("skipScheduleDraft");
                        var before = draft.Action(3).Category;
                        var next = schedule.transform.Find("Skip Plan Action 3/Next").GetComponent<LovePlusScheduleArrowButton>();
                        if (!TryClickOutingArrow(next)) return;
                        selectedNightAction = draft.Action(3).Category;
                        Require(selectedNightAction != before, "The legacy plan did not accept a real selection.");
                        return;
                    }
                    if (TryClick(Get<Button>("loverPlanConfirm"))) legacySettingsStep++;
                    break;
                case 5:
                    Require(ReferenceEquals(skip, settingsSkipOwner), "Confirming a real legacy schedule exited Skip.");
                    if (!skip.Plan.IsDayComplete) { TickActivities(persistent, home); return; }
                    Require(skip.Plan.Action(3).Category == selectedNightAction && skip.Plan.Processed(3) &&
                        !new LovePlusDownloadedSpotEventState(skip.State).TryReadAudioScheduleContext(0, out _) &&
                        File.ReadAllBytes(settingsLegacySource).SequenceEqual(settingsSourceBytes), "Legacy source was rewritten or replaced.");
                    if (ClickHomeButton("设置")) legacySettingsStep++;
                    break;
                case 6:
                    if (Click("Lover Mode Switch")) legacySettingsStep++;
                    break;
                case 7:
                    if (ConfirmFade("Myroom Save Yes Button")) legacySettingsStep++;
                    break;
                case 8:
                    Require(skip == null, "Switching back did not restore RTM.");
                    if (home.activeInHierarchy && ClickHomeButton("设置")) legacySettingsStep++;
                    else if (!home.activeInHierarchy) TickActivities(persistent, home);
                    break;
                case 9:
                    if (Click("Lover Time Settings")) legacySettingsStep++;
                    break;
                case 10:
                    if (!Click("Myroom Save Yes Button")) return;
                    Require(Find("Confirm Time Adjustment") == null, "An unchanged time draft unexpectedly offers Confirm.");
                    settingsRevision = persistent.Revision;
                    legacySettingsStep++;
                    break;
                case 11:
                    if (Click("Minute Up")) legacySettingsStep++;
                    break;
                case 12:
                    Require(Find("Confirm Time Adjustment") != null && persistent.Revision == settingsRevision,
                        "Adjusting the draft saved early or failed to show Confirm.");
                    if (Click("Back Button")) legacySettingsStep++;
                    break;
                case 13:
                    Require(persistent.Revision == settingsRevision && SavedOffset() == TimeSpan.Zero,
                        "Backing out of the draft committed a clock offset.");
                    if (Click("Lover Time Settings")) legacySettingsStep++;
                    break;
                case 14:
                    if (Click("Myroom Save Yes Button")) legacySettingsStep++;
                    break;
                case 15:
                    if (Click("Minute Up")) legacySettingsStep++;
                    break;
                case 16:
                    if (ConfirmFade("Confirm Time Adjustment")) legacySettingsStep++;
                    break;
                case 17:
                    Require(Find("Confirm Time Adjustment") == null && persistent.Revision == settingsRevision + 1 &&
                        SavedOffset() == TimeSpan.FromMinutes(1) &&
                        (DateTime)typeof(LovePlusDemoBootstrap).GetProperty("LoverLocalNow", Private).GetValue(host) ==
                            settingsDeviceClock.AddMinutes(1) &&
                        persistent.StoryMode.LoverCurrentDay.ObservedAt == settingsDeviceClock.AddMinutes(1),
                        "Confirmed clock adjustment did not commit the expected target exactly once.");
                    if (Click("Sync Phone Time")) legacySettingsStep++;
                    break;
                case 18:
                    if (ConfirmFade("Myroom Save Yes Button")) legacySettingsStep++;
                    break;
                case 19:
                    Require(settingsWhiteFrames == 4 && SavedOffset() == TimeSpan.Zero &&
                        persistent.StoryMode.LoverCurrentDay.ObservedAt == settingsDeviceClock &&
                        File.ReadAllBytes(settingsLegacySource).SequenceEqual(settingsSourceBytes),
                        "Settings did not fully reveal after four fades or reset its saved clock to device time.");
                    Debug.Log("LOVEPLUS_LEGACY_SKIP_SETTINGS_OK: four slots, two mode switches, adjusted and synchronized clock, four full white frames");
                    Finish();
                    break;
            }
        }

        public static void RunSkipRoomFromCommandLine()
        {
            RunSkipContinuousFromCommandLine();
            testSkipRoom = true;
            skipRoomPreviousSd = null;
            skipRoomGridStyle = null;
            skipRoomGeometryChecks = 0;
            skipRoomReturnSettingsChecked = false;
        }

        private static bool CaptureSkipRoomBaseline()
        {
            if (!testSkipRoom || skipRoomGridStyle != null) return true;
            var sd = Get<LovePlusHomeSdPresenter>("loverHomeSd");
            Require(sd != null && sd.LoadError == null, "RTM Home SD failed before Skip: " + sd?.LoadError);
            if (!sd.IsReady) return false;
            Canvas.ForceUpdateCanvases();
            skipRoomPreviousSd = sd;
            skipRoomRtmMenuPosition = ((RectTransform)Get<Transform>("loverHomeMenu")).anchoredPosition;
            skipRoomGridStyle = SkipRoomGridStyle();
            Capture("skip-room-rtm-before");
            return true;
        }

        private static string SkipRoomGridStyle()
        {
            var grid = (RectTransform)Get<Transform>("loverHomeContent").Find("Lover Icon Grid");
            return JsonConvert.SerializeObject(new[] { grid.anchorMin.x, grid.anchorMin.y,
                grid.anchorMax.x, grid.anchorMax.y, grid.pivot.x, grid.pivot.y,
                grid.anchoredPosition.x, grid.anchoredPosition.y, grid.sizeDelta.x, grid.sizeDelta.y,
                grid.localScale.x, grid.localScale.y, grid.localScale.z });
        }

        private static void VerifySkipRoomSettings(bool fromSkip)
        {
            if (!testSkipRoom) return;
            var root = Get<GameObject>("loverInventoryRoot");
            var time = root.GetComponentsInChildren<Button>(true).SingleOrDefault(b => b.name == "Lover Time Settings");
            Require(fromSkip ? time == null : time != null && time.interactable && time.gameObject.activeInHierarchy,
                "Time settings visibility is incorrect for the current mode.");
            if (fromSkip)
            {
                Call("ShowLoverTimeSettings");
                Require(ReferenceEquals(root, Get<GameObject>("loverInventoryRoot")),
                    "A retired RTM time-settings callback opened a page in Skip.");
            }
        }

        private static bool VerifySkipRoom()
        {
            if (!testSkipRoom) return true;
            Require(Get<LovePlusHomeSdPresenter>("loverHomeSd") == null,
                "Entering Skip retained the RTM Home SD owner.");
            if (skipRoomPreviousSd != null)
            {
                Require(!skipRoomPreviousSd.isActiveAndEnabled, "The retiring RTM Home SD remained active.");
                return false; // Destroy completes at the end of the Play Mode frame.
            }
            Require(!Get<RectTransform>("loverHomeSdArea").gameObject.activeInHierarchy &&
                !Object.FindObjectsOfType<Camera>().Any(c => c.transform.parent?.name == "Home SD Offscreen Stage"),
                "Skip retained an active Home SD surface or offscreen camera.");
            Require(!Get<LovePlusHomeActionPanel>("loverHomeActionPanel").gameObject.activeInHierarchy,
                "Skip retained the current-action card.");
            var state = Get<LovePlusSkipSession>("skipSession").State;
            var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
            Call("EnsureLoverHomeSd");
            Require(Get<LovePlusHomeSdPresenter>("loverHomeSd") == null &&
                JsonConvert.SerializeObject(state.CaptureSnapshot()) == before,
                "A Skip Home refresh created an SD or consumed simulation state/RNG.");
            Require(SkipRoomGridStyle() == skipRoomGridStyle, "Moving the Skip menu changed the bottom icon grid.");
            return true;
        }

        private static Rect SkipRoomBounds(RectTransform rect)
        {
            var content = Get<Transform>("loverHomeContent");
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            var a = content.InverseTransformPoint(corners[0]);
            var b = content.InverseTransformPoint(corners[2]);
            return Rect.MinMaxRect(a.x, a.y, b.x, b.y);
        }

        private static void VerifySkipRoomGeometry()
        {
            var content = (RectTransform)Get<Transform>("loverHomeContent");
            var menu = Get<Transform>("loverHomeMenu");
            var rows = menu.GetComponentsInChildren<RectTransform>(true);
            var first = SkipRoomBounds(rows.Single(row => row.name == "Room Bar main_btn00"));
            var last = SkipRoomBounds((RectTransform)Get<Button>("loverHomeLplusButton").transform);
            var grid = SkipRoomBounds((RectTransform)content.Find("Lover Icon Grid"));
            Require(first.yMax + 3 <= content.rect.yMax - 40 && last.yMin >= grid.yMax + 20,
                "Skip menu overlaps the header or bottom icon grid.");
            Require(first.xMin >= content.rect.xMin && first.xMax <= content.rect.xMax,
                "Skip menu is clipped horizontally.");
            var friend = Get<GameObject>("roomContent").transform;
            foreach (var name in new[] { "Room Bar main_btn00", "Room Bar main_btn01", "Room Bar main_btn02" })
            {
                var row = rows.Single(candidate => candidate.name == name);
                var friendRow = (RectTransform)friend.Find(name);
                Require(Vector2.Distance(((RectTransform)menu).anchoredPosition + row.anchoredPosition,
                    friendRow.anchoredPosition) < .05f && row.sizeDelta == friendRow.sizeDelta,
                    "Skip row does not match the existing Friend room: " + name);
            }
            skipRoomGeometryChecks++;
        }

        private static bool VerifySkipRoomReturn()
        {
            if (!testSkipRoom) return true;
            var sd = Get<LovePlusHomeSdPresenter>("loverHomeSd");
            Require(sd != null && sd.LoadError == null, "RTM Home SD failed to return: " + sd?.LoadError);
            if (!sd.IsReady || !Object.FindObjectsOfType<Camera>().Any(c =>
                c.transform.parent?.name == "Home SD Offscreen Stage")) return false;
            Canvas.ForceUpdateCanvases();
            Require(Get<RectTransform>("loverHomeSdArea").gameObject.activeInHierarchy &&
                ((RectTransform)Get<Transform>("loverHomeMenu")).anchoredPosition == skipRoomRtmMenuPosition &&
                SkipRoomGridStyle() == skipRoomGridStyle,
                "Leaving Skip did not restore the existing RTM room layout.");
            if (!skipRoomReturnSettingsChecked)
            {
                Capture("skip-room-rtm-return");
                Call("ShowLoverSettingsMenu", false);
                VerifySkipRoomSettings(false);
                Capture("skip-room-rtm-settings-return");
                Call("ShowLoverHome");
                skipRoomReturnSettingsChecked = true;
                return false;
            }
            File.WriteAllText(Path.Combine(output, "skip-room-result.json"), JsonConvert.SerializeObject(new
            {
                passed = true, timeSettingsHidden = true, retiredTimeCallbackRejected = true,
                homeSdRetired = true, skipSdRefreshPreservesState = true, bottomGridUnchanged = true,
                geometryChecks = skipRoomGeometryChecks, actualSchedulePointer = true,
                friendMenuRowsMatched = true,
                rtmLayoutRestored = true, rtmSdReady = true, rtmTimeSettingsRestored = true
            }, Formatting.Indented));
            return true;
        }
    }
}
