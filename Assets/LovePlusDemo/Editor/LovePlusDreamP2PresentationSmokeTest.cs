using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusDreamP2PresentationSmokeTest
    {
        [MenuItem("LovePlus/Verify P2 Dream Presentations")]
        public static void RunFromCommandLine()
        {
            var host = new GameObject("P2 Dream Test", typeof(RectTransform), typeof(Canvas));
            var cameraHost = new GameObject("P2 Dream Camera", typeof(Camera));
            var target = new RenderTexture(640, 1280, 24);
            var capture = new Texture2D(640, 1280, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            var directory = Path.GetFullPath("Builds/Validation/dream-p2-presentation");
            Directory.CreateDirectory(directory);
            try
            {
                var parent = (RectTransform)host.transform;
                parent.sizeDelta = new Vector2(320, 640);
                var camera = cameraHost.GetComponent<Camera>();
                camera.transform.position = new Vector3(0, 0, -10);
                camera.orthographic = true;
                camera.orthographicSize = 320;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.white;
                camera.cullingMask = 1 << 30;
                camera.targetTexture = target;
                var canvas = host.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace;
                canvas.worldCamera = camera;
                foreach (var token in new[] { 0x14002a0000000000UL, 0x14002a0064000000UL,
                    0x0100560064000000UL, 0x0b00560320000000UL, 0x01002a01f4000000UL })
                {
                    using (var view = LovePlusDreamPresentation.Create(parent, token))
                    {
                        view.Start();
                        view.SetAction(7, 0); // Renderer fixture explicitly reveals the native initial white cover.
                        Tick(view, 30);
                        Require(!view.IsBusy, "start transition completes");
                        var images = host.GetComponentsInChildren<Image>(true);
                        // Native BCLYT names differ: wedding Pic_BG, oil Pic_BG01,
                        // and Taisho/cat/bath Pic_BG00. All five primary plates are 1024x512.
                        var backgroundName = token == 0x14002a0000000000UL ? "Pic_BG" :
                            token == 0x14002a0064000000UL ? "Pic_BG01" : "Pic_BG00";
                        var background = images.SingleOrDefault(value => value.name == backgroundName);
                        Require(background != null && background.sprite != null &&
                            background.sprite.texture.width == 1024 && background.sprite.texture.height == 512,
                            "original 1024x512 background " + backgroundName + " for " + token.ToString("x16"));
                        Require(images.All(value => value.sprite != null && value.sprite.texture != null),
                            "all original picture panes retain their staged texture bindings");
                        Capture(token, "rest");
                        view.SetEye(token == 0x0100560064000000UL || token == 0x0b00560320000000UL ? 5 : 2);
                        view.SetMouth(token == 0x0100560064000000UL ? 5 : token == 0x0b00560320000000UL ? 4 : token == 0x14002a0000000000UL ? 1 : 2);
                        view.SetMouthPlaying(true);
                        Tick(view, 15);
                        view.MoveTo(-25, 35, 20);
                        Require(view.IsBusy, "movement owns native 20-frame wait");
                        Tick(view, 21);
                        Require(Vector2.Distance(view.NativeContent.anchoredPosition, new Vector2(-25, 35)) < .01f,
                            "movement reaches authored destination");
                        var screen = (Vector2)camera.WorldToScreenPoint(view.NativeContent.TransformPoint(new Vector3(12, -18, 0)));
                        Require(view.TryScreenToNative(screen, out var point) && Vector2.Distance(point, new Vector2(12, -18)) < .01f,
                            "touch inverse follows moved BG");
                        view.ResetPosition();
                        Tick(view, 21);
                        if (token == 0x14002a0064000000UL)
                        {
                            view.ChangeOther(2);
                            var body = Find("Body").GetComponent<CanvasGroup>();
                            Require(body != null && body.alpha == 0, "oil mode2 clears three overlays");
                            view.SetWipeEnabled(true);
                            for (var step = 1; step <= 32; step++)
                            {
                                view.SetPointerPosition(step, step / 2);
                                view.SetWipeProgress(step * 25);
                                Tick(view, 1);
                            }
                            Require(Mathf.Abs(body.alpha - 128f / 255f) < .001f, "oil increases by four alpha units per changed frame");
                            var alpha = body.alpha;
                            Tick(view, 10);
                            Require(body.alpha == alpha, "stationary held pointer cannot rub oil");
                            view.SetAction(19, 240);
                            Require(Find("TouchOil").gameObject.activeInHierarchy, "original oil hint");
                            Require(!view.IsBusy, "idle looping oil hint does not block");
                            view.PlayInputAccepted();
                            Require(view.IsBusy, "accepted input plays finite feedback for drWaitTouchIcon");
                            Tick(view, 52);
                            Require(!view.IsBusy, "oil feedback releases after original 51-frame act");
                        }
                        else if (token == 0x0b00560320000000UL)
                        {
                            view.SetAction(10, 240);
                            Require(Find("MunyaMouth").gameObject.activeInHierarchy, "cat action10 enables dream-talk overlay while voice runs");
                            view.SetMouthPlaying(false);
                            Require(!Find("MunyaMouth").gameObject.activeInHierarchy, "voice stop gates cat dream-talk overlay");
                            view.SetAction(25, 240);
                            Require(Find("IconShake").gameObject.activeInHierarchy, "cat action25 uses original shake icon");
                        }
                        else if (token == 0x01002a01f4000000UL)
                        {
                            Tick(view, 100);
                            Require(host.GetComponentsInChildren<Transform>().Any(value => value.name == "Firefly"),
                                "bath spawns original attached fireflies");
                            view.SetAction(25, 240);
                            Require(Find("TouchMike").gameObject.activeInHierarchy, "bath action25 uses microphone icon");
                        }
                        else view.SetAction(12, 240);
                        Capture(token, "interaction");
                        view.Next();
                        Tick(view, 2);
                        if (token == 0x0100560064000000UL)
                        {
                            Require(view.IsBusy, "Taisho Next retains flower fade state9");
                            Tick(view, 32);
                            Require(!Find("FlowerMouth").gameObject.activeInHierarchy, "Taisho Next hides flower at state12");
                        }
                        Require(!view.IsBusy, "subclass Next reaches state12");
                        view.Wakeup();
                        view.Advance(.72f);
                        view.Advance(.72f);
                        Require(!view.IsBusy && !view.NativeContent.gameObject.activeSelf, "wakeup completes both phases");
                    }
                    Require(parent.childCount == 0, "each profile disposes all layers");
                }
                Debug.Log("LOVEPLUS_DREAM_P2_PRESENTATION_OK: " + directory);

                Transform Find(string name) => host.GetComponentsInChildren<Transform>(true).First(value => value.name == name);
                void Capture(ulong token, string name)
                {
                    foreach (var item in host.GetComponentsInChildren<Transform>(true)) item.gameObject.layer = 30;
                    Canvas.ForceUpdateCanvases();
                    camera.Render();
                    RenderTexture.active = target;
                    capture.ReadPixels(new Rect(0, 0, 640, 1280), 0, 0);
                    capture.Apply();
                    Require(capture.GetPixels32().Count(pixel => pixel.r < 230 || pixel.g < 230 || pixel.b < 230) > 10000,
                        "profile contains rendered original content");
                    File.WriteAllBytes(Path.Combine(directory, token.ToString("x16") + "-" + name + ".png"), capture.EncodeToPNG());
                }
            }
            finally
            {
                RenderTexture.active = previous;
                UnityEngine.Object.DestroyImmediate(host);
                UnityEngine.Object.DestroyImmediate(cameraHost);
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(capture);
            }
        }

        private static void Tick(LovePlusDreamPresentation view, int frames)
        {
            for (var index = 0; index < frames; index++) view.Advance(1f / 60f);
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Dream P2 presentation: " + message);
        }
    }
}
