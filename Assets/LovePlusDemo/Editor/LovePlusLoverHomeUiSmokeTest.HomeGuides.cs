using System.Collections.Generic;
using System.Linq;
using LovePlus.Scenario;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static bool testHomeGuides;
        private const int RoomHelpVisitCount = 9;
        private static int roomHelpVisits, roomHelpStep, roomHelpSettingsStep;
        private static readonly List<int> youthGuidePages = new List<int>();

        public static void RunHomeGuidesFromCommandLine()
        {
            Require(Application.companyName == "LovePlusQA" && Application.productName.StartsWith("HelpView-"),
                "Run the settings proof in an isolated HelpView PlayerPrefs namespace.");
            Require(!PlayerPrefs.HasKey("LovePlus.Settings.HelpFrequency"), "Start with an unmigrated preferences fixture.");
            // Earlier builds persisted their default when saving any setting.
            PlayerPrefs.SetInt("LovePlus.Settings.HelpEveryTime", 1);
            PlayerPrefs.SetInt("LovePlus.Settings.TextSpeed", 3);
            PlayerPrefs.Save();
            RunCapsuleYouthFromCommandLine();
            testHomeGuides = true;
            roomHelpVisits = roomHelpStep = roomHelpSettingsStep = 0;
            youthGuidePages.Clear();
        }

        private static bool ClickYouthThroughGuides(GameObject home, Button entry)
        {
            var tutorial = home.transform.Find("Youth Tutorial");
            if (tutorial != null && tutorial.gameObject.activeInHierarchy)
            {
                var dialog = tutorial.GetComponentInChildren<LovePlusInformationDialog>();
                var page = int.Parse(dialog.name.Substring("Tutorial Page ".Length));
                if (testHomeGuides && !youthGuidePages.Contains(page))
                {
                    var slot = Get<LovePlusPersistentSession>("persistentSession");
                    Require(slot.StoryMode.PendingFollowupEvent == null && slot.Guide.HasSeenTutorial(169 + page),
                        "Youth marked a guide page late or started the episode behind the tutorial.");
                    youthGuidePages.Add(page);
                    LovePlusScenarioCapture.Capture(host, output, "youth-tutorial-" + page, 720, 1280);
                }
                TryClick(dialog.ConfirmButton);
                return false;
            }

            var help = home.transform.Find("Room Help");
            if (help != null && help.gameObject.activeInHierarchy)
            {
                var dialog = help.GetComponentInChildren<LovePlusInformationDialog>();
                if (testHomeGuides)
                {
                    Require(youthGuidePages.SequenceEqual(new[] { 1, 2, 3 }) && dialog.name == "Room Help 38" &&
                        Get<LovePlusPersistentSession>("persistentSession").StoryMode.PendingFollowupEvent == null,
                        "The second Youth tap should acknowledge its regular Help before launch.");
                    LovePlusScenarioCapture.Capture(host, output, "youth-followup-help", 720, 1280);
                }
                return TryClick(dialog.ConfirmButton);
            }

            if (!TryClick(entry)) return false;
            return home.transform.Find("Youth Tutorial")?.gameObject.activeInHierarchy != true &&
                home.transform.Find("Room Help")?.gameObject.activeInHierarchy != true;
        }

        private static void TickRoomHelp(LovePlusPersistentSession slot, GameObject home)
        {
            if (EditorApplication.timeSinceStartup < nextInput) return;
            nextInput = EditorApplication.timeSinceStartup + .12;
            var (control, field, back, index, sample) = roomHelpVisits switch
            {
                0 or 1 => ("Room Bar main_btn00", "loverScheduleRoot", "Cancel", 22, "schedule"),
                7 or 8 => ("Room Bar main_btn01", "loverNativeMailRoot", "返回", 24, "mail"),
                _ => ("Room Bar main_btn02", "loverTelephoneRoot", "Back Button", 25, "phone")
            };
            if (roomHelpStep == 0)
            {
                var everyTime = roomHelpVisits is 2 or 3 or 6;
                var settings = Get<LovePlusGameSettingsState>("gameSettings");
                if (roomHelpVisits == 0)
                {
                    Require(!settings.ShowHelpEveryTime, "An older saved default must fall back to Help once.");
                    Require(settings.TextSpeed == 3, "Updating the help default must preserve other saved settings.");
                }
                if (roomHelpSettingsStep != 0 || settings.ShowHelpEveryTime != everyTime)
                {
                    TickRoomHelpSetting(home, everyTime);
                    return;
                }
                if (home?.activeInHierarchy != true || Get<LovePlusMyroomMenuTransition>("roomMenuTransition").IsPlaying) return;
                if (LovePlusMyroomUiInput.TryClick(Get<Canvas>("canvas"), control)) roomHelpStep = 1;
                return;
            }
            if (roomHelpStep == 1)
            {
                var help = Get<RectTransform>("roomHelp");
                if (roomHelpVisits is 1 or 5 or 8)
                {
                    Require(help == null && slot.Guide.HasSeenHelp(index), "Once mode replayed known " + sample + " Help.");
                    roomHelpStep = 2;
                    return;
                }
                var dialog = help != null ? help.GetComponentInChildren<LovePlusInformationDialog>() : null;
                Require(dialog != null && dialog.name == "Room Help " + index && home.activeInHierarchy &&
                    Get<GameObject>(field)?.activeInHierarchy != true, "Room destination opened before its acknowledgement.");
                Require((slot.Guide?.HasSeenHelp(index) == true) == (roomHelpVisits is not (2 or 3)),
                    "Every-time Help altered the once bit or once Help failed to record it.");
                LovePlusScenarioCapture.Capture(host, output, "room-" + sample + "-help-" + roomHelpVisits, 720, 1280);
                if (TryClick(dialog.ConfirmButton)) roomHelpStep = 2;
                return;
            }
            var destination = Get<GameObject>(field);
            if (destination?.activeInHierarchy != true || destination.name == "Lover Schedule Loading") return;
            if (HandleSchedulePhoneTutorial(destination)) return;
            if (roomHelpVisits is 1 or 8)
                LovePlusScenarioCapture.Capture(host, output, "room-" + sample + "-reopened", 720, 1280);
            var backButton = destination.GetComponentsInChildren<Button>().Single(button => button.name == back);
            if (TryClick(backButton))
            {
                roomHelpVisits++;
                roomHelpStep = 0;
            }
        }

        private static void TickRoomHelpSetting(GameObject home, bool everyTime)
        {
            var canvas = Get<Canvas>("canvas");
            var settings = Get<GameObject>("loverInventoryRoot");
            var overlay = Get<LovePlusGameSettingsOverlay>("settingsOverlay");
            switch (roomHelpSettingsStep)
            {
                case 0 when home?.activeInHierarchy == true && !Get<LovePlusMyroomMenuTransition>("roomMenuTransition").IsPlaying:
                    if (LovePlusMyroomUiInput.TryClick(canvas, "Room Icon btn09")) roomHelpSettingsStep++;
                    break;
                case 1 when settings?.activeInHierarchy == true && settings.name == "Lover Settings Menu":
                    if (TryClick(settings.GetComponentsInChildren<Button>().Single(button => button.name == "Sound Display Settings")))
                        roomHelpSettingsStep++;
                    break;
                case 2 when overlay.IsVisible:
                    var choice = canvas.GetComponentsInChildren<LovePlusTexturedButton>()
                        .Single(button => button.name == (everyTime ? "Every Time Button" : "Once Button"));
                    if (!TryClick(choice)) return;
                    Require(choice.Selected && LovePlusGameSettingsStore.Load().ShowHelpEveryTime == everyTime,
                        "Clicking Help View did not select and persist the option.");
                    LovePlusScenarioCapture.Capture(host, output, "help-view-setting-" + roomHelpVisits, 720, 1280);
                    roomHelpSettingsStep++;
                    break;
                case 3 when overlay.IsVisible:
                    if (TryClick(canvas.GetComponentsInChildren<Button>().Single(button => button.name == "Settings Back Button")))
                        roomHelpSettingsStep++;
                    break;
                case 4 when !overlay.IsVisible && settings?.activeInHierarchy == true:
                    if (TryClick(settings.GetComponentsInChildren<Button>().Single(button => button.name == "Back Button")))
                        roomHelpSettingsStep = 0;
                    break;
            }
        }
    }
}
