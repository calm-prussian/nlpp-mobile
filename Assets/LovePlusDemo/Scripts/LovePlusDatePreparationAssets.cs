using System;
using System.Collections.Generic;
using LovePlus.Content;
using UnityEngine;

namespace LovePlus.Demo
{
    /// <summary>Original ScdKareshi icon IDs and geometry; no gameplay or UI state.</summary>
    public static class LovePlusDatePreparationAssets
    {
        private const string CatalogResource = "LovePlusDemo/UI/DatePreparation/catalog";
        private static Dictionary<int, Icon> plans;
        private static Dictionary<int, Icon> recommendations;

        [Serializable]
        private sealed class Catalog
        {
            public string schema;
            public Icon[] planIcons;
            public Icon[] recommendedHearts;
        }

        [Serializable]
        private sealed class Icon
        {
            public int index;
            public int axis;
            public string resource;
            public int width;
            public int height;
        }

        public static Texture2D PlanIcon(int originalIndex) => Load(Plan(originalIndex));
        public static Texture2D RecommendationHeart(int axis) => Load(Recommendation(axis));
        public static Vector2Int PlanIconSize(int originalIndex) => Size(Plan(originalIndex));
        public static Vector2Int RecommendationHeartSize(int axis) => Size(Recommendation(axis));

        // The staged PNGs preserve their original complete 42x42 / 30x27
        // canvases. They have no power-of-two padding to crop or stretch.
        public static Rect PlanIconUv(int originalIndex) => Uv(Plan(originalIndex));
        public static Rect RecommendationHeartUv(int axis) => Uv(Recommendation(axis));

        private static Icon Plan(int index)
        {
            EnsureCatalog();
            if (!plans.TryGetValue(index, out var icon))
                throw new ArgumentOutOfRangeException(nameof(index), index, "No original preparation icon for this ID.");
            return icon;
        }

        private static Icon Recommendation(int axis)
        {
            EnsureCatalog();
            if (!recommendations.TryGetValue(axis, out var icon))
                throw new ArgumentOutOfRangeException(nameof(axis), axis, "No original recommendation heart for this axis.");
            return icon;
        }

        private static Texture2D Load(Icon icon)
        {
            var name = icon.resource.Substring(icon.resource.LastIndexOf('/') + 1);
            var redraw = LovePlusResources.Load<Texture2D>("LovePlusDemo/UI/DatePreparationRedraw/" + name);
            if (redraw != null)
            {
                if (redraw.width != icon.width * 4 || redraw.height != icon.height * 4)
                    throw new InvalidOperationException("Date preparation redraw must preserve the exact 4x canvas: " + name);
                return redraw;
            }
            var texture = LovePlusResources.Load<Texture2D>(icon.resource);
            if (texture == null)
                throw new InvalidOperationException("Missing date preparation icon: " + icon.resource);
            if (texture.width != icon.width || texture.height != icon.height)
                throw new InvalidOperationException("Date preparation icon dimensions differ from its source: " + icon.resource);
            return texture;
        }

        private static Vector2Int Size(Icon icon) => new Vector2Int(icon.width, icon.height);
        private static Rect Uv(Icon icon)
        {
            Load(icon); // Validate the actual loaded canvas before returning its UV.
            return new Rect(0, 0, 1, 1);
        }

        private static void EnsureCatalog()
        {
            if (plans != null) return;
            var asset = LovePlusResources.Load<TextAsset>(CatalogResource);
            if (asset == null)
                throw new InvalidOperationException("Missing original date preparation catalog: " + CatalogResource);
            var catalog = JsonUtility.FromJson<Catalog>(asset.text);
            if (catalog == null || catalog.schema != "loveplus-date-preparation-ui-v1" ||
                catalog.planIcons == null || catalog.planIcons.Length != 18 ||
                catalog.recommendedHearts == null || catalog.recommendedHearts.Length != 4)
                throw new InvalidOperationException("Invalid original date preparation catalog.");
            var newPlans = new Dictionary<int, Icon>();
            var newRecommendations = new Dictionary<int, Icon>();
            foreach (var icon in catalog.planIcons)
            {
                Validate(icon);
                if (icon.index <= 0 || newPlans.ContainsKey(icon.index))
                    throw new InvalidOperationException("Duplicate/invalid original preparation icon ID.");
                newPlans.Add(icon.index, icon);
            }
            foreach (var icon in catalog.recommendedHearts)
            {
                Validate(icon);
                if (icon.axis < 0 || icon.axis > 3 || newRecommendations.ContainsKey(icon.axis))
                    throw new InvalidOperationException("Duplicate/invalid original recommendation axis.");
                newRecommendations.Add(icon.axis, icon);
            }
            recommendations = newRecommendations;
            plans = newPlans;
        }

        private static void Validate(Icon icon)
        {
            if (icon == null || string.IsNullOrEmpty(icon.resource) || icon.width <= 0 || icon.height <= 0 ||
                (!icon.resource.StartsWith("LovePlusDemo/UI/DatePreparation/", StringComparison.Ordinal) &&
                 !icon.resource.StartsWith("LovePlusDemo/UI/Daily/", StringComparison.Ordinal)) ||
                icon.resource.Contains("..") || icon.resource.Contains(":"))
                throw new InvalidOperationException("Invalid original preparation resource identity.");
        }
    }
}
