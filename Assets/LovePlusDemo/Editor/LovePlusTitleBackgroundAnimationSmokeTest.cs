using System;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.UiAnimation;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    /// <summary>Exercises the production Title hierarchy against original pane tracks.</summary>
    public static class LovePlusTitleBackgroundAnimationSmokeTest
    {
        private static int checks;

        public static void RunFromCommandLine()
        {
            try
            {
                RunAll();
                Debug.Log("LOVEPLUS_TITLE_BACKGROUND_CHANNELS_OK: checks=" + checks);
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogError("LOVEPLUS_TITLE_BACKGROUND_CHANNELS_FAILED: " + exception);
                EditorApplication.Exit(1);
            }
        }

        public static void RunAll()
        {
            checks = 0;
            var pack = JsonConvert.DeserializeObject<LovePlusTitlePresentationPack>(File.ReadAllText(
                "unity-assets/content/LovePlusDemo/Runtime/title_presentation_pack_v1.json"));
            var host = new GameObject("Title background channel fixture");
            host.SetActive(false);
            var bootstrap = host.AddComponent<LovePlusDemoBootstrap>();
            var parent = new GameObject("Title merged viewport", typeof(RectTransform));
            try
            {
                var build = typeof(LovePlusDemoBootstrap).GetMethod(
                    "CreateOriginalTitleBackgroundVariantVisual", BindingFlags.NonPublic | BindingFlags.Instance);
                foreach (var asset in pack.backgrounds)
                {
                    var arguments = new object[] { asset, parent.transform, "BG" + asset.variant, null };
                    var player = (LovePlusBclanPanePlayer)build.Invoke(bootstrap, arguments);
                    var root = (GameObject)arguments[3];
                    var panes = root.GetComponentsInChildren<RectTransform>(true)
                        .ToDictionary(rect => rect.name, StringComparer.Ordinal);
                    player.Play(asset.animation, true);
                    // Frame 160 is inside BG09's visible interval, after its
                    // original parent-alpha keys have reduced the group to100.
                    foreach (var frame in new[] { 0f, 45f, 135f, 151f, 160f, asset.animation.sections.pai1.frame_size - 1f }
                                 .Select(value => Mathf.Min(value, asset.animation.sections.pai1.frame_size - 1f)).Distinct())
                    {
                        Sample(player, frame);
                        foreach (var entry in asset.animation.sections.pai1.entries)
                        {
                            var rect = panes[entry.name];
                            foreach (var tag in entry.tags)
                            foreach (var channel in tag.entries)
                            {
                                if (channel.keyframes == null || channel.keyframes.Length == 0) continue;
                                var expected = LovePlusUiAnimationEvaluator.Evaluate(channel, frame);
                                var context = $"BG{asset.variant:00}/{entry.name}/{tag.tag}/{channel.target_name}@{frame}";
                                if (tag.tag == "CLVC" && channel.target_name == "PaneAlpha" && rect.GetComponent<Image>() == null)
                                {
                                    var group = rect.GetComponent<CanvasGroup>();
                                    Require(group != null, context + " has no parent-alpha binding.");
                                    Near(group.alpha, expected / 255f, context);
                                }
                                else if (tag.tag == "CLVI")
                                    Require(rect.gameObject.activeSelf == (expected >= .5f), context + " visibility mismatch.");
                                else if (tag.tag == "CLPA")
                                {
                                    if (channel.target_name == "TranslateX") Near(rect.anchoredPosition.x, expected, context);
                                    if (channel.target_name == "TranslateY") Near(rect.anchoredPosition.y, expected, context);
                                    if (channel.target_name == "SizeX") Near(rect.sizeDelta.x, expected, context);
                                    if (channel.target_name == "SizeY") Near(rect.sizeDelta.y, expected, context);
                                }
                                else if (tag.tag == "CLTP")
                                {
                                    var texture = asset.animation.sections.pai1.textures[Mathf.RoundToInt(expected)];
                                    var image = rect.GetComponent<Image>();
                                    Require(image != null && image.sprite != null &&
                                        image.sprite.name == Path.GetFileNameWithoutExtension(texture), context + " texture mismatch.");
                                }
                            }
                        }
                    }
                    if (asset.variant == 12)
                    {
                        Sample(player, 0);
                        // Original constant four-corner colour is141/243/254,
                        // replacing the authored colour rather than multiplying it twice.
                        AssertMeshColor(panes["Pic_bg_12_02_03"].GetComponent<LovePlusVertexColorImage>(),
                            new Color32(141, 243, 254, 255));
                    }
                    foreach (var pane in asset.layout.panes)
                    {
                        var rect = panes[pane.name];
                        Near(rect.pivot.x, pane.origin_x == "Left" ? 0 : pane.origin_x == "Right" ? 1 : .5f,
                            pane.name + " BCLYT horizontal origin");
                        Near(rect.pivot.y, pane.origin_y == "Up" ? 1 : pane.origin_y == "Down" ? 0 : .5f,
                            pane.name + " BCLYT vertical origin");
                    }
                    UnityEngine.Object.DestroyImmediate(root);
                }
                Debug.Log("LOVEPLUS_TITLE_BACKGROUND_CHANNELS_OK: checks=" + checks + " variants=8");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
                UnityEngine.Object.DestroyImmediate(parent);
            }
        }

        private static void AssertMeshColor(LovePlusVertexColorImage image, Color32 expected)
        {
            using var vertices = new VertexHelper();
            typeof(LovePlusVertexColorImage).GetMethod("OnPopulateMesh", BindingFlags.NonPublic | BindingFlags.Instance,
                    null, new[] { typeof(VertexHelper) }, null)
                .Invoke(image, new object[] { vertices });
            Require(vertices.currentVertCount >= 4, "BG12 colour check needs a real image quad.");
            for (var index = 0; index < vertices.currentVertCount; index++)
            {
                var vertex = new UIVertex();
                vertices.PopulateUIVertex(ref vertex, index);
                Near(vertex.color.r, expected.r, "BG12 mesh red", 1);
                Near(vertex.color.g, expected.g, "BG12 mesh green", 1);
                Near(vertex.color.b, expected.b, "BG12 mesh blue", 1);
                Near(vertex.color.a, expected.a, "BG12 mesh alpha", 1);
            }
        }

        private static void Sample(LovePlusBclanPanePlayer player, float frame) =>
            typeof(LovePlusBclanPanePlayer).GetMethod("Sample", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(player, new object[] { frame });

        private static void Near(float actual, float expected, string context, float tolerance = .002f) =>
            Require(Mathf.Abs(actual - expected) <= tolerance, $"{context}: expected {expected}, got {actual}.");

        private static void Require(bool condition, string message)
        {
            checks++;
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
