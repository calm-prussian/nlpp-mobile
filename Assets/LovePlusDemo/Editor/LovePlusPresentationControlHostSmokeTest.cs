using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using LovePlus.Scenario.Editor;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Demo.Editor
{
    /// <summary>Actual Bootstrap/Presenter/uGUI/voice and credits owner. The
    /// dialogue body and downloaded source are explicit component inputs.
    /// No natural server update, full950 root or new ordinary credits UI.</summary>
    public static class LovePlusPresentationControlHostSmokeTest
    {
        private const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
        private static bool oldOptions,stopping;private static EnterPlayModeOptions options;
        private static GameObject root,hostRoot,canvasRoot;private static LovePlusDemoBootstrap host;
        private static LovePlusDialoguePresenter presenter;private static ScenarioRuntimeDriver driver;
        private static NativeCommandRegistry commands;private static ScenarioRuntime vm;private static ScenarioGameState state;
        private static Button advance,auto;private static Text body;private static AudioSource voice;private static AudioClip clip;
        private static LovePlusMessageControlState message;private static LovePlusCapsuleStaffRoll staff;private static UnityScenarioScreenSink screen;
        private static UnityScenarioPresentationSink presentation;private static CanvasGroup messageVisibility;
        private static LovePlusHardwarePositionState hardware;private static LovePlusLoverDateTextScope text;private static LovePlusFriendMailTextCatalog catalog;
        private static int phase,frame,callbacks,checks;private static double deadline,phaseAt;private static string failure,before;
        public static void RunFromCommandLine()
        {
            oldOptions=EditorSettings.enterPlayModeOptionsEnabled;options=EditorSettings.enterPlayModeOptions;
            EditorSettings.enterPlayModeOptionsEnabled=true;EditorSettings.enterPlayModeOptions=EnterPlayModeOptions.DisableDomainReload;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);stopping=false;failure=null;phase=callbacks=checks=0;
            EditorApplication.playModeStateChanged+=PlayState;EditorApplication.isPlaying=true;
        }
        private static void PlayState(PlayModeStateChange mode)
        {
            if(mode==PlayModeStateChange.EnteredPlayMode)
            {try{CameraPresentationHostSmokeTest.RunFromCommandLine();Setup();deadline=EditorApplication.timeSinceStartup+40;EditorApplication.update+=Tick;}catch(Exception error){Finish(error);}}
            if(mode!=PlayModeStateChange.EnteredEditMode||!stopping)return;
            EditorApplication.playModeStateChanged-=PlayState;EditorSettings.enterPlayModeOptionsEnabled=oldOptions;EditorSettings.enterPlayModeOptions=options;
            if(failure!=null)Debug.LogError("LOVEPLUS_PRESENTATION_CONTROL_HOST_FAILED "+failure);
            else Debug.Log("LOVEPLUS_PRESENTATION_CONTROL_HOST_PASS checks="+checks+" actual-Bootstrap/520-button-typewriter-AUTO-voice-idle1s/1075-independent/Process-cross-VM/new-Process/old-VM/1077-late-scope-refresh-shared-resolver/1057-child-HW-update/fade9-11/ordinary-showfalse; controlled-dialogue/download-source graphics=component device=0");
            EditorApplication.Exit(failure==null?0:1);
        }
        private static void Setup()
        {
            root=new GameObject("Presentation controls actual UI");root.AddComponent<EventSystem>();root.AddComponent<AudioListener>();
            canvasRoot=Child("Canvas",root.transform);var canvas=canvasRoot.AddComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvasRoot.AddComponent<GraphicRaycaster>();
            var window=Child("Existing dialogue",canvasRoot.transform);var r=(RectTransform)window.transform;r.sizeDelta=new Vector2(600,250);r.anchoredPosition=new Vector2(0,-200);window.AddComponent<Image>().color=new Color(.1f,.12f,.18f,.95f);
            body=Label("Actual text",window.transform);body.rectTransform.sizeDelta=new Vector2(500,100);
            var speaker=Label("Name",window.transform);speaker.rectTransform.anchoredPosition=new Vector2(0,80);
            var choice=Child("Choices",canvasRoot.transform);advance=ButtonAt("Advance",window.transform,new Vector2(180,-90));auto=ButtonAt("AUTO",window.transform,new Vector2(-180,-90));
            voice=root.AddComponent<AudioSource>();voice.playOnAwake=false;voice.loop=true;voice.volume=0;
            clip=AudioClip.Create("Controlled silent busy voice",44100,1,44100,false);voice.clip=clip;
            var resolver=new LovePlusDialogueTextResolver(LovePlusDialogueProfile.CreateDemo());
            presenter=root.AddComponent<LovePlusDialoguePresenter>();presenter.Initialize(null,window,speaker,body,(RectTransform)choice.transform,advance,voice,
                Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"),resolver,autoButton:auto);presenter.SetTypewriterSpeed(10000);
            catalog=LovePlusFriendMailTextCatalog.LoadFromResources();
            hostRoot=new GameObject("Inactive Bootstrap control host");hostRoot.SetActive(false);host=hostRoot.AddComponent<LovePlusDemoBootstrap>();driver=hostRoot.AddComponent<ScenarioRuntimeDriver>();
            presentation=root.AddComponent<UnityScenarioPresentationSink>();presentation.Initialize(voice,window,speaker,body,(RectTransform)choice.transform);presentation.ConfigureMessageVisibilityRoots(window,speaker.gameObject,choice);presentation.ForceAutoMessageChanged+=presenter.SetForceAutoMessage;messageVisibility=window.GetComponent<CanvasGroup>();
            state=new ScenarioGameState();commands=LovePlusNativeCommands.CreateDefault(presentation);driver.Initialize(state,commands);vm=driver.Runtime;vm.LoverScriptProcess=new LovePlusLoverScriptProcessState();vm.RejectGenericPortableCommands=true;
            Set(host,"scenarioDriver",driver);Set(host,"dialoguePresenter",presenter);
            Configure(vm);message=Get<LovePlusMessageControlState>(host,"nativeMessageControl");hardware=Get<LovePlusHardwarePositionState>(host,"nativeHardwarePosition");
            Need(message.SkipEnabled&&hardware.Current==0,"Bootstrap did not initialize actual Message/HW models.");
            LovePlusGirlsRoomQueryCommands.Bind(vm,new LovePlusGirlsRoomQueryCommands.Inputs{SharedMapPresent=true,SharedMapState=state});
            var source=new byte[LovePlusDownloadedSpotEventState.SourceSize];source[0x1e4]=1;source[0x1e8]=201;source[0x1ea]=11;
            new LovePlusDownloadedSpotEventState(state).ImportOriginalSource(source);
            Need(vm.Start(NativeAsyncRegistrationSmokeTest.Program(Call(1077,65)))==ScenarioRuntimeStatus.Faulted&&vm.Error is NotSupportedException,"Unknown text owner was guessed before its actual scope existed.");
            Execute(vm,Call(520,0));
            text=new LovePlusLoverDateTextScope(resolver,catalog);Set(host,"sceneScriptText",text);Set(host,"sceneScriptTextState",state);
            //Actual Bootstrap sequence: reviewed controls first, then the
            //shared text scope, then ConfigureSceneScriptTextCommands refresh.
            Invoke(host,"ConfigureSceneScriptTextCommands",commands,false);
            Need(ReferenceEquals(message,Get<LovePlusMessageControlState>(host,"nativeMessageControl"))&&!message.SkipEnabled,"Late text binding recreated/reset the same actual Message.");
            Execute(vm,Call(1077,65));
            var expected=LovePlusPresentationControlCommands.FormatHeadCount(11,catalog.Resolve);
            Need(resolver.Resolve("Count: "+catalog.Resolve(0x200,32)).Text=="Count: "+expected,"1077 did not reach the actual shared text resolver.");
            before=JsonConvert.SerializeObject(state.CaptureSnapshot());
            Execute(vm,Call(520,0));Execute(vm,Call(519,1));Need(presenter.ForceAutoMessage&&!message.SkipEnabled,"519 overwrote520 state.");Execute(vm,Call(519,0));Need(!presenter.ForceAutoMessage&&!message.SkipEnabled,"520 false overwrote the independent519 forced AUTO.");
            //Keep one actual root running while1075 hides and restores the view.
            var controls=NativeAsyncRegistrationSmokeTest.Program(Call(1075,0),Call(5,1),Call(1075,1),Call(5,1));
            Need(vm.Start(controls)==ScenarioRuntimeStatus.Suspended&&messageVisibility.alpha==0&&!message.SkipEnabled,"1075 hide changed520 or failed its actual CanvasGroup.");
            Need(vm.Resume(vm.PendingTicket)==ScenarioRuntimeStatus.Suspended&&messageVisibility.alpha==1&&!message.SkipEnabled,"1075 show changed520 or failed its actual CanvasGroup.");
            Need(vm.Resume(vm.PendingTicket)==ScenarioRuntimeStatus.Completed,"Visibility independence body did not end.");
            Show("520 controlled line");voice.Play();phaseAt=EditorApplication.timeSinceStartup;
        }
        private static void Configure(ScenarioRuntime runtime)
        {Invoke(host,"ConfigurePresentationControlCommands",runtime,(Action)(()=>{if(!ReferenceEquals(driver.Runtime,runtime))throw new InvalidOperationException("Retired host VM.");}));}
        private static void Show(string value)
        {var line=new SceneDialogueLine();typeof(SceneDialogueLine).GetProperty("Text").SetValue(line,value);presenter.ShowScenarioLine(line,()=>callbacks++);}
        private static void Tick()
        {
            try
            {
                if(EditorApplication.timeSinceStartup>deadline)throw new TimeoutException("Presentation host timed out at "+phase);
                if(phase==0)
                {
                    Need(!advance.interactable&&!auto.interactable&&!presenter.NativeMessageInputAllowed,"520false left manual/AUTO UI enabled.");
                    advance.onClick.Invoke();auto.onClick.Invoke();Need(callbacks==0&&!presenter.AutoModeEnabled,"520false accepted manual click/AUTO.");
                    if(EditorApplication.timeSinceStartup-phaseAt<.2)return;
                    Need(voice.isPlaying&&message.AutomaticNanoseconds==0,"Busy real voice advanced the native false timer.");
                    voice.Stop();phaseAt=EditorApplication.timeSinceStartup;phase=1;
                }
                else if(phase==1)
                {
                    if(EditorApplication.timeSinceStartup-phaseAt<.7){Need(callbacks==0,"520false advanced before one idle second.");return;}
                    if(callbacks==0)return;
                    Need(callbacks==1&&!presenter.AutoModeEnabled,"520false did not automatically complete with AUTO preference unchanged.");
                    Execute(vm,Call(520,1));Show("Reenabled input");phase=2;frame=Time.frameCount;
                }
                else if(phase==2)
                {
                    if(Time.frameCount<=frame+2||Get<Coroutine>(presenter,"scenarioLineCoroutine")!=null)return;
                    Need(advance.interactable&&auto.interactable,"520true did not restore existing input controls.");advance.onClick.Invoke();Need(callbacks==2,"Enabled input did not advance current line.");
                    //A new VM reuses exactly the same actual Process/Message.
                    Execute(vm,Call(520,0));var old=vm;var process=vm.LoverScriptProcess;commands=LovePlusNativeCommands.CreateDefault(presentation);driver.Initialize(state,commands);vm=driver.Runtime;vm.LoverScriptProcess=process;Configure(vm);
                    Need(ReferenceEquals(message,Get<LovePlusMessageControlState>(host,"nativeMessageControl"))&&!message.SkipEnabled,"Cross-VM restart reset the same Process's dc3.");
                    var rejected=false;
                    try{rejected=old.Start(NativeAsyncRegistrationSmokeTest.Program(Call(520,1)))==ScenarioRuntimeStatus.Faulted&&old.Error is InvalidOperationException;}
                    catch(InvalidOperationException){rejected=true;} //The real retired name reader can reject before root admission.
                    Need(rejected&&!message.SkipEnabled,"Old VM changed the live Message.");
                    commands=LovePlusNativeCommands.CreateDefault(presentation);driver.Initialize(state,commands);vm=driver.Runtime;vm.LoverScriptProcess=new LovePlusLoverScriptProcessState();Configure(vm);message=Get<LovePlusMessageControlState>(host,"nativeMessageControl");
                    Need(message.SkipEnabled,"A new actual Process inherited old skip=false.");
                    screen=root.AddComponent<UnityScenarioScreenSink>();screen.Initialize(canvasRoot.GetComponent<Canvas>());commands=LovePlusNativeCommands.CreateDefault(presentation,screen:screen);driver.Initialize(state,commands);vm=driver.Runtime;vm.LoverScriptProcess=new LovePlusLoverScriptProcessState();Configure(vm);
                    staff=root.AddComponent<LovePlusCapsuleStaffRoll>();staff.Configure(canvasRoot.GetComponent<Canvas>(),Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"),catalog,commands,new LovePlusStaffRollCaptionBank(),error=>throw error,runtime:vm,showOnPortableScreen:false,hardwarePosition:hardware);
                    Set(host,"scenarioStaffRoll",staff);Execute(vm,Call(498,0,0));phase=3;frame=Time.frameCount;
                }
                else if(phase==3)
                {
                    if(Time.frameCount<=frame+2)return;
                    Need(staff.VisibleModeForCapture()==-1,"Ordinary950 unexpectedly opened a new credits UI.");
                    Need(Execute(vm,Call(1057))==0,"Credits child did not initialize from actual global LCD0.");
                    hardware.SetOverride(1,1);Need(Execute(vm,Call(1057))==1,"Original LCD change did not reach the actual credits child.");
                    Execute(vm,Call(6,11,1));Need(screen.LastFadeMode==11&&screen.FadeTargetProfile==3,"1057 LCD1 branch cannot use existing fade target11.");
                    hardware.SetOverride(1,2);Need(Execute(vm,Call(1057))==0,"Original child LCD2 mapping differs.");
                    Execute(vm,Call(6,9,1));Need(screen.LastFadeMode==9&&screen.FadeTargetProfile==4,"1057 LCD0 branch cannot use existing fade target9.");screen.ResetAtPortableBoundary();
                    Need(JsonConvert.SerializeObject(state.CaptureSnapshot())==before,"UI controls changed saved state/RNG.");
                    Show("Existing dialogue and LCD controls");phase=4;frame=Time.frameCount;
                }
                else if(phase==4)
                {
                    if(Time.frameCount<=frame+3||Get<Coroutine>(presenter,"scenarioLineCoroutine")!=null)return;
                    Canvas.ForceUpdateCanvases();Need(body.text=="Existing dialogue and LCD controls"&&body.cachedTextGenerator.characterCountVisible>0,"Existing UI did not produce actual text geometry.");
                    var folder=Environment.GetEnvironmentVariable("LOVEPLUS_PRESENTATION_CONTROL_QA")??"build/presentation-controls-completion-20261114";Directory.CreateDirectory(folder);
                    CaptureUi(Path.Combine(folder,"presentation-controls-ui.png"));
                    Invoke(host,"RetirePresentationControls");Need(vm.Start(NativeAsyncRegistrationSmokeTest.Program(Call(520,0)))==ScenarioRuntimeStatus.Faulted,"Retired Message host was reusable.");Finish(null);
                }
            }catch(Exception error){Finish(error);}
        }
        private static GameObject Child(string name,Transform parent){var go=new GameObject(name,typeof(RectTransform));go.transform.SetParent(parent,false);return go;}
        private static void CaptureUi(string path)
        {
            //Batchmode has no presented GameView backbuffer. Render the same
            //actual uGUI hierarchy through a camera, rather than accepting a
            //null ScreenCapture or manufacturing a screenshot.
            var cameraObject=new GameObject("Actual UI capture camera");var camera=cameraObject.AddComponent<Camera>();
            var canvas=canvasRoot.GetComponent<Canvas>();var texture=new RenderTexture(800,600,24);var image=new Texture2D(800,600,TextureFormat.RGB24,false);
            var previous=RenderTexture.active;var mode=canvas.renderMode;var world=canvas.worldCamera;var distance=canvas.planeDistance;
            try
            {
                camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.12f,.14f,.18f);camera.targetTexture=texture;
                canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.worldCamera=camera;canvas.planeDistance=1;
                Canvas.ForceUpdateCanvases();camera.Render();RenderTexture.active=texture;image.ReadPixels(new Rect(0,0,800,600),0,0);image.Apply();
                File.WriteAllBytes(path,image.EncodeToPNG());
            }
            finally
            {
                canvas.renderMode=mode;canvas.worldCamera=world;canvas.planeDistance=distance;RenderTexture.active=previous;
                camera.targetTexture=null;texture.Release();UnityEngine.Object.Destroy(texture);UnityEngine.Object.Destroy(image);UnityEngine.Object.Destroy(cameraObject);
            }
        }
        private static Text Label(string name,Transform parent){var t=Child(name,parent).AddComponent<Text>();t.raycastTarget=false;t.font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");t.fontSize=24;t.color=Color.white;return t;}
        private static Button ButtonAt(string name,Transform parent,Vector2 position){var go=Child(name,parent);var r=(RectTransform)go.transform;r.sizeDelta=new Vector2(140,50);r.anchoredPosition=position;go.AddComponent<Image>();var b=go.AddComponent<Button>();Label(name+" label",go.transform).text=name;return b;}
        private static void Need(bool value,string message){checks++;if(!value)throw new InvalidOperationException(message);}
        private static void Set(object obj,string name,object value)=>obj.GetType().GetField(name,Private).SetValue(obj,value);
        private static T Get<T>(object obj,string name)=>(T)obj.GetType().GetField(name,Private).GetValue(obj);
        private static object Invoke(object obj,string name,params object[] args)=>obj.GetType().GetMethod(name,Private).Invoke(obj,args);
        private static void Finish(Exception error)
        {if(stopping)return;stopping=true;failure=error?.ToString();EditorApplication.update-=Tick;text?.Dispose();if(root!=null)UnityEngine.Object.Destroy(root);if(hostRoot!=null)UnityEngine.Object.Destroy(hostRoot);if(clip!=null)UnityEngine.Object.Destroy(clip);EditorApplication.isPlaying=false;}
    }
}
