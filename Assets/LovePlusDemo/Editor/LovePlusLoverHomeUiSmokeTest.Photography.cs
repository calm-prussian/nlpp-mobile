using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using LovePlus.Scenario;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static bool testPhotography;
        private static uint photographyActorGirl;
        private static Task photographyModels;
        private static RenderTexture photographyPreviousTarget;
        private static float photographyPreviousAspect;
        private static bool photographyPortraitBound;
        private static ScenarioGameState photographyState;
        private static LovePlusPhotographySession photographyOwner;
        private static string photographyRoot, photographyError, photographySaveBefore;
        private static double photographyWaitUntil;
        private static double photographyProgressAt;
        private static ScenarioRuntimeDriver photographyDriver;
        private static int photographyZeroDurationStart, photographyZeroDurationFrames;
        private static Vector3 photographyPoseActorPosition, photographyPoseBackgroundPosition;
        private static Quaternion photographyPoseActorRotation;
        private static Transform photographyPoseActor,photographyPoseBackground;

        // Explicit loaded-scene fixture, actual camera VM/tickets/buttons/image IO.
        // The separate NaturalDate proof covers the original stage14 ->15 entrance.
        public static void RunPhotographyFromCommandLine() => Run(false, photography: true);

        private static void BeginPhotographyProof(LovePlusPersistentSession persistent)
        {
            Call("StopOriginalScenario", true);
            //The Title uses this same actor root in LateUpdate. Leave its
            //actual page before this explicit loaded-scene fixture owns it.
            Get<LovePlusTitlePresentationController>("titlePresentation").Hide();
            typeof(LovePlusDemoBootstrap).GetField("scenarioSessionActive", Private).SetValue(host, true);
            Get<GameObject>("loverHomeRoot")?.SetActive(false);
            Call("EnsureScenarioFashionSession");
            Get<GameObject>("fullBleedBackdrop").SetActive(false);
            Get<GameObject>("characterRoot").SetActive(true);
            var world = Get<Camera>("worldCamera");
            photographyPreviousTarget = world.targetTexture; photographyPreviousAspect = world.aspect;
            world.targetTexture = portraitTarget; world.aspect = 720f / 1592; photographyPortraitBound = true;
            Get<LovePlusCameraPresentationController>("cameraPresentation").RefreshViewport();
            photographyRoot = Get<string>("gallerySaveRoot");
            photographySaveBefore = Directory.GetFiles(Path.Combine(output, "saves"), "*.json", SearchOption.AllDirectories)
                .Select(File.ReadAllText).Aggregate("", (a,b)=>a+b);
            photographyState = new ScenarioGameState();
            LovePlusCameraWork.InitializeNewPlayer(photographyState);
            photographyOwner = new LovePlusPhotographySession(photographyState);
            if(photographyFeedback3D)
            {
                LovePlusLoverSharedStock.InitializeNewPlayer(photographyState);
                var stock=new LovePlusLoverSharedStock(photographyState,LovePlusLoverItemInventory.CreateNew());
                stock.Acquire(0,53,new DateTime(2012,7,15));
                new LovePlusCameraWork(photographyState).EquipOwned(stock,53);
                if(photographyZoomProof)
                {
                    stock.Acquire(0,24,new DateTime(2012,7,15));
                    new LovePlusCameraWork(photographyState).EquipOwned(stock,24);
                }
                var dateOwner=new LovePlusLoverDateScriptState();
                photographyOwner.BindFeedbackDate(dateOwner.ReadPhotographyLoadedRecordCount);
            }
            var models = Get<LovePlusExternalModelCommandSession>("scenarioFashionSession");
            photographyModels = models.ActivateAsync((int)photographyActorGirl);
            var background = Get<LovePlusBackgroundPresentationController>("backgroundPresentation");
            background.SetBackgroundVisible(true);
            if(photographyFeedback3D||photographyBackgroundProof)
            {
                //Original t900.object82 is the girl's room; flat street201 is
                //the separate903 fixture and cannot establish3D view bounds.
                background.ConfigureStateBytes(0,0,0);background.ConfigureNativeLightingEnvironment(0);
                background.BindPhotographyScriptClock(()=>new DateTime(2012,7,15,12,0,0));
            }
            background.SetBackground(photographyFeedback3D||photographyBackgroundProof?483u:201u, 0);
            background.FadeBackground(false, 0, 1);
            Get<LovePlusCameraPresentationController>("cameraPresentation").SetCamera(0);
        }

        private static ScenarioOperation PhotographyCall(int native,int offset,params uint[] arguments) =>
            new ScenarioOperation {op="call_native",function_id=native,argument_count=arguments.Length,
                source_offsets=new[]{offset,offset+1},arguments=arguments.Select((value,index)=>new ScenarioArgument
                {push_index=index,value=new ScenarioExpression{kind="constant",value=value}}).ToArray()};

        private static void StartPhotographyVm(uint duration,int native=903)
        {
            // Enter this declared loaded-scene fixture after leaving room UI.
            Get<LovePlusTitlePresentationController>("titlePresentation").Hide();
            Get<LovePlusTodoUi>("todoUi")?.HideImmediately();
            Get<GameObject>("loverRoomShellRoot")?.SetActive(false);
            Get<GameObject>("fullBleedBackdrop").SetActive(false);
            Get<GameObject>("characterRoot").SetActive(true);
            if (native == 903) photographyOwner.BindPoseOwners(_ => 2u, () => photographyBackgroundProof?483:201, _ => 0, false);
            if (photographyFeedbackProof) { photographyOwner.BindFeedbackPersonality(_ => 0); photographyOwner.BindPoseOwners(_ => 2u, () => photographyFeedback3D?483:201, _ => 0, false); }
            if (photographyDriver != null) UnityEngine.Object.Destroy(photographyDriver);
                var commands=LovePlusNativeCommands.CreateDefault(null);
                photographyDriver=host.gameObject.AddComponent<ScenarioRuntimeDriver>();
                typeof(LovePlusDemoBootstrap).GetField("scenarioDriver",Private).SetValue(host,photographyDriver);
                photographyDriver.Initialize(photographyState,commands);
                photographyDriver.Runtime.RejectGenericPortableCommands=true;
                var boundDriver = photographyDriver;
                var boundRuntime = boundDriver.Runtime;
                photographyOwner.Configure(commands,
                    Get<LovePlusCameraPresentationController>("cameraPresentation").SetPhotographyCamera,
                    owner=>Call("PrepareLoverPhotography",owner),
                    owner=>(ScenarioCommandResult)Call("WaitForLoverPhotography",owner),
                    ()=>Call("StopLoverPhotography"),
                    owner=>(ScenarioCommandResult)Call("WaitForLoverPhotographyReady",owner),
                    Get<LovePlusBackgroundPresentationController>("backgroundPresentation").ResetPhotographyPositions,
                    owner=>Call("ApplyLoverPhotographyStudio",owner), c =>
                    {
                        if (!ReferenceEquals(Get<ScenarioRuntimeDriver>("scenarioDriver"), boundDriver) ||
                            !ReferenceEquals(c.Runtime, boundRuntime) || !ReferenceEquals(c.GameState, photographyState))
                            throw new InvalidOperationException("Retired QA photography VM.");
                    });
                BindPhotographyLifetimeProbe(commands, boundRuntime);
                var result=new ScenarioExpression{kind="operation_result",operation="call_native",source_offset=60};
                var script=new ScenarioObjectIr{entry_points=new[]{new ScenarioEntryPoint{selector=0,target="main"}},blocks=new[]{new ScenarioBasicBlock
                {label="main",operations=new[]{PhotographyCall(951,-10,1),PhotographyCall(947,0,native==902?1u:0u,photographyActorGirl),PhotographyCall(695,10),PhotographyCall(native,20,duration,photographyActorGirl),
                    PhotographyCall(949,30),PhotographyCall(950,40),PhotographyCall(native==902?906:907,50),PhotographyCall(1059,60)},
                 state_out=new ScenarioBlockState{accumulator=result,condition_flag=new ScenarioExpression{kind="constant",value=0}},
                 terminator=new ScenarioTerminator{op="return",value=result}}}};
                Require(photographyDriver.StartScenario(script)==ScenarioRuntimeStatus.Suspended,"Camera VM did not wait: "+photographyDriver.Runtime.Error);
                Require(photographyDriver.Runtime.PendingTicket.Payload==949&&!photographyOwner.IsReady,"949 bypassed asynchronous presentation wait.");
        }

        private static void VerifyPhotographyModelTransformBoundary()
        {
            var session=Get<LovePlusExternalModelCommandSession>("scenarioFashionSession");
            var model=(LovePlus.Models.LovePlusLoadedPerformanceModel)typeof(LovePlusExternalModelCommandSession).GetField("loaded",Private).GetValue(session);
            var container=model.Container.transform;
            var positions=(Array)typeof(LovePlus.Models.LovePlusLoadedPerformanceModel).GetField("referencePoses",Private).GetValue(model);
            var bones = positions.Cast<object>().Where(value => ((Transform)value.GetType().GetField("Transform")
                .GetValue(value)).name.StartsWith("bone_", StringComparison.Ordinal)).ToArray();
            var reference = bones.First();
            var type=reference.GetType();var bone=(Transform)type.GetField("Transform").GetValue(reference);
            var expectedPosition=(Vector3)type.GetField("Position").GetValue(reference);
            var expectedRotation=(Quaternion)type.GetField("Rotation").GetValue(reference);
            var expectedScale=(Vector3)type.GetField("Scale").GetValue(reference);
            var oldPosition=container.localPosition;var oldRotation=container.localRotation;var oldScale=container.localScale;
            try
            {
                container.localPosition=oldPosition+new Vector3(.03f,.05f,.07f);
                container.localRotation=oldRotation*Quaternion.Euler(11,33,17);container.localScale=oldScale*.93f;
                var position=container.localPosition;var rotation=container.localRotation;var scale=container.localScale;
                bone.localPosition=expectedPosition+Vector3.one;bone.localRotation=Quaternion.Euler(15,25,35);bone.localScale=Vector3.one*7;
                model.RestoreReferencePose();
                Require(container.localPosition==position&&Quaternion.Angle(container.localRotation,rotation)<.001f&&container.localScale==scale,
                    "Reference pose reset the independent model container transform.");
                Require(bone.localPosition==expectedPosition&&Quaternion.Angle(bone.localRotation,expectedRotation)<.001f&&bone.localScale==expectedScale,
                    "Reference pose stopped restoring an actual skeleton child.");
                foreach (var pose in bones)
                {
                    var transform = (Transform)type.GetField("Transform").GetValue(pose);
                    Require(transform.localPosition == (Vector3)type.GetField("Position").GetValue(pose) &&
                        Quaternion.Angle(transform.localRotation, (Quaternion)type.GetField("Rotation").GetValue(pose)) < .001f &&
                        transform.localScale == (Vector3)type.GetField("Scale").GetValue(pose),
                        "Reference pose differs for " + transform.name);
                }
                Debug.Log($"LOVEPLUS_PHOTOGRAPHY_BONE_RESET_OK: girl={photographyActorGirl}, bones={bones.Length}");
                session.Tick(0);
                var presentation=model.Container.GetComponent<LovePlusCharacterPresentationController>();
                Require(presentation!=null,"Actual external model presentation component is missing.");
                typeof(LovePlusCharacterPresentationController).GetMethod("Update",Private).Invoke(presentation,null);
                Require(container.localPosition==position&&Quaternion.Angle(container.localRotation,rotation)<.001f&&container.localScale==scale,
                    "Body/face sampling reset the independent model container transform.");
            }
            finally
            {
                container.localPosition=oldPosition;container.localRotation=oldRotation;container.localScale=oldScale;session.Tick(0);
            }
        }
        [Serializable] private sealed class PhotographyPoseReport
        {
            public int pose;public Vector3 camera,actor,background,actorLocalRotation,actorWorldRotation,actorParentWorldRotation,cameraForward;
            public float actorYaw;public Vector2 viewportLow,viewportHigh;
        }
        private static void VerifyPhotographyCharacterDepth()
        {
            var models = Get<LovePlusExternalModelCommandSession>("scenarioFashionSession");
            var camera = Get<Camera>("worldCamera");
            var draws = models.PhotographyDraws(out var range, out var plane);
            Require(draws.Count > 0, "Published animated character has no photography draws.");
            var copy = LovePlus.Content.LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/PhotographyDepthAttachmentCopy");
            var surface = LovePlusPhotographySceneDepth.CaptureScene9(camera, draws,
                LovePlusPhotographySceneDepth.Pass.Perspective(plane, range.x, range.y, 0),
                new Vector2Int(256, 512), new Vector2Int(240, 320), copy);
            var old = RenderTexture.active;
            var pixels = new Texture2D(256, 512, TextureFormat.RGBAFloat, false, true);
            try
            {
                RenderTexture.active = surface;
                pixels.ReadPixels(new Rect(0, 0, 256, 512), 0, 0); pixels.Apply();
                var values = pixels.GetPixels();
                Require(values.Any(pixel => pixel.r > 0 && pixel.r < .999f),
                    "Actual animated character did not write original scene9 depth.");
                Require(values.All(pixel => !float.IsNaN(pixel.r) && pixel.r >= 0 && pixel.r <= 1),
                    "Scene9 character depth contains invalid values.");
                File.WriteAllText(Path.Combine(output, "character-depth.json"),
                    Newtonsoft.Json.JsonConvert.SerializeObject(new { draws = draws.Count, range = new[] { range.x, range.y, range.z, range.w },
                        plane = new[] { plane.x, plane.y, plane.z, plane.w },
                        minimum = values.Min(pixel => pixel.r), maximum = values.Max(pixel => pixel.r),
                        scope = "Published animated character draws only; room auxiliary owners tested separately." }));
                Debug.Log("LOVEPLUS_PHOTOGRAPHY_CHARACTER_DEPTH_PASS: actual animated owner draws=" + draws.Count);
            }
            finally
            {
                RenderTexture.active = old; RenderTexture.ReleaseTemporary(surface);
                UnityEngine.Object.DestroyImmediate(pixels);
            }
        }

        private static void TickPhotography(LovePlusPersistentSession persistent)
        {
            if (UnityEditor.EditorApplication.timeSinceStartup >= photographyProgressAt)
            {
                photographyProgressAt = UnityEditor.EditorApplication.timeSinceStartup + 1;
                File.WriteAllText(Path.Combine(output, "photography-progress.json"), Newtonsoft.Json.JsonConvert.SerializeObject(new
                {
                    stage, models = photographyModels?.Status.ToString(),
                    backgroundLoading = Get<LovePlusBackgroundPresentationController>("backgroundPresentation").IsLoading,
                    menuTransition = Get<LovePlusMyroomMenuTransition>("roomMenuTransition").IsPlaying,
                    activeScene = Get<bool>("scenarioSessionActive"),
                    characterActive = Get<GameObject>("characterRoot").activeInHierarchy,
                    hostActive = host.gameObject.activeInHierarchy,
                    appearanceLoading = Get<LovePlusExternalModelCommandSession>("scenarioFashionSession")?.IsAppearanceLoading,
                    motionPending = Get<LovePlusExternalModelCommandSession>("scenarioFashionSession")?.IsMotionStartPending,
                    visibleAppearance = Get<LovePlusExternalModelCommandSession>("scenarioFashionSession")?.HasVisiblePublishedAppearance,
                    cameraTransition = Get<LovePlusCameraPresentationController>("cameraPresentation")?.IsTransitioning,
                    auxiliary = Get<Task>("loverPhotographyAuxiliaryLoading")?.Status.ToString(),
                    coroutine = Get<Coroutine>("loverPhotographyLoading") != null,
                    ownerMatches = ReferenceEquals(photographyOwner, Get<LovePlusPhotographySession>("loverPhotography")),
                    current = ((Func<bool>)Call("CaptureLoverPhotographyValidity"))(),
                    vm = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime.Status.ToString(),
                    ticket = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime.PendingTicket?.Payload
                }, Newtonsoft.Json.Formatting.Indented));
            }
            ObservePhotographyLifetimeProbe();
            if (photographyBackgroundProof && TickPhotographyBackground()) return;
            if (photographyMaskedProof && TickPhotographyMasked(persistent)) return;
            if (photographyFeedbackProof && TickPhotographyFeedback(persistent)) return;
            var panel = Get<GameObject>("loverPhotographyRoot");
            bool ClickPhotography(string name)
            {
                Require(panel != null && panel.activeInHierarchy, "Photography panel is not visible.");
                return TryClick(panel.GetComponentsInChildren<Button>().Single(button=>button.name==name));
            }
            if(stage==120)
            {
                if(!photographyModels.IsCompleted||Get<LovePlusBackgroundPresentationController>("backgroundPresentation").IsLoading)return;
                if(photographyModels.IsFaulted)throw photographyModels.Exception;
                var models=Get<LovePlusExternalModelCommandSession>("scenarioFashionSession");
                Get<GameObject>("characterRoot").SetActive(true);
                models.SetVisible(true); models.PlayMotion(530,false); models.ApplyFace(0,false);
                if (photographyBackgroundProof)
                {
                    VerifyPhotographyModelTransformBoundary();
                    CapturePhotographyBackgroundState();
                }
                StartPhotographyVm(60,photographyFeedback3D?902:903);
                stage=121;return;
            }
            if(stage==121)
            {
                Require(photographyDriver.Runtime.Status!=ScenarioRuntimeStatus.Faulted,"Camera VM faulted: "+photographyDriver.Runtime.Error);
                if(!photographyOwner.IsReady || panel==null || !panel.activeInHierarchy)return;
                Require(Get<Canvas>("canvas").worldCamera!=Get<Camera>("worldCamera"),"Photo render camera includes UI canvas.");
                VerifyPhotographyPreview();
                Get<LovePlusPhotographyPreview>("loverPhotographyPreview").Suspend(true);
                try { VerifyPhotographyCharacterDepth(); }
                finally { Get<LovePlusPhotographyPreview>("loverPhotographyPreview").Suspend(false); }
                Capture("photography-ready");
                // Exercise real filesystem failure through the visible shutter.
                var blocker=Path.Combine(output,"photo-write-blocker");File.WriteAllText(blocker,"not a directory");
                typeof(LovePlusDemoBootstrap).GetField("gallerySaveRoot",Private).SetValue(host,blocker);
                if(!ClickPhotography("Photography Shutter"))return;
                photographyError=Get<Text>("loverPhotographyStatus").text;
                Require(photographyError.StartsWith("拍摄未完成"),"File write failure did not reach visible feedback.");
                Require(photographyOwner.Remaining==5&&new LovePlusCameraWork(photographyState).ReadOriginalField(0x34)==0,"Failed capture counted as success.");
                photographyWaitUntil=EditorApplication.timeSinceStartup+1;stage=122;return;
            }
            if(stage==122)
            {
                if(EditorApplication.timeSinceStartup<photographyWaitUntil)return;
                Require(Get<Text>("loverPhotographyStatus").text==photographyError,"Countdown erased the error feedback.");
                typeof(LovePlusDemoBootstrap).GetField("gallerySaveRoot",Private).SetValue(host,photographyRoot);
                if(!ClickPhotography("Photography Shutter"))return;
                Require(Get<Text>("loverPhotographyStatus").text=="照片已保存。","Successful capture did not report completion.");
                Require(photographyOwner.Remaining==4&&new LovePlusCameraWork(photographyState).ReadOriginalField(0x34)==1,"Completed capture counter differs.");
                var entry=new LovePlusPhotoAlbum(Path.Combine(photographyRoot,"photographs")).Read().Single();
                Require(entry.IsAvailable,"Committed image is missing.");
                var image=new Texture2D(2,2);Require(image.LoadImage(File.ReadAllBytes(entry.ImagePath)),"Captured PNG cannot decode.");
                Require(image.width>64&&image.height>64,"Captured image has no actual camera dimensions.");
                Require(image.GetPixels32().Select(pixel=>((uint)pixel.r<<16)|((uint)pixel.g<<8)|pixel.b).Distinct().Take(128).Count()>=128,"Captured world image is blank.");
                UnityEngine.Object.DestroyImmediate(image);
                File.Copy(entry.ImagePath,Path.Combine(output,"photograph-world-only.png"),true);
                Capture("photography-saved");photographyWaitUntil=EditorApplication.timeSinceStartup+1;stage=123;return;
            }
            if(stage==123)
            {
                if(EditorApplication.timeSinceStartup<photographyWaitUntil)return;
                Require(Get<Text>("loverPhotographyStatus").text=="照片已保存。","Countdown erased saved feedback.");
                if(!ClickPhotography("Photography Finish"))return;
                Require(photographyDriver.Runtime.Status==ScenarioRuntimeStatus.Completed,"Finish did not resume through907/1059: "+photographyDriver.Runtime.Error);
                Call("ShowLoverPhotoAlbum");stage=124;return;
            }
            if(stage==124)
            {
                var album=Get<GameObject>("loverInventoryRoot");
                Require(album!=null&&album.activeInHierarchy&&album.GetComponentInChildren<RawImage>().texture!=null,"Actual album did not load persisted PNG.");
                Capture("photo-album");
                var current=Directory.GetFiles(Path.Combine(output,"saves"),"*.json",SearchOption.AllDirectories)
                    .Where(path=>!path.Contains("photographs")).Select(File.ReadAllText).Aggregate("",(a,b)=>a+b);
                Require(current==photographySaveBefore,"Isolated photo fixture unexpectedly published gameplay progress.");
                Call("ShowLoverInventoryKinds");stage=125;return;
            }
            var equipment = Get<GameObject>("loverInventoryRoot");
            bool ClickEquipment(string name)
            {
                Require(equipment != null && equipment.activeInHierarchy,"Equipment panel disappeared.");
                return TryClick(equipment.GetComponentsInChildren<Button>().Single(button=>button.name==name));
            }
            bool ScrollEquipment(Button button)
            {
                var scroll = button.GetComponentInParent<ScrollRect>();
                if (scroll == null) return true;
                Canvas.ForceUpdateCanvases();
                var viewport = scroll.viewport;
                var bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(viewport, button.transform);
                var area = viewport.rect;
                if (bounds.min.y >= area.yMin + 1 && bounds.max.y <= area.yMax - 1) return true;
                var extent = scroll.content.rect.height - area.height;
                if (extent <= 0) return true;
                var position = Mathf.Clamp01(scroll.verticalNormalizedPosition - (area.center.y - bounds.center.y) / extent);
                if (Mathf.Abs(position - scroll.verticalNormalizedPosition) < .001f)
                {
                    Require(area.Contains(new Vector2(bounds.center.x, bounds.center.y)), "Camera item could not scroll into its viewport.");
                    return true;
                }
                scroll.StopMovement(); scroll.verticalNormalizedPosition = position;
                return false;
            }
            bool SelectEquipment(int slot, int item)
            {
                Require(equipment.GetComponent<LovePlusCameraEquipmentUi>() != null,
                    "Current shared camera equipment UI is unavailable.");
                var expected=LovePlusFriendMailTextCatalog.LoadFromResources().Resolve(0x0402,item);
                var row=equipment.GetComponentsInChildren<Button>().Single(button=>button.name=="Camera Equipment "+slot);
                var overlay = equipment.transform.Find("Camera Choice Overlay");
                if (overlay == null || !overlay.gameObject.activeInHierarchy)
                {
                    if (row.GetComponentInChildren<Text>().text.Contains(expected)) return true;
                    if (ScrollEquipment(row)) TryClick(row);
                    return false;
                }
                var rows = overlay.Find("Camera Choice List/Camera Choice Viewport/Camera Choice Rows");
                var choice = rows.GetComponentsInChildren<Button>().Single(button =>
                    button.GetComponentInChildren<Text>().text == expected);
                if (ScrollEquipment(choice)) TryClick(choice);
                return false;
            }
            if(stage==125)
            {
                if(!ClickEquipment("Inventory Camera Equipment"))return;
                stage=126;return;
            }
            if(stage==126 || stage==127)
            {
                if(!SelectEquipment(stage-126,stage==126?41:20))return;
                stage++;return;
            }
            if(stage==128)
            {
                Capture("camera-equipment-selected");
                if(!ClickEquipment("Camera Equipment Back"))return;
                stage=129;return;
            }
            if(stage==129)
            {
                Require(persistent.TryLoad(),"Camera settings did not reload from disk.");
                var saved = new LovePlusCameraWork(persistent.ScenarioState);
                Require(saved.ReadOriginalField(0x0c)==41 && saved.ReadOriginalField(0x0e)==20 &&
                    saved.ReadOriginalField(0x12)==28 && saved.ReadOriginalField(0x59)==11,
                    "Actual equipment UI did not persist selected body/lens/card.");
                Require(saved.ReadOriginalField(0x34)==0,"Isolated photography count leaked into gameplay save.");
                stage=130;return;
            }
            if(stage==130)
            {
                var menu = Get<GameObject>("todoRoot");
                var camera = menu.GetComponentsInChildren<Button>().Single(button => button.name == "Camera Button");
                if (TryClick(camera)) stage=131;
                return;
            }
            if(stage==131)
            {
                var catalog=LovePlusFriendMailTextCatalog.LoadFromResources();
                foreach(var item in new[]{41,20,28})
                    Require(equipment.GetComponentsInChildren<Text>().Any(text=>text.text.Contains(catalog.Resolve(0x0402,item))),
                        "Reopened equipment UI lost original selected name: "+item);
                Capture("camera-equipment-reloaded");
                if(!ClickEquipment("Camera Equipment Back"))return;
                Call("StopLoverInventoryUi");
                var restored=LovePlusSaveCodec.Restore(LovePlusSaveCodec.Capture(persistent.Progression,persistent.ScenarioState,persistent.Revision,storyMode:persistent.StoryMode));
                photographyState=restored.ScenarioState;
                photographyOwner=new LovePlusPhotographySession(photographyState,new LovePlusLoverSharedStock(photographyState,restored.Progression.LoverMode.Inventory));
                photographyZeroDurationStart=Time.frameCount;
                StartPhotographyVm(0);stage=132;return;
            }
            if(stage==132)
            {
                photographyZeroDurationFrames=Time.frameCount-photographyZeroDurationStart;
                Require(photographyZeroDurationFrames<12,"Duration-zero camera remained suspended after loaded scene was ready.");
                Require(photographyDriver.Runtime.Status!=ScenarioRuntimeStatus.Faulted,"Duration-zero VM faulted: "+photographyDriver.Runtime.Error);
                if(photographyDriver.Runtime.Status!=ScenarioRuntimeStatus.Completed)return;
                Require(photographyOwner.Capacity==20&&photographyOwner.Remaining==20&&photographyOwner.CompletedPhotographs==0,
                    "Duration-zero task ignored equipped capacity or counted a photo.");
                Require(new LovePlusPhotoAlbum(Path.Combine(photographyRoot,"photographs")).Read().Count==1,"Duration-zero task wrote a photo.");
                Call("ShowLoverInventoryKinds");stage=133;return;
            }
            if(stage==133)
            {
                if(!ClickEquipment("Inventory Camera Equipment"))return;
                stage=134;return;
            }
            if(stage==134)
            {
                if(SelectEquipment(2,0))stage=135;
                return;
            }
            if(stage==135)
            {
                Capture("camera-soft-focus-selected");
                if(!ClickEquipment("Camera Equipment Back"))return;
                stage=136;return;
            }
            if(stage==136)
            {
                Require(persistent.TryLoad(),"Filter settings did not reload from disk.");
                var saved=new LovePlusCameraWork(persistent.ScenarioState);
                Require(saved.ReadOriginalField(0x10)==0&&saved.ReadOriginalField(0x59)==15,
                    "Original filter item0 was confused with absent filter.");
                Call("StopLoverInventoryUi");
                var restored=LovePlusSaveCodec.Restore(LovePlusSaveCodec.Capture(persistent.Progression,persistent.ScenarioState,persistent.Revision,storyMode:persistent.StoryMode));
                photographyState=restored.ScenarioState;
                photographyOwner=new LovePlusPhotographySession(photographyState,new LovePlusLoverSharedStock(photographyState,restored.Progression.LoverMode.Inventory));
                StartPhotographyVm(60);stage=137;return;
            }
            if(stage==137)
            {
                Require(photographyDriver.Runtime.Status!=ScenarioRuntimeStatus.Faulted,"Filter VM faulted: "+photographyDriver.Runtime.Error);
                if(!photographyOwner.IsReady||panel==null||!panel.activeInHierarchy)return;
                Require(photographyOwner.CaptureFilterItem==0,"Actual equipped strong soft-focus did not bind.");
                if(!ClickPhotography("Photography Shutter"))return;
                Require(Get<Text>("loverPhotographyStatus").text=="照片已保存。","Filtered capture failed.");
                var entries=new LovePlusPhotoAlbum(Path.Combine(photographyRoot,"photographs")).Read();
                Require(entries.Count==2,"Filtered capture did not add exactly one image.");
                var entry=entries.Single(item=>item.Record.camera_filter_item==0);
                Require(entry.IsAvailable&&photographyOwner.Remaining==19&&photographyOwner.CompletedPhotographs==1,
                    "Filtered capture did not complete image and counters together.");
                File.Copy(entry.ImagePath,Path.Combine(output,"photograph-soft-focus.png"),true);
                Capture("photography-soft-focus-saved");
                if(!ClickPhotography("Photography Finish"))return;
                Require(photographyDriver.Runtime.Status==ScenarioRuntimeStatus.Completed,"Filtered VM did not finish through907/1059.");
                Call("ShowLoverPhotoAlbum");stage=138;return;
            }
            if(stage==138)
            {
                Require(equipment!=null&&equipment.GetComponentInChildren<RawImage>().texture!=null,"Filtered album image did not load.");
                Capture("photo-album-soft-focus");
                Call("StopLoverInventoryUi");
                var restored=LovePlusSaveCodec.Restore(LovePlusSaveCodec.Capture(persistent.Progression,persistent.ScenarioState,persistent.Revision,storyMode:persistent.StoryMode));
                photographyState=restored.ScenarioState;
                photographyOwner=new LovePlusPhotographySession(photographyState,new LovePlusLoverSharedStock(photographyState,restored.Progression.LoverMode.Inventory));
                //Original t900.object82 uses actual girl room483 for902.
                var background=Get<LovePlusBackgroundPresentationController>("backgroundPresentation");
                background.ConfigureStateBytes(0,0,0);background.ConfigureNativeLightingEnvironment(0);
                background.BindPhotographyScriptClock(() => new DateTime(2012, 7, 15, 12, 0, 0));
                background.SetBackground(483,0);
                photographyOwner.BindPoseOwners(_=>2,()=>483,_=>0,false);
                stage=1385;return;
            }
            if(stage==1385)
            {
                if(Get<LovePlusBackgroundPresentationController>("backgroundPresentation").IsLoading)return;
                VerifyPhotographyModelTransformBoundary();
                photographyPoseActor=Get<LovePlusExternalModelCommandSession>("scenarioFashionSession").ActiveVisual.transform;
                photographyPoseActorPosition=photographyPoseActor.localPosition;
                photographyPoseActorRotation=photographyPoseActor.localRotation;
                photographyPoseBackground=GameObject.Find("Recovered LovePlus Dynamic Background").transform.GetChild(0);
                photographyPoseBackgroundPosition=photographyPoseBackground.localPosition;
                StartPhotographyVm(60,902);stage=139;return;
            }
            if(stage==139)
            {
                Require(photographyDriver.Runtime.Status!=ScenarioRuntimeStatus.Faulted,"902 VM faulted: "+photographyDriver.Runtime.Error);
                if(!photographyOwner.IsReady||panel==null||!panel.activeInHierarchy)return;
                Require(photographyOwner.Pose<6&&photographyOwner.Framing!=null&&Get<bool>("loverPhotographyPoseApplied"),"902 did not apply actual pose framing.");
                Require(Get<LovePlusCameraPresentationController>("cameraPresentation").CurrentSelector==53,"902 did not use original camera53.");
                photographyWaitUntil=EditorApplication.timeSinceStartup+.5;stage=1391;return;
            }
            if(stage==1391)
            {
                if(EditorApplication.timeSinceStartup<photographyWaitUntil)return;
                Require(photographyPoseActor.localPosition==photographyPoseActorPosition,"1843f0 incorrectly moved the actor.");
                var placement=photographyOwner.Framing.BackgroundOffset;
                Require(Vector3.Distance(photographyPoseBackground.localPosition,new Vector3(-placement[0],placement[1],placement[2])*.01f)<.00001f,
                    "Actual1cf1ac stationary background did not receive original translation.");
                var camera=Get<Camera>("worldCamera");
                var renderers=photographyPoseActor.GetComponentsInChildren<Renderer>();
                Require(renderers.Length>0,"902 has no actual actor geometry.");
                var bounds=renderers[0].bounds;foreach(var renderer in renderers)bounds.Encapsulate(renderer.bounds);
                var low=new Vector2(float.MaxValue,float.MaxValue);var high=new Vector2(float.MinValue,float.MinValue);
                for(var i=0;i<8;i++)
                {
                    var corner=bounds.center+Vector3.Scale(bounds.extents,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1));
                    var point=camera.WorldToViewportPoint(corner);low=Vector2.Min(low,point);high=Vector2.Max(high,point);
                }
                File.WriteAllText(Path.Combine(output,"photography-pose-state.json"),JsonUtility.ToJson(new PhotographyPoseReport
                {pose=photographyOwner.Pose,camera=camera.transform.position,actor=photographyPoseActor.position,
                 actorYaw=photographyOwner.Framing.ActorYawRadians,background=photographyPoseBackground.localPosition,viewportLow=low,viewportHigh=high,
                 actorLocalRotation=photographyPoseActor.localEulerAngles,actorWorldRotation=photographyPoseActor.eulerAngles,
                 actorParentWorldRotation=photographyPoseActor.parent.eulerAngles,cameraForward=camera.transform.forward},true));
                var expectedRotation=photographyPoseActorRotation*Quaternion.AngleAxis(-photographyOwner.Framing.ActorYawRadians*Mathf.Rad2Deg,Vector3.up);
                Require(Quaternion.Angle(photographyPoseActor.localRotation,expectedRotation)<.001f,
                    "MOT reference sampling reset original model yaw: actual="+photographyPoseActor.localEulerAngles+", expected="+expectedRotation.eulerAngles);
                Require(high.y-low.y>.6f&&high.x-low.x>.15f&&high.x>.2f&&low.x<.8f&&high.y>.2f&&low.y<.8f,
                    "902 actor is not framed by the recovered camera: "+low+" / "+high);
                if(!ClickPhotography("Photography Shutter"))return;
                Require(Get<Text>("loverPhotographyStatus").text=="照片已保存。","902 photograph failed.");
                var entry=new LovePlusPhotoAlbum(Path.Combine(photographyRoot,"photographs")).Read().Single(item=>item.Record.source=="original-task88-pose");
                File.Copy(entry.ImagePath,Path.Combine(output,"photograph-original-pose.png"),true);
                Capture("photography-original-pose");
                if(!ClickPhotography("Photography Finish"))return;
                Require(photographyDriver.Runtime.Status==ScenarioRuntimeStatus.Completed&&!Get<bool>("loverPhotographyPoseApplied"),"902 did not finish and restore actor/camera.");
                Require(photographyOwner.Studio.Mode==4&&!photographyOwner.Studio.CameraFlag,"906 did not restore Studio bank.");
                Require(photographyPoseActor.localPosition==photographyPoseActorPosition&&
                    Quaternion.Angle(photographyPoseActor.localRotation,photographyPoseActorRotation)<.001f&&
                    photographyPoseBackground.localPosition==photographyPoseBackgroundPosition,
                    "Photography teardown did not restore actual actor rotation/background placement.");
                Call("ShowLoverPhotoAlbum");stage=140;return;
            }
            if(stage==140)
            {
                Capture("photo-album-original-pose");
                Call("ShowLoverInventoryKinds");stage=141;return;
            }
            if(stage==141)
            {
                if(!ClickEquipment("Inventory Camera Equipment"))return;
                stage=142;return;
            }
            if(stage==142)
            {
                if(SelectEquipment(2,14))stage=143;
                return;
            }
            if(stage==143)
            {
                Capture("camera-sepia-selected");
                if(!ClickEquipment("Camera Equipment Back"))return;
                stage=144;return;
            }
            if(stage==144)
            {
                Require(persistent.TryLoad(),"Sepia equipment did not reload from disk.");
                Require(new LovePlusCameraWork(persistent.ScenarioState).ReadOriginalField(0x10)==14,"Actual equipment UI did not select sepia14.");
                Call("StopLoverInventoryUi");
                var restored=LovePlusSaveCodec.Restore(LovePlusSaveCodec.Capture(persistent.Progression,persistent.ScenarioState,persistent.Revision,storyMode:persistent.StoryMode));
                photographyState=restored.ScenarioState;
                photographyOwner=new LovePlusPhotographySession(photographyState,new LovePlusLoverSharedStock(photographyState,restored.Progression.LoverMode.Inventory));
                StartPhotographyVm(60);stage=145;return;
            }
            if(stage==145)
            {
                Require(photographyDriver.Runtime.Status!=ScenarioRuntimeStatus.Faulted,"Sepia VM faulted: "+photographyDriver.Runtime.Error);
                if(!photographyOwner.IsReady||panel==null||!panel.activeInHierarchy)return;
                Require(photographyOwner.CaptureFilterItem==14,"Actual sepia owner was not bound.");
                if(!ClickPhotography("Photography Shutter"))return;
                Require(Get<Text>("loverPhotographyStatus").text=="照片已保存。","Sepia photograph failed.");
                var entry=new LovePlusPhotoAlbum(Path.Combine(photographyRoot,"photographs")).Read().Single(item=>item.Record.camera_filter_item==14);
                Require(entry.IsAvailable,"Sepia image is missing.");
                File.Copy(entry.ImagePath,Path.Combine(output,"photograph-original-sepia.png"),true);
                Capture("photography-original-sepia");
                if(!ClickPhotography("Photography Finish"))return;
                Require(photographyDriver.Runtime.Status==ScenarioRuntimeStatus.Completed,"Sepia VM did not end.");
                Call("ShowLoverPhotoAlbum");stage=146;return;
            }
            if(stage==146)
            {
                Capture("photo-album-original-sepia");
                Finish();
            }
        }
    }
}
