using System;
using System.Collections.Generic;
using LovePlus.Content;
using UnityEngine;

namespace LovePlus.Demo
{
    /// <summary>8x artwork substitution only; retail UV, colour and shop classification stay in the original catalog.</summary>
    public static class LovePlusShopArtAssets
    {
        private const string Prefix = "LovePlusDemo/UI/ShopRedraw/";
        [Serializable] private sealed class Catalog { public string schema; public int scale; public Image[] images; }
        [Serializable] private sealed class Image
        { public string name, resource; public int width, height, originalWidth, originalHeight; }
        private static Dictionary<string, Image> images;
        private static bool catalogAttempted;
        public static Texture2D Resolve(string name, Texture2D original)
        {
            if (!catalogAttempted)
            {
                catalogAttempted = true;
                var asset = LovePlusResources.Load<TextAsset>(Prefix + "catalog");
                var data = asset == null ? null : JsonUtility.FromJson<Catalog>(asset.text);
                if (data?.schema == "loveplus-shop-redraw-v1" && data.scale == 8 && data.images != null)
                {
                    var next = new Dictionary<string, Image>();
                    foreach (var row in data.images)
                    {
                        if (row.resource != Prefix + row.name || row.name.Contains("/") || row.name.Contains("..") ||
                            row.width != row.originalWidth * 8 || row.height != row.originalHeight * 8)
                            continue;
                        next.Add(row.name, row);
                    }
                    images = next;
                }
            }
            if (images == null || !images.TryGetValue(name, out var image)) return original;
            if (original != null && (original.width != image.originalWidth || original.height != image.originalHeight))
                return original;
            var texture = LovePlusResources.Load<Texture2D>(image.resource);
            var exact = texture != null && texture.width == image.width && texture.height == image.height;
            var aspectDownscaled = texture != null &&
                texture.width > 0 && texture.height > 0 &&
                texture.width <= image.width && texture.height <= image.height &&
                Mathf.Max(texture.width, texture.height) >= 512 &&
                Mathf.Abs(texture.width / (float)texture.height - image.width / (float)image.height) <= 0.015f;
            return (exact || aspectDownscaled) ? texture : original;
        }
    }
}
