using System;
using System.Collections.Generic;
using LovePlus.Content;
using UnityEngine;

namespace LovePlus.Demo
{
    /// <summary>Shared original identities; replace pixels without replacing sprites or animation.</summary>
    public static class LovePlusTitleOrnamentArt
    {
        private const string Prefix = "LovePlusDemo/UI/TitleOrnamentRedraw/";
        private const string CatalogSchema = "loveplus-title-ornament-redraw-v1";
        private const string BackgroundsPrefix = "LovePlusDemo/UI/Title/Backgrounds/";
        private const string CommonBackgroundPrefix = "LovePlusDemo/UI/Title/Backgrounds/Common/";
        [Serializable] private sealed class Source { public string resource; public string drawing; }
        [Serializable] private sealed class Catalog { public string schema; public Source[] sources; }
        private static Dictionary<string, string> sources;
        private static string cachedCatalogJson;
        private static string cachedCatalogRoot;
        private static int cachedCatalogGeneration = -1;
        private static bool catalogLoadAttempted;
        private static readonly Dictionary<string, Texture2D> Textures = new();

        internal static void ClearCache()
        {
            sources = null;
            cachedCatalogJson = null;
            cachedCatalogRoot = null;
            cachedCatalogGeneration = -1;
            catalogLoadAttempted = false;
            Textures.Clear();
        }

        public static void EnsureCatalogLoaded()
        {
            var currentRoot = LovePlusResources.MountedRoot;
            var currentGen = LovePlusResources.MountGeneration;
            if (catalogLoadAttempted && cachedCatalogGeneration == currentGen &&
                string.Equals(cachedCatalogRoot, currentRoot, StringComparison.Ordinal))
                return;
            cachedCatalogRoot = currentRoot;
            cachedCatalogGeneration = currentGen;
            catalogLoadAttempted = true;
            cachedCatalogJson = null;
            Textures.Clear();
            sources = new Dictionary<string, string>(StringComparer.Ordinal);

            if (LovePlusResources.TryReadDirectBytes(Prefix + "catalog", out var rawBytes) &&
                rawBytes != null && rawBytes.Length > 0)
            {
                cachedCatalogJson = System.Text.Encoding.UTF8.GetString(rawBytes);
            }
            else
            {
                var asset = LovePlusResources.Load<TextAsset>(Prefix + "catalog");
                if (asset != null)
                    cachedCatalogJson = asset.text;
            }

            if (string.IsNullOrWhiteSpace(cachedCatalogJson))
                return;
            var normalized = cachedCatalogJson[0] == '\uFEFF' ? cachedCatalogJson.Substring(1) : cachedCatalogJson;
            try
            {
                var catalog = JsonUtility.FromJson<Catalog>(normalized);
                foreach (var item in catalog?.sources ?? Array.Empty<Source>())
                {
                    if (item != null && !string.IsNullOrEmpty(item.resource) && !sources.ContainsKey(item.resource))
                        sources.Add(item.resource, item.drawing);
                }
            }
            catch
            {
            }
        }

        public static bool TryBuildPrewarmFilter(int? variant, out Func<string, bool> include)
        {
            EnsureCatalogLoaded();
            return TryBuildPrewarmFilterFromCatalogJson(cachedCatalogJson, variant, out include);
        }

        public static bool TryBuildPrewarmFilterFromCatalogJson(
            string catalogJson,
            int? variant,
            out Func<string, bool> include)
        {
            include = null;
            if (string.IsNullOrWhiteSpace(catalogJson))
                return false;
            if (catalogJson[0] == '\uFEFF')
                catalogJson = catalogJson.Substring(1);

            Catalog catalog;
            try
            {
                catalog = JsonUtility.FromJson<Catalog>(catalogJson);
            }
            catch
            {
                return false;
            }

            if (catalog == null ||
                !string.Equals(catalog.schema, CatalogSchema, StringComparison.Ordinal) ||
                catalog.sources == null ||
                catalog.sources.Length == 0)
            {
                return false;
            }

            var seenResources = new HashSet<string>(StringComparer.Ordinal);
            var allowedOrnamentResources = new HashSet<string>(StringComparer.Ordinal);
            var selectedThemePrefix = variant.HasValue && variant.Value >= 0
                ? $"{BackgroundsPrefix}BG{variant.Value:00}/"
                : null;

            for (var i = 0; i < catalog.sources.Length; i++)
            {
                var item = catalog.sources[i];
                if (item == null ||
                    string.IsNullOrWhiteSpace(item.resource) ||
                    string.IsNullOrWhiteSpace(item.drawing) ||
                    item.drawing.IndexOf('/') >= 0 ||
                    !seenResources.Add(item.resource))
                {
                    return false;
                }

                var ornamentId = Prefix + item.drawing;
                if (item.resource.StartsWith(CommonBackgroundPrefix, StringComparison.Ordinal))
                {
                    allowedOrnamentResources.Add(ornamentId);
                }
                else if (IsThemeBackgroundResource(item.resource))
                {
                    if (selectedThemePrefix != null &&
                        item.resource.StartsWith(selectedThemePrefix, StringComparison.Ordinal))
                    {
                        allowedOrnamentResources.Add(ornamentId);
                    }
                }
                else
                {
                    // Unknown non-theme source prefixes remain allowed by default.
                    allowedOrnamentResources.Add(ornamentId);
                }
            }

            include = resourceId =>
                string.IsNullOrEmpty(resourceId) ||
                !resourceId.StartsWith(Prefix, StringComparison.Ordinal) ||
                allowedOrnamentResources.Contains(resourceId);
            return true;
        }

        private static bool IsThemeBackgroundResource(string resource)
        {
            if (!resource.StartsWith(BackgroundsPrefix, StringComparison.Ordinal))
                return false;
            var cursor = BackgroundsPrefix.Length;
            if (cursor + 3 >= resource.Length || resource[cursor] != 'B' || resource[cursor + 1] != 'G')
                return false;
            cursor += 2;
            var digits = 0;
            while (cursor < resource.Length && resource[cursor] >= '0' && resource[cursor] <= '9')
            {
                digits++;
                cursor++;
            }
            return digits > 0 && cursor < resource.Length && resource[cursor] == '/';
        }

        public static void Register(Sprite original, string logicalResource)
        {
            if (original == null) return;
            if (sources == null || cachedCatalogGeneration != LovePlusResources.MountGeneration ||
                !string.Equals(cachedCatalogRoot, LovePlusResources.MountedRoot, StringComparison.Ordinal))
                EnsureCatalogLoaded();
            if (!sources.TryGetValue(logicalResource, out var drawing)) return;
            if (!Textures.TryGetValue(drawing, out var texture) || texture == null)
            {
                texture = LovePlusResources.Load<Texture2D>(Prefix + drawing);
                Textures[drawing] = texture;
            }
            if (texture != null) LovePlusHighDefinitionUi.RegisterEmbeddedReplacement(original.texture, texture);
        }
    }
}
