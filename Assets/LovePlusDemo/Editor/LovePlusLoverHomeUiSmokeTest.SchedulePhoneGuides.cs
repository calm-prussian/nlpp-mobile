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
        private static bool testSchedulePhoneGuides;
        private static int schedulePhoneVisit, schedulePhoneStage, guideTicket;
        private static readonly List<int> schedulePhonePages = new List<int>();
        private static readonly (string Button, string Destination, string Back, string Guide, string Capture, int Title, int Count)[] SchedulePhoneVisits =
        {
            ("Room Bar main_btn00", "loverScheduleRoot", "Cancel", "Event Records Tutorial", "event-records", 19, 5),
            ("Room Icon btn04", "loverCalendarRoot", "Back Button", null, null, 0, 0),
            ("Room Bar main_btn02", "loverTelephoneRoot", "Back Button", "Telephone Tutorial", "telephone", 92, 4),
            ("Room Bar main_btn02", "loverTelephoneRoot", "Back Button", "Extra Date Tutorial", "extra-date", 118, 4),
            ("Room Bar main_btn02", "loverTelephoneRoot", "Back Button", null, null, 0, 0)
        };

        public static void RunSchedulePhoneGuidesFromCommandLine()
        {
            RunCapsuleYouthFromCommandLine();
            testSchedulePhoneGuides = true;
            schedulePhoneVisit = schedulePhoneStage = 0;
            schedulePhonePages.Clear();
            guideTicket = Enumerable.Range(0, 30).First(item =>
                LovePlusLoverExtraDateRules.TicketMask(CapsuleAt.Month, id => id == item) != 0);
        }

        private static bool HandleSchedulePhoneTutorial(GameObject owner)
        {
            if (owner == null) return false;
            var tutorial = owner.GetComponentsInChildren<LovePlusInformationDialog>()
                .FirstOrDefault(dialog => dialog.name.StartsWith("Tutorial Page ") &&
                    IsSchedulePhoneTutorial(dialog.transform));
            if (tutorial == null) return false;
            TryClick(tutorial.ConfirmButton);
            return true;
        }

        internal static bool IsSchedulePhoneTutorial(Transform dialog)
        {
            var owner = dialog.parent;
            if (owner.name == "Event Record Legend Page") owner = owner.parent;
            return owner.name is "Friend Schedule Tutorial" or "Event Records Tutorial" or "Telephone Tutorial" or "Extra Date Tutorial";
        }

        private static void TickSchedulePhoneGuides(LovePlusPersistentSession slot, GameObject home)
        {
            if (EditorApplication.timeSinceStartup < nextInput) return;
            nextInput = EditorApplication.timeSinceStartup + .12;
            if (schedulePhoneVisit == SchedulePhoneVisits.Length)
            {
                CompleteSchedulePhoneSave(slot, home);
                return;
            }
            var visit = SchedulePhoneVisits[schedulePhoneVisit];
            var canvas = Get<Canvas>("canvas");
            if (schedulePhoneStage == 0)
            {
                if (home?.activeInHierarchy != true || Get<LovePlusMyroomMenuTransition>("roomMenuTransition").IsPlaying) return;
                if (LovePlusMyroomUiInput.TryClick(canvas, visit.Button)) schedulePhoneStage = 1;
                return;
            }
            var help = Get<RectTransform>("roomHelp");
            if (help?.gameObject.activeInHierarchy == true)
            {
                TryClick(help.GetComponentInChildren<LovePlusInformationDialog>().ConfirmButton);
                return;
            }
            var destination = Get<GameObject>(visit.Destination);
            if (destination?.activeInHierarchy != true || destination.name == "Lover Schedule Loading") return;
            var guides = destination.GetComponentsInChildren<LovePlusInformationDialog>().Where(value => IsSchedulePhoneTutorial(value.transform)).ToArray();
            if (schedulePhoneStage <= visit.Count)
            {
                var page = schedulePhoneStage;
                Require(guides.Length == 1 && guides[0].name == "Tutorial Page " + page,
                    "Wrong page in " + visit.Guide + " at " + page);
                var dialog = guides[0];
                var owner = destination.transform.Find(visit.Guide);
                Require(owner != null && dialog.transform.IsChildOf(owner) && slot.Guide.HasSeenTutorial(visit.Title + page),
                    "The correct guide needs to write its original page flag before selection.");
                Require(dialog.ConfirmButton.Label.text == (page == 1 ? "是" : page == visit.Count ? "O K" : "下一步") &&
                    dialog.CancelButton.gameObject.activeInHierarchy == (page == 1), "Original guide button kind changed.");
                if (visit.Title == 19)
                {
                    Require(owner.GetComponentInChildren<RawImage>() == null, "Retired 3DS illustration is still visible.");
                    var legend = owner.GetComponentsInChildren<LovePlusWindowFrame>()
                        .SingleOrDefault(frame => frame.name == "Event Record Legend");
                    if (page == 2)
                    {
                        Require(legend != null && legend.rectTransform.anchoredPosition.y > dialog.rectTransform.anchoredPosition.y,
                            "Event record legend must be above its tutorial dialog.");
                        var labels = legend.GetComponentsInChildren<Text>().Select(label => label.text);
                        Require(labels.SequenceEqual(new[] { "特别事件", "纪念日事件", "实时事件", "学校事件", "其他事件", "高级约会", "约会" }),
                            "Event record legend labels or order changed.");
                        var icons = legend.GetComponentsInChildren<LovePlusHighDefinitionUiImage>();
                        var symbols = icons.Where(icon => icon.name == "Event symbol").Select(icon => icon.sprite.texture.name);
                        Require(icons.Length == 14 && icons.All(icon => icon.sprite != null &&
                                icon.mainTexture != icon.sprite.texture && icon.mainTexture.width == 256) &&
                            symbols.SequenceEqual(new[] { "Scd_TimeLine_Btn03_Obj03", "Scd_TimeLine_Btn03_Obj04", "Scd_TimeLine_Btn03_Obj01",
                                "Scd_TimeLine_Btn03_Obj02", "Scd_TimeLine_Btn02_Obj01", "Scd_TimeLine_Btn01_Obj03", "Scd_TimeLine_Btn01_Obj01" }),
                            "Event record legend must display the seven layered HD badges in order.");
                    }
                    else
                    {
                        Require(legend == null && dialog.transform.parent == owner && dialog.rectTransform.anchoredPosition == Vector2.zero,
                            "A text-only tutorial page must show only the centered dialog.");
                    }
                }
                if (visit.Title == 92) Require(!slot.Guide.HasSeenTutorial(119), "Advanced Date interrupted the main phone explanation.");
                LovePlusScenarioCapture.Capture(host, output, visit.Capture + "-" + page, 720, 1280);
                if (!TryClick(dialog.ConfirmButton)) return;
                schedulePhonePages.Add(visit.Title + page);
                schedulePhoneStage++;
                return;
            }
            Require(guides.Length == 0, "An extra or already-read tutorial appeared.");
            if (visit.Destination == "loverTelephoneRoot")
                Require(destination.GetComponentsInChildren<Button>().Any(button => button.name == "Telephone ExtraDate"),
                    "The test ticket did not satisfy the real telephone menu predicate.");
            if (!TryClick(destination.GetComponentsInChildren<Button>().Single(button => button.name == visit.Back))) return;
            schedulePhoneVisit++;
            schedulePhoneStage = 0;
        }

        private static void CompleteSchedulePhoneSave(LovePlusPersistentSession slot, GameObject home)
        {
            if (home?.activeInHierarchy != true) return;
            var save = Get<LovePlusMyroomSaveDialog>("loverSaveDialog");
            switch (schedulePhoneStage)
            {
                case 0:
                    if (LovePlusMyroomUiInput.TryClick(Get<Canvas>("canvas"), "Room Icon btn08")) schedulePhoneStage++;
                    break;
                case 1 when save.Stage == LovePlusMyroomSaveDialogStage.SaveConfirmation:
                    if (ClickCapsuleDialog("Myroom Save Yes Button")) schedulePhoneStage++;
                    break;
                case 2 when save.Stage == LovePlusMyroomSaveDialogStage.ReturnConfirmation:
                    if (ClickCapsuleDialog("Myroom Save No Button")) schedulePhoneStage++;
                    break;
                case 3 when !save.IsVisible:
                    Require(slot.TryLoad() && schedulePhonePages.Count == 13 && schedulePhonePages.All(slot.Guide.HasSeenTutorial) &&
                        !slot.Progression.LoverMode.Appointments.HasDate, "Guide readback failed or tutorials wrote an appointment.");
                    Finish();
                    break;
            }
        }
    }
}
