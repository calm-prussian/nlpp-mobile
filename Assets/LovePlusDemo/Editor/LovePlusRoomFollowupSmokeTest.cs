using System;
using System.IO;
using System.Reflection;
using LovePlus.Scenario;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusRoomFollowupSmokeTest
    {
        public static void Run()
        {
            Require(LovePlusHomeSdTiming.FrameAt(1, 120, false) == 30 &&
                LovePlusHomeSdTiming.FrameAt(5, 120, true) == 30 &&
                LovePlusHomeSdTiming.ClipSeconds(30,120,2) == .5f &&
                LovePlusHomeSdTiming.ClipSeconds(30,120,4) == 1,
                "Home SD must advance native30 frames while sampling legacy60/new30 GLBs.");
            var root = Path.Combine(Path.GetTempPath(), "loveplus-home-save-" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new LovePlusJsonSaveStore(root);
                var session = new LovePlusPersistentSession(store);
                session.StartNewGame(); session.StoryMode.BeginOpening(); session.StoryMode.CompleteOpening();
                session.Progression.FriendMode.Complete(0);
                session.Progression.LoverMode.CompleteConfession(0, session.Progression.Relationship(0), session.Progression.Calendar.OriginalDate);
                session.StoryMode.CompleteFriendMode();
                var host = new LovePlusStoryModeSession(session.Progression, session.ScenarioState, session.StoryMode,
                    LovePlusStoryModeDemoContent.Create());
                host.InitializeLoverHome(observedTime: new DateTime(2026,11,19,13,0,0));
                session.Save();
                var revision = session.Revision;
                const uint key = 0x7f001234;
                session.ScenarioState.WriteNativeValue(key,123);
                var pending = session.BeginIdleHomeSave();
                Require(!session.CanSave && session.Revision == revision,"Pending save published its revision early.");
                // Deliberately mutate the live owner to prove the worker holds private data.
                // The production room host blocks such writes throughout the operation.
                session.ScenarioState.WriteNativeValue(key,456);
                Require(pending.Write.Wait(10000),"Home worker did not finish.");
                Require(session.Revision == revision,"Worker published live metadata off the main thread.");
                session.CompleteIdleHomeSave(pending);
                Require(session.CanSave && session.Revision == revision+1 &&
                    ScenarioGameState.FromSnapshot(store.Load("autosave").scenario_state).ReadNativeValue(key)==123,
                    "Home save snapshot was not isolated from live state.");
                revision=session.Revision;
                Directory.CreateDirectory(Path.Combine(root,"autosave.tmp"));
                pending=session.BeginIdleHomeSave();
                try { pending.Write.GetAwaiter().GetResult(); } catch(IOException) { }
                try { session.CompleteIdleHomeSave(pending); throw new InvalidOperationException("Write failure was accepted."); }
                catch(IOException) { }
                Require(session.CanSave && session.Revision==revision && store.Load("autosave").revision==revision,
                    "Failed Home save changed metadata or prevented retry.");
                Directory.Delete(Path.Combine(root,"autosave.tmp"));
                pending=session.BeginIdleHomeSave(); pending.Write.GetAwaiter().GetResult(); session.CompleteIdleHomeSave(pending);
                Require(session.Revision==revision+1,"Home save did not recover after failure.");
            }
            finally { if(Directory.Exists(root))Directory.Delete(root,true); }
            Debug.Log("LOVEPLUS_ROOM_FOLLOWUP_OK: native30/legacy clips, private Home save, deferred publication, failure/retry");
        }

        private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
        private static GameObject sdHostRoot;
        private static LovePlusHomeSdPresenter sdPresenter;
        private static bool boardCheck;
        private static int boardStep, boardFrame;
        private static Quaternion[] idleRotations;
        private static double sdDeadline;

        public static void RunBoardReturnFromCommandLine()
        {
            boardCheck=true;
            boardStep=boardFrame=0;
            idleRotations=null;
            RunHomeSdAntiAliasingFromCommandLine();
        }

        private static void CheckBoardReturn(RenderTexture rt)
        {
            if(Time.frameCount<boardFrame) return;
            var type=typeof(LovePlusHomeSdPresenter);
            var image=sdPresenter.GetComponent<RawImage>();
            var host=sdHostRoot.transform;
            bool visible=boardStep%2==0;
            var page=sdPresenter.transform.parent;
            var dir=Path.GetFullPath("build/board-return");
            Directory.CreateDirectory(dir);
            Require(sdPresenter.ModelImportCount==1,"Reimported board avatar");
            if(visible)
            {
                Require(image.enabled && image.texture==rt,"Avatar image detached");
                int pixels=SaveComposite(rt,Path.Combine(dir,"step-"+boardStep+".png"),rt.width,rt.height);
                Debug.Log($"BOARD_RETURN step={boardStep} visiblePixels={pixels} imports={sdPresenter.ModelImportCount}");
                Require(pixels>200,"Blank board avatar on step "+boardStep);
                if(boardStep==14) {FinishSd();return;}
                if(boardStep>=8)
                {
                    var mood=type.GetMethod("SetBoardMood",Private);
                    var result=new[]{"Won","Lost","Draw"}[(boardStep-8)/2];
                    mood.Invoke(sdPresenter,new[]{Enum.Parse(mood.GetParameters()[0].ParameterType,result)});
                    Require(sdPresenter.MotionState!=11,"Result pose not started");
                }
            }
            else Require(!image.enabled,"Hidden page still showing avatar");
            type.GetMethod("SetBoardVisible",Private).Invoke(sdPresenter,new object[]{false});
            sdPresenter.transform.SetParent(host,false);
            if(page!=host) {page.gameObject.SetActive(false); UnityEngine.Object.Destroy(page.gameObject);}
            var next=new GameObject("Game Surface",typeof(RectTransform));
            next.transform.SetParent(host,false);
            sdPresenter.transform.SetParent(next.transform,false);
            if(!visible)
            {
                type.GetMethod("SetBoardVisible",Private).Invoke(sdPresenter,new object[]{true});
                Require(sdPresenter.MotionState==11,"Result pose leaked into rematch");
                // Compare the same first idle frame, including the root and all
                // bones. A sideways model can pass an opaque pixel check.
                var model=(GameObject)type.GetField("model",Private).GetValue(sdPresenter);
                var bones=model.GetComponentsInChildren<Transform>(true);
                if(idleRotations==null) idleRotations=Array.ConvertAll(bones,b=>b.localRotation);
                Require(bones.Length==idleRotations.Length,"Board rig changed");
                for(int i=0;i<bones.Length;i++)
                    Require(Quaternion.Angle(idleRotations[i],bones[i].localRotation)<.25f,
                        "Rematch rotation changed on "+bones[i].name);
            }
            boardStep++;
            boardFrame=Time.frameCount+5;
        }

        private static string sdFailure;
        private static bool sdStopping, sdOldOptionsEnabled;
        private static EnterPlayModeOptions sdOldOptions;

        // Graphics required, no -quit. Verifies LovePlusHomeSdPresenter MSAA, aspect-preserving resolution,
        // and captures before/after comparison PNGs under build/home-sd-aa-review/.
        public static void RunHomeSdAntiAliasingFromCommandLine()
        {
            Run();
            sdOldOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            sdOldOptions = EditorSettings.enterPlayModeOptions;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            sdHostRoot = null; sdPresenter = null; sdFailure = null; sdStopping = false;
            EditorApplication.playModeStateChanged += OnSdPlayState;
            EditorApplication.isPlaying = true;
        }

        private static void OnSdPlayState(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                sdDeadline = EditorApplication.timeSinceStartup + 90;
                EditorApplication.update += TickSdCheck;
            }
            if (state != PlayModeStateChange.EnteredEditMode || !sdStopping) return;
            EditorApplication.playModeStateChanged -= OnSdPlayState;
            EditorSettings.enterPlayModeOptionsEnabled = sdOldOptionsEnabled;
            EditorSettings.enterPlayModeOptions = sdOldOptions;
            Debug.Log("LOVEPLUS_HOME_SD_AA_" + (sdFailure == null ? "OK" : "FAILED: " + sdFailure));
            EditorApplication.Exit(sdFailure == null ? 0 : 1);
        }

        private static void FinishSd()
        {
            if (sdStopping) return;
            sdStopping = true;
            EditorApplication.update -= TickSdCheck;
            EditorApplication.isPlaying = false;
        }

        private static void TickSdCheck()
        {
            try
            {
                Require(EditorApplication.timeSinceStartup < sdDeadline, "Home SD AA smoke test timed out.");
                if (sdHostRoot == null)
                {
                    sdHostRoot = new GameObject("SD AA Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
                    var canvas = sdHostRoot.GetComponent<Canvas>();
                    canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                    canvas.scaleFactor = 4.5f;
                    var go = new GameObject("Original Home SD", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
                    var rect = (RectTransform)go.transform;
                    rect.SetParent(sdHostRoot.transform, false);
                    rect.sizeDelta = boardCheck ? new Vector2(56,60) : new Vector2(240f, 110f);
                    sdPresenter = go.AddComponent<LovePlusHomeSdPresenter>();
                    var now = new DateTime(2026, 12, 6, 14, 0, 0);
                    int heroine=boardCheck?0:2;
                    if(boardCheck)
                    {
                        var mood=typeof(LovePlusHomeSdPresenter).GetMethod("SetBoardMood",Private);
                        mood.Invoke(sdPresenter,new[]{Enum.ToObject(mood.GetParameters()[0].ParameterType,0)});
                    }
                    sdPresenter.Configure(
                        heroine,
                        () => LovePlusHomeSdRules.Select(heroine, now, 0, false, false, false, max => 0),
                        () => now,
                        () => false,
                        () => 0.5f,
                        _ => { });
                    return;
                }
                Require(string.IsNullOrEmpty(sdPresenter.LoadError), "Home SD failed to load: " + sdPresenter.LoadError);
                if (!sdPresenter.IsReady) return;

                var target = (RenderTexture)typeof(LovePlusHomeSdPresenter).GetField("target", Private).GetValue(sdPresenter);
                var cam = (Camera)typeof(LovePlusHomeSdPresenter).GetField("camera", Private).GetValue(sdPresenter);
                var sel = (LovePlusHomeSdRules.Selection)typeof(LovePlusHomeSdPresenter).GetField("selection", Private).GetValue(sdPresenter);
                Require(target != null && cam != null, "Home SD RenderTexture/Camera missing.");
                if(boardCheck) { CheckBoardReturn(target); return; }
                Require(target.antiAliasing >= 2, $"Expected MSAA >= 2, got {target.antiAliasing}");
                Require(target.width >= 512, $"Expected high-res width >= 512, got {target.width}x{target.height}");
                var uiAspect = 240f / 110f;
                var rtAspect = (float)target.width / target.height;
                Require(Mathf.Abs(rtAspect - uiAspect) / uiAspect < .05f,
                    $"RenderTexture aspect ratio drifted: rt={rtAspect:F3} ({target.width}x{target.height}) vs ui={uiAspect:F3}");

                // Switch to IdleState so the SD doll is centered on screen instead of off-screen at EntryState frame 0.
                typeof(LovePlusHomeSdPresenter).GetMethod("PlayState", Private).Invoke(sdPresenter, new object[] { sel.IdleState });
                var outDir = Path.GetFullPath("build/home-sd-aa-review");
                Directory.CreateDirectory(outDir);
                cam.Render();
                var opaqueCount = SaveComposite(target, Path.Combine(outDir, "after-aa.png"), target.width, target.height);
                Require(opaqueCount > 3000, $"Expected visible SD pixels in IdleState, got {opaqueCount}");

                // Also capture legacy 384x220 antiAliasing=1 on the exact same camera pose for visual comparison
                var legacy = new RenderTexture(384, 220, 16, RenderTextureFormat.ARGB32)
                    { antiAliasing = 1, filterMode = FilterMode.Bilinear };
                legacy.Create();
                try
                {
                    var prevTarget = cam.targetTexture;
                    var prevAspect = cam.aspect;
                    cam.targetTexture = legacy;
                    cam.aspect = (float)legacy.width / legacy.height;
                    cam.Render();
                    SaveComposite(legacy, Path.Combine(outDir, "before-legacy-384-noaa.png"), target.width, target.height);
                    cam.targetTexture = prevTarget;
                    cam.aspect = prevAspect;
                }
                finally { legacy.Release(); UnityEngine.Object.Destroy(legacy); }

                Debug.Log($"LOVEPLUS_HOME_SD_AA_METRICS: size={target.width}x{target.height} msaa={target.antiAliasing} aspect={rtAspect:F3} pixels={opaqueCount}");
                FinishSd();
            }
            catch (Exception error) { sdFailure = error.ToString(); FinishSd(); }
        }

        private static int SaveComposite(RenderTexture source, string path, int outWidth, int outHeight)
        {
            var blitted = RenderTexture.GetTemporary(outWidth, outHeight, 0, RenderTextureFormat.ARGB32);
            var previous = RenderTexture.active;
            var tex = new Texture2D(outWidth, outHeight, TextureFormat.RGBA32, false);
            var opaque = 0;
            try
            {
                Graphics.Blit(source, blitted);
                RenderTexture.active = blitted;
                tex.ReadPixels(new Rect(0, 0, outWidth, outHeight), 0, 0);
                var pixels = tex.GetPixels32();
                // Composite over a typical light room wall color using UI/Default (straight alpha) so any dark halo is visible!
                const float bgR = 0.86f, bgG = 0.90f, bgB = 0.93f;
                for (var i = 0; i < pixels.Length; i++)
                {
                    var p = pixels[i];
                    if (p.a > 128) opaque++;
                    var a = p.a / 255f;
                    var r = (p.r / 255f) * a + bgR * (1f - a);
                    var g = (p.g / 255f) * a + bgG * (1f - a);
                    var b = (p.b / 255f) * a + bgB * (1f - a);
                    pixels[i] = new Color32(
                        (byte)Mathf.Clamp(Mathf.RoundToInt(r * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(g * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(b * 255f), 0, 255),
                        255);
                }
                tex.SetPixels32(pixels);
                tex.Apply();
                File.WriteAllBytes(path, tex.EncodeToPNG());
                return opaque;
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(blitted);
                UnityEngine.Object.Destroy(tex);
            }
        }

        private static void Require(bool value,string message) { if(!value)throw new InvalidOperationException(message); }
    }
}
