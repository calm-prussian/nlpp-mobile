using System;
using System.IO;
using System.Linq;
using LovePlus.Content;
using UnityEngine;
using UnityEngine.Rendering;
namespace LovePlus.Demo.Editor
{
    public static class PhotographySceneAlignmentSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var cameraObject = new GameObject("Photography asymmetric alignment probe");
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            var source = new Material(LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/CharacterUnlit"));
            try
            {
                var camera = cameraObject.AddComponent<Camera>();
                camera.enabled = false; camera.orthographic = true;
                camera.orthographicSize = 1; camera.nearClipPlane = .1f; camera.farClipPlane = 10;
                quad.GetComponent<Renderer>().sharedMaterial = source;
                source.SetFloat("_NativeCull", (float)CullMode.Off);
                source.SetFloat("_NativeZWrite", 1); source.SetFloat("_NativeAlphaTest", 0);
                foreach (var compare in new[] { CompareFunction.Less, CompareFunction.LessEqual })
                foreach (var size in new[] { new Vector2Int(640, 480), new Vector2Int(480, 640), new Vector2Int(720, 1592) })
                {
                    source.SetFloat("_NativeZTest", (float)compare);
                    camera.aspect = (float)size.x / size.y;
                    quad.transform.position = new Vector3(size.y > 1000 ? .15f : .3f, .45f, 1);
                    quad.transform.localScale = new Vector3(size.y > 1000 ? .2f : .4f, .6f, 1);
                    Verify(camera, quad, source, size.x, size.y);
                }
                Debug.Log("LOVEPLUS_PHOTOGRAPHY_ALIGNMENT_PASS: six actual landscape/portrait and strict/inclusive depth cases; color, padded-depth, outline and stencil bounds agree; asymmetric off-centre fixture.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(source);
                UnityEngine.Object.DestroyImmediate(quad);
                UnityEngine.Object.DestroyImmediate(cameraObject);
            }
        }
        private static void Verify(Camera camera, GameObject quad, Material source, int width, int height)
        {
            var variant = LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/CharacterUnlitPhotographyDepth");
            var copy = LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/PhotographyDepthAttachmentCopy");
            var outline = LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/PhotographyNativeOutline");
            var target = LovePlusPhotographyStencilCapture.CreateTarget(width, height);
            RenderTexture depth = null;
            var pixels = new Texture2D(width, height, TextureFormat.RGBA32, false);
            var depths = new Texture2D(256, 512, TextureFormat.RGBAFloat, false, true);
            var previous = RenderTexture.active;
            try
            {
                var pass = LovePlusPhotographySceneDepth.Pass.Perspective(new Vector4(0, 0, 100, 0), 50, 250, 0);
                var draws = new[] { new LovePlusPhotographySceneDepth.Draw(quad.GetComponent<Renderer>(), 0, source, variant) };
                RenderTexture.active = target; GL.Clear(true, true, new Color(.1f, .2f, .8f, 1));
                LovePlusPhotographySceneDepth.RenderScene9Color(camera, draws, pass, target);
                RenderTexture.active = target; pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0); pixels.Apply();
                var colors = pixels.GetPixels32();
                var colorBounds = Bounds(colors.Select(c => c.r > 220 && c.g > 220).ToArray(), width, height);
                depth = LovePlusPhotographySceneDepth.CaptureScene9(camera, draws, pass, new Vector2Int(256, 512), new Vector2Int(240, 320), copy);
                RenderTexture.active = depth; depths.ReadPixels(new Rect(0, 0, 256, 512), 0, 0); depths.Apply();
                var depthBounds = Bounds(depths.GetPixels().Select(c => c.r < .99f).ToArray(), 256, 512);
                Need(depths.GetPixels().Any(c => Mathf.Abs(c.r - .24999672f) < .00001f),
                    "Camera color resolve lost the explicit native depth attachment.");
                LovePlusPhotographyNativeOutline.Apply(target, depth, LovePlusPhotographyNativeOutline.DepthEncoding.NativeNormalizedDepth,
                    new Vector2Int(256, 512), new Vector2Int(240, 320), outline);
                RenderTexture.active = target; pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0); pixels.Apply();
                var after = pixels.GetPixels32();
                var changed = Bounds(after.Select((c, i) => c.r < colors[i].r - 3 || c.g < colors[i].g - 3 || c.b < colors[i].b - 3).ToArray(), width, height, true);
                var mask = LovePlusPhotographyStencilCapture.ReadMask(target);
                var marked = Enumerable.Range(0, width * height).Select(i => mask[i * 4] == 0).ToArray();
                var stencilBounds = Bounds(marked, width, height, true);
                var expected = new[] { 16 + colorBounds[0] * 240f / width, 192 + colorBounds[1] * 320f / height,
                    16 + (colorBounds[2] + 1) * 240f / width, 192 + (colorBounds[3] + 1) * 320f / height };
                var folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../build/photography-alignment"));
                Directory.CreateDirectory(folder);
                var label = width + "x" + height + "-z" + source.GetFloat("_NativeZTest");
                File.WriteAllText(Path.Combine(folder, "report-" + label + ".json"), Newtonsoft.Json.JsonConvert.SerializeObject(new
                { width, height, colorBounds, depthBounds, outlineBounds = changed, stencilBounds, expectedDepthBounds = expected,
                    topOrigin = SystemInfo.graphicsUVStartsAtTop, device = SystemInfo.graphicsDeviceType.ToString() }, Newtonsoft.Json.Formatting.Indented));
                File.WriteAllBytes(Path.Combine(folder, "outlined-" + label + ".png"), pixels.EncodeToPNG());
                Need(Mathf.Abs(depthBounds[0] - expected[0]) < 2 && Mathf.Abs(depthBounds[1] - expected[1]) < 2 &&
                    Mathf.Abs(depthBounds[2] + 1 - expected[2]) < 2 && Mathf.Abs(depthBounds[3] + 1 - expected[3]) < 2,
                    "Padded scene9 depth does not align with the actual color viewport.");
                Need(changed[2] >= changed[0] && changed[0] >= colorBounds[0] - 8 && changed[2] <= colorBounds[2] + 8 &&
                    changed[1] >= colorBounds[1] - 8 && changed[3] <= colorBounds[3] + 8,
                    "Original outline quad samples a displaced or reflected depth region.");
                Need(stencilBounds.SequenceEqual(changed), "Actual stencil mask does not cover the same original outline pixels.");
                for (var i = 0; i < marked.Length; i++)
                {
                    if (!marked[i]) continue;
                    var x = i % width; var y = i / width;
                    Need(x < colorBounds[0] + 8 || x > colorBounds[2] - 8 || y < colorBounds[1] + 8 || y > colorBounds[3] - 8,
                        "Original outline stencil filled the flat interior instead of its depth edge.");
                }
            }
            finally
            {
                RenderTexture.active = previous;
                if (depth != null) RenderTexture.ReleaseTemporary(depth);
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.DestroyImmediate(pixels); UnityEngine.Object.DestroyImmediate(depths);
            }
        }
        private static int[] Bounds(bool[] mask, int width, int height, bool allowEmpty = false)
        {
            var bounds = new[] { width, height, -1, -1 };
            for (var y = 0; y < height; y++) for (var x = 0; x < width; x++) if (mask[y * width + x])
            { bounds[0] = Math.Min(bounds[0], x); bounds[1] = Math.Min(bounds[1], y); bounds[2] = Math.Max(bounds[2], x); bounds[3] = Math.Max(bounds[3], y); }
            if (!allowEmpty) Need(bounds[2] >= bounds[0], "Alignment fixture emitted no pixels.");
            return bounds;
        }
        private static void Need(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    }
}
