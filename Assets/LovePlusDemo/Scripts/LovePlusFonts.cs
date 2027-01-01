using System;
using System.Collections.Generic;
using System.IO;
using LovePlus.Content;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public enum LovePlusFontRole { Interface, Story }

    /// <summary>Shared font identities, cache and live refresh. No gameplay state is touched.</summary>
    public static class LovePlusFonts
    {
        public const string DefaultInterface = "sarasa-ui-sc";
        public const string DefaultStory = "sarasa-ui-sc";
        public const string FallbackResource = "LovePlusDemo/Fonts/sarasa-ui-sc";

        [Serializable]
        public sealed class Entry
        {
            public string id;
            public string label;
            public string resource;
            [NonSerialized] internal Font Font;
            [NonSerialized] internal bool Requested;
            [NonSerialized] internal bool Unavailable;
            [NonSerialized] internal int Generation;
        }

        [Serializable] private sealed class Catalog { public Entry[] entries; }
        private static Entry[] entries;
        private static string entriesMountedRoot;
        private static int entriesMountGeneration = -1;
        private static bool entriesBuilt;
        private static Font fallback;
        private static string interfaceId = DefaultInterface;
        private static string storyId = DefaultStory;
        private static string mountedRoot;
        private static int mountGeneration = -1;
        public static event Action Changed;

        internal static void ClearMountedCache()
        {
            entries = null;
            entriesMountedRoot = null;
            entriesMountGeneration = -1;
            entriesBuilt = false;
            mountedRoot = null;
            mountGeneration = -1;
        }

        public static IReadOnlyList<Entry> Entries
        {
            get
            {
                if (!entriesBuilt || entriesMountedRoot != LovePlusResources.MountedRoot ||
                    entriesMountGeneration != LovePlusResources.MountGeneration)
                {
                    entriesMountedRoot = LovePlusResources.MountedRoot;
                    entriesMountGeneration = LovePlusResources.MountGeneration;
                    entriesBuilt = true;
                    var asset = LovePlusResources.Load<TextAsset>("LovePlusDemo/Fonts/catalog");
                    var raw = asset == null ? Array.Empty<Entry>() : JsonUtility.FromJson<Catalog>(asset.text).entries;
                    var embeddedFontResources = ResolveEmbeddedCatalogResources();
                    var ids = new HashSet<string>(StringComparer.Ordinal);
                    var resources = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    var resolved = new List<Entry>();
                    foreach (var entry in raw)
                    {
                        if (string.IsNullOrWhiteSpace(entry.id) || string.IsNullOrWhiteSpace(entry.label) ||
                            string.IsNullOrWhiteSpace(entry.resource) || !ids.Add(entry.id))
                            throw new InvalidOperationException("Invalid or duplicate font catalog entry.");
                        var isDefault = entry.resource == FallbackResource || entry.id == DefaultInterface || entry.id == DefaultStory;
                        // Never call Resources.Load<Font>(entry.resource) during catalog discovery:
                        // synchronously probing 12 unselected ~10-25 MB CJK fonts stalls startup by >1.0s
                        // and pins ~132 MB of unused font data in memory.
                        if (isDefault ||
                            LovePlusResources.IsExternalAvailable(entry.resource) ||
                            IsEmbeddedFontDeclared(entry.resource, embeddedFontResources))
                        {
                            resolved.Add(entry);
                            resources.Add(entry.resource);
                        }
                    }
                    // Auto-discover any user-supplied .ttf/.otf/.ttc files placed in extra/Fonts/.
                    foreach (var looseRes in LovePlusResources.LooseFontResources())
                    {
                        if (resources.Contains(looseRes)) continue;
                        var slash = looseRes.LastIndexOf('/');
                        var stem = slash >= 0 ? looseRes.Substring(slash + 1) : looseRes;
                        if (string.IsNullOrWhiteSpace(stem) ||
                            stem.StartsWith("LovePlusHomeSong", StringComparison.OrdinalIgnoreCase) ||
                            stem.StartsWith("LovePlusMail", StringComparison.OrdinalIgnoreCase))
                            continue;
                        if (!ids.Add(stem)) continue;
                        resolved.Add(new Entry { id = stem, label = stem, resource = looseRes });
                        resources.Add(looseRes);
                    }
                    entries = resolved.ToArray();
                }
                return entries;
            }
        }

        private static HashSet<string> ResolveEmbeddedCatalogResources()
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            var embeddedCatalog = Resources.Load<TextAsset>("LovePlusDemo/Fonts/catalog");
            var raw = embeddedCatalog == null ? null : JsonUtility.FromJson<Catalog>(embeddedCatalog.text)?.entries;
            if (raw == null) return set;
            for (var i = 0; i < raw.Length; i++)
            {
                var res = raw[i]?.resource;
                if (string.IsNullOrWhiteSpace(res)) continue;
#if UNITY_EDITOR
                if (!EditorFontFileExists(res)) continue;
#endif
                set.Add(res);
            }
            return set;
        }

        private static bool IsEmbeddedFontDeclared(string resource, HashSet<string> embeddedFontResources)
        {
            if (string.IsNullOrWhiteSpace(resource)) return false;
            if (embeddedFontResources != null && embeddedFontResources.Contains(resource))
                return true;
#if UNITY_EDITOR
            return EditorFontFileExists(resource);
#else
            return false;
#endif
        }

#if UNITY_EDITOR
        private static readonly string[] EditorFontExtensions = { ".ttf", ".otf", ".ttc" };

        private static bool EditorFontFileExists(string resource)
        {
            for (var i = 0; i < EditorFontExtensions.Length; i++)
            {
                var ext = EditorFontExtensions[i];
                if (File.Exists("Assets/Resources/" + resource + ext) ||
                    File.Exists("Assets/LovePlusContent/" + resource + ext))
                {
                    return true;
                }
            }
            return false;
        }
#endif

        public static void Configure(LovePlusGameSettingsState settings, Font originalFont = null)
        {
            settings ??= new LovePlusGameSettingsState();
            settings.Clamp();
            var changed = interfaceId != settings.InterfaceFontId || storyId != settings.StoryFontId ||
                (originalFont != null && fallback != originalFont);
            interfaceId = settings.InterfaceFontId;
            storyId = settings.StoryFontId;
            if (originalFont != null)
            {
                fallback = originalFont;
                if (!LovePlusResources.IsExternalAvailable(FallbackResource))
                {
                    foreach (var item in Entries)
                    {
                        if (item.resource == FallbackResource && item.Font == null)
                        {
                            item.Font = originalFont;
                            item.Requested = true;
                            item.Unavailable = false;
                        }
                    }
                }
            }
            // Resolve starts at most one request per entry; completion always reads the current IDs.
            Current(LovePlusFontRole.Interface);
            Current(LovePlusFontRole.Story);
            if (changed) Changed?.Invoke();
        }

        public static string SelectedId(LovePlusFontRole role) =>
            role == LovePlusFontRole.Story ? storyId : interfaceId;

        public static Font Current(LovePlusFontRole role)
        {
            if (mountedRoot != LovePlusResources.MountedRoot ||
                mountGeneration != LovePlusResources.MountGeneration)
            {
                mountedRoot = LovePlusResources.MountedRoot;
                mountGeneration = LovePlusResources.MountGeneration;
                foreach (var item in Entries)
                {
                    if (item.Font != null) continue;
                    item.Generation++;
                    item.Requested = false;
                    item.Unavailable = false;
                }
            }
            var id = SelectedId(role);
            foreach (var entry in Entries)
            {
                if (entry.id != id) continue;
                if (entry.Font != null) return entry.Font;
                if (!entry.Requested)
                {
                    entry.Requested = true;
                    if (!Application.isPlaying)
                    {
                        entry.Font = LovePlusResources.Load<Font>(entry.resource);
                        entry.Unavailable = entry.Font == null;
                    }
                    else
                    {
                        var resolving = true;
                        var generation = entry.Generation;
                        var request = LovePlusResources.LoadAsync<Font>(entry.resource);
                        request.completed += _ =>
                        {
                            if (generation != entry.Generation) return;
                            entry.Font = request.asset as Font;
                            entry.Unavailable = entry.Font == null;
                            if (!resolving) Changed?.Invoke();
                        };
                        resolving = false;
                    }
                }
                if (entry.Font != null) return entry.Font;
                break;
            }
            if (fallback == null) fallback = LovePlusResources.Load<Font>(FallbackResource);
            return fallback;
        }

        public static string Label(string id)
        {
            foreach (var entry in Entries)
                if (entry.id == id) return entry.label + (entry.Unavailable ? "（未就绪，使用回退）" : "");
            return "字体不可用（使用回退）";
        }

        public static void Bind(Text text, Font fallback = null, LovePlusFontRole role = LovePlusFontRole.Interface)
        {
            if (text == null) return;
            var binding = text.GetComponent<LovePlusFontBinding>() ?? text.gameObject.AddComponent<LovePlusFontBinding>();
            binding.Initialize(text, role, fallback);
        }
    }
}
