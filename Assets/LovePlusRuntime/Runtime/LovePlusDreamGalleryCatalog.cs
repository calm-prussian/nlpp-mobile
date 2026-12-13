using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario
{
    [Serializable]
    public sealed class LovePlusDreamGalleryEntry
    {
        public string id;
        public int heroine;
        public int index;
        public string title;
        public string token;
        public string scriptOwner;
        public int objectIndex;
        public int entrySelector;
        public string resourcePath;
        public string unlockHistoryId;

        [JsonIgnore] public string Id => id;
        [JsonIgnore] public int Girl => heroine;
        [JsonIgnore] public int Index => index;
        [JsonIgnore] public string Title => title;
        [JsonIgnore] public ulong Token => ParseHex(token);
        [JsonIgnore] public string ScriptOwner => scriptOwner;
        [JsonIgnore] public int ObjectIndex => objectIndex;
        [JsonIgnore] public int EntrySelector => entrySelector;
        [JsonIgnore] public string ResourcePath => resourcePath;
        [JsonIgnore] public uint UnlockHistoryId => checked((uint)ParseHex(unlockHistoryId));

        private static ulong ParseHex(string value)
        {
            var digits = value != null && value.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                ? value.Substring(2) : value;
            if (string.IsNullOrEmpty(digits) || !ulong.TryParse(
                    digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var parsed))
                throw new FormatException("Invalid dream gallery hexadecimal identity: " + value);
            return parsed;
        }

        internal void Validate()
        {
            if (heroine < 0 || heroine > 2 || index < 0 || index >= 20 ||
                id != "dream:" + heroine + ":" + index || string.IsNullOrWhiteSpace(resourcePath) ||
                resourcePath.StartsWith("/", StringComparison.Ordinal) || resourcePath.Contains("..") ||
                resourcePath.Contains("\\") || string.IsNullOrWhiteSpace(title) ||
                string.IsNullOrWhiteSpace(scriptOwner) || objectIndex < 0 || entrySelector < 0 ||
                entrySelector > ushort.MaxValue || Token == 0 || (Token & 0xffffu) != (uint)entrySelector ||
                UnlockHistoryId == 0)
                throw new FormatException("Invalid original dream gallery entry: " + id);
        }
    }

    [Serializable]
    public sealed class LovePlusDreamGalleryCatalogDocument
    {
        public string schema;
        public LovePlusDreamGalleryEntry[] entries;
    }

    /// <summary>
    /// The native DreamGallery presents twenty entries per heroine over three
    /// nine-cell pages. Additional source images are not additional gallery rows.
    /// </summary>
    public sealed class LovePlusDreamGalleryCatalog
    {
        public const string Schema = "loveplus-dream-gallery-catalog-v1";
        public const string ResourcePath = "LovePlusDemo/Runtime/DreamGallery/catalog";
        public const int EntriesPerPage = 9;
        private readonly LovePlusDreamGalleryEntry[] entries;
        private readonly Dictionary<string, LovePlusDreamGalleryEntry> byId;
        private readonly Dictionary<uint, LovePlusDreamGalleryEntry[]> byHistoryId;

        public LovePlusDreamGalleryCatalog(IEnumerable<LovePlusDreamGalleryEntry> entries)
        {
            this.entries = (entries ?? throw new ArgumentNullException(nameof(entries)))
                .OrderBy(entry => entry?.heroine).ThenBy(entry => entry?.index).ToArray();
            byId = new Dictionary<string, LovePlusDreamGalleryEntry>(StringComparer.Ordinal);
            foreach (var entry in this.entries)
            {
                if (entry == null) throw new FormatException("Null dream gallery entry.");
                entry.Validate();
                if (byId.ContainsKey(entry.Id))
                    throw new FormatException("Duplicate dream gallery entry: " + entry.Id);
                byId.Add(entry.Id, entry);
            }
            byHistoryId = this.entries.GroupBy(entry => entry.UnlockHistoryId)
                .ToDictionary(group => group.Key, group => group.ToArray());
        }

        public IReadOnlyList<LovePlusDreamGalleryEntry> AllEntries => Array.AsReadOnly(entries);

        public IReadOnlyList<LovePlusDreamGalleryEntry> Entries(int girl)
        {
            if (girl < 0 || girl > 2) throw new ArgumentOutOfRangeException(nameof(girl));
            return entries.Where(entry => entry.Girl == girl).ToArray();
        }

        public LovePlusDreamGalleryEntry RequireEntry(string id) =>
            id != null && byId.TryGetValue(id, out var entry) ? entry :
                throw new KeyNotFoundException("Unknown dream gallery entry: " + id);

        internal IEnumerable<LovePlusDreamGalleryEntry> MatchingHistory(uint historyId) =>
            byHistoryId.TryGetValue(historyId, out var matches)
                ? matches : Array.Empty<LovePlusDreamGalleryEntry>();

        public static LovePlusDreamGalleryCatalog FromJson(string json)
        {
            var document = JsonConvert.DeserializeObject<LovePlusDreamGalleryCatalogDocument>(json);
            if (document == null || document.schema != Schema || document.entries == null ||
                document.entries.Length == 0)
                throw new FormatException("Missing or unsupported dream gallery catalog.");
            return new LovePlusDreamGalleryCatalog(document.entries);
        }

        public static LovePlusDreamGalleryCatalog LoadResource()
        {
            var asset = LovePlus.Content.LovePlusResources.Load<TextAsset>(ResourcePath);
            if (asset == null) throw new InvalidOperationException("Missing dream gallery catalog: " + ResourcePath);
            return FromJson(asset.text);
        }
    }
}
