using System;
using System.Reflection;
using LovePlus.Scenario;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusStoryInteractionHintsSmokeTest
    {
        private static int checks;
        private static void Need(bool condition,string message)
        { checks++;if(!condition)throw new InvalidOperationException(message); }
        private static bool FoodVisible(ScenarioRuntime runtime) => (bool)typeof(LovePlusDemoBootstrap)
            .GetMethod("ShouldShowScenarioFoodTouchHint",BindingFlags.Static|BindingFlags.NonPublic)
            .Invoke(null,new object[]{runtime});

        public static void RunFromCommandLine()
        {
            try{Verify();Debug.Log("LOVEPLUS_STORY_INTERACTION_HINTS_OK checks="+checks);EditorApplication.Exit(0);}
            catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
        }

        public static void Verify()
        {
            checks=0;
            VerifyFoodWindows();
            VerifyTouchWait();
            VerifyPresentation();
        }

        private static void VerifyFoodWindows()
        {
            Need(!FoodVisible(null),"No VM displayed a feeding hint.");
            foreach(byte replay in new byte[]{0,1,2})
            {
                var commands=LovePlusNativeCommands.CreateDefault(null);
                var runtime=new ScenarioRuntime(new ScenarioGameState(),commands)
                    {LoverScriptProcess=new LovePlusLoverScriptProcessState(replay)};
                ulong now=0;
                using var owner=new LovePlusFoodInputSession(()=>now);
                owner.Configure(commands,runtime);
                owner.Execute(533,Array.Empty<uint>());
                Need(!FoodVisible(runtime),"Creating a TaskCB displayed a feeding hint before a touch window.");
                owner.Execute(547,Array.Empty<uint>());
                Need(owner.Input.Choosing&&!FoodVisible(runtime),"Food choice mode was mistaken for the 539/550 hint.");
                owner.Execute(549,Array.Empty<uint>());
                owner.Execute(539,Array.Empty<uint>());
                Need(!FoodVisible(runtime),"An invalid539 argument count opened the hint.");
                owner.Execute(539,new uint[]{1,2});
                Need(!FoodVisible(runtime),"A second invalid539 argument count opened the hint.");
                owner.Execute(539,new uint[]{10000});
                Need(FoodVisible(runtime)==(replay!=1),"539 did not share the original replay1 gate.");
                now=11000000000;owner.Advance(false,false);
                Need(FoodVisible(runtime)==(replay!=1),"The UI invented an independent deadline that closed539 before540.");
                owner.Execute(538,Array.Empty<uint>());
                Need(!owner.Input.FromHer&&FoodVisible(runtime)==(replay!=1),"Input reset was incorrectly substituted for the independent23943c UI request.");
                owner.Execute(540,Array.Empty<uint>());
                Need(!FoodVisible(runtime),"540 left the feeding hint visible.");
                owner.Execute(550,Array.Empty<uint>());
                Need(!FoodVisible(runtime),"An invalid550 argument count opened the hint.");
                owner.Execute(550,new uint[]{10000});
                Need(FoodVisible(runtime)==(replay!=1),"550 did not share the original replay1 gate.");
                owner.Execute(539,new uint[]{10000});
                owner.Execute(551,Array.Empty<uint>());
                Need(!FoodVisible(runtime),"551 left the shared hint visible because another input mode remained set.");
                owner.Execute(540,Array.Empty<uint>());
                owner.Execute(542,new uint[]{10000});
                Need(owner.Input.Face&&!FoodVisible(runtime),"Food face mode was mistaken for the feeding hint.");
                owner.Execute(543,Array.Empty<uint>());
                owner.Execute(550,new uint[]{10000});
                owner.Execute(535,Array.Empty<uint>());
                Need(!FoodVisible(runtime),"Releasing TaskCB retained its feeding hint.");
                owner.Execute(533,Array.Empty<uint>());
                Need(!FoodVisible(runtime),"A new TaskCB inherited the old window.");
                owner.Execute(550,new uint[]{10000});
                runtime.LoverScriptProcess=new LovePlusLoverScriptProcessState(replay);
                Need(!FoodVisible(runtime),"A replaced Process retained the retired food hint.");
            }
            var unowned=new ScenarioRuntime(new ScenarioGameState(),LovePlusNativeCommands.CreateDefault(null));
            Need(!FoodVisible(unowned),"Absent native Process fabricated a food hint.");
        }

        private static void VerifyTouchWait()
        {
            var host=new GameObject("Hint212 lifecycle");
            try
            {
                var sink=host.AddComponent<UnityScenarioTouchSink>();double now=0;bool blocked=false;
                sink.ConfigureProcessInput(()=>blocked,()=>true,()=>true,null,()=>now);
                sink.ConfigureHitResolver(_=>1);
                var commands=LovePlusNativeCommands.CreateDefault(null,touch:sink);
                var runtime=new ScenarioRuntime(new ScenarioGameState(),commands)
                    {LoverScriptProcess=new LovePlusLoverScriptProcessState()};
                var wait=sink.CreateTouchWaitTicket(runtime,1000);
                Need(sink.HandshakeVisible,"212 did not request the static handshake.");
                blocked=true;now=.5;sink.IsComplete(wait);
                Need(!sink.HandshakeVisible,"The native input mask did not hide handshake.");
                blocked=false;now=.6;sink.IsComplete(wait);
                Need(sink.HandshakeVisible,"Unmasked native212 did not restore its hint.");
                sink.FeedEditorPointerBegan(Vector2.zero);
                Need(sink.IsComplete(wait)&&!sink.HandshakeVisible,"Completed212 left handshake visible.");
                var timeout=sink.CreateTouchWaitTicket(runtime,100);now=.8;
                Need(sink.IsComplete(timeout)&&!sink.HandshakeVisible,"Expired212 left handshake visible.");
                var stale=sink.CreateTouchWaitTicket(runtime,1000);
                Need(sink.IsHandshakeVisibleFor(runtime),"An actual212 owner was not admitted by its hint projection.");
                var foreign=new ScenarioRuntime(new ScenarioGameState(),commands){LoverScriptProcess=runtime.LoverScriptProcess};
                Need(!sink.IsHandshakeVisibleFor(foreign),"A foreign VM borrowed another root's handshake.");
                runtime.LoverScriptProcess=new LovePlusLoverScriptProcessState();
                Need(!sink.IsHandshakeVisibleFor(runtime),"A retired Process remained visible before the next native poll.");
                sink.IsComplete(stale);
                Need(!sink.HandshakeVisible,"A replaced Process retained an old212 hint.");
                sink.CreateTouchWaitTicket(1000);sink.CancelPendingTouches();
                Need(!sink.HandshakeVisible,"Root cleanup retained the handshake request.");
            }
            finally{UnityEngine.Object.DestroyImmediate(host);}
        }

        private static void VerifyPresentation()
        {
            var root=new GameObject("Interaction hint canvas",typeof(RectTransform),typeof(Canvas));
            var camera=new GameObject("Interaction hint camera",typeof(Camera)).GetComponent<Camera>();
            var target=new RenderTexture(2400,3200,0);target.Create();camera.targetTexture=target;
            camera.transform.position=new Vector3(0,0,-1000);camera.orthographic=true;camera.orthographicSize=160;
            camera.nearClipPlane=.1f;camera.farClipPlane=2000;
            var canvas=root.GetComponent<Canvas>();canvas.renderMode=RenderMode.WorldSpace;canvas.worldCamera=camera;
            canvas.scaleFactor=10;((RectTransform)root.transform).sizeDelta=new Vector2(240,320);
            var view=new GameObject("Interaction hints",typeof(RectTransform),typeof(LovePlusScenarioTouchHint));
            view.transform.SetParent(root.transform,false);((RectTransform)view.transform).sizeDelta=new Vector2(240,320);
            var hint=view.GetComponent<LovePlusScenarioTouchHint>();double now=0;bool allowed=true;
            Rect? eyes=null;var viewport=new Rect(0,0,2400,3200);
            try
            {
                hint.Initialize(canvas,()=>viewport,()=>eyes,()=>allowed,()=>2900,()=>now);
                hint.Present(true,false);Canvas.ForceUpdateCanvases();
                Need(hint.IsVisible&&!hint.IsSkinshipVisible,"Independent handshake request showed the wrong hint.");
                Need(!hint.HandshakeImage.raycastTarget&&!hint.SkinshipImage.raycastTarget,"Hints intercepted touch input.");
                var old=ScreenBounds(hint.HandshakeImage,camera);
                Need(Mathf.Abs(old.xMin-60)<.1f,"No-eye handshake was not on the safe viewport's left edge.");
                eyes=new Rect(60,2800,500,220);hint.RefreshPresentation();Canvas.ForceUpdateCanvases();
                var after=ScreenBounds(hint.HandshakeImage,camera);
                Need(after.xMin>=eyes.Value.xMax+59.9f,"Handshake overlapped the actual eye/crowd bounds.");
                Need(Mathf.Abs(after.center.y-eyes.Value.center.y)<.1f,"Handshake did not align with the gaze row.");
                now=50d/60;hint.Present(false,true);
                Need(hint.IsSkinshipVisible&&!hint.IsVisible,"Feeding hint did not have independent visibility.");
                Need(Mathf.Abs(hint.SkinshipImage.color.a-32f/255)<.0001f,"Native picture alpha frame50 was not restored.");
                allowed=false;hint.RefreshPresentation();Need(!hint.IsSkinshipVisible,"A paused/modal hint remained visible.");
                now=100d/60;allowed=true;hint.RefreshPresentation();
                Need(hint.IsSkinshipVisible&&Mathf.Abs(hint.SkinshipImage.color.a-1)<.0001f,"Showing the window incorrectly restarted the native global animation.");
                eyes=null;hint.RefreshPresentation();Canvas.ForceUpdateCanvases();
                Need(Mathf.Abs(ScreenBounds(hint.SkinshipImage,camera).xMin-60)<.1f,"No-eye feeding hint left an empty handshake/eye slot.");
                hint.Present(true,true);Canvas.ForceUpdateCanvases();
                Need(ScreenBounds(hint.HandshakeImage,camera).xMax<ScreenBounds(hint.SkinshipImage,camera).xMin,"Independent hints overlapped.");
                now=115d/60;hint.RefreshPresentation();Need(hint.HandshakeImage.color.a==1,"A pulse animation was added to the static handshake.");
                Need(Mathf.Abs(LovePlusScenarioTouchHint.EvaluateSkinshipAlpha(0)-1)<.0001f&&
                    Mathf.Abs(LovePlusScenarioTouchHint.EvaluateSkinshipAlpha(10)-1)<.0001f&&
                    Mathf.Abs(LovePlusScenarioTouchHint.EvaluateSkinshipAlpha(130)-1)<.0001f,"Original130-frame loop/keyframes differ.");
            }
            finally
            {
                camera.targetTexture=null;target.Release();UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(root);UnityEngine.Object.DestroyImmediate(camera.gameObject);
            }
        }

        private static Rect ScreenBounds(Image image,Camera camera)
        {
            var corners=new Vector3[4];image.rectTransform.GetWorldCorners(corners);
            var min=new Vector2(float.PositiveInfinity,float.PositiveInfinity);
            var max=new Vector2(float.NegativeInfinity,float.NegativeInfinity);
            foreach(var c in corners){var p=RectTransformUtility.WorldToScreenPoint(camera,c);min=Vector2.Min(min,p);max=Vector2.Max(max,p);}
            return Rect.MinMaxRect(min.x,min.y,max.x,max.y);
        }
    }
}
