using System;
using System.Collections.Generic;
using System.Reflection;
using LovePlus.Scenario;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    /// <summary>Controlled presentation fixtures; does not read or write player preferences/saves.</summary>
    public static class LovePlusHighDefinitionRefreshSmokeTest
    {
        private const string FixtureRoot = "Assets/Resources/__LovePlusHdRefreshFixture";
        private const string HdRoot = "Assets/Resources/LovePlusDemo/HighDefinition";
        private const string Name = "__LovePlusHdRefreshFixture";
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly List<string> CreatedAssets = new List<string>();
        private static int checks;

        public static void RunFromCommandLine()
        {
            try
            {
                Run();
                Debug.Log("LOVEPLUS_HD_REFRESH_OK checks=" + checks + " real_prefs_untouched=1 controlled_fixtures=1");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        public static void Run()
        {
            try
            {
                CreateTexture(FixtureRoot + "/Original.asset", 32, 24);
                CreateTexture(HdRoot + "/Backgrounds/" + Name + ".asset", 24, 48);
                CreateTexture(HdRoot + "/EventSprites/" + Name + ".asset", 24, 48);
                VerifyBackground();
                VerifyEventSprite();
                foreach (var size in new[] { new Vector2(240, 320), new Vector2(240, 534) })
                    VerifyGallery(size);
            }
            finally
            {
                foreach (var path in CreatedAssets) AssetDatabase.DeleteAsset(path);
                CreatedAssets.Clear();
            }
        }

        private static void VerifyBackground()
        {
            var host = new GameObject("HD background refresh fixture");
            var cameraHost = new GameObject("HD refresh camera", typeof(Camera));
            var rendererHost = new GameObject("HD refresh background", typeof(SpriteRenderer));
            try
            {
                var controller = host.AddComponent<LovePlusBackgroundPresentationController>();
                var camera = cameraHost.GetComponent<Camera>();
                camera.orthographic = true;
                var renderer = rendererHost.GetComponent<SpriteRenderer>();
                var resource = new LovePlusBackgroundResourceData { status = "static_jpeg", asset = Name + ".jpg",
                    unity_resource_path = "__LovePlusHdRefreshFixture/Original" };
                var resolution = (LovePlusBackgroundResolution)Activator.CreateInstance(typeof(LovePlusBackgroundResolution),
                    Private, null, new object[] { 0x123u, 0x21u, 0x40u, 17u, 6, "fixture", resource }, null);
                Set(controller, "worldCamera", camera);
                Set(controller, "spriteRenderer", renderer);
                SetProperty(controller, "Current", resolution);
                controller.SetBackgroundVibration(2);
                controller.AdvanceBackgroundVibration(.0625f);
                controller.SetBackgroundMovement(false);
                var vibration = controller.BackgroundVibrationOffset;
                var phase = Get<float>(controller, "backgroundVibrationPhaseMinutes");
                var movement = Get<bool>(controller, "backgroundMovementEnabled");
                renderer.enabled = false;
                for (var i = 0; i < 6; i++)
                {
                    var hd = i % 2 == 0;
                    controller.SetUseHighDefinitionAssets(hd);
                    Need(ReferenceEquals(controller.Current, resolution) && controller.Current.OptionMask == 0x21u,
                        "Background refresh reselected the native row/options.");
                    Need(controller.BackgroundVibrationPreset == 2 && controller.BackgroundVibrationOffset == vibration &&
                        Get<float>(controller, "backgroundVibrationPhaseMinutes") == phase &&
                        Get<bool>(controller, "backgroundMovementEnabled") == movement && !renderer.enabled,
                        "Background quality refresh reset motion, phase or visibility.");
                    Need(controller.IsUsingHighDefinitionAsset == hd && renderer.sprite != null,
                        "Background refresh did not select the expected quality.");
                }
                resource.asset = Name + "Missing.jpg";
                controller.SetUseHighDefinitionAssets(true);
                Need(!controller.IsUsingHighDefinitionAsset && renderer.sprite != null, "Missing HD background did not use original.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
                UnityEngine.Object.DestroyImmediate(cameraHost);
                UnityEngine.Object.DestroyImmediate(rendererHost);
            }
        }

        private static void VerifyEventSprite()
        {
            var canvas = new GameObject("HD event sprite fixture", typeof(RectTransform), typeof(Canvas));
            try
            {
                var controller = canvas.AddComponent<LovePlusEventSpritePresentationController>();
                controller.Initialize((RectTransform)canvas.transform, new LovePlusEventSpriteDocument());
                var resolution = (LovePlusEventSpriteResolution)Activator.CreateInstance(typeof(LovePlusEventSpriteResolution),
                    Private, null, new object[] {
                        new LovePlusEventSpriteRow { asset = Name + ".png", content_path = "fixture.png" },
                        0x123u, 2u, 0u, 0, false }, null);
                // The resolution keeps a source row; changing quality must never run lookup again.
                SetProperty(controller, "Current", resolution);
                var original = LovePlus.Content.LovePlusResources.Load<Sprite>("__LovePlusHdRefreshFixture/Original");
                var location = typeof(LovePlusEventSpritePresentationController).GetMethod("ResolveContentLocation", Private)
                    .Invoke(controller, new object[] { resolution });
                var key = (string)location.GetType().GetProperty("RequestUri").GetValue(location);
                Get<Dictionary<string, Sprite>>(controller, "spriteCache")[key] = original;
                var requested = 0; var changing = 0;
                controller.EventSpriteRequested += (a, b, c, d) => requested++;
                controller.EventSpriteChanging += () => changing++;
                var generation = Get<uint>(controller, "generation");
                // Keep the original cached fixture alive when swapping to HD: the
                // production controller owns and destroys cached loose PNGs.
                Get<Image>(controller, "image").sprite = original;
                for (var i = 0; i < 6; i++)
                {
                    var hd = i % 2 == 0;
                    if (!hd) Get<Dictionary<string, Sprite>>(controller, "spriteCache")[key] = original;
                    controller.SetUseHighDefinitionAssets(hd);
                    Need(ReferenceEquals(controller.Current, resolution) && requested == 0 && changing == 0 &&
                        Get<uint>(controller, "generation") == generation,
                        "CG quality refresh repeated a script command, dialogue hide or generation change.");
                    Need(controller.IsUsingHighDefinitionAsset == hd && controller.IsVisible,
                        "CG quality refresh blanked the current picture.");
                    // The cache owns loose textures, so avoid destroying this AssetDatabase fixture.
                    Set(controller, "currentSpriteKey", null);
                    Get<Dictionary<string, Sprite>>(controller, "spriteCache").Clear();
                }
                Set(controller, "loading", true);
                var ticket = controller.CreateWaitTicket();
                controller.SetUseHighDefinitionAssets(true);
                Need(controller.IsComplete(ticket), "A ready HD replacement did not complete the existing presentation wait.");
                Set(controller, "loading", true);
                ticket = controller.CreateWaitTicket();
                controller.SetUseHighDefinitionAssets(false);
                Need(!controller.IsComplete(ticket) && Get<uint>(controller, "generation") == generation,
                    "Quality fallback prematurely completed an original-file wait.");
                Set(controller, "loading", false);
                Need(controller.IsComplete(ticket), "Original-file wait was orphaned after quality fallback.");
            }
            finally { UnityEngine.Object.DestroyImmediate(canvas); }
        }

        private static void VerifyGallery(Vector2 size)
        {
            var root = new GameObject("HD gallery refresh fixture", typeof(RectTransform));
            try
            {
                ((RectTransform)root.transform).sizeDelta = size;
                var gallery = root.AddComponent<LovePlusEventGalleryUi>();
                SetProperty(gallery, "CurrentPage", LovePlusEventGalleryUi.Page.Slideshow);
                var viewport = LovePlusGalleryMenuStyle.Rect("CG Viewport", root.transform, Vector2.zero, Vector2.zero);
                viewport.anchorMin = Vector2.zero; viewport.anchorMax = Vector2.one;
                viewport.gameObject.AddComponent<Image>();
                var header = new GameObject("Gallery Header"); header.transform.SetParent(root.transform, false);
                var layer = Layer(viewport); var outgoing = Layer(viewport);
                var entry = new LovePlusSpecialGalleryEntry { textureName = Name, imageResourcePath = "__LovePlusHdRefreshFixture/Original",
                    displayWidth = 32, displayHeight = 24, sourceWidth = 32, sourceHeight = 24 };
                var texture = LovePlus.Content.LovePlusResources.Load<Texture2D>(entry.FullResourcePath);
                var viewer = layer.GetComponent<LovePlusGalleryImageViewport>();
                viewer.Configure(texture, new Rect(0, 0, 1, 1), new Vector2(32, 24));
                viewer.ApplyGesture(Vector2.zero, new Vector2(8, 5), 2);
                var transition = layer.gameObject.AddComponent<CanvasGroup>(); transition.alpha = .4f;
                var options = LovePlusGalleryMenuStyle.Rect("Slideshow Options", root.transform, Vector2.zero, Vector2.one);
                Set(gallery, "cgViewport", viewport); Set(gallery, "cgHeader", header);
                Set(gallery, "activeCgLayer", layer.gameObject); Set(gallery, "outgoingCgLayer", outgoing.gameObject);
                Set(gallery, "displayedCg", entry); Set(gallery, "outgoingCg", entry); Set(gallery, "viewedCg", entry);
                Set(gallery, "cgTexture", texture); Set(gallery, "outgoingCgTexture", texture);
                Set(gallery, "cgTransition", transition); Set(gallery, "transitionElapsed", .28f);
                Set(gallery, "optionsPanel", options); Set(gallery, "slideIndex", 3); Set(gallery, "slideElapsed", 7f);
                var saved = 0; Set(gallery, "saveSpecial", new Action(() => saved++));
                for (var i = 0; i < 6; i++)
                {
                    var hd = i % 2 == 0;
                    gallery.SetUseHighDefinitionCg(hd);
                    Need(Get<GameObject>(gallery, "activeCgLayer") == layer.gameObject && Get<GameObject>(gallery, "outgoingCgLayer") == outgoing.gameObject &&
                        viewer.Zoom == 2 && gallery.SlideshowTransitionProgress == .4f && Get<float>(gallery, "transitionElapsed") == .28f,
                        "Gallery quality refresh rebuilt layers or reset zoom/crossfade.");
                    Need(gallery.SlideIndex == 3 && Get<float>(gallery, "slideElapsed") == 7 && gallery.SlideshowOptionsVisible && saved == 0 &&
                        ReferenceEquals(gallery.ViewedCg, entry), "Gallery quality refresh changed selection, timer, options or read history.");
                    Need(gallery.IsUsingHighDefinitionCg == hd && header.activeSelf == !hd,
                        "Gallery quality fallback/presentation variant was not applied.");
                }
                entry.textureName += "Missing";
                gallery.SetUseHighDefinitionCg(true);
                Need(!gallery.IsUsingHighDefinitionCg && viewer.Zoom == 2, "Gallery missing HD did not preserve original view.");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        private static RectTransform Layer(RectTransform parent)
        {
            var layer = LovePlusGalleryMenuStyle.Rect("CG Layer", parent, Vector2.zero, Vector2.zero);
            layer.anchorMin = Vector2.zero; layer.anchorMax = Vector2.one;
            layer.gameObject.AddComponent<Image>();
            layer.gameObject.AddComponent<LovePlusGalleryImageViewport>();
            return layer;
        }

        private static void CreateTexture(string path, int width, int height)
        {
            if (AssetDatabase.LoadMainAssetAtPath(path) != null) throw new InvalidOperationException("Fixture path already exists: " + path);
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
            AssetDatabase.Refresh();
            var texture = new Texture2D(width, height) { name = Name };
            AssetDatabase.CreateAsset(texture, path);
            CreatedAssets.Add(path);
            var sprite = Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(.5f, .5f), 100);
            AssetDatabase.AddObjectToAsset(sprite, texture);
            AssetDatabase.SaveAssets();
        }

        private static T Get<T>(object target, string field) => (T)target.GetType().GetField(field, Private).GetValue(target);
        private static void Set(object target, string field, object value) => target.GetType().GetField(field, Private).SetValue(target, value);
        private static void SetProperty(object target, string property, object value) => target.GetType().GetProperty(property).SetValue(target, value);
        private static void Need(bool condition, string message) { checks++; if (!condition) throw new InvalidOperationException(message); }
    }
}
