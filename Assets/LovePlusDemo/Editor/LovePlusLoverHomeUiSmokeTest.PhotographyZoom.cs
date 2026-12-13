using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static bool photographyZoomProof;
        private static uint photographyZoomFrameStart,photographyZoomSequenceStart;
        private static float photographyZoomFov;
        public static void RunPhotographyZoomFromCommandLine()
        {
            photographyZoomProof=true;
            RunPhotography3DFeedbackFromCommandLine();
        }
        private static bool TickPhotographyZoom(GameObject panel)
        {
            if(stage<600||stage>602)return false;
            Require(UnityEditor.EditorApplication.timeSinceStartup<photographyFeedbackDeadline,"Actual zoom camera did not advance.");
            var camera=Get<LovePlusCameraPresentationController>("cameraPresentation");
            bool Click(string name)=>TryClick(panel.GetComponentsInChildren<Button>().Single(button=>button.name==name));
            if(stage==600)
            {
                Require(photographyOwner.FeedbackSettings[4]==4&&photographyOwner.FeedbackSettings[8]==2,
                    "Original body53 + lens24 combined settings were not bound.");
                photographyZoomFov=Get<Camera>("worldCamera").fieldOfView;
                photographyZoomFrameStart=camera.PhotographyZoomFrame;photographyZoomSequenceStart=camera.PhotographyZoomNoticeSequence;
                if(!Click("Photography Zoom In"))return true;
                stage=601;return true;
            }
            if(camera.PhotographyZoomFrame-photographyZoomFrameStart<3)return true;
            if(stage==601)
            {
                Require(Mathf.Abs(camera.PhotographyZoomScale-.99f)<.000001f,"Actual zoom button did not consume original optical axis.");
                Require(camera.PhotographyZoomNoticeSequence==photographyZoomSequenceStart+1,"Original derived change flag was not published.");
                Require(Get<Camera>("worldCamera").fieldOfView<photographyZoomFov-.05f,"Optical zoom did not reach actual render projection.");
                Capture("photography-optical-zoom");
                File.WriteAllText(Path.Combine(output,"photography-optical-zoom.json"),Newtonsoft.Json.JsonConvert.SerializeObject(new
                {scale=camera.PhotographyZoomScale,magnification=camera.PhotographyMagnification,
                    beforeFov=photographyZoomFov,afterFov=Get<Camera>("worldCamera").fieldOfView,
                    changeSequence=camera.PhotographyZoomNoticeSequence,level=camera.PhotographyNoticeLevel}));
                photographyZoomFrameStart=camera.PhotographyZoomFrame;
                if(!Click("Photography Zoom Out"))return true;
                stage=602;return true;
            }
            Require(camera.PhotographyZoomScale==1,"Optical zoom did not return to1.");
            Require(Mathf.Abs(Get<Camera>("worldCamera").fieldOfView-photographyZoomFov)<.0001f,"Zoom reset did not restore projection.");
            Capture("photography-optical-zoom-restored");stage=122;return true;
        }
    }
}
