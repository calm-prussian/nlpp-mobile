using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario
{
    [Serializable]
    public sealed class LovePlusSpecialGalleryEntry
    {
        public string id;
        public int heroine;
        public int index;
        public int category;
        public int page;
        public int slot;
        public string textureName;
        public string resourcePath;
        public string imageResourcePath;
        public string blindResourcePath;
        public bool hidden;
        public int sourceWidth;
        public int sourceHeight;
        public int displayWidth;
        public int displayHeight;

        [JsonIgnore] public string Id => id;
        [JsonIgnore] public int Girl => heroine;
        [JsonIgnore] public int Index => index;
        [JsonIgnore] public int Category => category;
        [JsonIgnore] public int Page => page;
        [JsonIgnore] public int Slot => slot;
        [JsonIgnore] public string TextureName => textureName;
        [JsonIgnore] public string ResourcePath => resourcePath;
        [JsonIgnore] public string ImageResourcePath => imageResourcePath;
        [JsonIgnore] public string FullResourcePath => imageResourcePath;
        [JsonIgnore] public string BlindResourcePath => blindResourcePath;
        [JsonIgnore] public bool Hidden => hidden;
        [JsonIgnore] public int SourceWidth => sourceWidth;
        [JsonIgnore] public int TextureWidth => sourceWidth;
        [JsonIgnore] public int TextureHeight => sourceHeight;
        [JsonIgnore] public int SourceHeight => sourceHeight;
        [JsonIgnore] public int DisplayWidth => displayWidth;
        [JsonIgnore] public int DisplayHeight => displayHeight;

        internal void Validate()
        {
            if (heroine < 0 || heroine > 2 || index < 0 || index >= 192 ||
                id != "special:" + heroine + ":" + index || category < 0 || category > 8 ||
                page < 0 || slot < 0 || slot >= LovePlusSpecialGalleryCatalog.EntriesPerPage ||
                string.IsNullOrWhiteSpace(textureName) || !ValidPath(resourcePath) ||
                !ValidPath(imageResourcePath) || !ValidPath(blindResourcePath) ||
                sourceWidth <= 0 || sourceHeight <= 0 || displayWidth <= 0 || displayHeight <= 0 ||
                displayWidth > sourceWidth || displayHeight > sourceHeight)
                throw new FormatException("Invalid original special gallery entry: " + id);
        }

        private static bool ValidPath(string value) =>
            !string.IsNullOrWhiteSpace(value) && !value.StartsWith("/", StringComparison.Ordinal) &&
            !value.Contains("..") && !value.Contains("\\");
    }

    [Serializable]
    public sealed class LovePlusSpecialGalleryBgm
    {
        public int index;
        public string title;
        public uint soundId;

        [JsonIgnore] public int Index => index;
        [JsonIgnore] public string Title => title;
        [JsonIgnore] public uint SoundId => soundId;
    }

    [Serializable]
    public sealed class LovePlusSpecialGallerySpeed
    {
        public int index;
        public string title;
        public int frames;
        public float seconds;

        [JsonIgnore] public int Index => index;
        [JsonIgnore] public string Title => title;
        [JsonIgnore] public int Frames => frames;
        [JsonIgnore] public float Seconds => seconds;
    }

    [Serializable]
    public sealed class LovePlusSpecialGalleryCgMapping
    {
        public uint selector;
        public int seasonMask;
        public int heroine;
        public int personality;
        public int index;
    }

    [Serializable]
    public sealed class LovePlusSpecialGalleryCatalogDocument
    {
        public string schema;
        public LovePlusSpecialGalleryEntry[] entries;
        public LovePlusSpecialGalleryBgm[] bgmTracks;
        public LovePlusSpecialGallerySpeed[] speeds;
        public LovePlusSpecialGalleryCgMapping[] cgMappings;
        public int[] defaultPersonalities;
    }

    /// <summary>
    /// Original SPGD order and category boundaries. Page/slot are explicit because
    /// each native category starts a new nine-cell page rather than filling gaps.
    /// Index addresses the original heroine's 192-bit unlock state.
    /// </summary>
    public sealed class LovePlusSpecialGalleryCatalog
    {
        public const string Schema = "loveplus-special-gallery-catalog-v1";
        public const string ResourcePath = "LovePlusDemo/Runtime/SpecialGallery/catalog";
        public const int EntriesPerPage = 9;
        private readonly LovePlusSpecialGalleryEntry[] entries;
        private readonly Dictionary<string, LovePlusSpecialGalleryEntry> byId;
        private readonly LovePlusSpecialGalleryBgm[] bgmTracks;
        private readonly LovePlusSpecialGallerySpeed[] speeds;
        private readonly LovePlusSpecialGalleryCgMapping[] cgMappings;
        private readonly int[] defaultPersonalities;

        public LovePlusSpecialGalleryCatalog(
            IEnumerable<LovePlusSpecialGalleryEntry> entries,
            IEnumerable<LovePlusSpecialGalleryBgm> bgmTracks = null,
            IEnumerable<LovePlusSpecialGallerySpeed> speeds = null,
            IEnumerable<LovePlusSpecialGalleryCgMapping> cgMappings = null,
            IEnumerable<int> defaultPersonalities = null)
        {
            this.entries = (entries ?? throw new ArgumentNullException(nameof(entries)))
                .OrderBy(entry => entry?.heroine).ThenBy(entry => entry?.index).ToArray();
            byId = new Dictionary<string, LovePlusSpecialGalleryEntry>(StringComparer.Ordinal);
            var cells = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in this.entries)
            {
                if (entry == null) throw new FormatException("Null special gallery entry.");
                entry.Validate();
                if (byId.ContainsKey(entry.Id))
                    throw new FormatException("Duplicate special gallery entry: " + entry.Id);
                if (!cells.Add(entry.Girl + ":" + entry.Page + ":" + entry.Slot))
                    throw new FormatException("Duplicate special gallery page cell: " + entry.Id);
                byId.Add(entry.Id, entry);
            }
            this.bgmTracks = (bgmTracks ?? Array.Empty<LovePlusSpecialGalleryBgm>()).ToArray();
            this.speeds = (speeds ?? Array.Empty<LovePlusSpecialGallerySpeed>()).ToArray();
            this.cgMappings = (cgMappings ?? Array.Empty<LovePlusSpecialGalleryCgMapping>()).ToArray();
            this.defaultPersonalities = (defaultPersonalities ?? Array.Empty<int>()).ToArray();
            if (this.cgMappings.Length > 0 && (this.defaultPersonalities.Length != 3 ||
                this.defaultPersonalities.Any(value => value < 0 || value > 2)))
                throw new FormatException("Invalid original CG default personalities.");
            foreach (var mapping in this.cgMappings)
            {
                if (mapping == null || mapping.seasonMask < 0 || mapping.seasonMask > 255 ||
                    (mapping.heroine < -1 || mapping.heroine > 2) ||
                    mapping.personality < -1 || mapping.personality > 2 || mapping.index < -1 || mapping.index >= 192)
                    throw new FormatException("Invalid original CG unlock mapping.");
                if (mapping.index >= 0 && !TryGetEntry((int)mapping.heroine, mapping.index, out _))
                    throw new FormatException("CG mapping references an unknown gallery entry.");
            }
            for (var i = 0; i < this.bgmTracks.Length; i++)
            {
                var track = this.bgmTracks[i];
                if (track == null || track.Index != i || string.IsNullOrWhiteSpace(track.Title))
                    throw new FormatException("Invalid original special gallery BGM selection.");
            }
            for (var i = 0; i < this.speeds.Length; i++)
            {
                var speed = this.speeds[i];
                if (speed == null || speed.Index != i || string.IsNullOrWhiteSpace(speed.Title) ||
                    speed.Frames <= 0 || float.IsNaN(speed.Seconds) || float.IsInfinity(speed.Seconds) ||
                    speed.Seconds <= 0)
                    throw new FormatException("Invalid original special gallery slideshow speed.");
            }
        }

        public IReadOnlyList<LovePlusSpecialGalleryEntry> AllEntries => Array.AsReadOnly(entries);
        public IReadOnlyList<LovePlusSpecialGalleryBgm> BgmTracks => Array.AsReadOnly(bgmTracks);
        public IReadOnlyList<LovePlusSpecialGallerySpeed> SlideSpeeds => Array.AsReadOnly(speeds);

        public IReadOnlyList<LovePlusSpecialGalleryEntry> Entries(int girl)
        {
            if (girl < 0 || girl > 2) throw new ArgumentOutOfRangeException(nameof(girl));
            return entries.Where(entry => entry.Girl == girl && !entry.Hidden).ToArray();
        }

        public LovePlusSpecialGalleryEntry RequireEntry(string id) =>
            id != null && byId.TryGetValue(id, out var entry) ? entry :
                throw new KeyNotFoundException("Unknown special gallery entry: " + id);

        public bool TryGetEntry(int girl, int index, out LovePlusSpecialGalleryEntry entry) =>
            byId.TryGetValue("special:" + girl + ":" + index, out entry);

        internal LovePlusSpecialGalleryCgMapping FindCg(uint selector, uint season, uint girl, int personality)
        {
            var special = selector >= 0x815u && selector <= 0x817u ||
                selector >= 0x1800u && selector <= 0x1801u;
            if (special) return cgMappings.FirstOrDefault(row => row.selector == selector);
            if (season >= 4) season = 0;
            if (girl >= 3) girl = 0;
            if ((uint)personality >= 3u)
            {
                if (defaultPersonalities.Length != 3) return null;
                personality = defaultPersonalities[(int)girl];
            }
            var mask = 1 << (int)season;
            return cgMappings.FirstOrDefault(row => row.selector == selector && row.heroine == (int)girl &&
                (row.personality == -1 || row.personality == personality) && (row.seasonMask & mask) != 0);
        }

        public static LovePlusSpecialGalleryCatalog FromJson(string json)
        {
            LovePlusSpecialGalleryCatalogDocument document;
            try { document = JsonConvert.DeserializeObject<LovePlusSpecialGalleryCatalogDocument>(json); }
            catch (JsonException exception)
            {
                throw new FormatException("Malformed special gallery catalog.", exception);
            }
            if (document == null || document.schema != Schema || document.entries == null ||
                document.entries.Length == 0 || document.bgmTracks == null || document.bgmTracks.Length == 0 ||
                document.speeds == null || document.speeds.Length == 0 || document.cgMappings == null ||
                document.cgMappings.Length == 0 || document.defaultPersonalities == null)
                throw new FormatException("Missing or unsupported special gallery catalog.");
            return new LovePlusSpecialGalleryCatalog(document.entries, document.bgmTracks, document.speeds,
                document.cgMappings, document.defaultPersonalities);
        }

        public static LovePlusSpecialGalleryCatalog LoadResource()
        {
            var asset = LovePlus.Content.LovePlusResources.Load<TextAsset>(ResourcePath);
            if (asset == null) throw new InvalidOperationException("Missing special gallery catalog: " + ResourcePath);
            return FromJson(asset.text);
        }
    }
}
