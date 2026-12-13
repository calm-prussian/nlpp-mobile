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
        private static readonly Dictionary<string, Texture2D> Textures = new();

        public static void Register(Sprite original, string resource)
        {
            if (original == null) return;
            if (sources == null)
            {
                sources = new Dictionary<string, string>(StringComparer.Ordinal);
                var json = LovePlusResources.Load<TextAsset>(Prefix + "catalog");
                var catalog = json == null ? null : JsonUtility.FromJson<Catalog>(json.text);
                foreach (var item in catalog?.sources ?? Array.Empty<Source>())
                    sources.Add(item.resource, item.drawing);
            }
            if (!sources.TryGetValue(resource, out var drawing)) return;
            if (!Textures.TryGetValue(drawing, out var texture))
            {
                texture = LovePlusResources.Load<Texture2D>(Prefix + drawing);
                Textures[drawing] = texture;
            }
            if (texture != null) LovePlusHighDefinitionUi.RegisterEmbeddedReplacement(original.texture, texture);
        }
    }
}
