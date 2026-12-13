using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLplusHomeUiSmokeTest
    {
        private static bool presentationReview;
        private static int presentationStep;
        private static double presentationDeadline, presentationNextInput;
        private static ScenarioRuntime presentationVm;
        private static readonly List<object> presentationCommands = new List<object>();

        public static void RunRpsReviewFromCommandLine()
        {
            Environment.SetEnvironmentVariable("LOVEPLUS_LPLUS_UI_RPS_REVIEW", "1");
            RunFromCommandLine();
        }
        private static void ResetPresentationReview()
        {
            presentationReview = Environment.GetEnvironmentVariable("LOVEPLUS_LPLUS_UI_RPS_REVIEW") == "1";
            presentationStep = 0; presentationVm = null; presentationCommands.Clear();
            presentationNextInput = 0;
        }
        private static bool DrivePresentationReview(LovePlusLplusHomeSession session)
        {
            if (!presentationReview || session == null) return false;
            if (presentationStep == 0)
            {
                if (!session.CanOpenTools || Get<LovePlusScreenTransition>("lplusTransition").IsRunning) return false;
                CapturePresentation("rps-idle");
                var debug = Get<GameObject>("scenarioDebugOverlayRoot");
                var debugVisible = debug.activeSelf; debug.SetActive(false);
                try { CaptureHudReview(); }
                finally { debug.SetActive(debugVisible); }
                Require(session.RequestTools(), "Actual L+ RPS menu could not open.");
                presentationStep = 1; presentationDeadline = EditorApplication.timeSinceStartup + 90;
                return true;
            }
            Require(EditorApplication.timeSinceStartup < presentationDeadline, "Actual RPS introduction did not reach its translated opening line.");
            if (presentationStep == 1)
            {
                var menu = Get<LovePlusLplusToolPanel>("lplusToolsPanel").Menu;
                menu.Select(2); menu.Select(24); presentationStep = 2;
                return true;
            }
            var vm = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
            if (vm != null && !ReferenceEquals(vm, presentationVm))
            {
                presentationVm = vm;
                vm.NativeCommandExecuted += (context, result) =>
                    presentationCommands.Add(new {id=context.Operation.function_id,args=context.Arguments.ToArray()});
            }
            var line = Get<Text>("dialogueLineText");
            var camera = Get<LovePlusCameraPresentationController>("cameraPresentation");
            var fullLine = (string)typeof(LovePlusDialoguePresenter).GetField("scenarioLineText",Private)
                .GetValue(Get<LovePlusDialoguePresenter>("dialoguePresenter"));
            if (session.CanTouchKeywords)
            {
                var choices = session.ShowingKeywordAnswers
                    ? session.Conversation.AnswerChoices.Select(x => (x.Index,x.Caption)).ToArray()
                    : session.Conversation.Choices.Select(x => (x.Index,x.Caption)).ToArray();
                File.WriteAllText(Path.Combine(output,"rps-choices.json"),JsonConvert.SerializeObject(choices));
                var yes = choices.FirstOrDefault(x => !string.IsNullOrEmpty(x.Caption) && !x.Caption.Contains("不") &&
                    (x.Caption.Contains("好") || x.Caption.Contains("玩") || x.Caption.Contains("来吧") ||
                        x.Caption is "嗯" or "是" or "要" or "做"));
                if (yes.Caption != null)
                {
                    var button = Get<LovePlusLplusHomePanel>("lplusHomePanel").Root.GetComponentsInChildren<Button>()
                        .FirstOrDefault(x => x.name == "Lplus Keyword Bubble " + yes.Index && x.IsInteractable());
                    if (button != null) ClickVisibleChoice(button);
                }
            }
            if (line.gameObject.activeInHierarchy && line.text == fullLine &&
                (line.text.Contains("手下留情") || line.text.Contains("先出石头")) && !camera.IsTransitioning)
            {
                CapturePresentation("rps-dialogue");
                File.WriteAllText(Path.Combine(output,"rps-commands.json"),JsonConvert.SerializeObject(presentationCommands,Formatting.Indented));
                // This review observes the introduction, not a synthetic RPS result.
                // Normal Stop/Destroy retires the VM and rolls back the isolated entry.
                phase = 4; Finish();
                return true;
            }
            if (vm?.PendingTicket?.Kind == ScenarioTicketKind.Dialogue && line.gameObject.activeInHierarchy &&
                !camera.IsTransitioning && EditorApplication.timeSinceStartup >= presentationNextInput)
            {
                if (line.text != fullLine) return true;
                Call("OnScenarioAdvance"); presentationNextInput = EditorApplication.timeSinceStartup + .3;
            }
            return true;
        }
        private static void CapturePresentation(string name)
        {
            var projections = new List<object>();
            var camera = Get<Camera>("worldCamera");
            var controller = Get<LovePlusCameraPresentationController>("cameraPresentation");
            var debug = Get<GameObject>("scenarioDebugOverlayRoot");
            var debugVisible = debug.activeSelf; debug.SetActive(false);
            var wide = (bool)typeof(LovePlusCameraPresentationController).GetField("fullActivityFraming",Private).GetValue(controller);
            try
            {
                if (name == "rps-dialogue")
                {
                    controller.SetFullActivityFraming(true);
                    LovePlusScenarioCapture.Capture(demo,output,name+"-wide-720x1592",720,1592);
                    controller.SetFullActivityFraming(wide);
                }
                foreach (var size in new[] {new Vector2Int(720,1280),new Vector2Int(720,1592),new Vector2Int(240,320)})
                    LovePlusScenarioCapture.Capture(demo,output,name+"-"+size.x+"x"+size.y,size.x,size.y,
                        inspect: view => projections.Add(new {size.x,size.y,view.fieldOfView,view.aspect}));
            }
            finally { controller.SetFullActivityFraming(wide); debug.SetActive(debugVisible); }
            var background = Get<LovePlusBackgroundPresentationController>("backgroundPresentation");
            var coordinate = Get<Transform>("originalCharacterCoordinateRoot");
            float[] V(Vector3 v) => new[]{v.x,v.y,v.z};
            File.WriteAllText(Path.Combine(output,name+".json"),JsonConvert.SerializeObject(new {
                camera=controller.CurrentSelector,asset=controller.CurrentAsset,sourceFov=controller.OriginalFieldOfViewDegrees,
                appliedFov=camera.fieldOfView,aspect=camera.aspect,position=V(camera.transform.position),
                rotation=V(camera.transform.eulerAngles),coordinate=V(coordinate.position),scale=V(coordinate.lossyScale),
                background=background.Current?.Resource.background_id,background.BackgroundVisible,
                line=Get<Text>("dialogueLineText").text,projections
            },Formatting.Indented));
        }
    }
}
