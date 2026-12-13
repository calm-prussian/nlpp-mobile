using System;
using System.IO;
using System.Linq;
using LovePlus.Models;
using Newtonsoft.Json.Linq;
using Unity.Profiling;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusNativeLightingSmokeTest
    {
        public static void RunCapturedViewFromCommandLine()
        {
            var path = Environment.GetEnvironmentVariable("LOVEPLUS_CAPTURED_VIEW_FIXTURES");
            if (string.IsNullOrEmpty(path))
                throw new InvalidOperationException("Set LOVEPLUS_CAPTURED_VIEW_FIXTURES to the original retained-input report.");
            var report = JObject.Parse(File.ReadAllText(path));
            var fixtures = (JArray)report["fixtures"];
            if (fixtures == null || fixtures.Count == 0 ||
                (bool?)report["pixel_comparison_verified"] != false)
                throw new InvalidOperationException("Expected nonempty input-only captured view fixtures.");
            VerifyDirectionFixtures(fixtures);
            Debug.Log("LOVEPLUS_CAPTURED_VIEW_LIGHT_INPUTS_OK: " + fixtures.Count +
                "; stream=" + (string)report["stream_sha256"] + "; not a pixel comparison");
        }

        public static void RunFromCommandLine()
        {
            VerifyViewDirections();
            LovePlusNativeLighting.SetCameraView(Matrix4x4.identity);
            var fixtures = (JArray)JObject.Parse(File.ReadAllText("build/native-lighting/gpu-fixtures.json"))["fixtures"];
            var material = new Material(Shader.Find("Hidden/LovePlus Native Lighting Probe"));
            var target = new RenderTexture(2, 2, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            var pixels = new Texture2D(2, 2, TextureFormat.RGBAFloat, false, true);
            var previous = RenderTexture.active;
            var count = 0;
            try
            {
                foreach (var fixture in fixtures)
                {
                    LovePlusNativeLighting.ConfigureProgram(material, (int)fixture["program"], (int)fixture["preset"]);
                    var normal = fixture["normal"].ToObject<float[]>();
                    var view = fixture["view"].ToObject<float[]>();
                    material.SetVector("_ProbeNormal", new Vector4(normal[0], normal[1], normal[2], 0));
                    material.SetVector("_ProbeView", new Vector4(view[0], view[1], view[2], 0));
                    for (var secondary = 0; secondary < 2; secondary++)
                    {
                        material.SetFloat("_ProbeSecondary", secondary);
                        Graphics.Blit(Texture2D.whiteTexture, target, material);
                        RenderTexture.active = target;
                        pixels.ReadPixels(new Rect(0, 0, 2, 2), 0, 0); pixels.Apply();
                        var actual = pixels.GetPixel(0, 0);
                        var expected = fixture["expected"][secondary].ToObject<float[]>();
                        for (var channel = 0; channel < 4; channel++)
                            if (Mathf.Abs(actual[channel] - expected[channel]) > .002f)
                                throw new InvalidOperationException($"Lighting program {fixture["program"]}, preset {fixture["preset"]}, output {secondary}, channel {channel}: {actual[channel]} != {expected[channel]}");
                        count++;
                    }
                }
                Debug.Log("LOVEPLUS_NATIVE_LIGHTING_GPU_OK: " + count);
            }
            finally
            {
                RenderTexture.active = previous;
                target.Release();
                UnityEngine.Object.DestroyImmediate(material);
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(pixels);
            }
        }

        private static void VerifyViewDirections()
        {
            var fixtures=JArray.Parse(File.ReadAllText("build/native-lighting/view-fixtures.json"));
            VerifyDirectionFixtures(fixtures);
            Debug.Log("LOVEPLUS_NATIVE_VIEW_LIGHT_DIRECTIONS_OK: "+fixtures.Count);
            VerifyCameraLifecycle();
        }

        private static void VerifyDirectionFixtures(JArray fixtures)
        {
            foreach (var fixture in fixtures)
            {
                var view=Matrix4x4.identity;
                for (var row=0;row<3;row++)
                    for (var col=0;col<4;col++) view[row,col]=(float)fixture["view"][row*4+col];
                var actual=LovePlusNativeLighting.ViewDirections(view);
                for (var light=0;light<2;light++)
                    for (var channel=0;channel<3;channel++)
                    {
                        var expected=Mathf.HalfToFloat((ushort)(int)fixture["half"][light][channel]);
                        if (actual[light][channel] != expected)
                            throw new InvalidOperationException($"Native view direction mismatch: {actual[light][channel]} != {expected}");
                    }
            }
        }

        private static void VerifyCameraLifecycle()
        {
            // Exercise the production per-camera event, not only the helper.
            var model=((JObject)JObject.Parse(LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/NativeLighting").text)["models"])
                .Properties().First(value => LovePlusNativeLighting.HasIndependentLookupTables(value.Name,0)).Name;
            var material=new Material(LovePlus.Content.LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/CharacterUnlit"));
            var host=new GameObject("Native lighting camera regression");
            var coordinateRoot = new GameObject("Native lighting presentation space");
            var target=new RenderTexture(4,4,0);
            try
            {
                var camera=host.AddComponent<Camera>();
                camera.enabled=false;
                camera.cullingMask=0;
                camera.targetTexture=target;
                LovePlusNativeLighting.Configure(material,model,0);
                foreach (var rotation in new[] { new Vector3(13,41,7),new Vector3(-29,137,-17),Vector3.zero })
                {
                    camera.transform.rotation=Quaternion.Euler(rotation);
                    camera.Render();
                    var expected=LovePlusNativeLighting.ViewDirections(camera.worldToCameraMatrix);
                    var actual=material.GetVectorArray("_NativeLightDirection");
                    if (!actual.SequenceEqual(expected))
                        throw new InvalidOperationException("Native lighting did not update for the actual rendering camera");
                }

                // The story camera and actor are both expressed in this rotated space.
                camera.transform.rotation = Quaternion.Euler(13, 41, 7);
                camera.Render();
                var expectedInGameSpace = material.GetVectorArray("_NativeLightDirection");
                coordinateRoot.transform.SetPositionAndRotation(new Vector3(2, -1, 3), Quaternion.Euler(0, 180, 0));
                coordinateRoot.transform.localScale = Vector3.one * 1.55f;
                camera.transform.rotation = coordinateRoot.transform.rotation * camera.transform.rotation;
                LovePlusNativeLighting.BindCameraCoordinateRoot(camera, coordinateRoot.transform);
                camera.Render();
                if (!material.GetVectorArray("_NativeLightDirection").SequenceEqual(expectedInGameSpace))
                    throw new InvalidOperationException("The presentation rotation moved the native lights relative to the game camera.");
                Debug.Log("LOVEPLUS_NATIVE_LIGHTING_CAMERA_LIFECYCLE_OK");
                VerifyCameraAllocations();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
                UnityEngine.Object.DestroyImmediate(coordinateRoot);
                target.Release();
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(material);
                LovePlusNativeLighting.SetCameraView(Matrix4x4.identity);
            }
        }

        private static void VerifyCameraAllocations()
        {
            var view = Matrix4x4.Rotate(Quaternion.Euler(13, 41, 7));
            for (var i = 0; i < 8; i++) LovePlusNativeLighting.SetCameraView(view);
            var profiling = UnityEngine.Profiling.Profiler.enabled;
            UnityEngine.Profiling.Profiler.enabled = true;
            try
            {
                using (var recorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC.Alloc", 1,
                    ProfilerRecorderOptions.CollectOnlyOnCurrentThread | ProfilerRecorderOptions.StartImmediately |
                    ProfilerRecorderOptions.WrapAroundWhenCapacityReached))
                {
                    GC.KeepAlive(new byte[4096]);
                    if (!recorder.Valid || !recorder.IsRunning || recorder.Count == 0)
                        throw new InvalidOperationException("Lighting allocation recorder failed calibration");
                    recorder.Reset();
                    recorder.Start();
                    for (var i = 0; i < 120; i++) LovePlusNativeLighting.SetCameraView(view);
                    var samples = recorder.Count;
                    GC.KeepAlive(new byte[4096]);
                    if (recorder.Count == 0) throw new InvalidOperationException("Lighting recorder stopped collecting");
                    if (samples != 0) throw new InvalidOperationException("Camera light publication allocated in 120 frames");
                }
            }
            finally { UnityEngine.Profiling.Profiler.enabled = profiling; }
            Debug.Log("LOVEPLUS_NATIVE_LIGHTING_CAMERA_GC_OK: 120 publications, calibrated GC.Alloc = 0");
        }
    }
}
