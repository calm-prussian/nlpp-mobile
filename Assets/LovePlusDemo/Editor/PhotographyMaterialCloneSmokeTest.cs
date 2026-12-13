using System;
using System.Linq;
using LovePlus.Content;
using LovePlus.Models;
using UnityEngine;
using UnityEngine.Rendering;

namespace LovePlus.Demo.Editor
{
    // Exercises the real SceneDepth.Submit clone/switch/draw seam with the
    // non-Properties arrays consumed by all four character TEV variants.
    public static class PhotographyMaterialCloneSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var names = new[] { "CharacterUnlit", "CharacterUnlitHair", "CharacterUnlitEye", "CharacterUnlitFaceOverlay" };
            var cameraObject = new GameObject("Photography TEV clone regression");
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            var target = LovePlusPhotographyStencilCapture.CreateTarget(64, 64);
            var pixels = new Texture2D(64, 64, TextureFormat.RGBA32, false, true);
            var previous = RenderTexture.active;
            var previousFog = RenderSettings.fog;
            RenderSettings.fog = false;
            var samplerTexture = new Texture2D(4, 4, TextureFormat.RGBA32, true, true) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            samplerTexture.SetPixels(Enumerable.Repeat(Color.red, 16).ToArray(), 0);
            samplerTexture.SetPixels(Enumerable.Repeat(Color.green, 4).ToArray(), 1);
            samplerTexture.SetPixels(new[] { Color.blue }, 2); samplerTexture.Apply(false);
            try
            {
                var camera = cameraObject.AddComponent<Camera>();
                camera.enabled = false; camera.orthographic = true; camera.orthographicSize = .5f; camera.aspect = 1f;
                camera.nearClipPlane = .1f; camera.farClipPlane = 10;
                quad.transform.position = Vector3.forward;
                var renderer = quad.GetComponent<Renderer>();
                foreach (var name in names)
                {
                    var source = new Material(LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/" + name));
                    var variant = LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/" + name + "PhotographyDepth");
                    try
                    {
                        source.SetFloat("_NativeCull", (float)CullMode.Off);
                        source.SetFloat("_NativeZTest", (float)CompareFunction.LessEqual);
                        source.SetFloat("_NativeZWrite", 1); source.SetFloat("_NativeAlphaTest", 0);
                        source.SetFloat("_NativeLighting", 0); source.SetInt("_NativeTevCount", 1);
                        var constants = Enumerable.Repeat(Vector4.one, 6).ToArray();
                        constants[2] = new Vector4(64 / 255f, 128 / 255f, 192 / 255f, 1);
                        source.SetVectorArray("_NativeTevOperations", Enumerable.Repeat(new Vector4(0, 0, 1, 1), 6).ToArray());
                        source.SetVectorArray("_NativeTevRgbSources", Enumerable.Repeat(new Vector4(14, 14, 14, 2), 6).ToArray());
                        source.SetVectorArray("_NativeTevAlphaSources", Enumerable.Repeat(new Vector4(14, 14, 14, 2), 6).ToArray());
                        source.SetVectorArray("_NativeTevRgbOperands", new Vector4[6]);
                        source.SetVectorArray("_NativeTevAlphaOperands", new Vector4[6]);
                        source.SetVectorArray("_NativeTevConstants", constants);
                        renderer.sharedMaterial = source;
                        using (var probe = new TemporaryMaterial(source, variant))
                        {
                            var values = probe.Value.GetVectorArray("_NativeTevConstants") ?? Array.Empty<Vector4>();
                            Debug.Log("PHOTO_MATERIAL_CLONE_PROBE " + name + " constants=" + values.Length +
                                " value=" + (values.Length > 2 ? values[2].ToString("R") : "absent") +
                                " count=" + probe.Value.GetInt("_NativeTevCount"));
                        }
                        AssertColor(camera, renderer, source, variant, target, pixels, constants[2], name + "/TEV");

                        source.SetFloat("_NativeLighting", 1);
                        source.SetVectorArray("_NativeTevRgbSources", Enumerable.Repeat(new Vector4(1, 1, 1, 2), 6).ToArray());
                        source.SetVectorArray("_NativeLightingLutParameters", new Vector4[7]);
                        source.SetVectorArray("_NativeLightDirection", new[] { new Vector4(0, 0, 1, 0), new Vector4(0, 0, 1, 0) });
                        source.SetVectorArray("_NativeLightDiffuse", new Vector4[2]);
                        source.SetVectorArray("_NativeLightSpecular0", new Vector4[2]);
                        source.SetVectorArray("_NativeLightSpecular1", new Vector4[2]);
                        source.SetVectorArray("_NativeLightAmbient", new[] { new Vector4(16/255f, 32/255f, 48/255f, 0), Vector4.zero });
                        source.SetVector("_NativeLightingAmbient", new Vector4(32/255f, 64/255f, 96/255f, 0));
                        source.SetVector("_NativeLightingFlags", Vector4.zero);
                        AssertColor(camera, renderer, source, variant, target, pixels,
                            new Vector4(48/255f, 96/255f, 144/255f, 1), name + "/lighting");

                        if (name == "CharacterUnlit")
                        {
                            LovePlusNativeMaterialState.ConfigurePerioralShadowSoftening(source, "Package_00236/m_face", 0);
                            if (source.GetVector("_PerioralShadowMask") != Vector4.zero)
                                throw new InvalidOperationException("Non-skin face slot should keep zero perioral shadow mask.");
                            LovePlusNativeMaterialState.ConfigurePerioralShadowSoftening(source, "Package_00896/n_face", 1);
                            if (source.GetVector("_PerioralShadowMask") != Vector4.zero)
                                throw new InvalidOperationException("Nene face skin should keep zero perioral shadow mask.");
                            LovePlusNativeMaterialState.ConfigurePerioralShadowSoftening(source, "Package_01511/r_face", 1);
                            if (source.GetVector("_PerioralShadowMask") != Vector4.zero)
                                throw new InvalidOperationException("Rinko face skin should keep zero perioral shadow mask.");
                            LovePlusNativeMaterialState.ConfigurePerioralShadowSoftening(source, "Package_00236/m_face", 1);
                            source.SetVectorArray("_NativeLightDirection", new[] { new Vector4(0, 0, -1, 0), new Vector4(0, 0, -1, 0) });
                            source.SetVectorArray("_NativeLightDiffuse", new[] { new Vector4(0.6f, 0.8f, 0.8f, 0), Vector4.zero });
                            // With orthographicSize = 0.5 and aspect = 1, the 1x1 quad fills all 64x64 pixels 1:1 with UV.
                            // Nose/center UV (~0.51, ~0.51 => pixel 32, 32) must keep unsoftened shadow (48, 96, 144)/255,
                            // while Manaka mouth-corner UV (~0.086, ~0.258 => pixel 5, 16) lifts cleanly to litTarget
                            // in both CharacterUnlitPhotographyDepth (via RenderScene9Color) and CharacterUnlit (direct camera render).
                            AssertColor(camera, renderer, source, variant, target, pixels,
                                new Vector4(48/255f, 96/255f, 144/255f, 1), name + "/perioral-depth-nose-preserved");
                            var depthMouthPixel = pixels.GetPixel(5, 16);
                            if (depthMouthPixel.r < .60f || depthMouthPixel.g < .95f || depthMouthPixel.b < .95f)
                                throw new InvalidOperationException("Depth variant perioral shadow mask did not soften mouth-corner shadow: " + depthMouthPixel);

                            AssertDirectCameraPerioral(camera, target, pixels, new Vector4(48/255f, 96/255f, 144/255f, 1));
                            LovePlusNativeMaterialState.ConfigurePerioralShadowSoftening(source, "Package_00236/m_face", 0);
                        }

                        source.SetFloat("_NativeLighting", 0);
                        source.SetVectorArray("_NativeTevRgbSources", Enumerable.Repeat(new Vector4(4, 4, 4, 2), 6).ToArray());
                        source.SetTexture("_NativeTex1", samplerTexture);
                        source.SetInt("_NativeSamplerCount", 2);
                        source.SetVector("_NativeTextureSize0", Vector4.one);
                        source.SetVector("_NativeTextureSize1", new Vector4(4, 4, 0, 0));
                        source.SetVector("_NativeSampler1", new Vector4(0, 0, 0, 2));
                        source.SetFloat("_NativeSamplerBias1", 100);
                        AssertColor(camera, renderer, source, variant, target, pixels,
                            new Vector4(0, 0, 1, 1), name + "/native-mip-sampler");

                    }
                    finally { UnityEngine.Object.DestroyImmediate(source); }
                }
                Debug.Log("LOVEPLUS_PHOTOGRAPHY_MATERIAL_CLONE_PASS: four real character shaders, 12 actual SceneDepth Submit colors: four character shaders times TEV arrays, lighting arrays/global ambient and native mip sampler uniforms.");
            }
            finally
            {
                RenderTexture.active = previous; RenderSettings.fog = previousFog; RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.DestroyImmediate(samplerTexture);
                UnityEngine.Object.DestroyImmediate(pixels); UnityEngine.Object.DestroyImmediate(quad);
                UnityEngine.Object.DestroyImmediate(cameraObject);
            }
        }
        private static void AssertColor(Camera camera, Renderer renderer, Material source, Shader variant,
            RenderTexture target, Texture2D pixels, Vector4 expected, string label)
        {
            RenderTexture.active = target; GL.Clear(true, true, Color.magenta);
            var pass = LovePlusPhotographySceneDepth.Pass.Perspective(new Vector4(0, 0, 100, 0), 50, 250, 0);
            LovePlusPhotographySceneDepth.RenderScene9Color(camera,
                new[] { new LovePlusPhotographySceneDepth.Draw(renderer, 0, source, variant) }, pass, target);
            RenderTexture.active = target;
            pixels.ReadPixels(new Rect(0, 0, 64, 64), 0, 0); pixels.Apply();
            var actual = pixels.GetPixel(32, 32);
            if (Math.Abs(actual.r - expected.x) > .01f || Math.Abs(actual.g - expected.y) > .01f ||
                Math.Abs(actual.b - expected.z) > .01f)
                throw new InvalidOperationException("Actual SceneDepth color differs: " + label + " " + actual + " expected " + expected);
        }
        private static void AssertDirectCameraPerioral(Camera camera, RenderTexture target, Texture2D pixels, Vector4 expectedNose)
        {
            var oldTarget = camera.targetTexture;
            var oldMask = camera.cullingMask;
            var oldClear = camera.clearFlags;
            var oldBg = camera.backgroundColor;
            try
            {
                camera.targetTexture = target;
                camera.cullingMask = ~0;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.magenta;
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 64, 64), 0, 0);
                pixels.Apply();
            }
            finally
            {
                camera.targetTexture = oldTarget;
                camera.cullingMask = oldMask;
                camera.clearFlags = oldClear;
                camera.backgroundColor = oldBg;
            }
            var nose = pixels.GetPixel(32, 32);
            if (Math.Abs(nose.r - expectedNose.x) > .01f || Math.Abs(nose.g - expectedNose.y) > .01f ||
                Math.Abs(nose.b - expectedNose.z) > .01f)
                throw new InvalidOperationException("CharacterUnlit nose color differs: " + nose + " expected " + expectedNose);
            var mouth = pixels.GetPixel(5, 16);
            if (mouth.r < .60f || mouth.g < .95f || mouth.b < .95f)
                throw new InvalidOperationException("CharacterUnlit perioral shadow mask did not soften mouth-corner shadow: " + mouth);
        }
        private sealed class TemporaryMaterial : IDisposable
        {
            internal readonly Material Value;
            internal TemporaryMaterial(Material source, Shader shader) { Value = new Material(source) { shader = shader }; }
            public void Dispose() { UnityEngine.Object.DestroyImmediate(Value); }
        }
    }
}
