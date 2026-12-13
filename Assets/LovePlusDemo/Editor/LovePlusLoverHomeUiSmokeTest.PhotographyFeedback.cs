using System;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static bool photographyFeedbackProof;
        private static uint photographyOrbitFrameStart;
        private static float photographyOrbitInitialDistance;
        private static Vector3 photographyOrbitBefore;
        private static void DragPhotographyView(GameObject panel,Vector2 normalized)
        {
            var drag=panel.GetComponentInChildren<LovePlusPhotographyViewDrag>();
            Require(drag!=null,"3D photography has no actual drag surface.");
            var canvas=drag.GetComponentInParent<Canvas>().rootCanvas;
            var width=((RectTransform)canvas.transform).rect.width*canvas.scaleFactor;
            var data=new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current){delta=normalized*width};
            UnityEngine.EventSystems.ExecuteEvents.Execute(drag.gameObject,data,UnityEngine.EventSystems.ExecuteEvents.dragHandler);
        }
        private static bool photographyFeedback3D;
        public static void RunPhotography3DFeedbackFromCommandLine()
        { photographyFeedback3D=true; RunPhotographyFeedbackFromCommandLine(); }
        private static readonly System.Collections.Generic.HashSet<uint> photographyFeedbackVoices = new System.Collections.Generic.HashSet<uint>();
        private static uint photographyRecognitionBefore;
        private static int photographyRecognizedVoice = -1;
        private static int photographyFeedbackVoiceCount;
        private static int photographyFeedbackEmotion;
        private static double photographyFeedbackDeadline;
        public static void RunPhotographyFeedbackFromCommandLine()
        {
            photographyFeedbackProof=true; photographyFeedbackVoiceCount=0;
            Run(false,photography:true);
        }
        private static bool TickPhotographyFeedback(LovePlusPersistentSession persistent)
        {
            if(stage<121)return false;
            var panel=Get<GameObject>("loverPhotographyRoot");
            var feedback=Get<LovePlusPhotographyFeedback>("loverPhotographyFeedback");
            if(photographyZoomProof&&TickPhotographyZoom(panel))return true;
            bool Click(string name)
            {
                Require(panel!=null&&panel.activeInHierarchy,"Photography feedback UI disappeared.");
                return TryClick(panel.GetComponentsInChildren<Button>().Single(button=>button.name==name));
            }
            if(stage==121)
            {
                Require(photographyDriver.Runtime.Status!=ScenarioRuntimeStatus.Faulted,"Feedback VM fault: "+photographyDriver.Runtime.Error);
                if(!photographyOwner.IsReady||panel==null||!panel.activeInHierarchy)return true;
                Require(feedback!=null,"Actual Task88 feedback owner was not attached.");
                if(photographyFeedback3D) Require(photographyOwner.Pose<6 && photographyOwner.FeedbackSettings[9]==1 && photographyOwner.FeedbackSettings[10]==3,"Actual902 or special body was not selected.");
                if(!photographyFeedback3D)
                {
                var lens=Get<LovePlusCameraPresentationController>("cameraPresentation");
                var distance=lens.PhotographyDistanceCentimeters;
                Require(distance.HasValue,"Actual photography lens owner was not attached.");
                lens.PhotographyWorldPose(out var beforePosition,out var beforeTarget);
                Require(Click("Photography Lens Near"),"Near lens button was not clickable.");
                Require(lens.PhotographyDistanceCentimeters==distance.Value-2,"Near button did not consume original axis pulse.");
                lens.PhotographyWorldPose(out var afterPosition,out var afterTarget);
                Require(Vector3.Distance(beforePosition,afterPosition)>.005f,"Actual camera did not move after lens input.");
                Require(Mathf.Abs(Vector3.Distance(lens.PhotographyNativeOrigin(afterPosition),lens.PhotographyNativeOrigin(afterTarget))-(distance.Value-2))<.02f,
                    "Visible camera did not use original lens distance.");
                Capture("photography-lens-near");
                Require(Click("Photography Lens Far"),"Far lens button was not clickable.");
                Require(lens.PhotographyDistanceCentimeters==distance,"Lens pulse did not return to original distance.");
                File.WriteAllText(Path.Combine(output,"photography-lens-native.json"),Newtonsoft.Json.JsonConvert.SerializeObject(new
                { initial=distance.Value,near=distance.Value-2,restored=lens.PhotographyDistanceCentimeters,pose=photographyOwner.Pose }));
                }
                photographyFeedbackDeadline=EditorApplication.timeSinceStartup+45;
                Get<UnityScenarioPresentationSink>("scenarioPresentation").VoiceStarted += CountPhotographyFeedbackVoice;
                if(photographyFeedback3D)
                {
                    var lens=Get<LovePlusCameraPresentationController>("cameraPresentation");
                    photographyOrbitInitialDistance=lens.PhotographyDistanceCentimeters.Value;
                    lens.PhotographyWorldPose(out photographyOrbitBefore,out _);
                    //Original181ee4 +164488 neutral pose4 puts the camera in
                    //the actor's +45-degree facing direction. Compare the
                    //actual world relationship, not two camera-only conversions.
                    var actor=Get<LovePlusExternalModelCommandSession>("scenarioFashionSession").ActiveVisual.transform;
                    var facing=actor.forward;facing.y=0;facing.Normalize();
                    var toCamera=photographyOrbitBefore-actor.position;toCamera.y=0;toCamera.Normalize();
                    var framing=photographyOwner.Framing;
                    var originalPosition=LovePlusPhotographyFraming.For(photographyOwner.Girl,photographyOwner.Pose);
                    var originalYaw=-originalPosition.Yaw*2f*.0000479369f;
                    var originalToCamera=new Vector3(Mathf.Sin(originalYaw),0,Mathf.Cos(originalYaw));
                    var originalFacing=new Vector3(Mathf.Sin(framing.ActorYawRadians),0,Mathf.Cos(framing.ActorYawRadians));
                    var expectedDot=Vector3.Dot(originalFacing,originalToCamera);
                    var actualDot=Vector3.Dot(facing,toCamera);
                    File.WriteAllText(Path.Combine(output,"photography-coordinate-contract.json"),Newtonsoft.Json.JsonConvert.SerializeObject(new
                    {girl=photographyOwner.Girl,pose=photographyOwner.Pose,expectedDot,actualDot,
                        facing=new[]{facing.x,facing.y,facing.z},toCamera=new[]{toCamera.x,toCamera.y,toCamera.z},
                        actorPosition=new[]{actor.position.x,actor.position.y,actor.position.z},
                        actorEuler=new[]{actor.eulerAngles.x,actor.eulerAngles.y,actor.eulerAngles.z}}));
                    Require(Mathf.Abs(expectedDot-actualDot)<.002f,"Photography actor and camera do not share the original coordinate basis.");
                    DragPhotographyView(panel,new Vector2(.2f,.1f));photographyOrbitFrameStart=Get<LovePlusCameraPresentationController>("cameraPresentation").PhotographyViewFrame;
                    stage=127;return true;
                }
                stage=122;return true;
            }
            Require(EditorApplication.timeSinceStartup<photographyFeedbackDeadline,"Photography feedback/exit did not progress.");
            if(stage==127)
            {
                if(Get<LovePlusCameraPresentationController>("cameraPresentation").PhotographyViewFrame-photographyOrbitFrameStart<4)return true;
                var lens=Get<LovePlusCameraPresentationController>("cameraPresentation");
                Require(Vector2.Distance(lens.PhotographyInputDegrees,new Vector2(-9,18))<.001f,"Pointer drag did not reach calibrated input owner.");
                lens.PhotographyWorldPose(out var moved,out var target);
                VerifyPhotographyCoordinateRoundtrip(lens);
                File.WriteAllText(Path.Combine(output,"photography-drag-frames.json"),Newtonsoft.Json.JsonConvert.SerializeObject(new
                {startFrame=photographyOrbitFrameStart,endFrame=lens.PhotographyViewFrame,
                    before=new[]{photographyOrbitBefore.x,photographyOrbitBefore.y,photographyOrbitBefore.z},
                    after=new[]{moved.x,moved.y,moved.z},input=new[]{lens.PhotographyInputDegrees.x,lens.PhotographyInputDegrees.y}}));
                Require(Vector3.Distance(moved,photographyOrbitBefore)>.05f,"Actual3D camera did not consume dragging.");
                Capture("photography-3d-dragged");
                Require(Click("Photography Lens Near"),"3D near button missing.");
                photographyOrbitFrameStart=Get<LovePlusCameraPresentationController>("cameraPresentation").PhotographyViewFrame;stage=128;return true;
            }
            if(stage==128)
            {
                if(Get<LovePlusCameraPresentationController>("cameraPresentation").PhotographyViewFrame-photographyOrbitFrameStart<4)return true;
                var lens=Get<LovePlusCameraPresentationController>("cameraPresentation");
                lens.PhotographyWorldPose(out var position,out var target);
                Require(lens.PhotographyDistanceCentimeters==photographyOrbitInitialDistance-2,"3D lens did not consume original axis pulse.");
                Require(Mathf.Abs(Vector3.Distance(lens.PhotographyNativeOrigin(position),lens.PhotographyNativeOrigin(target))*.5f-(photographyOrbitInitialDistance-2))<.02f,"164488 actual3D radius differs from lens owner.");
                File.WriteAllText(Path.Combine(output,"photography-3d-input.json"),Newtonsoft.Json.JsonConvert.SerializeObject(new
                {pitch=lens.PhotographyInputDegrees.x,yaw=lens.PhotographyInputDegrees.y,radius=Vector3.Distance(lens.PhotographyNativeOrigin(position),lens.PhotographyNativeOrigin(target))*.5f,
                    position=new[]{position.x,position.y,position.z},target=new[]{target.x,target.y,target.z}}));
                Require(Click("Photography Lens Far"),"3D far button missing.");
                DragPhotographyView(panel,new Vector2(-.2f,-.1f));photographyOrbitFrameStart=Get<LovePlusCameraPresentationController>("cameraPresentation").PhotographyViewFrame;stage=129;return true;
            }
            if(stage==129)
            {
                if(Get<LovePlusCameraPresentationController>("cameraPresentation").PhotographyViewFrame-photographyOrbitFrameStart<8)return true;
                var lens=Get<LovePlusCameraPresentationController>("cameraPresentation");
                Require(lens.PhotographyInputDegrees.sqrMagnitude<.0001f,"Opposite drag did not restore input.");
                Require(lens.PhotographyDistanceCentimeters==photographyOrbitInitialDistance,"3D far did not restore radius.");
                Capture("photography-3d-view-restored");stage=photographyZoomProof?600:122;return true;
            }
            if(stage==122)
            {
                if(feedback.Suspended||feedback.Clock.SpeechCooldown>0||Get<UnityScenarioPresentationSink>("scenarioPresentation").IsVoiceSequencePlaying)return true;
                if(!Click("Photography Speech Open"))return true;
                Get<InputField>("loverPhotographySpeechInput").text="コッチ";
                photographyFeedbackVoiceCount=0;
                Capture("photography-recognized-text");
                stage=126;return true;
            }
            if(stage==126)
            {
                if(feedback.Suspended||feedback.Clock.SpeechCooldown>0||Get<UnityScenarioPresentationSink>("scenarioPresentation").IsVoiceSequencePlaying)return true;
                photographyRecognitionBefore=feedback.RecognitionSequence;
                photographyFeedbackVoices.Clear();
                if(!Click("Photography Speech Submit"))return true;
                stage=123;return true;
            }
            if(stage==123)
            {
                if(feedback.RecognitionSequence==photographyRecognitionBefore)return true;
                Require(feedback.LastRecognitionAction==310,"Recognized word selected a different original speech action: "+feedback.LastRecognitionAction);
                photographyRecognizedVoice=feedback.LastRecognitionVoice;
                if(!photographyFeedbackVoices.Contains((uint)photographyRecognizedVoice))return true;
                File.WriteAllText(Path.Combine(output,"photography-recognition-native.json"),Newtonsoft.Json.JsonConvert.SerializeObject(new
                {sequence=feedback.RecognitionSequence,selectedAction=feedback.LastRecognitionAction,selectedVoice=photographyRecognizedVoice,
                    currentAction=feedback.Action.CurrentAction,voiceEvents=photographyFeedbackVoices.ToArray()}));
                Require(feedback.Voices.LastPlayed>=0,"Actual voice event had no original selected queue entry.");
                Capture("photography-real-reply");
                if(!Click("Photography Shutter"))return true;
                Require(Get<Text>("loverPhotographyStatus").text=="照片已保存。","Feedback photograph was not written.");
                photographyFeedbackEmotion=feedback.Emotion.Value;
                stage=124;return true;
            }
            if(stage==124)
            {
                if(!Click("Photography Finish"))return true;
                Require(photographyDriver.Runtime.Status==ScenarioRuntimeStatus.Suspended,"Finish bypassed original voice/model waits.");
                photographyFeedbackDeadline=EditorApplication.timeSinceStartup+45;
                stage=125;return true;
            }
            if(stage==125)
            {
                Require(photographyDriver.Runtime.Status!=ScenarioRuntimeStatus.Faulted,"Feedback return fault: "+photographyDriver.Runtime.Error);
                if(photographyDriver.Runtime.Status!=ScenarioRuntimeStatus.Completed)return true;
                Get<UnityScenarioPresentationSink>("scenarioPresentation").VoiceStarted -= CountPhotographyFeedbackVoice;
                Require(Get<LovePlusPhotographyFeedback>("loverPhotographyFeedback")==null,"907 left the transient feedback owner attached.");
                Require(!Get<LovePlusCameraPresentationController>("cameraPresentation").PhotographyDistanceCentimeters.HasValue,"Photography kept lens input owner after exit.");
                var models=Get<LovePlusExternalModelCommandSession>("scenarioFashionSession");
                var gaze=models.ActiveVisual.GetComponent<LovePlus.Models.LovePlusNativeGazeController>();
                Require(gaze.HeadTargetWorld==null&&gaze.EyeTargetWorld==null&&!gaze.State.HeadEnabled&&gaze.State.OverrideEyeMode==-1,
                    "Photography return retained task head/eye targets.");
                var saved=LovePlusSaveCodec.Capture(persistent.Progression,photographyState,persistent.Revision,storyMode:persistent.StoryMode);
                var json=LovePlusSaveCodec.Serialize(saved);
                File.WriteAllText(Path.Combine(output,"photography-feedback-boundary.json"),json);
                var restored=LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(File.ReadAllText(Path.Combine(output,"photography-feedback-boundary.json"))));
                Require(new LovePlusCameraWork(restored.ScenarioState).ReadOriginalField(0x34)==1,"Completed photograph was lost on actual save reload.");
                Require(new LovePlusPhotoAlbum(Path.Combine(photographyRoot,"photographs")).Read().Single().IsAvailable,"Feedback photo disappeared after task cleanup.");
                File.WriteAllText(Path.Combine(output,"photography-feedback-proof.json"),Newtonsoft.Json.JsonConvert.SerializeObject(new
                {recognition="コッチ",action=310,selectedOriginalVoice=photographyRecognizedVoice,actualVoiceEvents=photographyFeedbackVoiceCount,emotion=photographyFeedbackEmotion,
                    pose=photographyOwner.Pose,bodyKind=photographyOwner.FeedbackSettings[9],bodyStrength=photographyOwner.FeedbackSettings[10],
                    scope=photographyFeedback3D?"Actual902 normal3D feedback with special body53, original voice/model waits,906, image and save reload.":"Actual903 feedback, original voice/model waits,907, image and save reload."}));
                Call("ShowLoverPhotoAlbum");Capture("photography-feedback-return-album");Finish();return true;
            }
            return true;
        }
        private static void VerifyPhotographyCoordinateRoundtrip(LovePlusCameraPresentationController camera)
        {
            var orbit=(LovePlusPhotographyOrbit)typeof(LovePlusCameraPresentationController)
                .GetField("photographyOrbit",Private).GetValue(camera);
            Require(orbit!=null,"Actual original orbit owner is missing.");
            Vector3 Point(float[] value)=>new Vector3(value[0],value[1],value[2]);
            camera.PhotographyWorldPose(out var position,out var target);
            Require(Vector3.Distance(camera.PhotographyNativeOrigin(position),Point(orbit.Position))<.002f&&
                    Vector3.Distance(camera.PhotographyNativeOrigin(target),Point(orbit.Target))<.002f,
                "Rendered3D view does not return to the same original feedback coordinates.");
            Require(Vector3.Distance(camera.PhotographyWorldPoint(Point(orbit.Position)),position)<.00002f&&
                    Vector3.Distance(camera.PhotographyWorldPoint(Point(orbit.Target)),target)<.00002f,
                "Original gaze/world mapping differs from the actual photography view.");
            var direction=target-position;
            var up=camera.PhotographyWorldPoint(Point(orbit.Up))-camera.PhotographyWorldPoint(Vector3.zero);
            var orthogonalUp=Vector3.ProjectOnPlane(up,direction).normalized;
            Require(Vector3.Dot(Get<Camera>("worldCamera").transform.up,orthogonalUp)>.99999f,
                "Actual photography up-vector uses a different reflection basis.");
            File.WriteAllText(Path.Combine(output,"photography-coordinate-roundtrip.json"),Newtonsoft.Json.JsonConvert.SerializeObject(new
            {nativePosition=orbit.Position,nativeTarget=orbit.Target,nativeUp=orbit.Up,
                actualNativePosition=new[]{camera.PhotographyNativeOrigin(position).x,camera.PhotographyNativeOrigin(position).y,camera.PhotographyNativeOrigin(position).z},
                upDot=Vector3.Dot(Get<Camera>("worldCamera").transform.up,orthogonalUp)}));
        }
        private static void CountPhotographyFeedbackVoice(uint voice) { photographyFeedbackVoiceCount++; photographyFeedbackVoices.Add(voice); }
    }
}
