using System;
using System.Collections.Generic;
using LovePlus.Content;
using UnityEngine;

namespace LovePlus.Demo
{
    /// <summary>Retail food mode1's category-selected title and skin textures.
    /// The signed16 category and original resource triple are generated from ARM;
    /// this accessor does not select meals, compute prices or change game state.</summary>
    public static class LovePlusFoodMenuUiAssets
    {
        private const string Prefix = "LovePlusDemo/UI/FoodMenu/";
        private static Dictionary<int, int> categories;
        private static Dictionary<int, Skin> skins;
        private static Texture2D detailOverlay, detailDivider;
        private static int fallbackIndex;

        public sealed class Skin
        {
            public int TextureIndex { get; }
            public Texture2D TitleTexture { get; }
            public Rect TitleUv { get; }
            public Vector2Int TitleSize { get; }
            public Texture2D PanelTexture { get; }
            public Rect PanelUv { get; }
            public Rect PanelVisibleUv { get; }
            public Rect DetailVisibleBounds { get; }
            public Vector2Int PanelSize { get; }
            public Texture2D DetailTexture { get; }
            public Rect DetailUv { get; }
            public Texture2D DetailOverlay => detailOverlay;
            public Texture2D DetailDivider => detailDivider;

            internal Skin(SkinRecord record)
            {
                TextureIndex = record.textureIndex;
                TitleTexture = LoadTexture(record.title);
                TitleUv = Uv(record.title);
                TitleSize = new Vector2Int(record.title.contentWidth, record.title.contentHeight);
                PanelTexture = LoadTexture(record.panel);
                PanelUv = Uv(record.panel);
                var panelBounds = AlphaBounds(record.panel);
                PanelVisibleUv = new Rect(panelBounds.x / record.panel.width,
                    1 - panelBounds.yMax / record.panel.height, panelBounds.width / record.panel.width, panelBounds.height / record.panel.height);
                DetailVisibleBounds = AlphaBounds(record.detail);
                PanelSize = new Vector2Int(record.panel.contentWidth, record.panel.contentHeight);
                DetailTexture = LoadTexture(record.detail);
                DetailUv = Uv(record.detail);
            }
        }

        [Serializable]
        private sealed class Catalog
        {
            public string schema;
            public CategoryRecord[] categories;
            public CategoryRecord fallback;
            public SkinRecord[] skins;
            public ImageRecord[] shared;
        }

        [Serializable]
        private sealed class CategoryRecord
        {
            public int category;
            public int textureIndex;
        }

        [Serializable]
        internal sealed class SkinRecord
        {
            public int textureIndex;
            public ImageRecord title;
            public ImageRecord panel;
            public ImageRecord detail;
        }

        [Serializable]
        internal sealed class ImageRecord
        {
            public string resource;
            public int width, height, contentWidth, contentHeight;
            public float[] uv;
            public int[] alphaBounds;
        }

        public static Skin Load(int category)
        {
            EnsureCatalog();
            //4caeb8 reads task+68 as signed16, including a legacy/raw caller's
            //narrowing. The fresh food task's constructor leaves descriptor0.
            var index = categories.TryGetValue(unchecked((short)category), out var selected)
                ? selected : fallbackIndex;
            return skins[index];
        }

        private static void EnsureCatalog()
        {
            if (categories != null) return;
            var asset = LovePlusResources.Load<TextAsset>(Prefix + "catalog");
            if (asset == null) throw new InvalidOperationException("Missing food menu UI catalog.");
            var catalog = JsonUtility.FromJson<Catalog>(asset.text);
            if (catalog?.schema != "loveplus-food-menu-ui-v1" || catalog.categories?.Length != 62 ||
                catalog.skins?.Length != 21 || catalog.shared?.Length != 2 || catalog.fallback == null)
                throw new InvalidOperationException("Invalid original food menu UI catalog.");
            detailOverlay = LoadTexture(catalog.shared[0]);
            detailDivider = LoadTexture(catalog.shared[1]);
            if (detailOverlay.name != "ShopPanel02_line" || detailDivider.name != "ShopPanel_Dot")
                throw new InvalidOperationException("Original food detail overlay identities differ.");
            var newSkins = new Dictionary<int, Skin>();
            foreach (var record in catalog.skins)
            {
                if (record == null || record.textureIndex < 0 || record.textureIndex >= 40 ||
                    newSkins.ContainsKey(record.textureIndex))
                    throw new InvalidOperationException("Invalid duplicate food menu skin identity.");
                newSkins.Add(record.textureIndex, new Skin(record));
            }
            var newCategories = new Dictionary<int, int>();
            foreach (var record in catalog.categories)
            {
                if (record == null || record.category < short.MinValue || record.category > short.MaxValue ||
                    newCategories.ContainsKey(record.category) || !newSkins.ContainsKey(record.textureIndex))
                    throw new InvalidOperationException("Invalid original food menu category mapping.");
                newCategories.Add(record.category, record.textureIndex);
            }
            if (!newSkins.ContainsKey(catalog.fallback.textureIndex))
                throw new InvalidOperationException("Missing original food menu fallback skin.");
            fallbackIndex = catalog.fallback.textureIndex;
            skins = newSkins;
            categories = newCategories;
        }

        private static Texture2D LoadTexture(ImageRecord image)
        {
            if (image == null || string.IsNullOrEmpty(image.resource) ||
                !image.resource.StartsWith(Prefix, StringComparison.Ordinal) ||
                image.resource.Contains("..") || image.resource.Contains(":") || image.width <= 0 || image.height <= 0 ||
                image.contentWidth <= 0 || image.contentWidth > image.width ||
                image.contentHeight <= 0 || image.contentHeight > image.height)
                throw new InvalidOperationException("Invalid original food menu texture identity.");
            var texture = LovePlusResources.Load<Texture2D>(image.resource);
            if (texture == null || texture.width != image.width || texture.height != image.height)
                throw new InvalidOperationException("Missing or incorrectly sized food menu texture: " + image.resource);
            return texture;
        }

        private static Rect AlphaBounds(ImageRecord image)
        {
            var b = image.alphaBounds;
            if (b?.Length != 4 || b[0] < 0 || b[1] < 0 || b[2] > image.contentWidth || b[3] > image.contentHeight ||
                b[2] <= b[0] || b[3] <= b[1])
                throw new InvalidOperationException("Invalid food artwork alpha bounds.");
            return Rect.MinMaxRect(b[0], b[1], b[2], b[3]);
        }

        private static Rect Uv(ImageRecord image)
        {
            // PNG preserves the original POT allocation. TEXI ow/oh describe
            //the top-left effective image; do not squash padding into the pane.
            var result = new Rect(0, 1f - (float)image.contentHeight / image.height,
                (float)image.contentWidth / image.width, (float)image.contentHeight / image.height);
            if (image.uv?.Length != 4 || !Mathf.Approximately(image.uv[0], result.x) ||
                !Mathf.Approximately(image.uv[1], result.y) || !Mathf.Approximately(image.uv[2], result.width) ||
                !Mathf.Approximately(image.uv[3], result.height))
                throw new InvalidOperationException("Original food menu texture bounds differ from TEXI metadata.");
            return result;
        }
    }
}
