using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario
{
    public enum LovePlusEventGalleryKind
    {
        Memory,
        MiniDrama
    }

    [Serializable]
    public sealed class LovePlusEventGalleryEntry
    {
        public string id;
        public string category;
        public int heroine;
        public int index;
        public string title;
        public string token;
        public string scriptOwner;
        public int objectIndex;
        public int entrySelector;
        public string unlockHistoryId;
        public bool hidden;
        public bool replayFriendMode;
        public int replayPersonality = -1;
        public int replayRinkoAppearanceFlag = -1;

        [JsonIgnore] public string Id => id;
        [JsonIgnore] public LovePlusEventGalleryKind Kind => category == "memory"
            ? LovePlusEventGalleryKind.Memory : LovePlusEventGalleryKind.MiniDrama;
        [JsonIgnore] public int Girl => heroine;
        [JsonIgnore] public int Index => index;
        [JsonIgnore] public string Title => title;
        [JsonIgnore] public bool Hidden => hidden;
        [JsonIgnore] public bool ReplayFriendMode => replayFriendMode;
        [JsonIgnore] public int ReplayPersonality => replayPersonality;
        [JsonIgnore] public int ReplayRinkoAppearanceFlag => replayRinkoAppearanceFlag;
        [JsonIgnore] public ulong Token => ParseHex(token);
        [JsonIgnore] public uint UnlockHistoryId => checked((uint)ParseHex(unlockHistoryId));
        [JsonIgnore] public string ScriptOwner => scriptOwner;
        [JsonIgnore] public int ObjectIndex => objectIndex;
        [JsonIgnore] public int EntrySelector => entrySelector;

        internal void Validate()
        {
            if ((category != "memory" && category != "minidrama") ||
                heroine < 0 || heroine > 2 || index < 0 ||
                id != category + ":" + heroine + ":" + index ||
                string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(scriptOwner) ||
                objectIndex < 0 || entrySelector < 0 || entrySelector > ushort.MaxValue)
            {
                throw new FormatException("Invalid original event gallery entry: " + id);
            }
            var parsedToken = Token;
            if ((parsedToken & 0xffffu) != (uint)entrySelector ||
                parsedToken == 0 || UnlockHistoryId == 0)
            {
                throw new FormatException("Invalid gallery dispatch or history identity: " + id);
            }
        }

        private static ulong ParseHex(string value)
        {
            var digits = value != null && value.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                ? value.Substring(2) : value;
            if (string.IsNullOrEmpty(digits) || !ulong.TryParse(
                digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var parsed))
            {
                throw new FormatException("Invalid gallery hexadecimal identity: " + value);
            }
            return parsed;
        }
    }

    [Serializable]
    public sealed class LovePlusEventGalleryCatalogDocument
    {
        public string schema;
        public LovePlusEventGalleryEntry[] entries;
    }

    /// <summary>
    /// Original MemoryGallery / MiniDramaGallery rows. The native history ID,
    /// display index and dispatch token are separate identities and stay separate.
    /// </summary>
    public sealed class LovePlusEventGalleryCatalog
    {
        public const string Schema = "loveplus-event-gallery-catalog-v1";
        public const string ResourcePath = "LovePlusDemo/Runtime/EventGallery/catalog";
        private readonly LovePlusEventGalleryEntry[] entries;
        private readonly Dictionary<string, LovePlusEventGalleryEntry> byId;
        private readonly Dictionary<uint, LovePlusEventGalleryEntry[]> byHistoryId;

        public LovePlusEventGalleryCatalog(IEnumerable<LovePlusEventGalleryEntry> entries)
        {
            this.entries = (entries ?? throw new ArgumentNullException(nameof(entries)))
                .OrderBy(entry => entry?.category, StringComparer.Ordinal)
                .ThenBy(entry => entry?.heroine).ThenBy(entry => entry?.index).ToArray();
            byId = new Dictionary<string, LovePlusEventGalleryEntry>(StringComparer.Ordinal);
            foreach (var entry in this.entries)
            {
                if (entry == null) throw new FormatException("Null event gallery entry.");
                entry.Validate();
                if (byId.ContainsKey(entry.Id))
                    throw new FormatException("Duplicate event gallery entry: " + entry.Id);
                byId.Add(entry.Id, entry);
            }
            byHistoryId = this.entries.GroupBy(entry => entry.UnlockHistoryId)
                .ToDictionary(group => group.Key, group => group.ToArray());
        }

        public IReadOnlyList<LovePlusEventGalleryEntry> AllEntries => Array.AsReadOnly(entries);

        public IReadOnlyList<LovePlusEventGalleryEntry> Entries(LovePlusEventGalleryKind kind, int girl)
        {
            if (girl < 0 || girl > 2) throw new ArgumentOutOfRangeException(nameof(girl));
            return entries.Where(entry => entry.Kind == kind && entry.Girl == girl && !entry.Hidden)
                .ToArray();
        }

        public LovePlusEventGalleryEntry RequireEntry(string id) =>
            id != null && byId.TryGetValue(id, out var entry) ? entry :
                throw new KeyNotFoundException("Unknown event gallery entry: " + id);

        internal IEnumerable<LovePlusEventGalleryEntry> MatchingHistory(uint historyId) =>
            byHistoryId.TryGetValue(historyId, out var matches)
                ? matches : Array.Empty<LovePlusEventGalleryEntry>();

        public static LovePlusEventGalleryCatalog FromJson(string json)
        {
            var document = JsonConvert.DeserializeObject<LovePlusEventGalleryCatalogDocument>(json);
            if (document == null || document.schema != Schema || document.entries == null ||
                document.entries.Length == 0)
                throw new FormatException("Missing or unsupported event gallery catalog.");
            return new LovePlusEventGalleryCatalog(document.entries);
        }

        public static LovePlusEventGalleryCatalog LoadResource()
        {
            var asset = LovePlus.Content.LovePlusResources.Load<TextAsset>(ResourcePath);
            if (asset == null) throw new InvalidOperationException("Missing event gallery catalog: " + ResourcePath);
            return FromJson(asset.text);
        }
    }
}
