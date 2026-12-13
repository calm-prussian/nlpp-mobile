using System;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusHighDefinitionAssetsSmokeTest
    {
        [MenuItem("LovePlus/Verify High Definition Assets")]
        public static void RunFromMenu()
        {
            RunAll();
            EditorUtility.DisplayDialog(
                "LovePlus",
                "High-definition asset switching passed.",
                "OK");
        }

        public static void RunFromCommandLine()
        {
            try
            {
                RunAll();
                Debug.Log("LOVEPLUS_HIGH_DEFINITION_ASSETS_OK");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        public static void ValidateEventSpriteLayoutFromCommandLine()
        {
            try
            {
                ValidateEventSpriteLayout();
                Debug.Log("LOVEPLUS_HD_EVENT_SPRITE_LAYOUT_OK");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        private static void RunAll()
        {
            GameObject cameraObject = null;
            GameObject backgroundHost = null;
            GameObject canvasObject = null;
            GameObject eventHost = null;
            try
            {
                var backgroundSprites = LovePlus.Content.LovePlusResources.LoadAll<Sprite>(
                    "LovePlusDemo/HighDefinition/Backgrounds");
                Require(
                    backgroundSprites.Length == 1310,
                    "expected 1310 HD backgrounds but found " +
                    backgroundSprites.Length);
                Require(
                    backgroundSprites.Select(sprite => sprite.name).Distinct().Count() == 1310,
                    "HD background names are not unique");
                Require(
                    backgroundSprites.Count(sprite => sprite.name.StartsWith("bg_")) == 60,
                    "expected 60 bg_* HD backgrounds");
                Require(
                    backgroundSprites.Count(sprite => sprite.name.StartsWith("bs_")) == 1250,
                    "expected 1250 bs_* HD backgrounds");
                foreach (var sprite in backgroundSprites)
                {
                    Require(
                        sprite.texture.width == 941 &&
                        sprite.texture.height == 1672,
                        "HD background has the wrong dimensions: " + sprite.name);
                }

                var eventSprites = LovePlus.Content.LovePlusResources.LoadAll<Sprite>(
                    "LovePlusDemo/HighDefinition/EventSprites");
                Require(
                    eventSprites.Length == 494,
                    "expected 494 HD event CGs but found " +
                    eventSprites.Length);
                Require(
                    eventSprites.Select(sprite => sprite.name).Distinct().Count() == 494,
                    "HD event CG names are not unique");
                foreach (var sprite in eventSprites)
                {
                    Require(
                        sprite.texture.width == 941 &&
                        sprite.texture.height == 1672,
                        "HD event CG has the wrong dimensions: " + sprite.name);
                }

                var batchAssets = new[]
                {
                    "LovePlusDemo/HighDefinition/Backgrounds/bg_0000_00",
                    "LovePlusDemo/HighDefinition/Backgrounds/bg_0002_33",
                    "LovePlusDemo/HighDefinition/Backgrounds/bg_0022_30",
                    "LovePlusDemo/HighDefinition/Backgrounds/bs_0000_00_01",
                    "LovePlusDemo/HighDefinition/Backgrounds/bs_0000_12_00",
                    "LovePlusDemo/HighDefinition/Backgrounds/bs_0004_91_00",
                    "LovePlusDemo/HighDefinition/Backgrounds/bs_0022_91_00",
                    "LovePlusDemo/HighDefinition/Backgrounds/bs_0050_32_00",
                    "LovePlusDemo/HighDefinition/Backgrounds/bs_0087_92_00",
                    "LovePlusDemo/HighDefinition/Backgrounds/bs_0120_92_00",
                    "LovePlusDemo/HighDefinition/Backgrounds/bs_0000_10_00",
                    "LovePlusDemo/HighDefinition/Backgrounds/bs_0001_00_00",
                    "LovePlusDemo/HighDefinition/Backgrounds/bs_0050_20_00",
                    "LovePlusDemo/HighDefinition/Backgrounds/bs_8010_00_01",
                    "LovePlusDemo/HighDefinition/Backgrounds/bs_8090_20_00",
                    "LovePlusDemo/HighDefinition/EventSprites/t000_104a",
                    "LovePlusDemo/HighDefinition/EventSprites/k000_004a",
                    "LovePlusDemo/HighDefinition/EventSprites/a000_004a"
                };
                foreach (var resourcePath in batchAssets)
                {
                    var sprite = LovePlus.Content.LovePlusResources.Load<Sprite>(resourcePath);
                    Require(
                        sprite != null &&
                        sprite.texture.width == 941 &&
                        sprite.texture.height == 1672,
                        "batch asset is missing or has the wrong dimensions: " +
                        resourcePath);
                }

                cameraObject = new GameObject("HD Test Camera", typeof(Camera));
                var camera = cameraObject.GetComponent<Camera>();
                camera.orthographic = true;
                camera.orthographicSize = 5f;
                camera.pixelRect = new Rect(0f, 0f, 1080f, 1920f);

                var backgroundAsset = LovePlus.Content.LovePlusResources.Load<TextAsset>(
                    "LovePlusDemo/Runtime/unity_backgrounds_v1");
                Require(backgroundAsset != null, "background database is staged");
                backgroundHost = new GameObject("HD Background Test Host");
                var background = backgroundHost.AddComponent<
                    LovePlusBackgroundPresentationController>();
                background.Initialize(
                    camera,
                    LovePlusBackgroundDocument.FromJson(backgroundAsset.text));

                background.SetUseHighDefinitionAssets(true);
                background.SetBackground(10027u, 0u);
                var renderer = cameraObject.GetComponentsInChildren<SpriteRenderer>(true)
                    .Single(value => value.name == "Recovered LovePlus Background");
                Require(
                    background.IsUsingHighDefinitionAsset &&
                    renderer.sprite.name == "bs_0000_00_00" &&
                    Quaternion.Angle(
                        renderer.transform.localRotation,
                        Quaternion.identity) < 0.01f,
                    "HD background is not loaded upright");

                background.SetUseHighDefinitionAssets(false);
                Require(
                    !background.IsUsingHighDefinitionAsset &&
                    Quaternion.Angle(
                        renderer.transform.localRotation,
                        Quaternion.Euler(
                            0f,
                            0f,
                            LovePlusBackgroundPresentationController
                                .SourceRotationDegrees)) < 0.01f,
                    "disabling HD assets does not restore the rotated original");

                var eventAsset = LovePlus.Content.LovePlusResources.Load<TextAsset>(
                    "LovePlusDemo/Runtime/unity_event_sprites_v1");
                Require(eventAsset != null, "event sprite database is staged");
                canvasObject = new GameObject(
                    "HD Event Test Canvas",
                    typeof(RectTransform),
                    typeof(Canvas));
                eventHost = new GameObject("HD Event Test Host");
                var eventSprite = eventHost.AddComponent<
                    LovePlusEventSpritePresentationController>();
                eventSprite.Initialize(
                    (RectTransform)canvasObject.transform,
                    LovePlusEventSpriteDocument.FromJson(eventAsset.text));
                eventSprite.SetUseHighDefinitionAssets(true);
                eventSprite.StartEventSprite(0u, 0u, true);
                var image = canvasObject.GetComponentsInChildren<Image>(true)
                    .Single(value => value.name == "Event Sprite Image");
                var aspect = image.GetComponent<AspectRatioFitter>();
                Require(
                    eventSprite.IsUsingHighDefinitionAsset &&
                    image.sprite != null && image.sprite.name == "t000_004a" &&
                    !image.preserveAspect &&
                    aspect != null &&
                    aspect.aspectMode == AspectRatioFitter.AspectMode.EnvelopeParent &&
                    Mathf.Approximately(
                        aspect.aspectRatio,
                        image.sprite.rect.width / image.sprite.rect.height),
                    "HD heroine CG does not fill the viewport at its original aspect ratio");
            }
            finally
            {
                if (eventHost != null) UnityEngine.Object.DestroyImmediate(eventHost);
                if (canvasObject != null) UnityEngine.Object.DestroyImmediate(canvasObject);
                if (backgroundHost != null) UnityEngine.Object.DestroyImmediate(backgroundHost);
                if (cameraObject != null) UnityEngine.Object.DestroyImmediate(cameraObject);
            }
        }

        private static void ValidateEventSpriteLayout()
        {
            GameObject viewportObject = null;
            GameObject eventHost = null;
            try
            {
                var eventAsset = LovePlus.Content.LovePlusResources.Load<TextAsset>(
                    "LovePlusDemo/Runtime/unity_event_sprites_v1");
                Require(eventAsset != null, "event sprite database is staged");
                viewportObject = new GameObject(
                    "HD Event Layout Test Viewport",
                    typeof(RectTransform));
                var viewport = (RectTransform)viewportObject.transform;
                viewport.sizeDelta = new Vector2(360f, 800f);
                eventHost = new GameObject("HD Event Layout Test Host");
                var eventSprite = eventHost.AddComponent<
                    LovePlusEventSpritePresentationController>();
                eventSprite.Initialize(
                    viewport,
                    LovePlusEventSpriteDocument.FromJson(eventAsset.text));
                eventSprite.SetUseHighDefinitionAssets(true);
                eventSprite.StartEventSprite(0u, 0u, true);
                var image = viewportObject.GetComponentsInChildren<Image>(true)
                    .Single(value => value.name == "Event Sprite Image");
                var aspect = image.GetComponent<AspectRatioFitter>();
                Require(
                    eventSprite.IsUsingHighDefinitionAsset &&
                    image.sprite != null &&
                    !image.preserveAspect &&
                    aspect != null &&
                    aspect.aspectMode == AspectRatioFitter.AspectMode.EnvelopeParent &&
                    Mathf.Approximately(
                        aspect.aspectRatio,
                        image.sprite.rect.width / image.sprite.rect.height),
                    "HD event sprite does not use the full-screen cover layout");
                LayoutRebuilder.ForceRebuildLayoutImmediate(viewport);
                Require(
                    image.rectTransform.rect.width >= viewport.rect.width &&
                    image.rectTransform.rect.height >= viewport.rect.height,
                    "HD event sprite does not cover the complete viewport");

                var configureLayout = typeof(
                    LovePlusEventSpritePresentationController).GetMethod(
                    "ConfigureImageLayout",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                Require(configureLayout != null, "event sprite layout helper is missing");
                // Native 240x320 CG content must also cover a tall phone,
                // including when HD is disabled or its replacement is missing.
                var texture = new Texture2D(240, 320);
                var original = Sprite.Create(texture, new Rect(0, 0, 240, 320), new Vector2(.5f, .5f));
                try
                {
                    foreach (var size in new[] { new Vector2(240, 320), new Vector2(360, 800), new Vector2(1216, 2688) })
                    {
                        viewport.sizeDelta = size;
                        image.sprite = original;
                        configureLayout.Invoke(eventSprite, new object[] { original });
                        LayoutRebuilder.ForceRebuildLayoutImmediate(viewport);
                        var bounds = image.rectTransform.rect;
                        Require(!image.preserveAspect && aspect.aspectMode == AspectRatioFitter.AspectMode.EnvelopeParent &&
                            bounds.width + .01f >= viewport.rect.width && bounds.height + .01f >= viewport.rect.height &&
                            Mathf.Abs(bounds.width / bounds.height - .75f) < .001f,
                            $"original CG covers all screen ratios without stretching: viewport={viewport.rect}, image={bounds}, aspect={aspect.aspectRatio}, mode={aspect.aspectMode}, preserve={image.preserveAspect}");
                    }
                }
                finally
                {
                    image.sprite = null;
                    UnityEngine.Object.DestroyImmediate(original);
                    UnityEngine.Object.DestroyImmediate(texture);
                }
                ValidateFullScreenArtworkParent();
            }
            finally
            {
                if (eventHost != null)
                {
                    UnityEngine.Object.DestroyImmediate(eventHost);
                }
                if (viewportObject != null)
                {
                    UnityEngine.Object.DestroyImmediate(viewportObject);
                }
            }
        }

        private static void ValidateFullScreenArtworkParent()
        {
            var host = new GameObject("Fullscreen CG bootstrap test");
            host.SetActive(false);
            Canvas canvas = null;
            try
            {
                var bootstrap = host.AddComponent<LovePlusDemoBootstrap>();
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                typeof(LovePlusDemoBootstrap).GetMethod("CreateCanvas", flags).Invoke(bootstrap, null);
                canvas = (Canvas)typeof(LovePlusDemoBootstrap).GetField("canvas", flags).GetValue(bootstrap);
                var artwork = (RectTransform)typeof(LovePlusDemoBootstrap).GetField("scenarioArtworkRoot", flags).GetValue(bootstrap);
                var safe = (RectTransform)typeof(LovePlusDemoBootstrap).GetField("safeAreaRoot", flags).GetValue(bootstrap);
                var backdrop = (GameObject)typeof(LovePlusDemoBootstrap).GetField("fullBleedBackdrop", flags).GetValue(bootstrap);
                safe.GetComponent<LovePlusSafeArea>().enabled = false;
                // Simulate both a top cutout and a bottom gesture area.
                safe.anchorMin = new Vector2(0, .04f);
                safe.anchorMax = new Vector2(1, .96f);
                Canvas.ForceUpdateCanvases();
                Require(artwork.parent == canvas.transform && artwork.anchorMin == Vector2.zero &&
                    artwork.anchorMax == Vector2.one && artwork.offsetMin == Vector2.zero && artwork.offsetMax == Vector2.zero,
                    "CG artwork ignores safe-area insets");
                Require(artwork.GetSiblingIndex() > backdrop.transform.GetSiblingIndex() &&
                    artwork.GetSiblingIndex() < safe.GetSiblingIndex(), "CG covers the backdrop while controls remain above it");
            }
            finally
            {
                if (canvas != null) UnityEngine.Object.DestroyImmediate(canvas.gameObject);
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        private static void Require(bool condition, string label)
        {
            if (!condition)
            {
                throw new InvalidOperationException(
                    "High-definition asset smoke failed: " + label);
            }
        }
    }
}
