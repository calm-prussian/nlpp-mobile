using System;
using System.Collections.Generic;
using LovePlus.Content;
using UnityEngine;

namespace LovePlus.Demo
{
    /// <summary>Approved HUD artwork; content rectangles remove generated outer padding,
    /// not pixels from the supplied PNG. Each asset has one Unity import identity.</summary>
    public static class LovePlusStoryFooterArt
    {
        public const string Root = "LovePlusDemo/UI/StoryFooterRedraw/";
        [Serializable] private sealed class Catalog { public Asset[] assets; }
        [Serializable] private sealed class Asset
        {
            public string name;
            public string resource;
            public int[] size;
            public int x, y, width, height;
        }
        private static Dictionary<string, Asset> assets;
        private static readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>(StringComparer.Ordinal);

        private const string OriginalClockInfoRoot = "LovePlusDemo/UI/ScenarioHud/ClockInfo/";
        private static bool catalogAttempted;

        internal static void ClearCache()
        {
            assets = null;
            catalogAttempted = false;
            sprites.Clear();
        }

        public static Sprite LoadSprite(string assetName)
        {
            if (string.IsNullOrEmpty(assetName)) return null;
            if (sprites.TryGetValue(assetName, out var cached))
            {
                if (cached != null && cached.texture != null) return cached;
                sprites.Remove(assetName);
            }
            if (!catalogAttempted)
            {
                catalogAttempted = true;
                var text = LovePlusResources.Load<TextAsset>(Root + "catalog");
                if (text != null)
                {
                    assets = new Dictionary<string, Asset>(StringComparer.Ordinal);
                    foreach (var asset in JsonUtility.FromJson<Catalog>(text.text).assets)
                        assets.Add(asset.name, asset);
                }
            }
            if (assets != null && assets.TryGetValue(assetName, out var entry))
            {
                var texture = LovePlusResources.Load<Texture2D>(entry.resource);
                if (texture != null)
                {
                    var sourceW = entry.size != null && entry.size.Length == 2 && entry.size[0] > 0 ? entry.size[0] : texture.width;
                    var sourceH = entry.size != null && entry.size.Length == 2 && entry.size[1] > 0 ? entry.size[1] : texture.height;
                    var scaleX = texture.width / (float)sourceW;
                    var scaleY = texture.height / (float)sourceH;
                    var rectX = Mathf.Clamp(entry.x * scaleX, 0f, texture.width);
                    var rectY = Mathf.Clamp(entry.y * scaleY, 0f, texture.height);
                    var rectW = Mathf.Clamp(entry.width * scaleX, 0f, texture.width - rectX);
                    var rectH = Mathf.Clamp(entry.height * scaleY, 0f, texture.height - rectY);
                    var rect = new Rect(rectX, rectY, rectW, rectH);
                    if (rect.width > 0 && rect.height > 0 && rect.xMin >= 0 && rect.yMin >= 0 &&
                        rect.xMax <= texture.width + 0.01f && rect.yMax <= texture.height + 0.01f)
                    {
                        var sprite = Sprite.Create(texture, rect, new Vector2(.5f, .5f), 100f, 0, SpriteMeshType.FullRect);
                        sprite.name = assetName + "_HD";
                        sprite.hideFlags = HideFlags.HideAndDontSave;
                        sprites.Add(assetName, sprite);
                        return sprite;
                    }
                }
            }
            // Fall back cleanly to the original 3DS ROM icon whenever the optional HD redraw pack is absent.
            var fallback = LovePlusResources.Load<Sprite>(OriginalClockInfoRoot + assetName)
                ?? LovePlusResources.Load<Sprite>("LovePlusDemo/UI/ScenarioTouch/" + assetName);
            if (fallback != null)
            {
                sprites.Add(assetName, fallback);
                return fallback;
            }
            return null;
        }
    }
}
