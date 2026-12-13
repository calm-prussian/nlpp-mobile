using System;
using System.Collections.Generic;
using System.Linq;
using LovePlus.Models;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusNativeRenderStateSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var data = JObject.Parse(LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/NativeMaterialState").text);
            var states = (JArray)data["render_states"]["states"];
            var count = 0;
            foreach (var state in states)
            foreach (var shader in new[] { "LovePlus/Character Unlit Cutout", "LovePlus/Character Unlit Hair", "LovePlus/Character Unlit Face Overlay" })
            foreach (var alpha in new[] { 0, 127, 128, 255 })
            {
                Check(state["registers"].ToObject<Dictionary<int, uint>>(), shader, alpha);
                count++;
            }
            Debug.Log("LOVEPLUS_NATIVE_STAT_GPU_OK: " + count);
        }

        private static void Check(Dictionary<int, uint> registers, string shader, int alphaByte)
        {
            var source = new Texture2D(1, 1, TextureFormat.RGBAFloat, false, true);
            var material = new Material(Shader.Find(shader));
            var target = new RenderTexture(4, 4, 24, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            var pixels = new Texture2D(4, 4, TextureFormat.RGBAFloat, false, true);
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            var cameraObject = new GameObject("Native STAT camera");
            var camera = cameraObject.AddComponent<Camera>();
            var previous = RenderTexture.active;
            try
            {
                var foreground = new Color(.2f, .3f, .4f, alphaByte / 255f);
                var background = new Color(.1f, .15f, .2f, .25f);
                source.SetPixel(0, 0, foreground); source.Apply();
                material.mainTexture = source;
                if (material.HasProperty("_HairColor")) material.SetColor("_HairColor", Color.white);
                if (material.HasProperty("_FaceDetailTex")) material.SetTexture("_FaceDetailTex", source);
                if (material.HasProperty("_FaceConstant1")) material.SetColor("_FaceConstant1", Color.white);
                LovePlusNativeMaterialState.ApplyRenderRegisters(material, registers);
                quad.layer = 31;
                quad.GetComponent<Renderer>().sharedMaterial = material;
                camera.cullingMask = 1 << 31;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = background;
                camera.orthographic = true;
                camera.orthographicSize = .5f;
                camera.transform.position = new Vector3(0, 0, -2);
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 4, 4), 0, 0); pixels.Apply();
                var actual = pixels.GetPixel(2, 2);
                var test = registers[0x104];
                var accepted = (test & 1) == 0 || alphaByte > (test >> 8 & 255);
                if ((test & 1) != 0 && (test >> 4 & 7) != 6)
                    throw new InvalidOperationException("Extend independent fixture evaluator for this compare.");
                var blend = registers[0x101];
                var sourceFactor = (blend >> 16 & 15) == 6 ? foreground.a : 1f;
                var destinationFactor = (blend >> 20 & 15) == 7 ? 1 - foreground.a : (blend >> 20 & 15);
                var expected = accepted ? foreground * sourceFactor + background * destinationFactor : background;
                if (accepted) expected.a = foreground.a;
                for (var channel = 0; channel < 4; channel++)
                    if (Mathf.Abs(actual[channel] - expected[channel]) > .006f)
                        throw new InvalidOperationException($"Native STAT {shader} alpha={alphaByte} test={test:x} blend={blend:x}, channel {channel}: {actual} != {expected}");
            }
            finally
            {
                RenderTexture.active = previous;
                camera.targetTexture = null;
                target.Release();
                foreach (var value in new UnityEngine.Object[] { source, material, target, pixels, quad, cameraObject })
                    UnityEngine.Object.DestroyImmediate(value);
            }
        }
    }
}
