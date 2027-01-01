using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Swaps only sampled pixels. Original sprites remain authoritative
    /// for layout, native sizing, cropped UVs and BCLAN texture-pattern tracks.</summary>
    public static class LovePlusHighDefinitionUi
    {
        [Serializable]
        public sealed class UvBounds
        {
            public float x;
            public float y;
            public float width;
            public float height;
            public Vector2 min => new Vector2(x, y);
            public Vector2 max => new Vector2(x + width, y + height);
        }

        [Serializable]
        public sealed class Region
        {
            public UvBounds sourceBounds;
            public UvBounds targetBounds;
        }

        [Serializable]
        public sealed class Entry
        {
            public string resource;
            public string highDefinition;
            public UvBounds sourceBounds;
            public UvBounds targetBounds;
            public Region[] regions;
            [NonSerialized] public Texture2D Texture;
            [NonSerialized] internal bool LoadAttempted;
        }

        [Serializable]
        private sealed class Catalog { public Entry[] entries; }

        private static Dictionary<Texture, Entry> entries;
        private static Dictionary<string, Entry> resourceEntries;
        private static Dictionary<string, List<Entry>> entriesByName;
        private static readonly List<UIVertex> RemapTriangles = new List<UIVertex>(64);
        private static readonly List<UIVertex> ClipBufferA = new List<UIVertex>(8);
        private static readonly List<UIVertex> ClipBufferB = new List<UIVertex>(8);
        private static readonly Dictionary<Texture, Entry> embeddedReplacements = new Dictionary<Texture, Entry>();
        private static readonly Dictionary<Texture, string> externalSources = new();
        private static string contentRoot;
        private static int contentGeneration = -1;
        private static string preparedCatalogRoot;
        private static int preparedCatalogGeneration = -1;
        private static Entry[] preparedUiEntries;
        private static Entry[] preparedScheduleEntries;
        public static event Action Changed;

        static LovePlusHighDefinitionUi()
        {
            LovePlus.Content.LovePlusResources.Unmounted += ClearAllUiResourceCaches;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void EnsureUnmountHookRegistered()
        {
            LovePlus.Content.LovePlusResources.Unmounted -= ClearAllUiResourceCaches;
            LovePlus.Content.LovePlusResources.Unmounted += ClearAllUiResourceCaches;
        }

        public static void ClearAllUiResourceCaches()
        {
            entries = null;
            resourceEntries = null;
            entriesByName = null;
            embeddedReplacements.Clear();
            externalSources.Clear();
            contentRoot = null;
            contentGeneration = -1;
            preparedCatalogRoot = null;
            preparedCatalogGeneration = -1;
            preparedUiEntries = null;
            preparedScheduleEntries = null;

            LovePlusFileSelectArt.ClearCache();
            LovePlusFileSelectNativeUi.ClearCache();
            LovePlusTitleMenuArt.ClearCache();
            LovePlusTitleOrnamentArt.ClearCache();
            LovePlusTitleGridArt.ClearCache();
            LovePlusTitleBar.ClearCache();
            LovePlusDataManagementIcon.ClearCache();
            LovePlusCommunicationIconArt.ClearCache();
            LovePlusStandardButton.ClearCache();
            LovePlusStoryFooterArt.ClearCache();
            LovePlusStoryWindowArt.ClearCache();
            LovePlusFonts.ClearMountedCache();
            LovePlusOriginalLayoutUi.ClearSharedCaches();
            LovePlusBclanPanePlayer.ClearDocumentCache();
            LovePlusDokodemoOriginalArt.ClearTextureCache();
            LovePlusDokodemoOriginalArt.ResetTrbCache();
            LovePlusDemoBootstrap.ClearStaticSpriteCaches();
        }

        // Pre-read and parse optional HD UI catalogs off the main thread during
        // copyright/startup so the first HD UI sprite lookup never freezes loading.
        public static Task PrepareCatalogsAsync()
        {
            var root = LovePlus.Content.LovePlusResources.MountedRoot;
            var generation = LovePlus.Content.LovePlusResources.MountGeneration;
            if (preparedCatalogRoot == root && preparedCatalogGeneration == generation &&
                (preparedUiEntries != null || preparedScheduleEntries != null))
                return Task.CompletedTask;
            return Task.Run(() =>
            {
                var ui = TryReadCatalogOffThread("LovePlusDemo/HighDefinition/UI/catalog");
                var schedule = TryReadCatalogOffThread("LovePlusDemo/HighDefinition/UI/Schedule/catalog");
                preparedUiEntries = ui;
                preparedScheduleEntries = schedule;
                preparedCatalogRoot = root;
                preparedCatalogGeneration = generation;
            });
        }

        private static Entry[] TryReadCatalogOffThread(string resource)
        {
            try
            {
                if (!LovePlus.Content.LovePlusResources.TryReadDirectBytes(resource, out var bytes) ||
                    bytes == null || bytes.Length == 0)
                    return null;
                var json = System.Text.Encoding.UTF8.GetString(bytes);
                return JsonConvert.DeserializeObject<Catalog>(json)?.entries;
            }
            catch
            {
                return null;
            }
        }

#if UNITY_EDITOR
        public static bool Enabled { get; private set; } = true;

        // Used by Editor comparisons. Player settings never change UI artwork.
        public static void SetEnabled(bool value)
        {
            if (Enabled == value) return;
            Enabled = value;
            Changed?.Invoke();
        }
#else
        public static bool Enabled => true;
#endif

        // Packed original PNGs retain one logical identity and share the existing catalog/switch/fallback path.
        public static void RegisterExternalSource(Texture original, string logicalResource)
        {
            if (original == null || string.IsNullOrEmpty(logicalResource)) throw new ArgumentException("Missing external UI identity");
            externalSources[original] = logicalResource;
        }

        public static void UnregisterExternalSource(Texture original)
        {
            if (original == null) return;
            externalSources.Remove(original);
            entries?.Remove(original);
        }

        public static Entry Resolve(Texture original)
        {
            if (!Enabled || original == null) return null;
            if (embeddedReplacements.TryGetValue(original, out var embedded) && embedded?.Texture == null)
            {
                embeddedReplacements.Remove(original);
                embedded = null;
            }
            if (original.name == "common_icon_new_RGBA4" && embedded == null)
            {
                RegisterEmbeddedReplacement(original, LovePlus.Content.LovePlusResources.Load<Texture2D>(
                    "LovePlusDemo/UI/RoomIconRedraw/common_icon_new_RGBA4"));
                embeddedReplacements.TryGetValue(original, out embedded);
            }
            var communication = LovePlusCommunicationIconArt.Resolve(original);
            if (communication != null && communication.Texture != null) return communication;
            var hasExternalIdentity = externalSources.TryGetValue(original, out var logical);
            if (embedded != null && embedded.Texture != null && !hasExternalIdentity) return embedded;
            if (contentRoot != LovePlus.Content.LovePlusResources.MountedRoot ||
                contentGeneration != LovePlus.Content.LovePlusResources.MountGeneration)
            {
                contentRoot = LovePlus.Content.LovePlusResources.MountedRoot;
                contentGeneration = LovePlus.Content.LovePlusResources.MountGeneration;
                entries = null;
            }
            EnsureCatalogsRegistered();
            if (!entries.TryGetValue(original, out var match))
            {
                if (hasExternalIdentity)
                {
                    resourceEntries.TryGetValue(logical, out match);
                }
                else if (!string.IsNullOrEmpty(original.name) &&
                    entriesByName.TryGetValue(original.name, out var candidates))
                {
                    // Only verify candidates sharing this already-loaded texture's name
                    // instead of synchronously loading hundreds of unrelated UI textures.
                    for (var i = 0; i < candidates.Count; i++)
                    {
                        var candidate = candidates[i];
                        var source = LovePlus.Content.LovePlusResources.Load<Texture2D>(candidate.resource);
                        if (ReferenceEquals(source, original))
                        {
                            match = candidate;
                            break;
                        }
                    }
                }
                entries[original] = match;
            }
            if (match == null) return embedded;
            if (match.Texture == null && !match.LoadAttempted)
            {
                // Select pixels and UVs together on the first draw. A missing
                // asset stays on its fallback for the life of this catalog.
                match.LoadAttempted = true;
                match.Texture = LovePlus.Content.LovePlusResources.Load<Texture2D>(match.highDefinition);
            }
            return match.Texture != null ? match : embedded;
        }

        public static Entry ResolveEmbedded(string resource)
        {
            if (!Enabled) return null;
            var json = LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/HighDefinition/UI/catalog");
            var catalog = json == null ? null : JsonUtility.FromJson<Catalog>(json.text);
            if (catalog?.entries == null) return null;
            foreach (var entry in catalog.entries)
            {
                if (entry.resource != resource) continue;
                entry.Texture = LovePlus.Content.LovePlusResources.Load<Texture2D>(entry.highDefinition);
                return entry.Texture == null ? null : entry;
            }
            return null;
        }

        // Pre-decodes matching HD UI replacement textures across frames so showing
        // a screen never stalls the main thread decoding multi-megabyte PNG bursts.
        public static System.Collections.IEnumerator PrewarmCatalogTexturesCoroutine(
            string highDefinitionPrefix,
            System.Diagnostics.Stopwatch budget,
            long maxFrameMs = 10,
            Func<long> dynamicBudgetMs = null)
        {
            if (!Enabled || string.IsNullOrEmpty(highDefinitionPrefix)) yield break;
            if (contentRoot != LovePlus.Content.LovePlusResources.MountedRoot ||
                contentGeneration != LovePlus.Content.LovePlusResources.MountGeneration)
            {
                contentRoot = LovePlus.Content.LovePlusResources.MountedRoot;
                contentGeneration = LovePlus.Content.LovePlusResources.MountGeneration;
                entries = null;
            }
            EnsureCatalogsRegistered();
            if (resourceEntries == null || resourceEntries.Count == 0) yield break;
            var candidates = new List<Entry>();
            foreach (var pair in resourceEntries)
            {
                var entry = pair.Value;
                if (entry != null && !entry.LoadAttempted && entry.Texture == null &&
                    !string.IsNullOrEmpty(entry.highDefinition) &&
                    entry.highDefinition.StartsWith(highDefinitionPrefix, StringComparison.Ordinal))
                {
                    candidates.Add(entry);
                }
            }
            for (var i = 0; i < candidates.Count; i++)
            {
                var limitMs = dynamicBudgetMs?.Invoke() ?? maxFrameMs;
                if (budget != null && budget.ElapsedMilliseconds >= limitMs)
                {
                    yield return null;
                    budget.Restart();
                }
                var entry = candidates[i];
                if (entry.LoadAttempted || entry.Texture != null) continue;
                entry.LoadAttempted = true;
                entry.Texture = LovePlus.Content.LovePlusResources.Load<Texture2D>(entry.highDefinition);
            }
        }

        private static void EnsureCatalogsRegistered()
        {
            if (entries != null) return;
            entries = new Dictionary<Texture, Entry>();
            resourceEntries = new Dictionary<string, Entry>(StringComparer.Ordinal);
            entriesByName = new Dictionary<string, List<Entry>>(StringComparer.Ordinal);
            if (preparedCatalogRoot == contentRoot && preparedCatalogGeneration == contentGeneration &&
                (preparedUiEntries != null || preparedScheduleEntries != null))
            {
                RegisterCatalogEntries(preparedUiEntries);
                RegisterCatalogEntries(preparedScheduleEntries);
            }
            else
            {
                LoadCatalog("LovePlusDemo/HighDefinition/UI/catalog");
                LoadCatalog("LovePlusDemo/HighDefinition/UI/Schedule/catalog");
            }
        }

        private static void LoadCatalog(string resource)
        {
            var json = LovePlus.Content.LovePlusResources.Load<TextAsset>(resource);
            var catalog = json == null ? null : JsonUtility.FromJson<Catalog>(json.text);
            RegisterCatalogEntries(catalog?.entries);
        }

        private static void RegisterCatalogEntries(Entry[] catalogEntries)
        {
            foreach (var entry in catalogEntries ?? Array.Empty<Entry>())
            {
                if (entry.sourceBounds == null || entry.targetBounds == null ||
                    entry.sourceBounds.width <= 0f || entry.sourceBounds.height <= 0f ||
                    entry.targetBounds.width <= 0f || entry.targetBounds.height <= 0f ||
                    string.IsNullOrEmpty(entry.resource)) continue;
                resourceEntries[entry.resource] = entry;
                var slash = entry.resource.LastIndexOf('/');
                var keyName = slash >= 0 ? entry.resource.Substring(slash + 1) : entry.resource;
                if (!entriesByName.TryGetValue(keyName, out var list))
                {
                    list = new List<Entry>(1);
                    entriesByName[keyName] = list;
                }
                list.Add(entry);
            }
        }

        internal static void RegisterEmbeddedReplacement(Texture original, Texture2D replacement)
        {
            if (original == null || replacement == null) return;
            if (embeddedReplacements.TryGetValue(original, out var existing) && existing?.Texture != null) return;
            var full = new UvBounds { width = 1, height = 1 };
            embeddedReplacements[original] = new Entry { Texture = replacement, sourceBounds = full, targetBounds = full };
        }

        public static Vector2 MapUv(Vector2 uv, Entry entry)
        {
            var source = entry.sourceBounds;
            var target = entry.targetBounds;
            // Cropped atlas sprites may share a single HD drawing. Geometry
            // stays in original logical coordinates; only sampling changes.
            foreach (var region in entry.regions ?? Array.Empty<Region>())
            {
                var bounds = region.sourceBounds;
                if (bounds == null || region.targetBounds == null || bounds.width <= 0 || bounds.height <= 0) continue;
                const float tolerance = .00001f;
                if (uv.x >= bounds.x - tolerance && uv.x <= bounds.x + bounds.width + tolerance &&
                    uv.y >= bounds.y - tolerance && uv.y <= bounds.y + bounds.height + tolerance)
                { source = bounds; target = region.targetBounds; break; }
            }
            return new Vector2(
                target.x + (uv.x - source.x) * target.width / source.width,
                target.y + (uv.y - source.y) * target.height / source.height);
        }

        public static void Remap(VertexHelper mesh, Entry entry)
        {
            if (entry == null) return;
            RemapTriangles.Clear();
            mesh.GetUIVertexStream(RemapTriangles);
            mesh.Clear();
            for (var i = 0; i < RemapTriangles.Count; i += 3)
            {
                var input = ClipBufferA;
                var output = ClipBufferB;
                input.Clear();
                for (var j = 0; j < 3; j++)
                {
                    var vertex = RemapTriangles[i + j];
                    var uv = MapUv(vertex.uv0, entry);
                    vertex.uv0 = new Vector4(uv.x, uv.y, vertex.uv0.z, vertex.uv0.w);
                    input.Add(vertex);
                }
                // Crop out-of-texture samples geometrically; clamp sampling alone
                // would stretch the edge pixels across the original transparent margin.
                for (var edge = 0; edge < 4 && input.Count > 0; edge++)
                {
                    ClipInto(input, output, edge);
                    var swap = input;
                    input = output;
                    output = swap;
                }
                for (var j = 1; j + 1 < input.Count; j++)
                {
                    var start = mesh.currentVertCount;
                    mesh.AddVert(input[0]);
                    mesh.AddVert(input[j]);
                    mesh.AddVert(input[j + 1]);
                    mesh.AddTriangle(start, start + 1, start + 2);
                }
            }
        }

        private static float Distance(UIVertex vertex, int edge)
        {
            switch (edge)
            {
                case 0: return vertex.uv0.x;
                case 1: return 1f - vertex.uv0.x;
                case 2: return vertex.uv0.y;
                default: return 1f - vertex.uv0.y;
            }
        }

        private static void ClipInto(List<UIVertex> input, List<UIVertex> output, int edge)
        {
            output.Clear();
            var previous = input[input.Count - 1];
            var previousDistance = Distance(previous, edge);
            for (var index = 0; index < input.Count; index++)
            {
                var current = input[index];
                var currentDistance = Distance(current, edge);
                if ((currentDistance >= 0f) != (previousDistance >= 0f))
                {
                    var t = previousDistance / (previousDistance - currentDistance);
                    var intersection = previous;
                    intersection.position = Vector3.LerpUnclamped(previous.position, current.position, t);
                    intersection.uv0 = Vector4.LerpUnclamped(previous.uv0, current.uv0, t);
                    intersection.uv1 = Vector4.LerpUnclamped(previous.uv1, current.uv1, t);
                    intersection.uv2 = Vector4.LerpUnclamped(previous.uv2, current.uv2, t);
                    intersection.uv3 = Vector4.LerpUnclamped(previous.uv3, current.uv3, t);
                    intersection.color = Color.LerpUnclamped(previous.color, current.color, t);
                    output.Add(intersection);
                }
                if (currentDistance >= 0f) output.Add(current);
                previous = current;
                previousDistance = currentDistance;
            }
        }
    }
}
