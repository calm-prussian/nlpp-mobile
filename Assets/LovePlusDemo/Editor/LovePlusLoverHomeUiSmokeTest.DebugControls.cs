using System;
using System.Globalization;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static bool testLoverDebugControls;
        private static int loverDebugStep;

        public static void RunDebugControlsFromCommandLine()
        {
            testLoverDebugControls = true;
            loverDebugStep = 0;
            RunRoomSubpagesFromCommandLine();
        }

        private static void TickLoverDebugControls(LovePlusPersistentSession session)
        {
            var canvas = Get<Canvas>("canvas");
            Button Button(string name) => canvas.GetComponentsInChildren<Button>().FirstOrDefault(b => b.name == name);
            bool Click(string name) => Button(name) is Button button && TryClick(button);
            InputField Field(string name) => canvas.GetComponentsInChildren<InputField>().Single(f => f.name == name + " Input");
            var store = new LovePlusJsonSaveStore(Path.Combine(output, "saves"));
            var restored = new LovePlusPersistentSession(store, session.SlotName);
            var target = RoomSubpagesClock.AddDays(1).AddMinutes(-45);
            var nextDeviceMinute = RoomSubpagesClock.AddMinutes(1);
            switch (loverDebugStep)
            {
                case 1:
                    var badge = Get<GameObject>("loverHomeRoot").GetComponentsInChildren<Button>().Single(b => b.name == "Mode Friend Icon");
                    if (!TryClick(badge)) return;
                    var debugPanel = Get<LovePlusFriendProgressPanel>("friendProgressPanel");
                    Require(debugPanel != null && debugPanel.IsVisible && debugPanel.IsLoverMode, "RT debug modal did not open");
                    CaptureVersion12("rt-status");
                    break;
                case 2:
                    if (!Click("Close Progress")) return;
                    Call("ShowLoverSettingsMenu", false);
                    break;
                case 3: case 7: case 11:
                    if (!Click("Lover UI Debug Settings")) return;
                    break;
                case 4:
                    if (!Click("Debug Lover Player")) return;
                    Field("女友好感度").text = "500";
                    Field("女友心情").text = "200";
                    Field("金钱").text = "4321";
                    Field("行动力").text = "21";
                    Field("运动").text = "168";
                    Field("知识").text = "84";
                    Field("感性").text = "42";
                    Field("魅力").text = "126";
                    CaptureVersion12("debug-player");
                    break;
                case 5:
                    if (!Click("Debug Apply Player")) return;
                    break;
                case 6:
                    Require(restored.TryLoad() && restored.Progression.LoverMode.Wallet.balance == 4321 &&
                        restored.Progression.LoverMode.Friendship == 500 && restored.Progression.LoverMode.Feeling == 200 &&
                        restored.Progression.PlayerActive.Current == 21 &&
                        new LovePlusPlayerAbilityState(restored.ScenarioState).Snapshot().SequenceEqual(new[]{168,84,42,126}),
                        "Player edits did not persist in the selected slot");
                    Call("ShowLoverSettingsMenu", false);
                    break;
                case 8:
                    if (!Click("Debug Lover Clock")) return;
                    Field("Clock Year").text = target.Year.ToString("0000", CultureInfo.InvariantCulture);
                    Field("Clock Month").text = target.Month.ToString("00", CultureInfo.InvariantCulture);
                    Field("Clock Day").text = target.Day.ToString("00", CultureInfo.InvariantCulture);
                    Field("Clock Hour").text = target.Hour.ToString("00", CultureInfo.InvariantCulture);
                    Field("Clock Minute").text = target.Minute.ToString("00", CultureInfo.InvariantCulture);
                    CaptureVersion12("debug-clock");
                    break;
                case 9:
                    if (!Click("Debug Apply Clock")) return;
                    break;
                case 10:
                    Require(restored.TryLoad() && restored.StoryMode.LoverCurrentDay.ObservedAt == target &&
                        LovePlusLoverClockSynchronizationState.ReadOffset(restored.ScenarioState) == target - RoomSubpagesClock,
                        "Cross-day clock edit did not persist");
                    Require(Get<GameObject>("loverHomeRoot").activeInHierarchy, "Clock edit did not reopen Home");
                    var fashion = Get<LovePlusLoverHomeFashionState>("loverHomeFashion");
                    Require(fashion.Current != null && Get<uint>("loverHomeFashionVisualRevision") == fashion.Revision &&
                        Get<bool>("loverHomeNativeActionsAvailable"), "Cross-day Home did not publish its outfit and resume event checks");
                    typeof(LovePlusDemoBootstrap).GetField("loverEditorClock", Private)
                        .SetValue(host, (Func<DateTime>)(() => nextDeviceMinute));
                    Call("ShowLoverSettingsMenu", false);
                    break;
                case 12:
                    if (!Click("Debug Lover Clock")) return;
                    var expected = target.AddMinutes(1);
                    Require(Field("Clock Year").text == expected.Year.ToString("0000", CultureInfo.InvariantCulture) &&
                        Field("Clock Month").text == expected.Month.ToString("00", CultureInfo.InvariantCulture) &&
                        Field("Clock Day").text == expected.Day.ToString("00", CultureInfo.InvariantCulture) &&
                        Field("Clock Hour").text == expected.Hour.ToString("00", CultureInfo.InvariantCulture) &&
                        Field("Clock Minute").text == expected.Minute.ToString("00", CultureInfo.InvariantCulture),
                        "The adjusted clock did not advance with the device clock");
                    break;
                case 13:
                    if (!Click("Debug Restore Device Clock")) return;
                    break;
                default:
                    Require(restored.TryLoad() && restored.StoryMode.LoverCurrentDay.ObservedAt == nextDeviceMinute &&
                        LovePlusLoverClockSynchronizationState.ReadOffset(restored.ScenarioState) == TimeSpan.Zero &&
                        Get<GameObject>("loverHomeRoot").activeInHierarchy && Get<bool>("loverHomeNativeActionsAvailable"),
                        "Following the device clock did not persist and reopen Home");
                    Debug.Log("LOVER_DEBUG_CONTROLS_PASS");
                    Finish();
                    return;
            }
            loverDebugStep++;
        }
    }
}
