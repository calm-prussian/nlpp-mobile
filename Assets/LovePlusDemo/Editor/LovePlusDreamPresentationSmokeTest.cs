using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusDreamPresentationSmokeTest
    {
        [MenuItem("LovePlus/Verify Wedding Dream Presentation and Renders")]
        public static void RunFromCommandLine()
        {
            var canvasHost = new GameObject("Dream Presentation Test", typeof(RectTransform), typeof(Canvas));
            var cameraHost = new GameObject("Dream Presentation Camera", typeof(Camera));
            var target = new RenderTexture(640, 1280, 24);
            var capture = new Texture2D(640, 1280, TextureFormat.RGB24, false);
            var oldTarget = RenderTexture.active;
            LovePlusDreamPresentation presentation = null;
            var output = Path.GetFullPath("Builds/Validation/dream-presentation");
            Directory.CreateDirectory(output);
            try
            {
                var camera = cameraHost.GetComponent<Camera>();
                camera.transform.position = new Vector3(0, 0, -10);
                camera.orthographic = true;
                camera.orthographicSize = 320;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.white;
                camera.cullingMask = 1 << 30;
                camera.targetTexture = target;
                var canvas = canvasHost.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace;
                canvas.worldCamera = camera;
                var parent = (RectTransform)canvasHost.transform;
                parent.sizeDelta = new Vector2(320, 640);
                presentation = LovePlusDreamPresentation.Create(parent);
                Require(presentation.TextureCount == 50, "all original animation texture dependencies are loaded");
                var images = canvasHost.GetComponentsInChildren<Image>(true);
                Require(images.Single(item => item.name == "Pic_BG").sprite.texture.width == 1024,
                    "background uses full original resolution");
                presentation.Start();
                presentation.Advance(.35f);
                Require(presentation.FadeCoverAlpha == 1 && presentation.FadeCoverColor == Color.white,
                    "native initial white cover survives drStart and waits for script reveal");
                Render("wedding-entry-white");
                Require(capture.GetPixel(320, 640).r > .99f && capture.GetPixel(320, 640).g > .99f,
                    "entry renders opaque white instead of revealing the picture");
                presentation.SetAction(7, 240);
                presentation.Advance(.12f);
                Require(Mathf.Abs(presentation.FadeCoverAlpha - .5f) < .001f && presentation.IsBusy,
                    "original action7 uses its authored 240ms linear reveal");
                Render("wedding-entry-half");
                presentation.Advance(.12f);
                Render("wedding-rest");
                var mouth = images.Single(item => item.name == "Pic_Mouth");
                var closed = mouth.sprite;
                presentation.SetMouthPlaying(true);
                presentation.Advance(.1f);
                Require(mouth.sprite != closed, "voiced mouth act changes texture");
                presentation.SetEye(1);
                presentation.SetAction(12, 240);
                presentation.SetTouchHint(true, 149, 17);
                Require(images.Single(item => item.name == "Pic_TouchHand").gameObject.activeInHierarchy &&
                    !images.Single(item => item.name == "Pic_TouchPont").gameObject.activeInHierarchy,
                    "native default hint selects the hand instead of the point circle");
                for (var frame = 0; frame < 90; frame++) presentation.Advance(1f / 60f);
                Render("wedding-touch-petals");
                var withSparkles = capture.GetPixels32();
                var starImages = canvasHost.GetComponentsInChildren<Image>().Where(item => item.name == "Pic_Star").ToArray();
                Require(starImages.Length > 0 && starImages.All(item => item.material.shader.name == "LovePlus/Dream Native Additive"),
                    "original additive material is applied to active sparkle panes");
                foreach (var star in starImages) star.gameObject.SetActive(false);
                Render("wedding-touch-petals-baseline");
                var withoutSparkles = capture.GetPixels32();
                var brighterPixels = 0;
                for (var pixel = 0; pixel < withSparkles.Length; pixel++)
                {
                    var before = withoutSparkles[pixel];
                    var after = withSparkles[pixel];
                    Require(after.r + 2 >= before.r && after.g + 2 >= before.g && after.b + 2 >= before.b,
                        "additive stars never darken the original picture (no opaque black quads)");
                    if (after.r > before.r + 3 || after.g > before.g + 3 || after.b > before.b + 3) brighterPixels++;
                }
                Require(brighterPixels > 100, "native star RGB contributes visible light");
                foreach (var star in starImages) star.gameObject.SetActive(true);
                var world = presentation.NativeContent.TransformPoint(new Vector3(149, 17, 0));
                var screen = (Vector2)camera.WorldToScreenPoint(world);
                Require(presentation.TryScreenToNative(screen, out var native) && Vector2.Distance(native, new Vector2(149, 17)) < .01f,
                    "portrait touch inverse transform preserves native mouth region");
                presentation.SetTouchHint(true, -112, -84);
                presentation.MoveTo(75, 0, 20);
                presentation.Advance(20f / 60f);
                Require(Vector2.Distance(presentation.TouchHintNativePosition, new Vector2(-112, -84)) < .01f,
                    "BG translation does not drag the initial viewport pointer");
                presentation.SetPointerPosition(149, 17);
                presentation.SetPointerPressed(true);
                Require(Vector2.Distance(presentation.TouchHintNativePosition, new Vector2(224, 17)) < .01f &&
                    presentation.TouchHintAnimation == 1,
                    "pressed hand follows transformed BG touch coordinates using original act1");
                presentation.SetPointerPosition(143, 19);
                Require(Vector2.Distance(presentation.TouchHintNativePosition, new Vector2(218, 19)) < .01f,
                    "drag updates the hand instead of leaving it at the initial hint point");
                presentation.PlayInputAccepted();
                presentation.SetPointerPressed(false);
                Require(presentation.TouchHintAnimation == 2 && presentation.IsInputFeedbackPlaying,
                    "release retains finite accepted hand feedback");
                presentation.Advance(.5f);
                Require(presentation.TouchHintAnimation == 0 && !presentation.IsInputFeedbackPlaying,
                    "completed success feedback returns to the released idle hand");
                presentation.SetPointerPressed(true);
                presentation.ResetPointerInput();
                Require(presentation.TouchHintAnimation == 0,
                    "focus cancellation restores idle without manufacturing success");
                presentation.FillViewport = true;
                presentation.RefreshViewport();
                presentation.MoveTo(75, 0, 20);
                presentation.Advance(20f / 60f);
                Render("wedding-fullscreen-hint-pan");
                var viewportCorners = new Vector3[4];
                parent.GetWorldCorners(viewportCorners);
                foreach (var corner in viewportCorners)
                {
                    var local = presentation.NativeContent.InverseTransformPoint(corner);
                    Require(Mathf.Abs(local.x) <= 320.01f && Mathf.Abs(local.y) <= 160.01f,
                        "single-screen interaction pan keeps art behind every viewport corner, including below HINT");
                }
                presentation.FillViewport = false;
                presentation.MoveTo(0, 0, 0);
                presentation.SetInputType(1);
                presentation.SetTouchLayoutActive(true);
                presentation.MoveTo(40, 0, 20);
                presentation.Advance(20f / 60f);
                Require(Mathf.Abs(presentation.NativeContent.anchoredPosition.x - 40) < .01f,
                    "portrait mode uses the same pan for the art and native touch coordinates");
                presentation.SetTouchLayoutActive(false);
                presentation.Advance(20f / 60f);
                Require(presentation.NativeContent.anchoredPosition.sqrMagnitude < .01f,
                    "ending portrait touch restores the opening position");
                presentation.ClearHint();
                Require(!presentation.HintVisible, "scene cleanup hides the cursor");
                presentation.SetAction(5, 240);
                Require(presentation.IsBusy, "fade waits for authored duration");
                presentation.Advance(.12f);
                Render("wedding-fade-half");
                presentation.Advance(.12f);
                Require(!presentation.IsBusy, "fade releases after authored duration");
                Require(presentation.FadeCoverAlpha == 1 && presentation.FadeCoverColor == Color.white,
                    "action5 covers the scene in white");
                presentation.SetAction(4, 0);
                Require(presentation.FadeCoverColor == Color.black, "action4 changes the cover to black");
                presentation.SetAction(5, 0);
                presentation.SetAction(7, 240);
                presentation.Advance(.24f);
                presentation.Wakeup();
                presentation.Advance(.72f);
                Require(presentation.IsBusy, "wakeup retains its second transition");
                presentation.Advance(.72f);
                Require(!presentation.IsBusy && !presentation.NativeContent.gameObject.activeSelf,
                    "wakeup clears presentation and completes both transitions");
                presentation.Dispose();
                presentation = null;
                Require(parent.childCount == 0, "dispose releases all dream layers");
                using (var replay = LovePlusDreamPresentation.Create(parent))
                {
                    replay.Start();
                    replay.Advance(.35f);
                    Require(replay.NativeContent.gameObject.activeSelf, "second playback starts cleanly");
                }
                VerifyAdditiveMask(false);
                VerifyAdditiveMask(true);
                Debug.Log("LOVEPLUS_DREAM_PRESENTATION_OK: " + output);

                void VerifyAdditiveMask(bool stencil)
                {
                    var holder = new GameObject("Native Additive Mask Probe", typeof(RectTransform));
                    var rect = (RectTransform)holder.transform;
                    rect.SetParent(parent, false);
                    rect.sizeDelta = new Vector2(80, 80);
                    if (stencil)
                    {
                        holder.AddComponent<Image>();
                        holder.AddComponent<Mask>().showMaskGraphic = false;
                    }
                    else holder.AddComponent<RectMask2D>();
                    var probe = new GameObject("Native Additive Probe", typeof(RectTransform), typeof(Image));
                    var probeRect = (RectTransform)probe.transform;
                    probeRect.SetParent(rect, false);
                    probeRect.sizeDelta = new Vector2(160, 160);
                    var material = new Material(LovePlus.Content.LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/DreamAdditive"));
                    var image = probe.GetComponent<Image>();
                    image.material = material;
                    image.color = new Color(.2f, .3f, .4f, .5f);
                    camera.backgroundColor = new Color(.05f, .1f, .15f, 1);
                    try
                    {
                        probe.SetActive(false);
                        Render("mask-baseline-" + stencil);
                        var outsideBefore = capture.GetPixel(440, 640);
                        var insideBefore = capture.GetPixel(320, 640);
                        probe.SetActive(true);
                        Render("mask-result-" + stencil);
                        var outsideAfter = capture.GetPixel(440, 640);
                        var insideAfter = capture.GetPixel(320, 640);
                        Require(Mathf.Abs(outsideAfter.r - outsideBefore.r) < .01f &&
                            Mathf.Abs(outsideAfter.g - outsideBefore.g) < .01f &&
                            Mathf.Abs(outsideAfter.b - outsideBefore.b) < .01f,
                            "native additive shader respects " + (stencil ? "stencil Mask" : "RectMask2D") + " bounds");
                        Require(insideAfter.r > insideBefore.r + .03f && insideAfter.g > insideBefore.g + .03f,
                            "additive shader remains visible within mask");
                    }
                    finally
                    {
                        UnityEngine.Object.DestroyImmediate(holder);
                        UnityEngine.Object.DestroyImmediate(material);
                    }
                }

                void Render(string name)
                {
                    foreach (var item in canvasHost.GetComponentsInChildren<Transform>(true)) item.gameObject.layer = 30;
                    Canvas.ForceUpdateCanvases();
                    camera.Render();
                    RenderTexture.active = target;
                    capture.ReadPixels(new Rect(0, 0, 640, 1280), 0, 0);
                    capture.Apply();
                    File.WriteAllBytes(Path.Combine(output, name + ".png"), capture.EncodeToPNG());
                }
            }
            finally
            {
                presentation?.Dispose();
                RenderTexture.active = oldTarget;
                UnityEngine.Object.DestroyImmediate(canvasHost);
                UnityEngine.Object.DestroyImmediate(cameraHost);
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(capture);
            }
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Wedding presentation: " + message);
        }
    }
}
