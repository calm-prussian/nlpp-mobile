using System;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusNaturalDateUiSmokeTest
    {
        private static bool reportedDateUi;
        private static bool reportedFocusedEyes;
        private static int reportedDateExitChecks, reportedDateEyesChecks, reportedDateNextChecks, reportedDatePhotoChecks;
        private static int reportedTrainCameraChecks;

        public static void RunPresentationComponentsFromCommandLine()
        {
            LovePlusDialogueScrollSmokeTest.RunFromCommandLine();
            LovePlus.Scenario.Editor.SceneCameraSituationSmokeTest.RunFromCommandLine();
        }

        private static void ResetReportedDateUi()
        {
            reportedDateUi = Environment.GetEnvironmentVariable("LOVEPLUS_NATURAL_DATE_PRESENTATION") == "1";
            reportedFocusedEyes = Environment.GetEnvironmentVariable("LOVEPLUS_NATURAL_DATE_DIALOGUE_EYES_ONLY") == "1";
            reportedDateExitChecks = reportedDateEyesChecks = reportedDateNextChecks = reportedDatePhotoChecks = 0;
            reportedTrainCameraChecks = 0;
        }

        private static void VerifyReportedDateVisibleUi()
        {
            var session = Get<LovePlus.Scenario.LovePlusLoverDateSession>("loverDateSession");
            if (session == null) return;
            var exit = Get<GameObject>("loverDateExit");
            Require(exit == null || exit.GetComponentsInChildren<Button>(true).Length == 0,
                "An original Date stage exposes the removed debug exit.");
            reportedDateExitChecks++;
            if (Get<LovePlusBackgroundPresentationController>("backgroundPresentation").CurrentScriptBackground == 46 &&
                Get<LovePlusCameraPresentationController>("cameraPresentation").CurrentSelector == 13)
            {
                var process = Get<LovePlusLoverDateSkinshipSession>("renewalDateInteraction")?.Process;
                Require(process?.SceneCameraSelector == 13 && process.Situation == 3 &&
                    Get<LovePlusOrdinaryDialogueEntry>("ordinaryDialogueEntry")?.CanEnter != true,
                    "The actual train camera lost its original side-sitting situation or wrongly permits ordinary touch.");
                reportedTrainCameraChecks++;
            }
            var eyes = Get<GameObject>("ordinaryDialogueEyesRoot");
            var camera = Get<Button>("storyPhotographyButton");
            if (eyes?.activeInHierarchy == true && camera?.gameObject.activeInHierarchy == true)
            {
                Call("UpdateOrdinaryDialogueEyes");
                LovePlusOrdinaryEyesGeometrySmokeTest.Verify(demo);
                reportedDateEyesChecks++;
            }
            var panel = Get<LovePlusLoverFreeTimePanel>("loverDateFreeTimePanel");
            if (panel?.Root?.activeInHierarchy == true)
            {
                var buttons = panel.Root.GetComponentsInChildren<Button>();
                Require(!panel.Root.GetComponentsInChildren<Text>().Any(t => t.text == "轻触画面继续" || t.text == "▶") &&
                    !buttons.Any(b => b.name == "Free Time Background"), "The placeholder free-time overlay survived.");
                Require(buttons.Any(b => b.name == "Free Time Next"), "Free time has no original normal Next action.");
                Require(camera?.gameObject.activeInHierarchy != true, "Free time shows two camera entrances.");
                reportedDateNextChecks++;
            }
            var photo = Get<LovePlus.Scenario.LovePlusPhotographySession>("loverPhotography");
            if (photo != null && photo.IsReady && !photo.IsFinished && !photo.IsStoryView &&
                Get<GameObject>("loverPhotographyRoot")?.activeInHierarchy == true)
            {
                LovePlusScriptedPhotographyUiSmokeTest.Verify(demo);
                reportedDatePhotoChecks++;
            }
        }

        private static void SaveReportedDateUiResult()
        {
            if (!reportedDateUi) return;
            // These are separate legitimate script routes: early collection
            // and train scenes deliberately forbid ordinary input. The photo
            // route must not manufacture a touch just to display its eyes.
            var covered = reportedFocusedEyes ? reportedDateEyesChecks > 0 :
                reportedDateNextChecks > 0 && reportedDatePhotoChecks > 0 && reportedTrainCameraChecks > 0;
            if (failure == null && (reportedDateExitChecks == 0 || !covered))
                failure = "The requested Date presentation coverage did not reach all real UI owners.";
            File.WriteAllText(Path.Combine(output, "reported-date-ui-result.json"), JsonConvert.SerializeObject(new
            {
                passed = failure == null, reportedDateExitChecks, reportedDateEyesChecks,
                reportedFocusedEyes,
                reportedDateNextChecks, reportedDatePhotoChecks,
                reportedTrainCameraChecks,
                resolutions = new[] { "720x1280", "720x1592" }, photographTaken, photographFinished,
                cancellationScope = "explicit host retirement, with no in-date debug exit control"
            }, Formatting.Indented));
        }
    }
}
