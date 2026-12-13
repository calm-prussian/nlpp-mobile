using System;
using System.Collections.Generic;
using LovePlus.Content;
using UnityEngine;

namespace LovePlus.Demo
{
    /// <summary>Retail shop selector and initialized descriptor colours, generated from ARM.</summary>
    public static class LovePlusShopUiAssets
    {
        private const string Prefix = "LovePlusDemo/UI/Shop/";
        [Serializable] private sealed class Catalog
        { public string schema; public Store[] shops; public Store fallback; public Image[] images; public Classification[] classifications; }
        [Serializable] internal sealed class Store
        { public int shop, textureIndex; public int[] tileColor, titleColor; }
        [Serializable] private sealed class Image
        { public string name, resource; public int width, height; public float[] uv; public int[] alphaBounds; }
        [Serializable] private sealed class Classification { public int category, item, label; }
        private static Catalog catalog;
        private static Dictionary<string, Image> images;
        private static Dictionary<int, int> classifications;
        public sealed class Skin
        {
            public int TextureIndex { get; }
            public Color TileColor { get; }
            public Color TitleColor { get; }
            public Texture2D Detail { get; }
            public Rect DetailUv { get; }
            public Rect DetailBounds { get; }
            internal Skin(Store store)
            {
                TextureIndex = store.textureIndex; TileColor = ColorOf(store.tileColor); TitleColor = ColorOf(store.titleColor);
                var image = images["ShopPanel02_" + TextureIndex.ToString("00")];
                Detail = Texture(image.name); DetailUv = Uv(image);
                DetailBounds = Rect.MinMaxRect(image.alphaBounds[0], image.alphaBounds[1], image.alphaBounds[2], image.alphaBounds[3]);
            }
        }
        public static Skin Load(int shop)
        { Ensure(); var selector = unchecked((byte)shop); return new Skin(selector < catalog.shops.Length ? catalog.shops[selector] : catalog.fallback); }
        public static int ProductLabel(int category, int item)
        {
            Ensure();
            if (!classifications.TryGetValue(category * 65536 + item, out var label))
                throw new InvalidOperationException("Missing original shop product classification: " + category + "/" + item);
            return label;
        }
        public static Texture2D Texture(string name)
            => LovePlusShopArtAssets.Resolve(name, OriginalTexture(name));
        public static Texture2D OriginalTexture(string name)
        {
            Ensure(); var record = images[name];
            var texture = LovePlusResources.Load<Texture2D>(record.resource);
            if (texture == null || texture.width != record.width || texture.height != record.height)
                throw new InvalidOperationException("Missing original shop artwork: " + record.resource);
            return texture;
        }
        private static Rect Uv(Image image) => new Rect(image.uv[0], image.uv[1], image.uv[2], image.uv[3]);
        private static Color32 ColorOf(int[] color) => new Color32((byte)color[0], (byte)color[1], (byte)color[2], (byte)color[3]);
        private static void Ensure()
        {
            if (catalog != null) return;
            var asset = LovePlusResources.Load<TextAsset>(Prefix + "catalog");
            var next = asset == null ? null : JsonUtility.FromJson<Catalog>(asset.text);
            if (next?.schema != "loveplus-shop-ui-v1" || next.shops?.Length != 21 || next.images?.Length != 32 ||
                next.classifications?.Length != 643 || next.fallback == null) throw new InvalidOperationException("Invalid retail shop UI catalog.");
            images = new Dictionary<string, Image>(); classifications = new Dictionary<int, int>();
            foreach (var image in next.images)
            {
                if (image.resource != Prefix + image.name || image.name.Contains("/") || image.name.Contains(".."))
                    throw new InvalidOperationException("Invalid shop texture identity.");
                images.Add(image.name, image);
            }
            foreach (var row in next.classifications) classifications.Add(row.category * 65536 + row.item, row.label);
            catalog = next;
        }
    }
}
