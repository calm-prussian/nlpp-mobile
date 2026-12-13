using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusDreamP3PresentationSmokeTest
    {
        [MenuItem("LovePlus/Tests/Dream P3 Presentation")]
        public static void Run()
        {
            var canvas = new GameObject("DreamP3ContractCanvas", typeof(Canvas), typeof(CanvasScaler));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var parent = new GameObject("Host", typeof(RectTransform)).GetComponent<RectTransform>();
            parent.SetParent(canvas.transform, false);
            parent.sizeDelta = new Vector2(480, 960);
            try
            {
                var catalog = JObject.Parse(LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/UI/Dream/catalog").text);
                var entries = (JArray)catalog["entries"];
                Require(entries.Count == 60, "all sixty original tokens are staged");
                foreach (var entry in entries)
                {
                    var name = (string)entry["profile"];
                    var source = JObject.Parse(LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/UI/Dream/" + name + "/presentation").text);
                    using (var view = LovePlusDreamPresentation.Create(parent, Convert.ToUInt64((string)entry["token"], 16)))
                    {
                        Require(view.TextureCount > 0, name + " original textures");
                        // The screen fader is a solid-color Image, not a resource binding.
                        var images = view.Root.GetComponentsInChildren<LovePlusDreamPaneImage>(true);
                        Require(images.Length > 0 && images.All(image => image.sprite != null), name + " no missing bound texture");
                        Require(images.Any(image => image.sprite.texture.width >= 512), name + " original full-size composition");
                        foreach (var binding in source["native"]["bindings"])
                        {
                            var slot = (int)binding["slot"];
                            var count = ((JArray)binding["acts"]).Count;
                            if ((string)binding["kind"] == "eye")
                            {
                                var expressions = count / ((bool)source["native"]["groupedEyes"] ? 3 : 1);
                                for (var value = 0; value < expressions; value++) { view.SetEye(value, slot); view.Advance(.5f); }
                            }
                            if ((string)binding["kind"] == "mouth")
                                for (var value = 0; value < count / 2; value++)
                                { view.SetMouth(value, slot); view.SetMouthPlaying(true, slot); view.Advance(.1f); view.SetMouthPlaying(false, slot); }
                        }
                        view.Start();
                        view.SetAction(7, 0); // Script-less renderer fixture must reveal its initial cover.
                        for (var frame = 0; frame < 60; frame++) view.Advance(1f / 60);
                        Require(!view.IsBusy, name + " enters without hanging on idle loops");
                        if (name is "Rinko02" or "Manaka10") VerifyPictureReset(view);
                        if (name == "Rinko08") VerifyLastLeafMouth(view, images.Single(image => image.name == "Pic_Mouth"));
                        if (name == "Manaka05")
                        {
                            view.SetHeartPanelState(Enumerable.Repeat(99, 9).ToArray(), -1, 0);
                            var head = view.Root.GetComponentsInChildren<RectTransform>(true).Single(pane => pane.name == "Bod_Head");
                            var point = (Vector2)view.NativeContent.InverseTransformPoint(head.TransformPoint(Vector3.zero));
                            Require(view.TryGetHeartPart(point, out var part) && part == 3, "original heart head bounds map to part3");
                        }
                        if (name == "Rinko02")
                        {
                            view.Next();
                            Require(view.NativeBeardRequested && view.IsBusy, "stray-cat Next waits for beard pull");
                            view.SetPointerPosition(-100, 0); view.SetPointerPressed(true);
                            view.SetPointerPosition(285, -50); view.SetPointerPressed(false);
                            for (var frame = 0; frame < 90; frame++) view.Advance(1f / 60);
                            Require(view.NativeBeardRequested, "pull must begin inside original BeardDefault");
                            view.SetPointerPosition(168, -31); view.SetPointerPressed(true);
                            view.SetPointerPosition(178, -31); view.SetPointerPressed(false);
                            for (var frame = 0; frame < 90; frame++) view.Advance(1f / 60);
                            Require(view.NativeBeardRequested, "short beard pull returns and retries");
                            view.SetPointerPosition(168, -31); view.SetPointerPressed(true);
                            view.SetPointerPosition(285, -50); view.SetPointerPressed(false);
                            Require(view.NativeBeardRequested, "successful beard pull waits for spring return");
                            for (var frame = 0; frame < 90; frame++) view.Advance(1f / 60);
                            Require(!view.NativeBeardRequested && !view.IsBusy, "native beard threshold and spring complete Next");
                        }
                        if (name == "Rinko12")
                        {
                            uint effect = 0;
                            view.SoundEffectRequested += value => effect = value;
                            view.Next();
                            Require(view.NativeSwipeRequested && view.IsBusy, "Shinsengumi Next waits for original swipe");
                            view.SetPointerPosition(0, 0); view.SetPointerPressed(true);
                            view.SetPointerPosition(20, 0); view.SetPointerPressed(false);
                            Require(view.NativeSwipeRequested, "short swipe is rejected");
                            view.SetPointerPosition(-100, 0); view.SetPointerPressed(true);
                            view.SetPointerPosition(100, 0); view.SetPointerPressed(false);
                            Require(effect == 0x010006b9, "original EF action sound is emitted to host audio");
                            Require(!view.NativeSwipeRequested && view.IsBusy, "successful swipe waits for authored EF animation");
                            for (var frame = 0; frame < 600; frame++) view.Advance(1f / 60);
                            Require(!view.IsBusy, "EF animation reaches finite native boundary");
                        }
                        view.ClearHint();
                    }
                    Require(parent.childCount == 0, name + " disposal removes original layers");
                }
                Debug.Log("Dream P3 presentation contract passed: 60 native layouts, expressions, full-size textures, Heart, swipe, beard, native effect cue, disposal.");
            }
            finally { UnityEngine.Object.DestroyImmediate(canvas); }
        }

        private static void VerifyPictureReset(LovePlusDreamPresentation view)
        {
            view.MoveTo(32, -12, 20);
            Require(view.MovementState == 3 && view.IsBusy, "slide publishes movement state 3");
            for (var frame = 0; frame < 21; frame++) view.Advance(1f / 60);
            Require(view.MovementState == 0 && view.NativeContent.anchoredPosition == new Vector2(32, -12),
                "slide reaches the authored coordinates");
            var local = new Vector2(12, -18);
            void VerifyTouch()
            {
                var screen = RectTransformUtility.WorldToScreenPoint(null, view.NativeContent.TransformPoint(local));
                Require(view.TryScreenToNative(screen, out var point) && (point - local).sqrMagnitude < .001f,
                    "touch inversion uses the actual scene transform");
            }
            VerifyTouch();
            view.ResetPosition();
            Require(view.MovementState == 2, "picture reset publishes movement state 2");
            view.Advance(1f / 60);
            VerifyTouch();
            for (var frame = 0; frame < 20; frame++) view.Advance(1f / 60);
            Require(view.MovementState == 0 && view.NativeContent.anchoredPosition == Vector2.zero,
                "picture reset returns to the center of the portrait composition");
            VerifyTouch();
        }

        private static void VerifyLastLeafMouth(LovePlusDreamPresentation view, LovePlusDreamPaneImage mouth)
        {
            view.SetMouth(0);
            view.SetMouthPlaying(true);
            view.SetMouthShape(0, 2);
            Require(mouth.sprite.texture.name == "R_HV_Mouth01_02", "mouth shape 2 selects frame 5 of the original act");
            view.Advance(.5f);
            Require(mouth.sprite.texture.name == "R_HV_Mouth01_02", "voice sample is held between mouth updates");
            view.SetMouthShape(0, 0);
            Require(mouth.sprite.texture.name == "R_HV_Mouth01_01", "zero mouth shape selects the closed act");
            view.SetMouthPlaying(false);
        }
        private static void Require(bool value, string detail)
        {
            if (!value) throw new InvalidDataException("Dream P3 presentation: " + detail);
        }
    }
}
