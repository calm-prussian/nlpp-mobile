using System;
using System.Collections.Generic;
using LovePlus.Content;
using UnityEngine;

namespace LovePlus.Demo
{
    /// <summary>Approved art only. The original food catalog still selects the restaurant skin.</summary>
    public static class LovePlusFoodHeaderArt
    {
        private const string Prefix = "LovePlusDemo/UI/FoodHeaderArt/";
        [Serializable] private sealed class Image { public string id, resource; public int width, height; public float[] uv; }
        [Serializable] private sealed class Mapping { public int index; public string panel, title; }
        [Serializable] private sealed class Catalog { public string schema; public Image[] assets; public Mapping[] mapping; }
        private static Dictionary<string, Image> images;
        private static Dictionary<int, Mapping> mapping;
        private static bool catalogAttempted;
        public readonly struct Header
        {
            public readonly Texture2D Panel, Title;
            public readonly Rect PanelUv, TitleUv;
            internal Header(Texture2D panel, Rect panelUv, Texture2D title, Rect titleUv)
            { Panel = panel; PanelUv = panelUv; Title = title; TitleUv = titleUv; }
        }
        private static void EnsureCatalogLoaded()
        {
            if (catalogAttempted) return;
            catalogAttempted = true;
            var source = LovePlusResources.Load<TextAsset>(Prefix + "catalog");
            var catalog = source == null ? null : JsonUtility.FromJson<Catalog>(source.text);
            if (catalog?.schema == "loveplus-food-header-art-v1" && catalog.assets != null && catalog.mapping != null)
            {
                images = new Dictionary<string, Image>();
                foreach (var image in catalog.assets) images.Add(image.id, image);
                var next = new Dictionary<int, Mapping>();
                foreach (var row in catalog.mapping) next.Add(row.index, row);
                mapping = next;
            }
        }

        public static void PrefetchBytesForIndex(int originalIndex)
        {
            EnsureCatalogLoaded();
            if (mapping == null || !mapping.TryGetValue(originalIndex, out var selected)) return;
            if (!images.TryGetValue(selected.panel, out var panel) || !images.TryGetValue(selected.title, out var title)) return;
            _ = LovePlusResources.PrefetchLooseTextureBytesAsync(panel.resource, title.resource);
        }

        public static bool TryLoad(int originalIndex, out Header header)
        {
            header = default;
            EnsureCatalogLoaded();
            if (mapping == null || !mapping.TryGetValue(originalIndex, out var selected)) return false;
            if (!images.TryGetValue(selected.panel, out var panel) || !images.TryGetValue(selected.title, out var title)) return false;
            var panelTex = TryTexture(panel);
            var titleTex = TryTexture(title);
            if (panelTex == null || titleTex == null) return false;
            header = new Header(panelTex, Uv(panel), titleTex, Uv(title));
            return true;
        }
        public static Header Load(int originalIndex)
        {
            if (TryLoad(originalIndex, out var header)) return header;
            throw new InvalidOperationException("Missing approved food header art catalog or texture for index: " + originalIndex);
        }
        private static Rect Uv(Image image)
        {
            var uv = image.uv;
            if (uv?.Length != 4 || uv[0] < 0 || uv[1] < 0 || uv[2] <= 0 || uv[3] <= 0 ||
                uv[0] + uv[2] > 1.0001f || uv[1] + uv[3] > 1.0001f)
                throw new InvalidOperationException("Invalid approved header bounds.");
            return new Rect(uv[0], uv[1], uv[2], uv[3]);
        }
        private static Texture2D TryTexture(Image image)
        {
            if (image.resource != Prefix + image.id) return null;
            var texture = LovePlusResources.Load<Texture2D>(image.resource);
            var exact = texture != null && texture.width == image.width && texture.height == image.height;
            var aspectDownscaled = texture != null &&
                texture.width > 0 && texture.height > 0 &&
                texture.width <= image.width && texture.height <= image.height &&
                Mathf.Max(texture.width, texture.height) >= 512 &&
                Mathf.Abs(texture.width / (float)texture.height - image.width / (float)image.height) <= 0.015f;
            return (exact || aspectDownscaled) ? texture : null;
        }
    }
}
