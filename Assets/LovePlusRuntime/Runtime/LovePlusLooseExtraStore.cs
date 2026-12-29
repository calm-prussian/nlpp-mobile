using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LovePlus.Content
{
    /// <summary>
    /// Zero-bundle runtime loader for loose files placed under <c>&lt;contentRoot&gt;/extra/</c>.
    /// Supports loose HD backgrounds, event CGs, UI textures/catalogs (.jpg/.png/.json), and
    /// TrueType/OpenType fonts (.ttf/.otf/.ttc) without requiring Unity AssetBundles.
    /// Any resource not present in <c>extra/</c> transparently falls back to ROM or embedded assets.
    /// </summary>
    public sealed class LovePlusLooseExtraStore : IDisposable
    {
        private const int MaxTextureCacheEntries = 96;
        private const long MaxTextureCacheBytes = 96L * 1024 * 1024;

        private enum LooseKind
        {
            Texture,
            Text,
            Font,
            Bytes,
        }

        private sealed class LooseEntry
        {
            public string Resource;
            public string FullPath;
            public LooseKind Kind;
            public int Priority;
        }

        private static readonly HashSet<string> ImageExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".png", ".jpg", ".jpeg",
        };

        private static readonly HashSet<string> FontExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".ttf", ".otf", ".ttc",
        };

        private static readonly HashSet<string> TextExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".json", ".txt", ".xml",
        };

        // UI redraw folders that C# loads directly via "LovePlusDemo/UI/<Folder>/..."
        // (and whose internal catalog.json entries reference those same logical IDs),
        // unified on disk under "extra/HighDefinition/UI/<Folder>/...".
        private static readonly HashSet<string> DirectUiHighDefinitionFolders = new HashSet<string>(StringComparer.Ordinal)
        {
            "DataManagementRedraw",
            "DatePreparationRedraw",
            "DialogueFixed",
            "FileSelectRedraw",
            "FoodHeaderArt",
            "ModeBadges",
            "MyroomIcons",
            "ProfileInput",
            "RenewalArt",
            "RoomIconRedraw",
            "ScheduleRedraw",
            "ShopRedraw",
            "StoryCamera",
            "StoryFooterRedraw",
            "StoryWindowRedraw",
            "TitleBarRedraw",
            "TitleGridRedraw",
            "TitleMenuRedraw",
            "TitleOrnamentRedraw",
        };

        private readonly string extraRoot;
        private readonly Dictionary<string, LooseEntry> entries;
        private readonly Dictionary<string, Texture2D> textureCache = new Dictionary<string, Texture2D>(StringComparer.Ordinal);
        private readonly Dictionary<string, Sprite> spriteCache = new Dictionary<string, Sprite>(StringComparer.Ordinal);
        private readonly LinkedList<string> textureLru = new LinkedList<string>();
        private readonly Dictionary<string, (LinkedListNode<string> Node, long Bytes)> textureLruNodes =
            new Dictionary<string, (LinkedListNode<string> Node, long Bytes)>(StringComparer.Ordinal);
        private long cachedTextureBytes;
        private readonly Dictionary<string, TextAsset> textCache = new Dictionary<string, TextAsset>(StringComparer.Ordinal);
        private readonly Dictionary<string, Font> fontCache = new Dictionary<string, Font>(StringComparer.Ordinal);
        private readonly HashSet<string> unsupportedFonts = new HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<string, Task<byte[]>> inFlightByteReads = new Dictionary<string, Task<byte[]>>(StringComparer.Ordinal);
        private bool disposed;

        private LovePlusLooseExtraStore(string extraRoot, Dictionary<string, LooseEntry> entries)
        {
            this.extraRoot = extraRoot;
            this.entries = entries;
        }

        public int Count => entries.Count;
        public string ExtraRoot => extraRoot;

        public static bool HasLooseFiles(string contentRoot)
        {
            if (string.IsNullOrEmpty(contentRoot)) return false;
            return DirectoryHasRecognizedLooseFile(Path.Combine(contentRoot, "extra")) ||
                   DirectoryHasRecognizedLooseFile(Path.Combine(contentRoot, "other"));
        }

        private static bool DirectoryHasRecognizedLooseFile(string rootDir)
        {
            if (!Directory.Exists(rootDir)) return false;
            foreach (var file in Directory.EnumerateFiles(rootDir, "*", SearchOption.AllDirectories))
            {
                var ext = Path.GetExtension(file);
                if (string.IsNullOrEmpty(ext)) continue;
                if (ImageExtensions.Contains(ext) || FontExtensions.Contains(ext) || TextExtensions.Contains(ext))
                    return true;
            }
            return false;
        }

        public static LovePlusLooseExtraStore TryMount(string contentRoot)
        {
            if (string.IsNullOrEmpty(contentRoot)) return null;
            var extraDir = Path.Combine(contentRoot, "extra");
            var otherDir = Path.Combine(contentRoot, "other");
            var hasExtra = Directory.Exists(extraDir);
            var hasOther = Directory.Exists(otherDir);
            if (!hasExtra && !hasOther) return null;

            var map = new Dictionary<string, LooseEntry>(StringComparer.Ordinal);
            if (hasOther)
                ScanDirectory(otherDir, tierPriority: 0, map);
            if (hasExtra)
                ScanDirectory(extraDir, tierPriority: 1000, map);

            if (map.Count == 0) return null;
            return new LovePlusLooseExtraStore(Path.GetFullPath(hasExtra ? extraDir : otherDir), map);
        }

        private static void ScanDirectory(string rootDir, int tierPriority, Dictionary<string, LooseEntry> map)
        {
            foreach (var file in Directory.EnumerateFiles(rootDir, "*", SearchOption.AllDirectories))
            {
                var fileName = Path.GetFileName(file);
                if (string.IsNullOrEmpty(fileName) || fileName.StartsWith(".", StringComparison.Ordinal))
                    continue;
                if (fileName.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
                    continue;

                var rel = Path.GetRelativePath(rootDir, file).Replace('\\', '/');
                if (string.IsNullOrEmpty(rel)) continue;
                // Skip legacy AssetBundles, indexes, ROM supplement archives, and dev-only backups.
                if (rel.StartsWith("unity/", StringComparison.OrdinalIgnoreCase) ||
                    rel.Equals("unity-index.json", StringComparison.OrdinalIgnoreCase) ||
                    rel.StartsWith("rom-supplement", StringComparison.OrdinalIgnoreCase) ||
                    rel.StartsWith("rom-loose-supplement", StringComparison.OrdinalIgnoreCase) ||
                    rel.StartsWith("redraw-sources/", StringComparison.OrdinalIgnoreCase) ||
                    rel.StartsWith("editor-capture/", StringComparison.OrdinalIgnoreCase) ||
                    rel.StartsWith("test-fixtures/", StringComparison.OrdinalIgnoreCase) ||
                    rel.StartsWith("AppIcon/", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var ext = Path.GetExtension(fileName);
                LooseKind kind;
                int extPriority;
                if (ImageExtensions.Contains(ext))
                {
                    kind = LooseKind.Texture;
                    extPriority = ext.Equals(".png", StringComparison.OrdinalIgnoreCase) ? 2 : 1;
                }
                else if (FontExtensions.Contains(ext))
                {
                    kind = LooseKind.Font;
                    extPriority = 2;
                }
                else if (TextExtensions.Contains(ext))
                {
                    kind = LooseKind.Text;
                    extPriority = 2;
                }
                else if (ext.Equals(".bytes", StringComparison.OrdinalIgnoreCase))
                {
                    kind = LooseKind.Bytes;
                    extPriority = 1;
                }
                else
                {
                    continue;
                }

                if (!TryMapLogicalResource(rel, ext, kind, out var logical, out var pathPriority))
                    continue;

                var priority = tierPriority + pathPriority * 10 + extPriority;
                if (!map.TryGetValue(logical, out var existing) || priority > existing.Priority)
                {
                    map[logical] = new LooseEntry
                    {
                        Resource = logical,
                        FullPath = Path.GetFullPath(file),
                        Kind = kind,
                        Priority = priority,
                    };
                }
            }
        }

        private static bool TryMapLogicalResource(
            string relativePath,
            string extension,
            LooseKind kind,
            out string logicalResource,
            out int pathPriority)
        {
            logicalResource = null;
            pathPriority = 0;
            var withoutExt = relativePath.Substring(0, relativePath.Length - extension.Length);
            if (string.IsNullOrEmpty(withoutExt)) return false;

            // Canonical: extra/LovePlusDemo/... -> LovePlusDemo/...
            if (withoutExt.StartsWith("LovePlusDemo/", StringComparison.Ordinal))
            {
                logicalResource = withoutExt;
                pathPriority = 3;
                return true;
            }
            // Standard loose layout:
            //   extra/HighDefinition/UI/<DirectRedrawFolder>/... -> LovePlusDemo/UI/<DirectRedrawFolder>/...
            //   extra/HighDefinition/{Backgrounds,EventSprites,UI}/... -> LovePlusDemo/HighDefinition/...
            //   extra/Typography/... -> LovePlusDemo/Typography/...
            //   extra/Fonts/...      -> LovePlusDemo/Fonts/...
            if (withoutExt.StartsWith("HighDefinition/UI/", StringComparison.Ordinal))
            {
                var sub = withoutExt.Substring("HighDefinition/UI/".Length);
                var slash = sub.IndexOf('/');
                if (slash > 0 && DirectUiHighDefinitionFolders.Contains(sub.Substring(0, slash)))
                {
                    logicalResource = "LovePlusDemo/UI/" + sub;
                    pathPriority = 2;
                    return true;
                }
            }
            if (withoutExt.StartsWith("Typography/", StringComparison.Ordinal) && kind == LooseKind.Font)
            {
                logicalResource = "LovePlusDemo/Fonts/" + withoutExt.Substring("Typography/".Length);
                pathPriority = 1;
                return true;
            }
            if (withoutExt.StartsWith("HighDefinition/", StringComparison.Ordinal) ||
                withoutExt.StartsWith("Typography/", StringComparison.Ordinal) ||
                withoutExt.StartsWith("Fonts/", StringComparison.Ordinal))
            {
                logicalResource = "LovePlusDemo/" + withoutExt;
                pathPriority = 2;
                return true;
            }
            // Convenience shorthand for player drop-in HD folders:
            //   extra/Backgrounds/<name>.jpg   -> LovePlusDemo/HighDefinition/Backgrounds/<name>
            //   extra/EventSprites/<name>.png  -> LovePlusDemo/HighDefinition/EventSprites/<name>
            //   extra/UI/<subpath>.png|.json   -> LovePlusDemo/UI/<subpath> (for direct redraw folders) or LovePlusDemo/HighDefinition/UI/<subpath>
            if ((withoutExt.StartsWith("Backgrounds/", StringComparison.Ordinal) ||
                 withoutExt.StartsWith("EventSprites/", StringComparison.Ordinal)) &&
                kind == LooseKind.Texture)
            {
                logicalResource = "LovePlusDemo/HighDefinition/" + withoutExt;
                pathPriority = 1;
                return true;
            }
            if (withoutExt.StartsWith("UI/", StringComparison.Ordinal) &&
                (kind == LooseKind.Texture || kind == LooseKind.Text))
            {
                var sub = withoutExt.Substring("UI/".Length);
                var slash = sub.IndexOf('/');
                logicalResource = (slash > 0 && DirectUiHighDefinitionFolders.Contains(sub.Substring(0, slash)))
                    ? "LovePlusDemo/UI/" + sub
                    : "LovePlusDemo/HighDefinition/" + withoutExt;
                pathPriority = 1;
                return true;
            }
            return false;
        }

        public bool Contains(string resource) =>
            !disposed && !string.IsNullOrEmpty(resource) && entries.ContainsKey(resource);

        public IReadOnlyList<string> GetFontResources()
        {
            if (disposed || entries.Count == 0) return Array.Empty<string>();
            var list = new List<string>();
            foreach (var pair in entries)
            {
                if (pair.Value.Kind == LooseKind.Font)
                    list.Add(pair.Key);
            }
            list.Sort(StringComparer.OrdinalIgnoreCase);
            return list;
        }

        public IReadOnlyList<string> GetTextureResourcesWithPrefix(string prefix)
        {
            if (disposed || entries.Count == 0 || string.IsNullOrEmpty(prefix))
                return Array.Empty<string>();
            var list = new List<string>();
            foreach (var pair in entries)
            {
                if (pair.Value.Kind == LooseKind.Texture &&
                    pair.Key.StartsWith(prefix, StringComparison.Ordinal))
                {
                    list.Add(pair.Key);
                }
            }
            list.Sort(StringComparer.Ordinal);
            return list;
        }

        public bool CanOpenReadStream(string resource) => Contains(resource);

        public bool TryOpenReadStream(string resource, out Stream stream)
        {
            stream = null;
            if (disposed || string.IsNullOrEmpty(resource) || !entries.TryGetValue(resource, out var entry))
                return false;
            if (!File.Exists(entry.FullPath)) return false;
            stream = File.OpenRead(entry.FullPath);
            return true;
        }

        public bool TryReadBytes(string resource, out byte[] bytes)
        {
            bytes = null;
            if (disposed || string.IsNullOrEmpty(resource) || !entries.TryGetValue(resource, out var entry))
                return false;
            if (!File.Exists(entry.FullPath)) return false;
            bytes = File.ReadAllBytes(entry.FullPath);
            return true;
        }

        public T Load<T>(string resource) where T : Object
        {
            if (disposed || string.IsNullOrEmpty(resource) || !entries.TryGetValue(resource, out var entry))
                return null;
            var requested = typeof(T);
            if (requested == typeof(Texture2D))
                return entry.Kind == LooseKind.Texture ? LoadTexture2D(entry) as T : null;
            if (requested == typeof(Sprite))
                return entry.Kind == LooseKind.Texture ? LoadSprite(entry) as T : null;
            if (requested == typeof(TextAsset))
                return entry.Kind == LooseKind.Text || entry.Kind == LooseKind.Bytes ? LoadTextAsset(entry) as T : null;
            if (requested == typeof(Font))
                return entry.Kind == LooseKind.Font ? LoadFont(entry) as T : null;
            if (requested == typeof(Object))
            {
                switch (entry.Kind)
                {
                    case LooseKind.Texture: return LoadTexture2D(entry) as T;
                    case LooseKind.Font: return LoadFont(entry) as T;
                    default: return LoadTextAsset(entry) as T;
                }
            }
            return null;
        }

        public T[] LoadAll<T>(string prefix) where T : Object
        {
            if (disposed || string.IsNullOrEmpty(prefix)) return Array.Empty<T>();
            var normalized = prefix.TrimEnd('/') + "/";
            var results = new List<T>();
            foreach (var pair in entries)
            {
                if (!pair.Key.StartsWith(normalized, StringComparison.Ordinal)) continue;
                var loaded = Load<T>(pair.Key);
                if (loaded != null) results.Add(loaded);
            }
            return results.ToArray();
        }

        public LovePlusResourceRequest LoadAsync<T>(string resource) where T : Object
        {
            if (disposed || string.IsNullOrEmpty(resource) || !entries.TryGetValue(resource, out var entry))
                return null;
            if (TryGetCached<T>(entry, out var cached))
                return new LovePlusResourceRequest(null, () => cached);
            if (!Application.isPlaying || entry.Kind == LooseKind.Font)
            {
                var loaded = Load<T>(resource);
                return loaded != null ? new LovePlusResourceRequest(null, () => loaded) : null;
            }
            return new LovePlusResourceRequest(LoadEntryAsync<T>(entry));
        }

        private bool TryGetCached<T>(LooseEntry entry, out T value) where T : Object
        {
            value = null;
            var requested = typeof(T);
            if ((requested == typeof(Texture2D) || requested == typeof(Object)) &&
                entry.Kind == LooseKind.Texture &&
                textureCache.TryGetValue(entry.Resource, out var tex) && tex != null)
            {
                TouchTextureLru(entry.Resource);
                value = tex as T;
                return value != null;
            }
            if (requested == typeof(Sprite) &&
                entry.Kind == LooseKind.Texture &&
                spriteCache.TryGetValue(entry.Resource, out var spr) && spr != null)
            {
                TouchTextureLru(entry.Resource);
                value = spr as T;
                return value != null;
            }
            if ((requested == typeof(TextAsset) || requested == typeof(Object)) &&
                (entry.Kind == LooseKind.Text || entry.Kind == LooseKind.Bytes) &&
                textCache.TryGetValue(entry.Resource, out var txt) && txt != null)
            {
                value = txt as T;
                return value != null;
            }
            if ((requested == typeof(Font) || requested == typeof(Object)) &&
                entry.Kind == LooseKind.Font &&
                fontCache.TryGetValue(entry.Resource, out var fnt) && fnt != null)
            {
                value = fnt as T;
                return value != null;
            }
            return false;
        }

        private void TouchTextureLru(string resource)
        {
            if (textureLruNodes.TryGetValue(resource, out var existing))
            {
                textureLru.Remove(existing.Node);
                textureLru.AddFirst(existing.Node);
            }
        }

        private async Task<Object> LoadEntryAsync<T>(LooseEntry entry) where T : Object
        {
            if (disposed) return null;
            if (TryGetCached<T>(entry, out var cached))
                return cached;

            byte[] bytes = null;
            if (!TryConsumePrefetchedBytes(entry.Resource, out bytes))
            {
                if (!inFlightByteReads.TryGetValue(entry.Resource, out var readTask))
                {
                    var fullPath = entry.FullPath;
                    readTask = Task.Run(() => File.Exists(fullPath) ? File.ReadAllBytes(fullPath) : null);
                    inFlightByteReads[entry.Resource] = readTask;
                }

                try
                {
                    bytes = await readTask;
                }
                finally
                {
                    if (inFlightByteReads.TryGetValue(entry.Resource, out var active) && ReferenceEquals(active, readTask))
                        inFlightByteReads.Remove(entry.Resource);
                }
            }

            if (disposed || bytes == null) return null;
            if (TryGetCached<T>(entry, out cached))
                return cached;

            var requested = typeof(T);
            if (requested == typeof(Texture2D) || (requested == typeof(Object) && entry.Kind == LooseKind.Texture))
                return DecodeTexture2DFromBytes(entry, bytes);
            if (requested == typeof(Sprite) && entry.Kind == LooseKind.Texture)
            {
                var tex = DecodeTexture2DFromBytes(entry, bytes);
                return tex != null ? CreateAndCacheSprite(entry.Resource, tex) : null;
            }
            if (requested == typeof(TextAsset) || requested == typeof(Object))
            {
                var text = System.Text.Encoding.UTF8.GetString(bytes);
                var asset = new TextAsset(text) { name = AssetName(entry.Resource) };
                textCache[entry.Resource] = asset;
                return asset;
            }
            return null;
        }

        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte[]> prefetchedTextureBytes =
            new System.Collections.Concurrent.ConcurrentDictionary<string, byte[]>(StringComparer.Ordinal);
        private long prefetchedBytesTotal;
        private const long MaxPrefetchedTextureBytes = 48L * 1024L * 1024L;

        public System.Threading.Tasks.Task PrefetchTextureBytesAsync(IReadOnlyList<string> prefixes)
        {
            if (disposed || entries.Count == 0 || prefixes == null || prefixes.Count == 0)
                return System.Threading.Tasks.Task.CompletedTask;

            var candidates = new List<LooseEntry>();
            foreach (var pair in entries)
            {
                var entry = pair.Value;
                if (entry.Kind != LooseKind.Texture || textureCache.ContainsKey(entry.Resource))
                    continue;
                for (var i = 0; i < prefixes.Count; i++)
                {
                    var prefix = prefixes[i];
                    if (!string.IsNullOrEmpty(prefix) && entry.Resource.StartsWith(prefix, StringComparison.Ordinal))
                    {
                        candidates.Add(entry);
                        break;
                    }
                }
            }
            if (candidates.Count == 0)
                return System.Threading.Tasks.Task.CompletedTask;

            return System.Threading.Tasks.Task.Run(() =>
            {
                for (var i = 0; i < candidates.Count; i++)
                {
                    if (disposed || System.Threading.Interlocked.Read(ref prefetchedBytesTotal) >= MaxPrefetchedTextureBytes)
                        break;
                    var entry = candidates[i];
                    if (prefetchedTextureBytes.ContainsKey(entry.Resource))
                        continue;
                    try
                    {
                        if (!File.Exists(entry.FullPath)) continue;
                        var bytes = File.ReadAllBytes(entry.FullPath);
                        if (prefetchedTextureBytes.TryAdd(entry.Resource, bytes))
                            System.Threading.Interlocked.Add(ref prefetchedBytesTotal, bytes.Length);
                    }
                    catch
                    {
                    }
                }
            });
        }

        public void ClearPrefetchedBytes()
        {
            prefetchedTextureBytes.Clear();
            System.Threading.Interlocked.Exchange(ref prefetchedBytesTotal, 0L);
        }

        private bool TryConsumePrefetchedBytes(string resource, out byte[] bytes)
        {
            if (prefetchedTextureBytes.TryRemove(resource, out bytes) && bytes != null)
            {
                System.Threading.Interlocked.Add(ref prefetchedBytesTotal, -bytes.Length);
                return true;
            }
            bytes = null;
            return false;
        }

        private Texture2D LoadTexture2D(LooseEntry entry)
        {
            if (textureCache.TryGetValue(entry.Resource, out var cached) && cached != null)
            {
                TouchTextureLru(entry.Resource);
                return cached;
            }
            if (!TryConsumePrefetchedBytes(entry.Resource, out var bytes))
            {
                if (!File.Exists(entry.FullPath)) return null;
                bytes = File.ReadAllBytes(entry.FullPath);
            }
            return DecodeTexture2DFromBytes(entry, bytes);
        }

        private Texture2D DecodeTexture2DFromBytes(LooseEntry entry, byte[] bytes)
        {
            if (textureCache.TryGetValue(entry.Resource, out var cached) && cached != null)
            {
                TouchTextureLru(entry.Resource);
                return cached;
            }
            var useMipMaps = entry.Resource.StartsWith("LovePlusDemo/UI/", StringComparison.Ordinal) ||
                             entry.Resource.StartsWith("LovePlusDemo/HighDefinition/UI/", StringComparison.Ordinal);
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, useMipMaps, false)
            {
                name = AssetName(entry.Resource),
                filterMode = useMipMaps ? FilterMode.Trilinear : FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            // Release CPU-side copy immediately after GPU upload to halve RAM footprint for HD images.
            if (!texture.LoadImage(bytes, markNonReadable: true))
            {
                DestroyOwned(texture);
                Debug.LogWarning("LOVEPLUS_LOOSE_EXTRA_IMAGE_DECODE_FAILED: " + entry.FullPath);
                return null;
            }
            CacheTexture(entry.Resource, texture);
            return texture;
        }

        private void CacheTexture(string resource, Texture2D texture)
        {
            var estBytes = Math.Max(4096L, 4L * texture.width * texture.height);
            if (textureLruNodes.TryGetValue(resource, out var previous))
            {
                textureLru.Remove(previous.Node);
                cachedTextureBytes -= previous.Bytes;
            }
            var node = textureLru.AddFirst(resource);
            textureLruNodes[resource] = (node, estBytes);
            textureCache[resource] = texture;
            cachedTextureBytes += estBytes;
            while ((textureCache.Count > MaxTextureCacheEntries || cachedTextureBytes > MaxTextureCacheBytes) &&
                   textureLru.Last != null && textureLru.Count > 1)
            {
                var victim = textureLru.Last.Value;
                textureLru.RemoveLast();
                if (textureLruNodes.TryGetValue(victim, out var victimInfo))
                {
                    cachedTextureBytes -= victimInfo.Bytes;
                    textureLruNodes.Remove(victim);
                }
                textureCache.Remove(victim);
                spriteCache.Remove(victim);
            }
        }

        private Sprite LoadSprite(LooseEntry entry)
        {
            if (spriteCache.TryGetValue(entry.Resource, out var cached) && cached != null)
            {
                TouchTextureLru(entry.Resource);
                return cached;
            }
            var texture = LoadTexture2D(entry);
            return texture != null ? CreateAndCacheSprite(entry.Resource, texture) : null;
        }

        private Sprite CreateAndCacheSprite(string resource, Texture2D texture)
        {
            if (spriteCache.TryGetValue(resource, out var existing) && existing != null)
                return existing;
            var sprite = Sprite.Create(
                texture,
                new Rect(0f, 0f, texture.width, texture.height),
                new Vector2(0.5f, 0.5f),
                100f);
            sprite.name = texture.name;
            spriteCache[resource] = sprite;
            return sprite;
        }

        private TextAsset LoadTextAsset(LooseEntry entry)
        {
            if (textCache.TryGetValue(entry.Resource, out var cached) && cached != null)
                return cached;
            if (!File.Exists(entry.FullPath)) return null;
            var text = File.ReadAllText(entry.FullPath);
            var asset = new TextAsset(text) { name = AssetName(entry.Resource) };
            textCache[entry.Resource] = asset;
            return asset;
        }

        private Font LoadFont(LooseEntry entry)
        {
            if (fontCache.TryGetValue(entry.Resource, out var cached) && cached != null)
                return cached;
            if (unsupportedFonts.Contains(entry.Resource))
                return null;
            if (!File.Exists(entry.FullPath)) return null;
            try
            {
                // Unity 2022.3 Font(string) invokes Internal_CreateFontFromPath when given an absolute path.
                var font = new Font(entry.FullPath);
                if (font == null) return null;
                // Legacy uGUI Text requires a dynamic font with a valid material and glyph atlas.
                // On mobile/IL2CPP, new Font(path) can yield a Font that renders blank glyphs in uGUI;
                // detect that upfront and return null so callers fall back cleanly to built-in fonts.
                if (!IsRenderableByUGui(font))
                {
                    var isDynamic = font.dynamic;
                    var hasMaterial = font.material != null;
                    DestroyOwned(font);
                    unsupportedFonts.Add(entry.Resource);
                    Debug.LogWarning(
                        $"LOVEPLUS_LOOSE_EXTRA_FONT_FALLBACK: {entry.FullPath} is not uGUI-renderable " +
                        $"(dynamic={isDynamic}, material={hasMaterial}); using built-in fallback font.");
                    return null;
                }
                font.name = AssetName(entry.Resource);
                fontCache[entry.Resource] = font;
                return font;
            }
            catch (Exception ex)
            {
                unsupportedFonts.Add(entry.Resource);
                Debug.LogWarning($"LOVEPLUS_LOOSE_EXTRA_FONT_FAILED: {entry.FullPath}: {ex.Message}");
                return null;
            }
        }

        private static bool IsRenderableByUGui(Font font)
        {
            if (font == null || !font.dynamic) return false;
            var material = font.material;
            if (material == null || material.mainTexture == null) return false;
            font.RequestCharactersInTexture("0123456789A", 24, FontStyle.Normal);
            if (!font.GetCharacterInfo('1', out var info, 24, FontStyle.Normal)) return false;
            if (info.glyphWidth <= 0 || info.glyphHeight <= 0) return false;
            if (Mathf.Approximately(info.uvTopLeft.x, info.uvBottomRight.x) &&
                Mathf.Approximately(info.uvTopLeft.y, info.uvBottomRight.y))
                return false;
            return true;
        }

        public void TrimCaches()
        {
            ClearPrefetchedBytes();
            textureCache.Clear();
            spriteCache.Clear();
            textureLru.Clear();
            textureLruNodes.Clear();
            cachedTextureBytes = 0;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            TrimCaches();
            textCache.Clear();
            foreach (var font in fontCache.Values)
                DestroyOwned(font);
            fontCache.Clear();
            unsupportedFonts.Clear();
        }

        private static string AssetName(string resource)
        {
            var slash = resource.LastIndexOf('/');
            return slash >= 0 ? resource.Substring(slash + 1) : resource;
        }

        private static void DestroyOwned(Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Object.Destroy(obj);
            else Object.DestroyImmediate(obj);
        }
    }
}
