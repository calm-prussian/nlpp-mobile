using System;
using System.IO;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using LovePlus.Models;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static bool rainReview;
        private static int rainReviewFrame, rainReviewStage;
        public static void RunRainReviewFromCommandLine()
        {
            rainReview = true; rainReviewStage = 0;
            RunLegacyRtmFromCommandLine();
        }
        private static void TickRainReview()
        {
            var background = Get<LovePlusBackgroundPresentationController>("backgroundPresentation");
            var material = (Material)typeof(LovePlusBackgroundPresentationController)
                .GetField("spriteMaterial", Private).GetValue(background);
            Require(material.HasProperty("_SceneWeatherHsv"), "Rain scene is missing the original static weather colour path.");
            var offset = material.GetVector("_SceneWeatherHsv");
            Require(Mathf.Abs(offset.y + .1f) < .00001f && Mathf.Abs(offset.z + .2f) < .00001f,
                "Rain scene has the wrong original HSV offset: " + offset);
            var camera = Get<Camera>("worldCamera");
            var rain = camera.transform.Find("Original scene rain");
            Require(rain != null && rain.gameObject.activeInHierarchy, "Rain scene has no active precipitation renderer.");
            Require(rain.GetComponent<MeshFilter>().sharedMesh.vertexCount == 800, "Original rain capacity200 was lost.");
            if (rainReviewStage == 0)
            {
                VerifyRainRules(); VerifyRainShader(material);
                background.SetBackgroundVisible(false);
                Require(!rain.gameObject.activeSelf, "Hidden background kept rain active.");
                background.SetBackgroundVisible(true);
                Require(rain.gameObject.activeSelf, "Background reveal failed to restore rain.");
                background.SetScriptWeather(0);
                Require(!rain.gameObject.activeSelf && material.GetVector("_SceneWeatherHsv") == Vector4.zero,
                    "Sunny weather retained rain or tint.");
                background.SetScriptWeather(2);
                CaptureRain("schoolgate-rain-0", 720, 1592);
                rainReviewFrame = Time.frameCount; rainReviewStage = 1; return;
            }
            if (Time.frameCount - rainReviewFrame < 12) return;
            CaptureRain("schoolgate-rain-1", 720, 1592);
            CaptureRain("schoolgate-rain-720x1280", 720, 1280);
            CaptureRain("schoolgate-rain-768x1024", 768, 1024);
            // Capture the same scene with only the recovered rain disabled.
            rain.gameObject.SetActive(false);
            try { CaptureRain("schoolgate-tint-only", 720, 1592); }
            finally { rain.gameObject.SetActive(true); }
            VerifyRainVisibility("schoolgate-rain-1", "schoolgate-tint-only");
            CaptureRain("schoolgate-rain-phone", 1216, 2688);
            rain.gameObject.SetActive(false);
            try { CaptureRain("schoolgate-tint-only-phone", 1216, 2688); }
            finally { rain.gameObject.SetActive(true); }
            VerifyRainVisibility("schoolgate-rain-phone", "schoolgate-tint-only-phone");
            var saved = material.GetVector("_SceneWeatherHsv");
            material.SetVector("_SceneWeatherHsv", Vector4.zero); rain.gameObject.SetActive(false);
            try { CaptureRain("schoolgate-before", 720, 1592); }
            finally { material.SetVector("_SceneWeatherHsv", saved); rain.gameObject.SetActive(true); }
            File.WriteAllText(Path.Combine(output, "schoolgate-rain-report.json"), JsonConvert.SerializeObject(new {
                background=background.Current.Resource.background_id, hsv=new[]{offset.x,offset.y,offset.z},
                rainVertices=800, frames=Time.frameCount-rainReviewFrame,
                scope="Actual captured pending event and real Choice; no synthetic choice/result or formal player save mutation."
            }, Formatting.Indented));
            Finish();
        }

        private static void CaptureRain(string name, int width, int height)
        {
            var debug = Get<GameObject>("scenarioDebugOverlayRoot"); var visible = debug.activeSelf;
            debug.SetActive(false);
            try { LovePlusScenarioCapture.Capture(host, output, name, width, height); }
            finally { debug.SetActive(visible); }
        }

        private static void VerifyRainVisibility(string rainName, string tintName)
        {
            var wet = new Texture2D(2, 2); var dry = new Texture2D(2, 2);
            try
            {
                wet.LoadImage(File.ReadAllBytes(Path.Combine(output, rainName + ".png")));
                dry.LoadImage(File.ReadAllBytes(Path.Combine(output, tintName + ".png")));
                var a = wet.GetPixels32(); var b = dry.GetPixels32();
                // Clear sky between the header and choice UI, at the actual output size.
                var top = Mathf.RoundToInt(wet.height * (200f / 1592));
                var bottom = Mathf.RoundToInt(wet.height * (600f / 1592));
                var visible = 0; var total = (bottom - top) * wet.width;
                for (var y = top; y < bottom; y++)
                    for (var x = 0; x < wet.width; x++)
                    {
                        var i = (wet.height - 1 - y) * wet.width + x;
                        if (Mathf.Max(Mathf.Abs(a[i].r - b[i].r),
                            Mathf.Abs(a[i].g - b[i].g), Mathf.Abs(a[i].b - b[i].b)) >= 20) visible++;
                    }
                var fraction = (float)visible / total;
                File.WriteAllText(Path.Combine(output, rainName + "-visibility.json"),
                    JsonConvert.SerializeObject(new { width=wet.width, height=wet.height, visible, total,
                        fraction, minimum=.006f, scope="Presentation contrast against tint-only same-frame sky; not original GPU parity." }, Formatting.Indented));
                Require(fraction >= .006f, "Rain is effectively invisible at " + wet.width + "px: " + fraction);
                Debug.Log("LOVEPLUS_SCENE_RAIN_VISIBILITY_PASS width=" + wet.width + " fraction=" + fraction);
            }
            finally { UnityEngine.Object.DestroyImmediate(wet); UnityEngine.Object.DestroyImmediate(dry); }
        }

        private static void VerifyRainRules()
        {
            var golden = JObject.Parse(File.ReadAllText("build/scene-rain-fix-20261120/native-rules.json"));
            var admitted = new System.Collections.Generic.HashSet<int>(golden["outdoor"].ToObject<int[]>());
            var offsets = golden["hsvOffsets"].ToObject<float[][]>(); var checks = 0;
            foreach (var token in golden["backgrounds"])
            {
                var background = (int)token;
                Require(LovePlusSceneWeatherRules.AllowsWeather(background) == admitted.Contains(background), "Weather eligibility differs from ARM.");
                for (uint weather = 0; weather < 4; weather++)
                {
                    var hsv = LovePlusSceneWeatherRules.HsvOffset(background, weather);
                    var expected = admitted.Contains(background) ? new Vector4(offsets[weather][0], offsets[weather][1], offsets[weather][2], 0) : Vector4.zero;
                    Require((hsv - expected).sqrMagnitude < .00000000001f, "Weather HSV differs from ARM."); checks++;
                }
            }
            Debug.Log("LOVEPLUS_SCENE_WEATHER_RULES_PASS checks=" + checks);
        }

        private static void VerifyRainShader(Material source)
        {
            var input = new Texture2D(3, 1, TextureFormat.RGBA32, false);
            input.filterMode = FilterMode.Point;
            input.SetPixels32(new[]{new Color32(50,160,245,255),new Color32(255,255,255,255),new Color32(100,180,80,255)}); input.Apply();
            var material = new Material(source);
            material.SetFloat("_NativeZWrite", 0); material.SetFloat("_NativeZTest", 8);
            material.SetFloat("_FadeAmount", 0); material.SetVector("_BackgroundPixelOffset", Vector4.zero);
            var target = RenderTexture.GetTemporary(3,1,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            var output = new Texture2D(3,1,TextureFormat.RGBA32,false); var previous = RenderTexture.active;
            var sprite = Sprite.Create(input,new Rect(0,0,3,1),new Vector2(.5f,.5f),1);
            var plane = new GameObject("Weather RGB test sprite",typeof(SpriteRenderer)); plane.layer=31;
            plane.transform.position=new Vector3(1000,1000,0);
            plane.GetComponent<SpriteRenderer>().sprite=sprite; plane.GetComponent<SpriteRenderer>().sharedMaterial=material;
            var cameraObject=new GameObject("Weather RGB test camera",typeof(Camera)); var camera=cameraObject.GetComponent<Camera>();
            camera.enabled=false; camera.orthographic=true; camera.orthographicSize=.5f; camera.aspect=3;
            camera.transform.position=new Vector3(1000,1000,-10); camera.cullingMask=1<<31;
            camera.clearFlags=CameraClearFlags.SolidColor; camera.backgroundColor=Color.magenta; camera.targetTexture=target;
            var clip=Shader.GetGlobalVector("_NativeCharacterClipRange"); Shader.SetGlobalVector("_NativeCharacterClipRange",Vector4.zero);
            try
            {
                camera.Render(); RenderTexture.active=target;
                output.ReadPixels(new Rect(0,0,3,1),0,0); output.Apply();
                var expected = new[]{new Color32(58,135,194,255),new Color32(204,204,204,255),new Color32(81,129,70,255)};
                var actual = output.GetPixels32();
                for(var i=0;i<3;i++)
                    Require(Mathf.Abs(actual[i].r-expected[i].r)<=1 && Mathf.Abs(actual[i].g-expected[i].g)<=1 && Mathf.Abs(actual[i].b-expected[i].b)<=1,
                        "GPU weather colour differs from original ARM sample: " + actual[i] + " expected " + expected[i]);
                Debug.Log("LOVEPLUS_SCENE_WEATHER_GPU_PASS actual-ARM-RGB-samples=3 tolerance=1byte");
            }
            finally
            {
                RenderTexture.active=previous; RenderTexture.ReleaseTemporary(target);
                Shader.SetGlobalVector("_NativeCharacterClipRange",clip); camera.targetTexture=null;
                UnityEngine.Object.DestroyImmediate(cameraObject); UnityEngine.Object.DestroyImmediate(plane); UnityEngine.Object.DestroyImmediate(sprite);
                UnityEngine.Object.DestroyImmediate(input); UnityEngine.Object.DestroyImmediate(output); UnityEngine.Object.DestroyImmediate(material);
            }
        }
    }
}
