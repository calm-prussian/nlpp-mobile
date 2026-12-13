using System;
using System.Linq;
using LovePlus.Models;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusNativeDefaultMaterialSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var material = LovePlusNativeMaterialState.CreateDefaultMaterial();
            var source = new Texture2D(1, 1, TextureFormat.RGBAFloat, false, true);
            var target = new RenderTexture(4, 4, 24, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            var pixels = new Texture2D(4, 4, TextureFormat.RGBAFloat, false, true);
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            var mesh = UnityEngine.Object.Instantiate(quad.GetComponent<MeshFilter>().sharedMesh);
            var cameraObject = new GameObject("Original default material test camera");
            var camera = cameraObject.AddComponent<Camera>();
            var previous = RenderTexture.active;
            var checks = 0;
            try
            {
                quad.GetComponent<MeshFilter>().sharedMesh = mesh;
                quad.GetComponent<Renderer>().sharedMaterial = material;
                quad.layer = 31;
                camera.cullingMask = 1 << 31;
                camera.clearFlags = CameraClearFlags.SolidColor;
                var background = new Color(.1f, .15f, .2f, .25f);
                camera.backgroundColor = background;
                camera.orthographic = true;
                camera.orthographicSize = .5f;
                camera.transform.position = new Vector3(0, 0, -2);
                camera.targetTexture = target;
                material.mainTexture = source;
                Color Render(Color vertex)
                {
                    mesh.colors = Enumerable.Repeat(vertex, mesh.vertexCount).ToArray();
                    camera.Render();
                    RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(0, 0, 4, 4), 0, 0); pixels.Apply();
                    return pixels.GetPixel(2, 2);
                }
                foreach (var textureColor in new[] { Color.magenta, Color.green })
                foreach (var primary in new[] { 17, 93 })
                foreach (var alpha in new[] { 0, 1, 63, 127, 128, 254, 255 })
                {
                    source.SetPixel(0, 0, textureColor); source.Apply();
                    var vertex = new Color(primary / 255f, 129 / 255f, 213 / 255f, alpha / 255f);
                    // Constructor's stage 0 selects vertex RGBA. STAT uses
                    // src-alpha / one-minus-src-alpha for BOTH RGB and alpha.
                    var expected = vertex * vertex.a + background * (1 - vertex.a);
                    var actual = Render(vertex);
                    for (var channel = 0; channel < 4; channel++)
                        if (Mathf.Abs(actual[channel] - expected[channel]) > 1f / 1024 + .00001f)
                            throw new InvalidOperationException($"Default material output differs: primary={primary}, alpha={alpha}, actual={actual}, expected={expected}");
                    checks++;
                }
                material.SetInt("_NativeTevCount", 0);
                source.SetPixel(0, 0, Color.magenta); source.Apply();
                var control = new Color(17 / 255f, 129 / 255f, 213 / 255f, 1);
                var wrong = Render(control);
                if (Mathf.Abs(wrong.r - control.r) < .1f && Mathf.Abs(wrong.g - control.g) < .1f)
                    throw new InvalidOperationException("Default material negative control did not reject source-texture shading.");
                Debug.Log("LOVEPLUS_NATIVE_DEFAULT_MATERIAL_OK: draws=" + checks + "; wrongCombRejected=true");
            }
            finally
            {
                RenderTexture.active = previous;
                camera.targetTexture = null;
                target.Release();
                foreach (var value in new UnityEngine.Object[] { material, source, target, pixels, mesh, quad, cameraObject })
                    UnityEngine.Object.DestroyImmediate(value);
            }
        }
    }
}
