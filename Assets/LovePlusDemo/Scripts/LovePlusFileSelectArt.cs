using System;
using System.Collections.Generic;
using System.Linq;
using LovePlus.Content;
using UnityEngine;

namespace LovePlus.Demo
{
    public static class LovePlusFileSelectArt
    {
        [Serializable] private sealed class Source { public string resource; public string drawing; }
        [Serializable] private sealed class Catalog
        {
            public Source[] sources;
            public Source[] slot_labels;
        }
        private const string RedrawRoot = "LovePlusDemo/UI/FileSelectRedraw/";
        private static Dictionary<string, Source> sources;
        private static readonly Dictionary<string, Sprite> originals = new();
        private static readonly Dictionary<string, Texture2D> drawings = new();
        private static int cachedGeneration = -1;

        static LovePlusFileSelectArt()
        {
            LovePlusResources.Unmounted += ClearCache;
        }

        public static void ClearCache()
        {
            sources = null;
            originals.Clear();
            drawings.Clear();
            cachedGeneration = -1;
        }

        public static Sprite Load(string name)
        {
            if (cachedGeneration != LovePlusResources.MountGeneration)
            {
                ClearCache();
                cachedGeneration = LovePlusResources.MountGeneration;
            }
            if (originals.TryGetValue(name, out var existing))
            {
                if (existing != null && existing.texture != null) return existing;
                originals.Remove(name);
            }
            if (sources == null)
            {
                sources = new Dictionary<string, Source>(StringComparer.Ordinal);
                var json = LovePlusResources.Load<TextAsset>(RedrawRoot + "catalog");
                var catalog = json == null ? null : JsonUtility.FromJson<Catalog>(json.text);
                var numbersJson = LovePlusResources.Load<TextAsset>(RedrawRoot + "slot-numbers-catalog");
                var numbers = numbersJson == null ? null : JsonUtility.FromJson<Catalog>(numbersJson.text);
                foreach (var item in (catalog?.sources ?? Array.Empty<Source>()).Concat(catalog?.slot_labels ?? Array.Empty<Source>())
                    .Concat(numbers?.sources ?? Array.Empty<Source>()))
                    sources.Add(item.drawing, item);
            }
            var redrawResource = RedrawRoot + name;
            var resource = sources.TryGetValue(name, out var source) ? source.resource : "LovePlusDemo/UI/FileSelect/" + name;
            var sprite = LovePlusResources.Load<Sprite>(resource);
            if (sprite == null && source == null)
            {
                var nativeResource = "LovePlusDemo/UI/FileSelectNative/" + name;
                sprite = LovePlusResources.Load<Sprite>(nativeResource);
                if (sprite != null) resource = nativeResource;
            }
            if (sprite == null)
            {
                var texture = LovePlusResources.Load<Texture2D>(resource)
                    ?? (source == null ? LovePlusResources.Load<Texture2D>("LovePlusDemo/UI/FileSelectNative/" + name) : null);
                if (texture != null)
                {
                    sprite = Sprite.Create(texture, new Rect(0,0,texture.width,texture.height),Vector2.one*.5f,100);
                    sprite.name = name;
                }
            }
            if (sprite != null && source != null && resource != redrawResource)
            {
                if (!drawings.TryGetValue(name, out var drawing) || drawing == null)
                    drawings[name] = drawing = LovePlusResources.Load<Texture2D>(redrawResource);
                if (drawing != null) LovePlusHighDefinitionUi.RegisterEmbeddedReplacement(sprite.texture,drawing);
            }
            if (sprite != null) originals[name] = sprite;
            return sprite;
        }
    }
}
