#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    // Diagnostic of the authored layer graph only. It deliberately does not
    // claim original task completion, dual-screen mapping or minigame input.
    public static class LovePlusTravelDreamLayersUiSmokeTest
    {
        private static readonly int[] Scenes = { 1, 3, 8, 10, 17, 19 };
        private static readonly List<object> captures = new List<object>();
        private static string output, failure;
        private static int index, lastFrame;
        private static double ready, deadline;
        private static bool stopping, oldOptionsEnabled;
        private static EnterPlayModeOptions oldOptions;
        private static GameObject host;
        private static Canvas canvas;
        private static Camera camera;
        private static RenderTexture target;
        private static LovePlusTravelDreamLayerGraph graph;
        private static bool testUnboundMouth;
        private static int unboundMouths;
        private static int Scene => testUnboundMouth ? index / 3 + 1 : Scenes[index];
        private static int Hair => testUnboundMouth ? index % 3 : 0;

        public static void RunUnboundMouthFromCommandLine()
        {
            RunFromCommandLine();
            testUnboundMouth = true;
        }

        public static void RunFromCommandLine()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                throw new InvalidOperationException("TripDream layer diagnostics require a real graphics device.");
            output = Path.GetFullPath("build/travel-dream-layers-ui/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(output);
            index = 0; lastFrame = -1; stopping = false; failure = null; captures.Clear();
            testUnboundMouth = false; unboundMouths = 0;
            oldOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled; oldOptions = EditorSettings.enterPlayModeOptions;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            AssetDatabase.DisallowAutoRefresh(); EditorApplication.LockReloadAssemblies();
            Application.logMessageReceived += OnLog; EditorApplication.playModeStateChanged += StateChanged;
            EditorApplication.isPlaying = true;
        }
        private static void StateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode)
            { deadline = EditorApplication.timeSinceStartup + (testUnboundMouth ? 360 : 120); EditorApplication.update += Tick; }
            else if (state == PlayModeStateChange.EnteredEditMode && stopping)
            {
                Application.logMessageReceived -= OnLog; EditorApplication.playModeStateChanged -= StateChanged;
                EditorApplication.UnlockReloadAssemblies(); AssetDatabase.AllowAutoRefresh();
                EditorSettings.enterPlayModeOptionsEnabled = oldOptionsEnabled; EditorSettings.enterPlayModeOptions = oldOptions;
                File.WriteAllText(Path.Combine(output,"report.json"), JsonConvert.SerializeObject(new
                {
                    passed = failure == null, failure, captures, testUnboundMouth, unboundMouths,
                    scope = "Authored original BCLYT/BCLAN graph and textures in a portrait preview. Not native dual-screen mapping or a completed TripDream task."
                }, Formatting.Indented));
                EditorApplication.Exit(failure == null ? 0 : 1);
            }
        }
        private static void Tick()
        {
            try
            {
                if (failure != null) { Finish(); return; }
                if (Time.frameCount == lastFrame) return; lastFrame = Time.frameCount;
                if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("TripDream layer rendering timed out.");
                if (host == null) Initialize();
                if (graph == null)
                {
                    if (index == (testUnboundMouth ? 57 : Scenes.Length)) { Finish(); return; }
                    graph = new LovePlusTravelDreamLayerGraph(canvas.transform, Scene, Hair);
                    if (testUnboundMouth) VerifyUnboundMouths();
                    graph.Root.localEulerAngles = new Vector3(0,0,90);
                    graph.Root.localScale = Vector3.one * 1.8f;
                    if (graph.ActCount("bg",0)>0) graph.Play("bg",0,0,true);
                    if (graph.HasLayer("0x5c7dc0",0)) graph.Play("0x5c7dc0",0,0,true);
                    if (graph.HasLayer("0x5c8064",0)) graph.Play("0x5c8064",0,1,true);
                    if (graph.HasLayer("0x5c69d4",0)) graph.Play("0x5c69d4",0,0,true);
                    if (graph.HasLayer("0x5c7f30",0)) graph.SetVisible("0x5c7f30",0,false);
                    if (graph.HasLayer("other",0)) graph.SetVisible("other",0,false);
                    ready = EditorApplication.timeSinceStartup + .5;
                    return;
                }
                graph.Advance(Time.unscaledDeltaTime);
                if (EditorApplication.timeSinceStartup < ready) return;
                Capture(); graph.Dispose(); graph = null; index++;
            }
            catch (Exception error) { failure=error.ToString();Finish(); }
        }
        private static void Initialize()
        {
            target = new RenderTexture(720,1280,24);
            host = new GameObject("TripDream Layers Diagnostic");
            var cameraHost = new GameObject("Original Layer Capture Camera",typeof(Camera)); cameraHost.transform.SetParent(host.transform);
            camera = cameraHost.GetComponent<Camera>(); camera.enabled=false; camera.targetTexture=target;
            camera.transform.position = new Vector3(0,0,-10); camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.white;
            var canvasHost = new GameObject("Original Layer Canvas",typeof(RectTransform),typeof(Canvas));canvasHost.transform.SetParent(host.transform);
            canvas=canvasHost.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.worldCamera=camera;canvas.planeDistance=1;
        }
        private static void Capture()
        {
            Canvas.ForceUpdateCanvases();camera.Render();
            var old = RenderTexture.active;var texture = new Texture2D(720,1280,TextureFormat.RGBA32,false);
            try
            {
                RenderTexture.active=target;texture.ReadPixels(new Rect(0,0,720,1280),0,0);texture.Apply();
                var pixels=texture.GetPixels32();var visible=0;var minimumX=720;var maximumX=-1;
                for(var y=0;y<1280;y++)for(var x=0;x<720;x++)
                {
                    var color=pixels[y*720+x];
                    if(color.r>247 && color.g>247 && color.b>247)continue;
                    visible++;minimumX=Math.Min(minimumX,x);maximumX=Math.Max(maximumX,x);
                }
                if(visible<10000)throw new InvalidOperationException("Original TripDream layers produced no meaningful visible artwork.");
                File.WriteAllBytes(Path.Combine(output,"scene-"+Scene+"-hair-"+Hair+".png"),texture.EncodeToPNG());
                captures.Add(new { scene=Scene,hair=Hair,layers=graph.LayerCount,visible,minimumX,maximumX });
            }
            finally { RenderTexture.active=old;UnityEngine.Object.DestroyImmediate(texture); }
        }
        private static void OnLog(string message,string stack,LogType type)
        { if(type==LogType.Error || type==LogType.Exception || type==LogType.Assert) failure=message+"\n"+stack; }
        private static void VerifyUnboundMouths()
        {
            const string mouth = "0x5c8064";
            var require = typeof(LovePlusTravelDreamLayerGraph).GetMethod("Require", BindingFlags.NonPublic | BindingFlags.Instance);
            for (var slot = 0; slot < 8; slot++)
            {
                if (!graph.HasLayer(mouth, slot)) continue;
                var layer = require.Invoke(graph, new object[] { mouth, slot });
                var frame = layer.GetType().GetField("Frame");
                frame.SetValue(layer, 17f); //Explicit primitive fixture, not gameplay progress.
                graph.FreezeFrame(mouth, slot, 0);
                graph.FreezeFrame(mouth, slot, 20);
                if (graph.CurrentAct(mouth, slot) != -1 || (float)frame.GetValue(layer) != 17f)
                    throw new InvalidOperationException("An unbound original mouth changed act/frame.");
                if (graph.ActCount(mouth, slot) > 1)
                {
                    graph.Play(mouth, slot, 1, true);
                    graph.FreezeFrame(mouth, slot, 0);
                    if (graph.CurrentAct(mouth, slot) != 1 || (float)frame.GetValue(layer) != 0)
                        throw new InvalidOperationException("A later bound mouth could not resume normal phoneme rendering.");
                }
                unboundMouths++;
            }
        }
        private static void Finish()
        {
            if(stopping)return;stopping=true;EditorApplication.update-=Tick;
            graph?.Dispose();graph=null;
            if(target!=null)target.Release();
            if(host!=null)UnityEngine.Object.Destroy(host);
            EditorApplication.isPlaying=false;
        }
    }
}
#endif
