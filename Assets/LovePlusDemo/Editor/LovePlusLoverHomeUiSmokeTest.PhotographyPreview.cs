using System;
using System.IO;
using System.Linq;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        public static void RunPhotographyPreviewFromCommandLine()
        {
            PhotographyNativeOutlineSmokeTest.RunFromCommandLine();
            PhotographySceneAlignmentSmokeTest.RunFromCommandLine();
            Run(false, photography: true);
        }

        private static float[] SavePreviewDepth(RenderTexture target, string label)
        {
            var old = RenderTexture.active;
            var pixels = new Texture2D(target.width, target.height, TextureFormat.RFloat, false, true);
            try
            {
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0,0,target.width,target.height),0,0); pixels.Apply();
                File.WriteAllBytes(Path.Combine(output,label+".raw"),pixels.GetRawTextureData<byte>().ToArray());
                return pixels.GetRawTextureData<float>().ToArray();
            }
            finally { RenderTexture.active = old; UnityEngine.Object.DestroyImmediate(pixels); }
        }

        private static void VerifyPhotographyPreview()
        {
            var camera = Get<Camera>("worldCamera");
            var oldTarget = camera.targetTexture;
            var oldAspect = camera.aspect;
            var oldActive = RenderTexture.active;
            var reports = new System.Collections.Generic.List<object>();
            try
            {
                foreach (var size in new[] { new Vector2Int(640, 480), new Vector2Int(720, 1280), new Vector2Int(720, 1592) })
                {
                    var target = LovePlusPhotographyStencilCapture.CreateTarget(size.x, size.y);
                    var live = new Texture2D(size.x, size.y, TextureFormat.RGBA32, false);
                    var still = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    try
                    {
                        camera.targetTexture = target;
                        camera.aspect = (float)size.x / size.y;
                        camera.Render();
                        RenderTexture.active = target;
                        live.ReadPixels(new Rect(0, 0, size.x, size.y), 0, 0); live.Apply();
                        File.WriteAllBytes(Path.Combine(output, $"preview-{size.x}x{size.y}.png"), live.EncodeToPNG());
                        var preview = Get<LovePlusPhotographyPreview>("loverPhotographyPreview");
                        var liveDepth = (RenderTexture)typeof(LovePlusPhotographyPreview).GetField("nativeDepth", Private).GetValue(preview);
                        var liveDepthValues = SavePreviewDepth(liveDepth, "live-depth");
                        preview.Suspend(true);
                        RenderTexture referenceDepth = null;
                        try
                        {
                            var background = Get<LovePlusBackgroundPresentationController>("backgroundPresentation");
                            var draws = Get<LovePlusExternalModelCommandSession>("scenarioFashionSession").PhotographyDraws(out var range, out var plane,
                                background.PhotographyAuxiliaryTransform, background.PhotographyAuxiliaryDraws);
                            referenceDepth = LovePlusPhotographySceneDepth.CaptureScene9(camera, draws,
                                LovePlusPhotographySceneDepth.Pass.Perspective(plane, range.x, range.y, 0),
                                new Vector2Int(256,512), new Vector2Int(240,320),
                                LovePlus.Content.LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/PhotographyDepthAttachmentCopy"));
                            var referenceDepthValues = SavePreviewDepth(referenceDepth, "reference-depth");
                            Require(liveDepthValues.SequenceEqual(referenceDepthValues), "Live native depth differs from shutter depth attachment.");
                        }
                        finally { if (referenceDepth != null) RenderTexture.ReleaseTemporary(referenceDepth); preview.Suspend(false); }
                        object[] arguments = { 0, 0 };
                        var png = (byte[])typeof(LovePlusDemoBootstrap).GetMethod("RenderLoverPhotograph", Private).Invoke(host, arguments);
                        Require(still.LoadImage(png), "Stationary photograph could not decode.");
                        Require(still.GetPixels32().All(pixel => pixel.a == 255),
                            "Saved photo contains transparent pixels from scene blending.");
                        Require(still.width == size.x && still.height == size.y, "Live/still extents differ.");
                        File.WriteAllBytes(Path.Combine(output, $"preview-reference-{size.x}x{size.y}.png"), png);
                        var a = live.GetPixels32(); var b = still.GetPixels32();
                        var changed = 0; var max = 0;
                        for (var i = 0; i < a.Length; i++)
                        {
                            var delta = Math.Max(Math.Abs(a[i].r - b[i].r), Math.Max(Math.Abs(a[i].g - b[i].g), Math.Abs(a[i].b - b[i].b)));
                            if (delta != 0) changed++;
                            max = Math.Max(max, delta);
                        }
                        reports.Add(new { size.x, size.y, changed, max, pixels = a.Length,
                            camera.allowHDR, camera.allowMSAA, renderingPath = camera.actualRenderingPath.ToString(),
                            targetFormat = target.graphicsFormat.ToString() });
                        File.WriteAllText(Path.Combine(output, "preview-comparison.json"), Newtonsoft.Json.JsonConvert.SerializeObject(reports, Newtonsoft.Json.Formatting.Indented));
                        Require(changed == 0, "Live scene9 and saved photograph differ: " + size + " pixels=" + changed + " max=" + max);
                    }
                    finally
                    {
                        camera.targetTexture = oldTarget;
                        RenderTexture.ReleaseTemporary(target);
                        UnityEngine.Object.DestroyImmediate(live); UnityEngine.Object.DestroyImmediate(still);
                    }
                }
                Debug.Log("LOVEPLUS_PHOTOGRAPHY_PREVIEW_ACTOR_PASS: stationary published model/background live and saved RGB agree at three resolutions.");
            }
            finally
            {
                camera.targetTexture = oldTarget; camera.aspect = oldAspect; RenderTexture.active = oldActive;
            }
        }
    }
}
