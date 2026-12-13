using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static bool photographyBackgroundProof;
        private static readonly List<(Transform transform, Vector3 position, Quaternion rotation, Vector3 scale, int slot)> photographyBackgroundBefore =
            new List<(Transform, Vector3, Quaternion, Vector3, int)>();

        public static void RunPhotographyDynamicBackgroundFromCommandLine()
        {
            var girl = Environment.GetEnvironmentVariable("LOVEPLUS_PHOTOGRAPHY_QA_GIRL") ?? "0";
            if (!uint.TryParse(girl, out photographyActorGirl) || photographyActorGirl > 2)
                throw new ArgumentException("LOVEPLUS_PHOTOGRAPHY_QA_GIRL requires 0, 1, or 2.");
            photographyBackgroundProof = true;
            RunPhotographyFromCommandLine();
        }

        private static void CapturePhotographyBackgroundState()
        {
            var background=Get<LovePlusBackgroundPresentationController>("backgroundPresentation");
            var dynamic=(LovePlusDynamicBackgroundPresentationController)typeof(LovePlusBackgroundPresentationController)
                .GetField("dynamicPresentation",Private).GetValue(background);
            Require(dynamic!=null&&dynamic.IsReady&&dynamic.CurrentScene!=null,"Real903 dynamic background fixture is not loaded.");
            var parts=(IEnumerable)typeof(LovePlusDynamicBackgroundPresentationController).GetField("loadedParts",Private).GetValue(dynamic);
            photographyBackgroundBefore.Clear();
            foreach(var part in parts)
            {
                var type=part.GetType();
                var transform=((GameObject)type.GetProperty("Container").GetValue(part)).transform;
                photographyBackgroundBefore.Add((transform,transform.localPosition,transform.localRotation,transform.localScale,
                    (int)type.GetProperty("NativeSlot").GetValue(part)));
            }
            Require(photographyBackgroundBefore.Any(p=>p.slot<0&&(p.position.sqrMagnitude>.0001f||Quaternion.Angle(p.rotation,Quaternion.identity)>.01f)),
                "Real room placement must exercise a nonzero original position or rotation.");
        }

        private static void VerifyPhotographyBackgroundState(bool restored)
        {
            var background=Get<LovePlusBackgroundPresentationController>("backgroundPresentation");
            Require(restored ? !background.PhotographyNativeBackgroundOffset.HasValue :
                background.PhotographyNativeBackgroundOffset==Vector3.zero,"903 used a3D framing table or lost background lifetime.");
            var dynamic=(LovePlusDynamicBackgroundPresentationController)typeof(LovePlusBackgroundPresentationController)
                .GetField("dynamicPresentation",Private).GetValue(background);
            Require(dynamic.UsesNativePhotographyCoordinates!=restored,"Task88 coordinate scope was not restored.");
            var camera=Get<LovePlusCameraPresentationController>("cameraPresentation");
            Require((bool)typeof(LovePlusCameraPresentationController).GetField("photographyCoordinatesActive",Private).GetValue(camera)!=restored,
                "Camera native scope must follow Task88, not its optional3D framing.");
            if(!restored)
            {
                var originalRoot=(Transform)typeof(LovePlusCameraPresentationController).GetField("originalCharacterRoot",Private).GetValue(camera);
                var native=new Vector3(37,141,-83);
                var expectedWorld=originalRoot.TransformPoint(new Vector3(-native.x,native.y,native.z)*.01f);
                Require(Vector3.Distance(camera.PhotographyWorldPoint(native),expectedWorld)<.00001f&&
                    Vector3.Distance(camera.PhotographyNativeOrigin(expectedWorld),native)<.0001f,
                    "Actual903 camera and native reflected scene do not share a basis.");
            }
            foreach(var part in photographyBackgroundBefore)
            {
                var expectedPosition=restored||part.slot>=0?part.position:Vector3.zero;
                var expectedRotation=restored||part.slot>=0?part.rotation:Quaternion.identity;
                Require(Vector3.Distance(part.transform.localPosition,expectedPosition)<.00001f&&
                    Quaternion.Angle(part.transform.localRotation,expectedRotation)<.001f&&part.transform.localScale==part.scale,
                    "Task88 original1821e8/1825a8 background position/rotation boundary differs: "+part.transform.name);
            }
        }

        private static bool TickPhotographyBackground()
        {
            if(stage==120)return false;
            var panel=Get<GameObject>("loverPhotographyRoot");
            Require(photographyDriver.Runtime.Status!=ScenarioRuntimeStatus.Faulted,"903 background VM fault: "+photographyDriver.Runtime.Error);
            if(stage==121||stage==701)
            {
                if(!photographyOwner.IsReady||panel==null||!panel.activeInHierarchy)return true;
                Require(photographyOwner.Girl == photographyActorGirl && photographyOwner.Pose == 8 && photographyOwner.Framing == null,
                    "Fixture did not execute actual903 pose8 for the requested heroine.");
                VerifyPhotographyBackgroundState(false);
                if (stage == 121) VerifyPhotographyPreview();
                //A second readiness observation must not overwrite the saved native state.
                Get<LovePlusBackgroundPresentationController>("backgroundPresentation").BeginPhotographyBackgroundState();
                VerifyPhotographyBackgroundState(false);
                Capture(stage==121?"photography-2d-dynamic-ready":"photography-2d-dynamic-cancel-ready");
                if(stage==701)
                {
                    Call("StopOriginalScenario",true);
                    VerifyPhotographyBackgroundState(true);
                    Require(Get<GameObject>("loverPhotographyRoot")==null,"Cancelled Task88 left photography UI active.");
                    Require(new LovePlusCameraWork(photographyState).ReadOriginalField(0x34)==1,"Cancel changed completed photograph count.");
                    Require(new LovePlusPhotoAlbum(Path.Combine(photographyRoot,"photographs")).Read().Count==1,"Cancel created another external photo.");
                    var current=Directory.GetFiles(Path.Combine(output,"saves"),"*.json",SearchOption.AllDirectories)
                        .Where(path=>!path.Contains("photographs")).Select(File.ReadAllText).Aggregate("",(a,b)=>a+b);
                    Require(current==photographySaveBefore,"Cancelled isolated camera published gameplay state.");
                    File.WriteAllText(Path.Combine(output,"photography-2d-background-proof.json"),
                        Newtonsoft.Json.JsonConvert.SerializeObject(new{native=903,girl=photographyActorGirl,pose=8,background=483,stationary=photographyBackgroundBefore.Count(p=>p.slot<0),
                            completed=1,cancelled=1,reset=true,restored=true,originalPoseTableNotUsed=true}));
                    Capture("photography-2d-dynamic-restored");Finish();return true;
                }
                if(!TryClick(panel.GetComponentsInChildren<Button>().Single(button=>button.name=="Photography Shutter")))return true;
                Require(Get<Text>("loverPhotographyStatus").text=="照片已保存。","903 real dynamic background capture failed.");
                Require(new LovePlusCameraWork(photographyState).ReadOriginalField(0x34)==1,"Actual903 capture did not commit.");
                stage=700;return true;
            }
            if(stage==700)
            {
                if(!TryClick(panel.GetComponentsInChildren<Button>().Single(button=>button.name=="Photography Finish")))return true;
                Require(photographyDriver.Runtime.Status==ScenarioRuntimeStatus.Completed,"903 finish did not complete907/1059.");
                VerifyPhotographyBackgroundState(true);
                VerifyEventPhotographView();
                if (Environment.GetEnvironmentVariable("LOVEPLUS_PHOTOGRAPHY_LIFETIME_QA") != "1")
                    photographyOwner=new LovePlusPhotographySession(photographyState);
                StartPhotographyVm(60);stage=701;return true;
            }
            throw new InvalidOperationException("Unexpected dynamic photography stage: "+stage);
        }

        private static void VerifyEventPhotographView()
        {
            var album = new LovePlusPhotoAlbum(Path.Combine(photographyRoot, "photographs"));
            var frame = File.ReadAllBytes(album.Read().Single().ImagePath);
            var previousOwner = new LovePlusPhotographySession(photographyState);
            Call("PresentEventPhotograph", previousOwner, frame);
            Call("PresentEventPhotograph", photographyOwner, frame);
            var view = Get<GameObject>("scheduledPhotographView");
            var image = view?.GetComponentInChildren<RawImage>();
            Require(image != null && image.texture != null && !image.raycastTarget &&
                view.GetComponent<Image>().color == Color.white, "The existing memorial photo view lost its frame or its border.");
            Call("PresentEventPhotograph", previousOwner, null);
            Require(ReferenceEquals(view, Get<GameObject>("scheduledPhotographView")) && view.activeInHierarchy,
                "Retiring a stale photo owner hid the active photograph.");
            Capture("event-photograph-owner");
            Call("PresentEventPhotograph", photographyOwner, null);
            Require(Get<GameObject>("scheduledPhotographView") == null && !view.activeSelf && album.Read().Count == 1,
                "Closing the active photograph left a view or changed the ordinary album.");
            Debug.Log("LOVEPLUS_EVENT_PHOTOGRAPH_VIEW_OK");
        }
    }
}
