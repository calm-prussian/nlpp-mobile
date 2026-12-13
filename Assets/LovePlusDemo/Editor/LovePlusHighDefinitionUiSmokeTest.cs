using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusHighDefinitionUiSmokeTest
    {
        [Serializable]
        private sealed class Catalog { public LovePlusHighDefinitionUi.Entry[] entries; }

        public static void RunFromCommandLine()
        {
            try
            {
                RunAll();
                Debug.Log("LOVEPLUS_HD_UI_OK: original layout, UV crop and fallback preserved");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        [MenuItem("LovePlus/Verify High Definition UI")]
        public static void RunAll()
        {
            var enabled = LovePlusHighDefinitionUi.Enabled;
            var host = new GameObject("HD UI Test", typeof(RectTransform));
            var rawHost = new GameObject("HD Raw UI Test", typeof(RectTransform));
            try
            {
                var json = LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/HighDefinition/UI/catalog");
                Require(json != null, "catalog missing");
                var catalog = JsonUtility.FromJson<Catalog>(json.text);
                Require(catalog.entries.Length >= 46 && catalog.entries.Select(x => x.resource).Distinct().Count() == catalog.entries.Length,
                    "HD catalog is incomplete or contains duplicate identities");
                foreach (var home in new[] { "HomeAction/AcInfo_01_Plate01", "HomeAction/Scd_Acticon_L_38_00",
                    "HomeAction/Scd_Acticon_L_02_00", "Myroom/main_icon_love_RGBA4", "ScenarioHud/ClockInfo/main_left_underflame" })
                    Require(catalog.entries.Any(x => x.resource == "LovePlusDemo/UI/" + home), "Home HD mapping missing: " + home);
                ValidateVisibleLandmarks(catalog);
                var image = host.AddComponent<LovePlusHighDefinitionUiImage>();
                image.preserveAspect = true;
                image.rectTransform.sizeDelta = new Vector2(100f, 30f);
                image.rectTransform.anchoredPosition = new Vector2(12f, 18f);
                foreach (var entry in catalog.entries)
                {
                    Require(!entry.resource.Contains("Opt_Scn_BG"), "excluded panel is present");
                    LovePlusHighDefinitionUi.SetEnabled(true);
                    if (entry.resource.StartsWith("LovePlusDemo/TownMap/", StringComparison.Ordinal))
                    {
                        var surface = LovePlus.Content.LovePlusResources.Load<Texture2D>(entry.resource);
                        Require(surface != null && LovePlusHighDefinitionUi.Resolve(surface)?.Texture != null,
                            "Map background mapping is missing: " + entry.resource);
                        continue;
                    }
                    var sprite = LovePlus.Content.LovePlusResources.Load<Sprite>(entry.resource);
                    Require(sprite != null, "source missing: " + entry.resource);
                    image.sprite = sprite;
                    var resolved = LovePlusHighDefinitionUi.Resolve(sprite.texture);
                    Require(resolved != null, "HD missing: " + entry.highDefinition);
                    Require(image.mainTexture == resolved.Texture, "image did not switch");
                    Require(image.sprite == sprite && image.preserveAspect &&
                        image.rectTransform.sizeDelta == new Vector2(100f, 30f) &&
                        image.rectTransform.anchoredPosition == new Vector2(12f, 18f),
                        "sprite/layout mutated");
                    Require(Vector2.Distance(LovePlusHighDefinitionUi.MapUv(entry.sourceBounds.min, entry),
                        entry.targetBounds.min) < 0.0001f, "content minimum misaligned");
                    Require(Vector2.Distance(LovePlusHighDefinitionUi.MapUv(entry.sourceBounds.max, entry),
                        entry.targetBounds.max) < 0.0001f, "content maximum misaligned");
                    ValidateMesh(entry);
                    LovePlusHighDefinitionUi.SetEnabled(false);
                    Require(image.mainTexture == sprite.texture && image.sprite == sprite,
                        "original fallback failed");
                }
                LovePlusHighDefinitionUi.SetEnabled(true);
                var untouched = LovePlus.Content.LovePlusResources.Load<Sprite>("LovePlusDemo/UI/Option/Opt_Scn_BG");
                image.sprite = untouched;
                Require(image.mainTexture == untouched.texture, "excluded image changed");

                var raw = rawHost.AddComponent<LovePlusHighDefinitionUiRawImage>();
                raw.texture = LovePlus.Content.LovePlusResources.Load<Texture2D>("LovePlusDemo/UI/Startup/KONAMI_CI_240X400");
                var original = raw.texture;
                var crop = new Rect(0.5f / 256f, 112.5f / 512f, 239f / 256f, 399f / 512f);
                raw.uvRect = crop;
                Require(raw.mainTexture != original && raw.texture == original && raw.uvRect == crop,
                    "startup crop or source changed");
                LovePlusHighDefinitionUi.SetEnabled(false);
                Require(raw.mainTexture == original, "startup fallback failed");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
                UnityEngine.Object.DestroyImmediate(rawHost);
                LovePlusHighDefinitionUi.SetEnabled(enabled);
            }
        }

        private static void ValidateMesh(LovePlusHighDefinitionUi.Entry entry)
        {
            using (var mesh = new VertexHelper())
            {
                var vertices = new UIVertex[4];
                for (var i = 0; i < 4; i++) vertices[i] = UIVertex.simpleVert;
                vertices[0].uv0 = new Vector2(0f, 0f);
                vertices[1].uv0 = new Vector2(0f, 1f);
                vertices[2].uv0 = new Vector2(1f, 1f);
                vertices[3].uv0 = new Vector2(1f, 0f);
                for (var i = 0; i < 4; i++) vertices[i].position = vertices[i].uv0;
                mesh.AddUIVertexQuad(vertices);
                LovePlusHighDefinitionUi.Remap(mesh, entry);
                Require(mesh.currentVertCount > 0, "empty remapped mesh");
                var v = UIVertex.simpleVert;
                for (var i = 0; i < mesh.currentVertCount; i++)
                {
                    mesh.PopulateUIVertex(ref v, i);
                    Require(v.uv0.x >= -0.0001f && v.uv0.x <= 1.0001f &&
                        v.uv0.y >= -0.0001f && v.uv0.y <= 1.0001f &&
                        v.position.x >= -0.0001f && v.position.x <= 1.0001f &&
                        v.position.y >= -0.0001f && v.position.y <= 1.0001f,
                        "UV clipping escaped original quad");
                }
            }
        }

        // Measure the actual artwork, not just the mapping's own bounds: opaque
        // padding and multi-region textures made those self-consistency checks pass.
        private static void ValidateVisibleLandmarks(Catalog catalog)
        {
            foreach (var entry in catalog.entries)
            {
                var plus = entry.resource.EndsWith("/Title_Logo01_05");
                var startup = entry.resource.EndsWith("/KONAMI_CI_240X400") ||
                    entry.resource.EndsWith("/ProductionLogo_240X320");
                if (!plus && !startup) continue;
                var source = ReadLandmark(entry.resource, plus, true, out var sourceSize);
                var target = ReadLandmark(entry.highDefinition, plus, false, out _);
                var bounds = entry.sourceBounds;
                var hdBounds = entry.targetBounds;
                var projected = new Rect(
                    bounds.x + (target.x - hdBounds.x) * bounds.width / hdBounds.width,
                    bounds.y + (target.y - hdBounds.y) * bounds.height / hdBounds.height,
                    target.width * bounds.width / hdBounds.width,
                    target.height * bounds.height / hdBounds.height);
                var error = Vector2.Max(
                    Vector2.Scale(projected.min - source.min, sourceSize),
                    Vector2.Scale(projected.max - source.max, sourceSize));
                var minError = Vector2.Min(
                    Vector2.Scale(projected.min - source.min, sourceSize),
                    Vector2.Scale(projected.max - source.max, sourceSize));
                Require(error.x <= 1f && error.y <= 1f && minError.x >= -1f && minError.y >= -1f,
                    $"visible landmark shifted/scaled: {entry.resource}; " +
                    $"expected={source}, projected={projected} (normalized original texture)");
                if (startup)
                {
                    var height = entry.resource.Contains("KONAMI") ? 400f : 320f;
                    Require(projected.yMin >= (512f - height) / 512f && projected.yMax <= 1f,
                        "startup artwork clipped by original authored-area UV");
                }
            }
        }

        private static Rect ReadLandmark(string resource, bool plus, bool original, out Vector2 size)
        {
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                var path = AssetDatabase.GetAssetPath(LovePlus.Content.LovePlusResources.Load<Texture2D>(resource));
                Require(texture.LoadImage(File.ReadAllBytes(path)),
                    "cannot decode landmark PNG: " + resource);
                size = new Vector2(texture.width, texture.height);
                var pixels = texture.GetPixels32();
                var minX = texture.width;
                var minY = texture.height;
                var maxX = -1;
                var maxY = -1;
                for (var y = 0; y < texture.height; y++)
                for (var x = 0; x < texture.width; x++)
                {
                    // Original 88x56 atlas: plus is in the lower-right 40x40;
                    // the separate top text is not part of this glyph.
                    if (plus && original && (x < 48 || y >= 40)) continue;
                    var pixel = pixels[y * texture.width + x];
                    if (pixel.a < 128) continue;
                    if (!plus)
                    {
                        var low = Mathf.Min(pixel.r, Mathf.Min(pixel.g, pixel.b));
                        var high = Mathf.Max(pixel.r, Mathf.Max(pixel.g, pixel.b));
                        if (low >= 180 || high - low <= 50) continue;
                    }
                    minX = Mathf.Min(minX, x);
                    minY = Mathf.Min(minY, y);
                    maxX = Mathf.Max(maxX, x);
                    maxY = Mathf.Max(maxY, y);
                }
                Require(maxX >= minX && maxY >= minY, "empty landmark: " + resource);
                return new Rect(minX / size.x, minY / size.y,
                    (maxX + 1 - minX) / size.x, (maxY + 1 - minY) / size.y);
            }
            finally { UnityEngine.Object.DestroyImmediate(texture); }
        }

        // Run without -nographics. These snapshots exercise the real Image /
        // RawImage mesh and importer, in addition to the PNG landmark contract.
        public static void RunVisualFromCommandLine()
        {
            try
            {
                RunAll();
                RenderPair("Startup/KONAMI_CI_240X400", 240, 400, false);
                RenderPair("Startup/ProductionLogo_240X320", 240, 320, false);
                RenderPair("Title/Title_Logo01_05", 88, 56, true);
                Debug.Log("LOVEPLUS_HD_UI_VISUAL_OK: original/HD landmark edges within one logical pixel");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        private static void RenderPair(string resource, int width, int height, bool plus)
        {
            const int scale = 4;
            var previousEnabled = LovePlusHighDefinitionUi.Enabled;
            var previousTarget = RenderTexture.active;
            var cameraHost = new GameObject("HD UI comparison camera");
            var canvasHost = new GameObject("HD UI comparison canvas", typeof(RectTransform));
            var target = new RenderTexture(width * scale, height * scale, 24);
            var capture = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            try
            {
                var camera = cameraHost.AddComponent<Camera>();
                camera.transform.position = new Vector3(0, 0, -10);
                camera.orthographic = true;
                camera.orthographicSize = height / 2f;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.white;
                camera.cullingMask = 1 << 30;
                camera.targetTexture = target;
                var canvas = canvasHost.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace;
                canvas.worldCamera = camera;
                canvasHost.layer = 30;
                ((RectTransform)canvasHost.transform).sizeDelta = new Vector2(width, height);
                var imageHost = new GameObject("Landmark", typeof(RectTransform));
                imageHost.layer = 30;
                imageHost.transform.SetParent(canvasHost.transform, false);
                var rect = (RectTransform)imageHost.transform;
                rect.sizeDelta = new Vector2(width, height);
                if (plus)
                {
                    var image = imageHost.AddComponent<LovePlusHighDefinitionUiImage>();
                    image.sprite = LovePlus.Content.LovePlusResources.Load<Sprite>("LovePlusDemo/UI/" + resource);
                    image.color = new Color32(0, 151, 224, 255);
                }
                else
                {
                    var raw = imageHost.AddComponent<LovePlusHighDefinitionUiRawImage>();
                    raw.texture = LovePlus.Content.LovePlusResources.Load<Texture2D>("LovePlusDemo/UI/" + resource);
                    raw.uvRect = new Rect(.5f / 256f, (512f - height + .5f) / 512f,
                        (width - 1f) / 256f, (height - 1f) / 512f);
                }
                var original = new RectInt();
                var output = "Builds/Validation/hd-ui-layout";
                Directory.CreateDirectory(output);
                for (var pass = 0; pass < 2; pass++)
                {
                    LovePlusHighDefinitionUi.SetEnabled(pass == 1);
                    Canvas.ForceUpdateCanvases();
                    camera.Render();
                    RenderTexture.active = target;
                    capture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                    capture.Apply();
                    File.WriteAllBytes(output + "/" + Path.GetFileName(resource) +
                        (pass == 0 ? "-original.png" : "-hd.png"), capture.EncodeToPNG());
                    var pixels = capture.GetPixels32();
                    var minX = target.width;
                    var minY = target.height;
                    var maxX = -1;
                    var maxY = -1;
                    for (var y = 0; y < target.height; y++)
                    for (var x = 0; x < target.width; x++)
                    {
                        if (plus && (x < 48 * scale || y >= 40 * scale)) continue;
                        var pixel = pixels[y * target.width + x];
                        var low = Mathf.Min(pixel.r, Mathf.Min(pixel.g, pixel.b));
                        var high = Mathf.Max(pixel.r, Mathf.Max(pixel.g, pixel.b));
                        if (low >= 180 || high - low <= 50) continue;
                        minX = Mathf.Min(minX, x); minY = Mathf.Min(minY, y);
                        maxX = Mathf.Max(maxX, x); maxY = Mathf.Max(maxY, y);
                    }
                    Require(maxX >= minX && maxY >= minY, "empty rendered landmark: " + resource);
                    var bounds = new RectInt(minX, minY, maxX + 1 - minX, maxY + 1 - minY);
                    if (pass == 0) original = bounds;
                    else Require(Mathf.Abs(bounds.xMin - original.xMin) <= scale &&
                        Mathf.Abs(bounds.yMin - original.yMin) <= scale &&
                        Mathf.Abs(bounds.xMax - original.xMax) <= scale &&
                        Mathf.Abs(bounds.yMax - original.yMax) <= scale,
                        $"rendered landmark mismatch: {resource}, original={original}, HD={bounds}");
                    Debug.Log($"HD UI rendered landmark: {resource}, hd={pass == 1}, bounds={bounds}");
                }
            }
            finally
            {
                RenderTexture.active = previousTarget;
                UnityEngine.Object.DestroyImmediate(canvasHost);
                UnityEngine.Object.DestroyImmediate(cameraHost);
                UnityEngine.Object.DestroyImmediate(capture);
                target.Release();
                UnityEngine.Object.DestroyImmediate(target);
                LovePlusHighDefinitionUi.SetEnabled(previousEnabled);
            }
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
