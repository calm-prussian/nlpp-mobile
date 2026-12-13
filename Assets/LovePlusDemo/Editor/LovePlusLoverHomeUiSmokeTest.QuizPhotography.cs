using System;
using System.IO;
using System.Linq;
using LovePlus.Content;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static bool CaptureQuizPhotograph(Button shutter)
        {
            var camera = Get<Camera>("worldCamera");
            var presentation = Get<LovePlusCameraPresentationController>("cameraPresentation");
            var original = camera.targetTexture; var aspect = camera.aspect;
            var target = LovePlusPhotographyStencilCapture.CreateTarget(720, 1592);
            var pixels = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                camera.targetTexture = target; camera.aspect = 720f / 1592; presentation.RefreshViewport();
                var background = VerifyQuizPhotoPasses();
                if (!TryClick(shutter)) return false;
                Require(Get<LovePlusPhotographySession>("loverPhotography").CompletedPhotographs == 1,
                    "Actual quiz shutter did not complete exactly one photograph.");
                var root = Get<string>("gallerySaveRoot");
                Require(Path.GetFullPath(root).StartsWith(Path.GetFullPath(output) + Path.DirectorySeparatorChar, StringComparison.Ordinal),
                    "Quiz photograph escaped its isolated fixture root.");
                var entry = new LovePlusPhotoAlbum(Path.Combine(root, "photographs")).Read().Single();
                Require(pixels.LoadImage(File.ReadAllBytes(entry.ImagePath)) && pixels.width == 720 && pixels.height == 1592,
                    "Actual quiz shutter PNG has the wrong portrait extent.");
                var savedBright = BrightenedPixels(background, pixels.GetPixels32());
                Require(savedBright > 100, "Saved photograph contains only a background or dark outline; actor RGB is missing.");
                File.Copy(entry.ImagePath, Path.Combine(output, "quiz-saved-photograph.png"), true);
                File.WriteAllText(Path.Combine(output, "photo-saved-color-proof.json"),
                    Newtonsoft.Json.JsonConvert.SerializeObject(new { pixels.width, pixels.height, savedBright }));
                return true;
            }
            finally
            {
                camera.targetTexture = original; camera.aspect = aspect; presentation.RefreshViewport();
                RenderTexture.ReleaseTemporary(target); UnityEngine.Object.DestroyImmediate(pixels);
            }
        }

        private static Color32[] VerifyQuizPhotoPasses()
        {
            var camera = Get<Camera>("worldCamera");
            var preview = Get<LovePlusPhotographyPreview>("loverPhotographyPreview");
            var original = camera.targetTexture;
            var previous = RenderTexture.active;
            var target = LovePlusPhotographyStencilCapture.CreateTarget(camera.pixelWidth, camera.pixelHeight);
            RenderTexture depth = null;
            preview.Suspend(true);
            try
            {
                camera.targetTexture = target;
                var background = Get<LovePlusBackgroundPresentationController>("backgroundPresentation");
                var draws = Get<LovePlusExternalModelCommandSession>("scenarioFashionSession").PhotographyDraws(out var range, out var plane,
                    background.PhotographyAuxiliaryTransform, background.PhotographyAuxiliaryDraws);
                var pass = LovePlusPhotographySceneDepth.Pass.Perspective(plane, range.x, range.y, 0);
                var renderers = draws.Select(draw => draw.Renderer).Distinct().ToArray();
                var hidden = renderers.Select(renderer => renderer.forceRenderingOff).ToArray();
                try
                {
                    foreach (var renderer in renderers) renderer.forceRenderingOff = true;
                    camera.Render();
                }
                finally { for (var i = 0; i < renderers.Length; i++) renderers[i].forceRenderingOff = hidden[i]; }
                var before = ReadQuizPhoto(target, "photo-scene8");
                LovePlusPhotographySceneDepth.RenderScene9Color(camera, draws, pass, target);
                var color = ReadQuizPhoto(target, "photo-scene9-color");
                depth = LovePlusPhotographySceneDepth.CaptureScene9(camera, draws, pass, new Vector2Int(256, 512), new Vector2Int(240, 320),
                    LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/PhotographyDepthAttachmentCopy"));
                ReadQuizPhoto(target, "photo-after-depth");
                LovePlusPhotographyNativeOutline.Apply(target, depth, LovePlusPhotographyNativeOutline.DepthEncoding.NativeNormalizedDepth,
                    new Vector2Int(256, 512), new Vector2Int(240, 320), LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/PhotographyNativeOutline"));
                var outlined = ReadQuizPhoto(target, "photo-after-outline");
                var coloredBright = BrightenedPixels(before, color);
                var outlinedBright = BrightenedPixels(before, outlined);
                File.WriteAllText(Path.Combine(output, "photo-color-proof.json"), Newtonsoft.Json.JsonConvert.SerializeObject(new
                {
                    range = new[] { range.x, range.y, range.z, range.w }, plane = new[] { plane.x, plane.y, plane.z, plane.w },
                    camera.nearClipPlane, camera.farClipPlane,
                    coloredBright, outlinedBright,
                    draws = draws.Select(draw => new { name = draw.Renderer.name, shader = draw.Material.shader.name,
                        mask = draw.Material.GetFloat("_NativeColorMask"), source = draw.Material.GetFloat("_NativeSrcBlend"),
                        destination = draw.Material.GetFloat("_NativeDstBlend"), z = draw.Material.GetFloat("_NativeZTest"),
                        fade = draw.Material.HasProperty("_FadeAmount") ? draw.Material.GetFloat("_FadeAmount") : 0 }).ToArray()
                }, Newtonsoft.Json.Formatting.Indented));
                Require(coloredBright > 100 && outlinedBright > 100,
                    "Actual quiz scene9 failed to retain actor RGB before and after native depth/outline.");
                return before;
            }
            finally
            {
                camera.targetTexture = original; RenderTexture.active = previous; preview.Suspend(false);
                if (depth != null) RenderTexture.ReleaseTemporary(depth);
                RenderTexture.ReleaseTemporary(target);
            }
        }

        //The native outline only darkens RGB. Brightened scene9 interior pixels
        //prove that the real actor color survived, rather than only its silhouette.
        private static int BrightenedPixels(Color32[] before, Color32[] after)
        {
            Require(before.Length == after.Length, "Photograph pixel extents differ.");
            return after.Where((pixel, index) => pixel.r > before[index].r + 8 ||
                pixel.g > before[index].g + 8 || pixel.b > before[index].b + 8).Count();
        }

        private static Color32[] ReadQuizPhoto(RenderTexture target, string label)
        {
            var previous = RenderTexture.active;
            var pixels = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false);
            try
            {
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); pixels.Apply();
                File.WriteAllBytes(Path.Combine(output, label + ".png"), pixels.EncodeToPNG());
                return pixels.GetPixels32();
            }
            finally { RenderTexture.active = previous; UnityEngine.Object.DestroyImmediate(pixels); }
        }
    }
}
