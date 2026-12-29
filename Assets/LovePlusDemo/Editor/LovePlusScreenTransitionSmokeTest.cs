using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusScreenTransitionSmokeTest
    {
        private static SceneSetup[] scenes;
        private static EnterPlayModeOptions options;
        private static bool optionsEnabled, stopping;
        private static string output, failure;
        private static int checks, frame;
        private static float previousScale;
        private static Camera camera;
        private static RenderTexture target;
        private static EventSystem events;
        private static RectTransform button;
        private static LovePlusScreenTransition transition;
        private static readonly List<object> samples = new();

        public static void RunFromCommandLine()
        {
            output=Path.Combine("Builds/tmp/screen-transition-smoke",DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(output);failure=null;stopping=false;checks=frame=0;samples.Clear();
            scenes=EditorSceneManager.GetSceneManagerSetup();
            optionsEnabled=EditorSettings.enterPlayModeOptionsEnabled;options=EditorSettings.enterPlayModeOptions;
            EditorSettings.enterPlayModeOptionsEnabled=true;
            EditorSettings.enterPlayModeOptions=EnterPlayModeOptions.DisableDomainReload;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            Application.logMessageReceived+=Logged;
            EditorApplication.playModeStateChanged+=Changed;
            EditorApplication.isPlaying=true;
        }
        private static void Changed(PlayModeStateChange state)
        {
            if(state==PlayModeStateChange.EnteredPlayMode)
            {
                try { Build();transition.StartCoroutine(Run()); }
                catch(Exception e){failure=e.ToString();Finish();}
            }
            else if(state==PlayModeStateChange.EnteredEditMode && stopping)
            {
                Application.logMessageReceived-=Logged;EditorApplication.playModeStateChanged-=Changed;
                if(target!=null){target.Release();UnityEngine.Object.DestroyImmediate(target);}
                EditorSettings.enterPlayModeOptionsEnabled=optionsEnabled;EditorSettings.enterPlayModeOptions=options;
                if(scenes.Any(scene=>!string.IsNullOrEmpty(scene.path)))EditorSceneManager.RestoreSceneManagerSetup(scenes);
                File.WriteAllText(Path.Combine(output,"report.json"),JsonConvert.SerializeObject(
                    new{passed=failure==null,failure,checks,samples,scope="Actual shared white/black component, pixels, raycast blocking, unscaled clock, cancel/disable, legacy Play; no device install."},Formatting.Indented));
                Debug.Log((failure==null?"LOVEPLUS_SCREEN_TRANSITION_OK: ":"LOVEPLUS_SCREEN_TRANSITION_FAILED: "+failure)+output);
                EditorApplication.Exit(failure==null?0:1);
            }
        }
        private static void Build()
        {
            previousScale=Time.timeScale;Time.timeScale=0;
            target=new RenderTexture(360,640,24);
            camera=new GameObject("Transition Camera",typeof(Camera)).GetComponent<Camera>();
            camera.transform.position=new Vector3(0,0,-10);camera.orthographic=true;
            camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.gray;camera.targetTexture=target;
            var canvas=new GameObject("Transition Canvas",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster)).GetComponent<Canvas>();
            canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.worldCamera=camera;canvas.planeDistance=1;
            var scaler=canvas.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(360,640);
            var backdrop=new GameObject("Destination",typeof(RectTransform),typeof(Image)).GetComponent<Image>();
            backdrop.transform.SetParent(canvas.transform,false);backdrop.color=new Color32(62,137,155,255);backdrop.raycastTarget=false;
            backdrop.rectTransform.anchorMin=Vector2.zero;backdrop.rectTransform.anchorMax=Vector2.one;backdrop.rectTransform.offsetMin=backdrop.rectTransform.offsetMax=Vector2.zero;
            var control=LovePlusStandardButton.Create(canvas.transform,Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"),
                "Underlying Button","Destination page",Vector2.zero,new Vector2(220,48),()=>{});
            button=(RectTransform)control.transform;
            events=new GameObject("Transition Events",typeof(EventSystem)).GetComponent<EventSystem>();
            transition=LovePlusScreenTransition.ForCanvas(canvas);
            Need(ReferenceEquals(transition,LovePlusScreenTransition.ForCanvas(canvas)),"Root Canvas must share one transition.");
        }
        private static IEnumerator Run()
        {
            foreach(var color in new[]{LovePlusScreenTransition.TransitionColor.White,LovePlusScreenTransition.TransitionColor.Black})
            {
                transition.Cover(color:color);
                var expected=color==LovePlusScreenTransition.TransitionColor.White?Color.white:Color.black;
                var timeout=Time.realtimeSinceStartup+5;var next=0f;
                while(!transition.IsCovered)
                {
                    Need(Time.realtimeSinceStartup<timeout,"Cover did not finish with timeScale=0.");
                    CheckColor(expected);BlockInput();
                    if(Time.realtimeSinceStartup>=next){Capture(color+"-cover");next=Time.realtimeSinceStartup+.1f;}
                    yield return null;
                }
                var pixel=Capture(color+"-covered");
                Need(Mathf.Abs(pixel.r-expected.r)<.01f && Mathf.Abs(pixel.g-expected.g)<.01f && Mathf.Abs(pixel.b-expected.b)<.01f,
                    "Opaque rendered pixels differ from requested transition color.");
                yield return new WaitForSecondsRealtime(.6f);
                Need(transition.IsCovered && transition.Opacity==1,"Covered screen did not hold while waiting for destination readiness.");
                transition.Finish();timeout=Time.realtimeSinceStartup+5;
                while(transition.IsRunning)
                {
                    Need(Time.realtimeSinceStartup<timeout,"Reveal did not finish with timeScale=0.");
                    CheckColor(expected);BlockInput();
                    if(Time.realtimeSinceStartup>=next){Capture(color+"-reveal");next=Time.realtimeSinceStartup+.1f;}
                    yield return null;
                }
                Capture(color+"-ready");
                Need(transition.Phase==LovePlusScreenTransition.TransitionPhase.Idle && transition.Surface==null,"Finished transition retained an input blocker.");
            }
            // A default call after black must still produce the existing white effect.
            transition.Cover(0);while(!transition.IsCovered)yield return null;
            Need(transition.CurrentColor==LovePlusScreenTransition.TransitionColor.White && transition.Surface.color==Color.white,"Black selection leaked into default white calls.");
            transition.Cancel();Need(!transition.IsRunning,"Cancel retained the covered surface.");
            transition.Cover(0,color:LovePlusScreenTransition.TransitionColor.Black);
            while(!transition.IsCovered)yield return null;
            transition.Finish(0);
            while(transition.IsRunning)yield return null;
            Need(transition.Surface==null,"Zero-duration Finish retained its blocker after the destination render frame.");
            transition.Cover(color:LovePlusScreenTransition.TransitionColor.Black);yield return null;
            transition.enabled=false;Need(!transition.IsRunning,"Disable retained a partially opaque blocker.");transition.enabled=true;
            var changed=false;
            transition.Play(()=>{Need(transition.Surface.color==Color.white,"Legacy Play changed its white default.");changed=true;});
            while(transition.IsRunning)yield return null;
            Need(changed,"Legacy synchronous page callback did not execute.");
            transition.Play(()=>Need(transition.Surface.color==Color.black,"Black Play callback did not run under full black."),color:LovePlusScreenTransition.TransitionColor.Black);
            while(transition.IsRunning)yield return null;
            var sleepChanged=false;var sleepReady=false;
            transition.PlaySleep(()=>
            {
                Need(transition.IsSleepTransition && transition.Surface.color==Color.black,
                    "Installed room sleep callback lost its opaque black boundary.");
                sleepChanged=true;
            },()=>sleepReady);
            var sleepDeadline=Time.realtimeSinceStartup+5;
            while(!sleepChanged)
            {Need(Time.realtimeSinceStartup<sleepDeadline,"Room sleep cover did not complete.");yield return null;}
            yield return new WaitForSecondsRealtime(.85f);
            Need(transition.IsRunning && transition.IsSleepTransition && transition.Opacity==1,
                "Room sleep ignored its destination readiness gate.");
            sleepReady=true;
            while(transition.IsRunning)yield return null;
            Need(!transition.IsSleepTransition,"Room sleep flag survived cleanup.");
            var scriptScreen = transition.gameObject.AddComponent<LovePlus.Scenario.UnityScenarioScreenSink>();
            scriptScreen.Initialize(transition.GetComponent<Canvas>());
            var assetsReady = false;
            scriptScreen.BindRevealReadiness(() => !assetsReady);
            scriptScreen.Fade(true, 0, 1);
            scriptScreen.Fade(false, 0, 1);
            for (var i = 0; i < 3; i++)
            {
                yield return null;
                Need(scriptScreen.IsFading && scriptScreen.OverlayAlpha == 1,
                    "An immediate script reveal must hold its mask while new visuals are loading.");
            }
            assetsReady = true;
            var revealDeadline = Time.realtimeSinceStartup + 2;
            while (scriptScreen.IsFading)
            {
                Need(Time.realtimeSinceStartup < revealDeadline, "Script reveal did not resume after assets became ready.");
                yield return null;
            }
            Need(scriptScreen.OverlayAlpha == 0, "Script reveal retained its mask after readiness.");

            // Uncovered FadeIn while revealBlocked is true must NEVER snap OverlayAlpha from 0 to 1 (no flash).
            assetsReady = false;
            scriptScreen.Fade(false, 1, 500);
            yield return null;
            Need(scriptScreen.OverlayAlpha == 0f, "Uncovered FadeIn flashed opaque while revealBlocked was true.");
            assetsReady = true;
            while (scriptScreen.IsFading) yield return null;

            // Verify HUD bar slide animator has been removed per user request (#55 follow-up).
            Need(typeof(LovePlusDemoBootstrap).Assembly.GetType("LovePlus.Demo.LovePlusScenarioHudBarSlide") == null,
                "LovePlusScenarioHudBarSlide must be removed so top/bottom bars show/hide immediately without slide animation.");

            // Verify scripted countdown camera HUD creates storyPhotographyFlash and shutter feedback never throws (#42).
            var bootstrapHost = new GameObject("Photography Flash Smoke Host");
            bootstrapHost.SetActive(false);
            var bootstrap = bootstrapHost.AddComponent<LovePlusDemoBootstrap>();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(LovePlusDemoBootstrap).GetField("uiFont", flags).SetValue(
                bootstrap, Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
            typeof(LovePlusDemoBootstrap).GetField("canvas", flags).SetValue(
                bootstrap, transition.GetComponent<Canvas>());
            typeof(LovePlusDemoBootstrap).GetField("safeAreaRoot", flags).SetValue(
                bootstrap, (RectTransform)transition.transform);
            typeof(LovePlusDemoBootstrap).GetField("cameraPresentation", flags).SetValue(
                bootstrap, bootstrapHost.AddComponent<LovePlusCameraPresentationController>());
            var session = new LovePlus.Scenario.LovePlusPhotographySession(new LovePlus.Scenario.ScenarioGameState(1));
            typeof(LovePlusDemoBootstrap).GetMethod("PrepareLoverPhotography", flags)
                .Invoke(bootstrap, new object[] { session });
            var photoRoot = (GameObject)typeof(LovePlusDemoBootstrap).GetField("loverPhotographyRoot", flags).GetValue(bootstrap);
            photoRoot.SetActive(true);
            typeof(LovePlusDemoBootstrap).GetMethod("ConfigureScriptedPhotographyHud", flags)
                .Invoke(bootstrap, new object[] { session });
            var flash = (Image)typeof(LovePlusDemoBootstrap).GetField("storyPhotographyFlash", flags).GetValue(bootstrap);
            Need(flash != null && photoRoot.transform.Find("Shutter Flash") != null,
                "Scripted countdown camera did not initialize storyPhotographyFlash.");
            typeof(LovePlusDemoBootstrap).GetMethod("PlayStoryPhotographyShutterFeedback", flags)
                .Invoke(bootstrap, Array.Empty<object>());
            typeof(LovePlusDemoBootstrap).GetMethod("ClearStoryPhotographyHud", flags)
                .Invoke(bootstrap, Array.Empty<object>());
            Need(typeof(LovePlusDemoBootstrap).GetField("storyPhotographyFlash", flags).GetValue(bootstrap) == null,
                "ClearStoryPhotographyHud did not clear storyPhotographyFlash.");
            UnityEngine.Object.Destroy(photoRoot);
            UnityEngine.Object.Destroy(bootstrapHost);

            // Verify Story Camera enter/exit veil fade methods have been completely removed.
            Need(typeof(LovePlusDemoBootstrap).GetMethod("EnsureStoryPhotographyVeil", flags) == null &&
                 typeof(LovePlusDemoBootstrap).GetMethod("FadeStoryPhotography", flags) == null &&
                 typeof(LovePlusDemoBootstrap).GetMethod("PutAwayStoryPhotography", flags) == null,
                "Story Camera synthetic enter/exit veil fade methods must be removed.");

            // Verify Scenario Fade Overlay covers Top Bar and Bottom Bar pixels when placed above Dialogue UI,
            // and drops behind Dialogue UI for static post-fade narration.
            var mockDialogue = new GameObject("Mock Dialogue UI", typeof(RectTransform));
            mockDialogue.transform.SetParent(transition.transform, false);
            var mockDialogueRect = (RectTransform)mockDialogue.transform;
            mockDialogueRect.anchorMin = Vector2.zero;
            mockDialogueRect.anchorMax = Vector2.one;
            mockDialogueRect.offsetMin = mockDialogueRect.offsetMax = Vector2.zero;
            var mockTopBar = new GameObject("Mock Top Bar", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            mockTopBar.transform.SetParent(mockDialogue.transform, false);
            mockTopBar.color = Color.white;
            mockTopBar.rectTransform.anchorMin = new Vector2(0f, 1f);
            mockTopBar.rectTransform.anchorMax = Vector2.one;
            mockTopBar.rectTransform.pivot = new Vector2(0.5f, 1f);
            mockTopBar.rectTransform.sizeDelta = new Vector2(0f, 40f);
            var mockBottomBar = new GameObject("Mock Bottom Bar", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            mockBottomBar.transform.SetParent(mockDialogue.transform, false);
            mockBottomBar.color = Color.white;
            mockBottomBar.rectTransform.anchorMin = Vector2.zero;
            mockBottomBar.rectTransform.anchorMax = new Vector2(1f, 0f);
            mockBottomBar.rectTransform.pivot = new Vector2(0.5f, 0f);
            mockBottomBar.rectTransform.sizeDelta = new Vector2(0f, 36f);
            var mockSkip = new GameObject("Mock Replay Controls", typeof(RectTransform));
            mockSkip.transform.SetParent(transition.transform, false);

            scriptScreen.PlaceBefore(mockSkip.transform);
            scriptScreen.Fade(true, 0, 1);
            Canvas.ForceUpdateCanvases();
            camera.Render();
            var prevActive = RenderTexture.active;
            RenderTexture.active = target;
            var checkTex = new Texture2D(360, 640, TextureFormat.RGB24, false);
            checkTex.ReadPixels(new Rect(0, 0, 360, 640), 0, 0);
            checkTex.Apply();
            RenderTexture.active = prevActive;
            var topBarPixel = checkTex.GetPixel(180, 635);
            var bottomBarPixel = checkTex.GetPixel(180, 5);
            UnityEngine.Object.Destroy(checkTex);
            Need(topBarPixel.r < 0.02f && topBarPixel.g < 0.02f && topBarPixel.b < 0.02f &&
                 bottomBarPixel.r < 0.02f && bottomBarPixel.g < 0.02f && bottomBarPixel.b < 0.02f,
                $"Full-screen scenario fade did not cover Top Bar ({topBarPixel}) or Bottom Bar ({bottomBarPixel}).");
            scriptScreen.PlaceBefore(mockDialogue.transform);
            var fadeNode = transition.transform.Find("LovePlus Scenario Fade Overlay");
            Need(fadeNode.GetSiblingIndex() < mockDialogue.transform.GetSiblingIndex(),
                "PlaceBefore(dialogue) did not move fade overlay behind Dialogue UI for post-fade narration.");
            scriptScreen.PlaceBefore(mockSkip.transform);
            Need(fadeNode.GetSiblingIndex() > mockDialogue.transform.GetSiblingIndex() &&
                 fadeNode.GetSiblingIndex() < mockSkip.transform.GetSiblingIndex(),
                "PlaceBefore(skip) did not restore fade overlay above Dialogue UI.");
            scriptScreen.ResetAtPortableBoundary();
            UnityEngine.Object.Destroy(mockDialogue);
            UnityEngine.Object.Destroy(mockSkip);

            // Verify off-thread opaque-alpha PNG encoding + EnqueueSave + Read/CountEntries flush barrier.
            var asyncAlbumDir = Path.Combine(output, "async-album");
            var album = new LovePlus.Scenario.LovePlusPhotoAlbum(asyncAlbumDir);
            var encodeMethod = typeof(LovePlusDemoBootstrap).GetMethod(
                "EncodeCapturedPhotographPng", BindingFlags.Static | BindingFlags.NonPublic);
            Need(encodeMethod != null, "EncodeCapturedPhotographPng helper was not found.");
            var sampleTex = new Texture2D(32, 32, TextureFormat.RGBA32, false);
            var gfxFormat = sampleTex.graphicsFormat;
            UnityEngine.Object.Destroy(sampleTex);
            for (var photoIdx = 0; photoIdx < 3; photoIdx++)
            {
                var raw = new byte[32 * 32 * 4];
                for (var p = 0; p < raw.Length; p += 4)
                {
                    raw[p] = (byte)(40 + photoIdx * 30);
                    raw[p + 1] = 120;
                    raw[p + 2] = 200;
                    raw[p + 3] = 0; // Transparent alpha that must be forced to 255 off-thread.
                }
                _ = album.EnqueueSave(
                    () => (byte[])encodeMethod.Invoke(null, new object[] { raw, gfxFormat, 32, 32, false }),
                    new DateTime(2026, 4, 19, 10, 0, photoIdx, DateTimeKind.Utc),
                    0, 32, 32, "original-task88-pose");
            }
            var savedEntries = album.Read();
            Need(savedEntries.Count == 3 && album.CountEntries() == 3 && savedEntries.All(e => e.IsAvailable),
                $"Async photo album Read() barrier expected 3 published photos, got {savedEntries.Count}.");
            var verifyTex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            Need(verifyTex.LoadImage(File.ReadAllBytes(savedEntries[0].ImagePath)) &&
                 verifyTex.GetPixels32().All(c => c.a == 255),
                "Async encoded PNG did not force opaque alpha off-thread.");
            UnityEngine.Object.Destroy(verifyTex);

            // Verify CESA patch notice detection & extra HD framing (POT 1:2 padded vs direct 3:5 unpadded).
            var decodeCesa = typeof(LovePlusStartupSequenceController).GetMethod(
                "TryDecodePatchedCesaTexture", BindingFlags.Static | BindingFlags.NonPublic);
            var framingCesa = typeof(LovePlusStartupSequenceController).GetMethod(
                "ComputePatchNoticeFraming", BindingFlags.Static | BindingFlags.NonPublic);
            Need(decodeCesa != null && framingCesa != null, "CESA patch notice helpers were not found.");
            var customPatchTex = new Texture2D(256, 512, TextureFormat.RGBA32, false);
            var patchColors = new Color32[256 * 512];
            for (var i = 0; i < patchColors.Length; i++) patchColors[i] = new Color32(255, 255, 255, 255);
            patchColors[0] = new Color32(12, 98, 210, 255);
            customPatchTex.SetPixels32(patchColors);
            var customPatchPng = customPatchTex.EncodeToPNG();
            UnityEngine.Object.Destroy(customPatchTex);
            object[] decodeArgs = { customPatchPng, null };
            Need((bool)decodeCesa.Invoke(null, decodeArgs) && decodeArgs[1] is Texture2D,
                "Non-retail patched CESA_240X400 PNG was not accepted.");
            UnityEngine.Object.Destroy((Texture2D)decodeArgs[1]);

            object[] potFramingArgs = { 512, 1024, Vector2.zero, default(Rect) };
            framingCesa.Invoke(null, potFramingArgs);
            var potSize = (Vector2)potFramingArgs[2];
            var potUv = (Rect)potFramingArgs[3];
            Need(potSize == new Vector2(240f, 400f) &&
                 Mathf.Abs(potUv.width - 479f / 512f) < 0.001f &&
                 Mathf.Abs(potUv.yMin - 224.5f / 1024f) < 0.001f,
                $"512x1024 POT extra CESA UV framing did not crop top-left 240x400 region: size={potSize}, uv={potUv}");

            object[] croppedFramingArgs = { 480, 800, Vector2.zero, default(Rect) };
            framingCesa.Invoke(null, croppedFramingArgs);
            var croppedSize = (Vector2)croppedFramingArgs[2];
            var croppedUv = (Rect)croppedFramingArgs[3];
            Need(croppedSize == new Vector2(240f, 400f) &&
                 croppedUv.yMin < 0.01f && croppedUv.width > 0.99f && croppedUv.height > 0.99f,
                $"480x800 unpadded extra CESA UV framing did not sample full texture: size={croppedSize}, uv={croppedUv}");

            var readRomCesa = typeof(LovePlusStartupSequenceController).GetMethod(
                "TryReadRomPatchCesaBytes", BindingFlags.Static | BindingFlags.NonPublic);
            Need(readRomCesa != null, "TryReadRomPatchCesaBytes helper was not found.");
            var mockRomUnpatched = Path.Combine(output, "mock-rom-unpatched");
            Directory.CreateDirectory(Path.Combine(mockRomUnpatched, "images/all"));
            File.WriteAllText(Path.Combine(mockRomUnpatched, "images/all/index.json"),
                "{\"entries\":[{\"id\":\"Package_00089/CESA_240X400.png\",\"length\":44514,\"offset\":0,\"pack\":\"image-000.lpar\",\"sha256\":\"fbed94c2425dc730058a98cc76e493ececddd83b04fcccad1f43c30b3f4768c4\"}]}");
            object[] unpatchedArgs = { mockRomUnpatched, null };
            Need(!(bool)readRomCesa.Invoke(null, unpatchedArgs),
                "Unpatched retail Japanese CESA_240X400 entry must be skipped.");

            var mockRomPatched = Path.Combine(output, "mock-rom-patched");
            Directory.CreateDirectory(Path.Combine(mockRomPatched, "images/all"));
            var prefixBytes = new byte[] { 1, 2, 3, 4, 5, 6, 7 };
            var packBytes = prefixBytes.Concat(customPatchPng).ToArray();
            File.WriteAllBytes(Path.Combine(mockRomPatched, "images/all/image-000.lpar"), packBytes);
            File.WriteAllText(Path.Combine(mockRomPatched, "images/all/index.json"),
                "{\"entries\":[{\"id\":\"Package_00089/CESA_240X400.png\",\"length\":" + customPatchPng.Length +
                ",\"offset\":7,\"pack\":\"image-000.lpar\",\"sha256\":\"8ee9f972dc4092425b354ef7c4384abe9f9d1953febff21df83143284af450e4\"}]}");
            object[] patchedArgs = { mockRomPatched, null };
            Need((bool)readRomCesa.Invoke(null, patchedArgs) &&
                 ((byte[])patchedArgs[1]).SequenceEqual(customPatchPng),
                "Patched CESA_240X400 entry was not read accurately from images/all/image-000.lpar.");

            Finish();
        }
        private static void CheckColor(Color expected)
        {
            var actual=transition.Surface.color;
            Need(actual.r==expected.r && actual.g==expected.g && actual.b==expected.b,"Transition tint changed while fading.");
        }
        private static void BlockInput()
        {
            Canvas.ForceUpdateCanvases();camera.Render();
            var hits=new List<RaycastResult>();
            events.RaycastAll(new PointerEventData(events){position=camera.WorldToScreenPoint(button.position)},hits);
            Need(hits.Count>0 && hits[0].gameObject==transition.Surface.gameObject,
                "Pointer input passed through the transition: hits="+string.Join(",",hits.Select(hit=>hit.gameObject.name))+
                " pointer="+camera.WorldToScreenPoint(button.position)+" depth="+transition.Surface.depth+
                " mode="+transition.Surface.canvas.renderMode+" camera="+transition.Surface.GetComponent<GraphicRaycaster>().eventCamera);
        }
        private static Color Capture(string phase)
        {
            Canvas.ForceUpdateCanvases();camera.Render();
            var old=RenderTexture.active;RenderTexture.active=target;
            var pixels=new Texture2D(360,640,TextureFormat.RGB24,false);
            pixels.ReadPixels(new Rect(0,0,360,640),0,0);pixels.Apply();RenderTexture.active=old;
            var pixel=pixels.GetPixel(5,5);var name="frame-"+(frame++).ToString("000")+".png";
            File.WriteAllBytes(Path.Combine(output,name),pixels.EncodeToPNG());UnityEngine.Object.Destroy(pixels);
            samples.Add(new{file=name,phase,opacity=transition.Opacity,time=Time.realtimeSinceStartup,pixel=new[]{pixel.r,pixel.g,pixel.b}});
            return pixel;
        }
        private static void Need(bool value,string message){checks++;if(!value)throw new InvalidOperationException(message);}
        private static void Logged(string message,string stack,LogType type)
        {if(type==LogType.Exception && !stopping){failure=message+"\n"+stack;Finish();}}
        private static void Finish(){if(stopping)return;stopping=true;Time.timeScale=previousScale;EditorApplication.isPlaying=false;}
    }
}
