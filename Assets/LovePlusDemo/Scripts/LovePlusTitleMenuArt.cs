using System;
using System.Collections.Generic;
using LovePlus.Content;
using UnityEngine;

namespace LovePlus.Demo
{
    /// <summary>Approved Title menu pixels; keep original sprite geometry and animation bindings.</summary>
    public static class LovePlusTitleMenuArt
    {
        private const string Prefix = "LovePlusDemo/UI/TitleMenuRedraw/";
        public static readonly Vector2 TextPosition = new Vector2(21.5f, 0f);
        [Serializable] private sealed class Source { public string resource; public string drawing; }
        [Serializable] private sealed class Catalog { public Source[] sources; }
        private static Dictionary<string, string> sources;
        private static string cachedCatalogRoot;
        private static int cachedCatalogGeneration = -1;
        private static readonly Dictionary<string, Texture2D> Textures = new();

        internal static void ClearCache()
        {
            sources = null;
            cachedCatalogRoot = null;
            cachedCatalogGeneration = -1;
            Textures.Clear();
        }

        public static void EnsureCatalogLoaded()
        {
            var currentRoot = LovePlusResources.MountedRoot;
            var currentGen = LovePlusResources.MountGeneration;
            if (sources != null && cachedCatalogGeneration == currentGen &&
                string.Equals(cachedCatalogRoot, currentRoot, StringComparison.Ordinal))
                return;
            cachedCatalogRoot = currentRoot;
            cachedCatalogGeneration = currentGen;
            Textures.Clear();
            sources = new Dictionary<string, string>(StringComparer.Ordinal);
            string jsonText = null;
            if (LovePlusResources.TryReadDirectBytes(Prefix + "catalog", out var rawBytes) &&
                rawBytes != null && rawBytes.Length > 0)
            {
                jsonText = System.Text.Encoding.UTF8.GetString(rawBytes);
            }
            else
            {
                var json = LovePlusResources.Load<TextAsset>(Prefix + "catalog");
                if (json != null)
                    jsonText = json.text;
            }
            if (string.IsNullOrWhiteSpace(jsonText))
                return;
            if (jsonText[0] == '\uFEFF')
                jsonText = jsonText.Substring(1);
            var catalog = JsonUtility.FromJson<Catalog>(jsonText);
            foreach (var item in catalog?.sources ?? Array.Empty<Source>())
            {
                if (item != null && !string.IsNullOrEmpty(item.resource) && !sources.ContainsKey(item.resource))
                    sources.Add(item.resource, item.drawing);
            }
        }

        public static void Register(Sprite original, string resource)
        {
            if (original == null) return;
            EnsureCatalogLoaded();
            if (!sources.TryGetValue(resource, out var drawing)) return;
            if (!Textures.TryGetValue(drawing, out var texture) || texture == null)
            {
                texture = LovePlusResources.Load<Texture2D>(Prefix + drawing);
                Textures[drawing] = texture;
            }
            if (texture != null) LovePlusHighDefinitionUi.RegisterEmbeddedReplacement(original.texture, texture);
        }
    }
}
