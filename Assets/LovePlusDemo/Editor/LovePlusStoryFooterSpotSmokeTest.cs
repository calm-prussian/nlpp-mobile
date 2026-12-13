using System;
using System.Collections;
using System.IO;
using System.Reflection;
using LovePlus.Scenario;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusStoryFooterSpotSmokeTest
    {
        [Serializable] private sealed class ArtCatalog { public ArtAsset[] assets; }
        [Serializable] private sealed class ArtAsset { public string name; public string sha256; public int[] size; }
        static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        static readonly Type Host = typeof(LovePlusDemoBootstrap);
        static string Output => Environment.GetEnvironmentVariable("LOVEPLUS_SPOT_REVIEW_OUTPUT") ??
            Path.GetFullPath("build/story-footer-extra-icons-20261120");
        static int checks;
        static void Need(bool value, string message) { checks++; if (!value) throw new InvalidOperationException(message); }
        static void Put(object host, string name, object value) => Host.GetField(name, Private).SetValue(host, value);
        static object Call(object host, string name, params object[] values) => Host.GetMethod(name, Private).Invoke(host, values);

        public static void RunFromCommandLine()
        {
            try { Run(); Debug.Log("LOVEPLUS_STORY_FOOTER_SPOT_OK checks="+checks); EditorApplication.Exit(0); }
            catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
        }

        static void Run()
        {
            Directory.CreateDirectory(Output);
            LovePlusStoryFooterArtAssets.Validate();
            LovePlus.Scenario.Editor.LovePlusSpotMoodCommandSmokeTest.Verify();
            var art=LovePlus.Content.LovePlusResources.Load<TextAsset>(LovePlusStoryFooterArt.Root+"catalog");
            Need(art!=null,"HD HUD catalog missing.");
            var icons=JsonUtility.FromJson<ArtCatalog>(art.text).assets;
            Need(icons.Length==17,"Expected all nine TYPE avatars, five FEELING states, SPOT and two touch hints.");
            foreach(var asset in icons)
            {
                var hd=LovePlusStoryFooterArt.LoadSprite(asset.name);
                Need(hd.texture.width==asset.size[0] && hd.texture.height==asset.size[1],"HD image was resized during import: "+asset.name);
                Need(hd.texture.format==TextureFormat.RGBA32,"HD HUD texture is compressed: "+asset.name);
                Need(Math.Min(hd.texture.width,hd.texture.height)>=64,"Low resolution HUD image: "+asset.name);
            }
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            var root = new GameObject("SPOT footer review",typeof(RectTransform),typeof(Canvas));
            var canvas = root.GetComponent<Canvas>(); canvas.renderMode=RenderMode.WorldSpace;
            ((RectTransform)root.transform).sizeDelta=new Vector2(240,60);
            canvas.referencePixelsPerUnit=100;canvas.scaleFactor=12;
            root.AddComponent<CanvasScaler>().dynamicPixelsPerUnit=12;
            var bootstrap = root.AddComponent<LovePlusDemoBootstrap>(); bootstrap.enabled=false;
            var dialogue = new GameObject("Active dialogue"); Put(bootstrap,"dialogueRoot",dialogue);
            var driver=root.AddComponent<ScenarioRuntimeDriver>();driver.enabled=false;Put(bootstrap,"scenarioDriver",driver);
            var background = new GameObject("Footer background",typeof(RectTransform),typeof(Image));
            background.transform.SetParent(root.transform,false);((RectTransform)background.transform).sizeDelta=new Vector2(240,32);
            var sprite=LovePlus.Content.LovePlusResources.Load<Sprite>("LovePlusDemo/UI/ScenarioHud/ClockInfo/main_left_underflame");
            background.GetComponent<Image>().sprite=sprite;
            var widgetType=Host.GetNestedType("ScenarioHudWidgets",BindingFlags.NonPublic);
            var widgets=Activator.CreateInstance(widgetType,true);
            Call(bootstrap,"CreateOriginalStatusIndicators",root.transform,widgets);
            ((IList)Host.GetField("scenarioHudInstances",Private).GetValue(bootstrap)).Add(widgets);
            var spot=root.transform.Find("Spot Icon").GetComponent<Image>();
            Need(spot.sprite!=null && spot.sprite.name=="main_left_icon_spot_HD","Approved HD SPOT sprite is missing.");
            Need(!spot.gameObject.activeSelf && !spot.raycastTarget,"SPOT must start hidden and must not intercept input.");
            var type=root.transform.Find("Type Plate").GetComponent<RectTransform>();
            var feel=root.transform.Find("Feeling Plate").GetComponent<RectTransform>();
            Need(type.anchoredPosition.x<feel.anchoredPosition.x && feel.anchoredPosition.x<spot.rectTransform.anchoredPosition.x,"Footer order is not TYPE, FEELING, SPOT.");
            Need(type.anchoredPosition.x+type.sizeDelta.x/2 < feel.anchoredPosition.x-feel.sizeDelta.x/2,"TYPE and FEELING overlap.");
            Need(Mathf.Abs(type.anchoredPosition.x+type.rect.xMin+feel.anchoredPosition.x+feel.rect.xMax)<.001f,"Initial TYPE/FEELING pair was not centered.");
            var feelingIcon=root.transform.Find("Feeling Icon").GetComponent<Image>();
            var nativeCircleCenter=feel.anchoredPosition+new Vector2((78f-49f)*82.5f/98f,-.5f*32f/38f);
            Need(Vector2.Distance(feelingIcon.rectTransform.anchoredPosition,nativeCircleCenter)<.001f,"FEELING icon is not centered in the native circle.");
            Need(feelingIcon.sprite.name.EndsWith("_HD",StringComparison.Ordinal),"FEELING still uses a native low resolution sprite.");

            var runtime=new ScenarioRuntime(new ScenarioGameState(),LovePlusNativeCommands.CreateDefault(null))
                {LoverScriptProcess=new LovePlusLoverScriptProcessState(2)};
            runtime.BindScriptClock(new DateTime(2026,9,13,12,59,31));
            var calendar=new LovePlusLoverCalendar(new LovePlusPlayerProfile("姓","名","せい","めい",1,1),null,0);
            int? mapRoot=-1;bool datePresent=false;var date=new LovePlusLoverDateScriptState();
            LovePlusSpotMoodCommands.BindApp(runtime,calendar,()=>mapRoot??throw new NotSupportedException("Unobserved map root"),()=>datePresent,()=>date);
            driver.Initialize(runtime);
            Action refresh=()=>Call(bootstrap,"RefreshScenarioSpotIndicator");
            LovePlusReviewedStateQueryCommands.ObserveBackground(runtime,483,489);refresh();Need(!spot.gameObject.activeSelf,"An ordinary location displayed SPOT.");
            var pairTypeX=type.anchoredPosition.x;var pairFeelingX=feel.anchoredPosition.x;
            Need(Mathf.Abs(type.anchoredPosition.x+type.rect.xMin+feel.anchoredPosition.x+feel.rect.xMax)<.001f,"Hidden SPOT left an empty slot instead of centering the pair.");
            Render(root,canvas,"footer-spot-off.png");
            //+25c remains ordinary: only the actual mood source +25e changes.
            LovePlusReviewedStateQueryCommands.ObserveBackground(runtime,489,483);refresh();Need(spot.gameObject.activeSelf,"Mood source +25e did not display SPOT.");
            Need(Mathf.Abs(type.anchoredPosition.x+type.rect.xMin+spot.rectTransform.anchoredPosition.x+spot.rectTransform.rect.xMax)<.001f,"Visible TYPE/FEELING/SPOT group was not centered.");
            Need(feel.anchoredPosition.x+feel.rect.xMax<spot.rectTransform.anchoredPosition.x+spot.rectTransform.rect.xMin,"Visible FEELING and SPOT overlap.");
            Need(spot.rectTransform.anchoredPosition.x+spot.rectTransform.rect.xMax<=120,"Visible SPOT extends beyond the portrait viewport.");
            Need(Vector2.Distance(feelingIcon.rectTransform.anchoredPosition-feel.anchoredPosition,new Vector2((78f-49f)*82.5f/98f,-.5f*32f/38f))<.001f,"Recentring moved FEELING away from its circle.");
            for(var n=0;n<12;n++)refresh();
            Need(Mathf.Abs(type.anchoredPosition.x+type.rect.xMin+spot.rectTransform.anchoredPosition.x+spot.rectTransform.rect.xMax)<.001f,"Repeated refresh accumulated a centering offset.");
            Render(root,canvas,"footer-spot-on.png");
            LovePlusReviewedStateQueryCommands.ObserveBackground(runtime,483,489);refresh();
            Need(Mathf.Abs(type.anchoredPosition.x-pairTypeX)<.001f&&Mathf.Abs(feel.anchoredPosition.x-pairFeelingX)<.001f,"Hiding SPOT failed to restore pair centering.");
            LovePlusReviewedStateQueryCommands.ObserveBackground(runtime,489,483);refresh();
            var frameDirectory=Path.Combine(Output,"frames");
            if(File.Exists(Path.Combine(frameDirectory,"main_left_icon_type.png")))
            {
                var typeImage=type.GetComponent<Image>();var feelImage=feel.GetComponent<Image>();
                var oldType=typeImage.sprite;var oldFeel=feelImage.sprite;
                typeImage.sprite=FrameDraft(Path.Combine(frameDirectory,"main_left_icon_type.png"));
                feelImage.sprite=FrameDraft(Path.Combine(frameDirectory,"main_left_icon_feeling.png"));
                Render(root,canvas,"footer-frames-hd-review.png");
                typeImage.sprite=oldType;feelImage.sprite=oldFeel;
            }
            type.gameObject.SetActive(false);feel.gameObject.SetActive(false);refresh();Need(spot.gameObject.activeSelf,"SPOT incorrectly depends on TYPE/FEELING visibility.");
            type.gameObject.SetActive(true);feel.gameObject.SetActive(true);
            dialogue.SetActive(false);refresh();Need(!spot.gameObject.activeSelf,"Retired dialogue left SPOT visible.");dialogue.SetActive(true);
            LovePlusReviewedStateQueryCommands.ObserveBackground(runtime,483,489);mapRoot=null;refresh();Need(!spot.gameObject.activeSelf,"Missing Map inputs fabricated SPOT.");
            mapRoot=5;refresh();Need(spot.gameObject.activeSelf,"Presentation failed to retry after actual Map input became available.");
            mapRoot=-1;datePresent=true;date.SetPart(13);date.SetSelectedSkills(new[]{20,-1,-1});refresh();Need(spot.gameObject.activeSelf,"Date effect20 did not display SPOT.");
            date.SetSelectedSkills(new[]{20,19,-1});refresh();Need(!spot.gameObject.activeSelf,"Date effect19 did not win over20.");
            date.SetPart(19);refresh();Need(!spot.gameObject.activeSelf,"Date effects escaped stages10..18.");
            datePresent=false;mapRoot=5;runtime.LoverScriptProcess=new LovePlusLoverScriptProcessState(2);refresh();Need(!spot.gameObject.activeSelf,"A replaced Process reused stale SPOT state.");
        }

        static Sprite FrameDraft(string path)
        {
            var texture=new Texture2D(2,2,TextureFormat.RGBA32,false,false);
            texture.LoadImage(File.ReadAllBytes(path));texture.filterMode=FilterMode.Bilinear;
            texture.wrapMode=TextureWrapMode.Clamp;
            return Sprite.Create(texture,new Rect(0,0,texture.width,texture.height),new Vector2(.5f,.5f));
        }

        static void Render(GameObject root,Canvas canvas,string filename)
        {
            var camera=new GameObject("Footer camera",typeof(Camera)).GetComponent<Camera>();camera.transform.position=new Vector3(0,0,-1000);
            camera.orthographic=true;camera.orthographicSize=30;camera.nearClipPlane=.1f;camera.farClipPlane=2000;
            camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.white;camera.allowHDR=false;camera.allowMSAA=false;
            canvas.worldCamera=camera;
            var target=new RenderTexture(2880,720,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);target.Create();camera.targetTexture=target;
            Canvas.ForceUpdateCanvases();camera.Render();var previous=RenderTexture.active;RenderTexture.active=target;
            var texture=new Texture2D(2880,720,TextureFormat.RGBA32,false,false);texture.ReadPixels(new Rect(0,0,2880,720),0,0);texture.Apply();
            File.WriteAllBytes(Path.Combine(Output,filename),texture.EncodeToPNG());
            RenderTexture.active=previous;camera.targetTexture=null;target.Release();UnityEngine.Object.DestroyImmediate(target);UnityEngine.Object.DestroyImmediate(texture);UnityEngine.Object.DestroyImmediate(camera.gameObject);
        }
    }
}
