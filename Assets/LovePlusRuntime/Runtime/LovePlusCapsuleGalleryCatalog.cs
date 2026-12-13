using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario
{
    /// <summary>Mode3 has its own123 rows. It is not the historical MiniDrama=1 catalog.</summary>
    public sealed class LovePlusCapsuleGalleryCatalog
    {
        public const string Schema = "loveplus-capsule-gallery-catalog-v1";
        public const string ResourcePath = "LovePlusDemo/Runtime/CapsuleGallery/catalog";
        public const string CodeSha256 = "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c";
        private static readonly int[] Counts = { 39, 42, 42 };

        [Serializable]
        public sealed class Row
        {
            [JsonProperty(Required = Required.Always)]
            public string id;
            [JsonProperty(Required = Required.Always)]
            public int heroine;
            [JsonProperty(Required = Required.Always)]
            public int index;
            [JsonProperty(Required = Required.Always)]
            public string title;
            [JsonProperty(Required = Required.Always)]
            public string token;
            [JsonProperty(Required = Required.Always)]
            public string scriptOwner;
            [JsonProperty(Required = Required.Always)]
            public int objectIndex;
            [JsonProperty(Required = Required.Always)]
            public int entrySelector;
            [JsonProperty(Required = Required.Always)]
            public string unlockHistoryId;
            [JsonProperty(Required = Required.Always)]
            public bool hidden;
        }

        [Serializable]
        public sealed class Document
        {
            public string schema;
            public int? nativeMode;
            public string sourceCodeSha256;
            public Row[] entries;
        }

        public sealed class Entry
        {
            public string Id { get; }
            public int Girl { get; }
            public int Index { get; }
            public string Title { get; }
            public ulong Token { get; }
            public string ScriptOwner { get; }
            public int ObjectIndex { get; }
            public int EntrySelector { get; }
            public uint UnlockHistoryId { get; }
            public bool Hidden { get; }

            internal Entry(Row row)
            {
                if (row == null || row.heroine < 0 || row.heroine >= 3 || row.index < 0 || row.index >= Counts[row.heroine] ||
                    row.id != $"capsule:{row.heroine}:{row.index}" || string.IsNullOrWhiteSpace(row.title) ||
                    row.scriptOwner != new[] { "t116", "k116", "a116" }[row.heroine] || row.objectIndex < 0 || row.entrySelector < 0 || row.entrySelector > ushort.MaxValue ||
                    !ulong.TryParse(row.token, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var token) || token == 0 ||
                    !uint.TryParse(row.unlockHistoryId, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var history) || history == 0 ||
                    (token & 0xffff) != (uint)row.entrySelector)
                    throw new FormatException("Invalid native Capsule gallery row: " + row?.id);
                Id = row.id; Girl = row.heroine; Index = row.index; Title = row.title;
                Token = token; ScriptOwner = row.scriptOwner; ObjectIndex = row.objectIndex;
                EntrySelector = row.entrySelector; UnlockHistoryId = history; Hidden = row.hidden;
            }
        }

        private readonly Entry[] entries;
        private readonly Dictionary<string, Entry> byId;
        private readonly Dictionary<uint, Entry> byHistory;
        public IReadOnlyList<Entry> AllEntries => Array.AsReadOnly(entries);

        private LovePlusCapsuleGalleryCatalog(Document document)
        {
            if (document == null || document.schema != Schema || document.nativeMode != 3 || document.sourceCodeSha256 != CodeSha256 || document.entries?.Length != 123)
                throw new FormatException("Missing or unsupported original Capsule gallery catalog.");
            entries = document.entries.Select(row => new Entry(row)).OrderBy(row => row.Girl).ThenBy(row => row.Index).ToArray();
            if (entries.Select(row => row.Id).Distinct().Count() != 123 || entries.Select(row => row.Token).Distinct().Count() != 123 ||
                entries.Select(row => row.UnlockHistoryId).Distinct().Count() != 123)
                throw new FormatException("Duplicate native Capsule gallery identity.");
            for (var girl = 0; girl < 3; girl++)
                if (entries.Count(row => row.Girl == girl) != Counts[girl] || entries.Count(row => row.Girl == girl && !row.Hidden) != 24)
                    throw new FormatException("Incomplete original Capsule gallery directory.");
            byId = entries.ToDictionary(row => row.Id, StringComparer.Ordinal);
            byHistory = entries.ToDictionary(row => row.UnlockHistoryId);
        }

        public IReadOnlyList<Entry> VisibleMetadata(int girl)
        {
            if (girl < 0 || girl >= 3) throw new ArgumentOutOfRangeException(nameof(girl));
            return entries.Where(row => row.Girl == girl && !row.Hidden).ToArray();
        }

        public Entry RequireEntry(string id) => id != null && byId.TryGetValue(id, out var row)
            ? row : throw new KeyNotFoundException("Unknown original Capsule gallery entry: " + id);
        public Entry FindHistory(uint history) => byHistory.TryGetValue(history, out var row) ? row : null;
        //43d250 returns the original table index, never a filtered list position.
        public int FindIndex(int girl, ulong token) => entries.FirstOrDefault(row => row.Girl == girl && row.Token == token)?.Index ?? -1;
        public static int CountForGirl(int girl) => girl >= 0 && girl < 3 ? Counts[girl] : 0;
        public static LovePlusCapsuleGalleryCatalog FromJson(string json) => new LovePlusCapsuleGalleryCatalog(JsonConvert.DeserializeObject<Document>(json));

        public static LovePlusCapsuleGalleryCatalog LoadResource()
        {
            var asset = LovePlus.Content.LovePlusResources.Load<TextAsset>(ResourcePath);
            if (asset == null) throw new InvalidOperationException("Missing original Capsule gallery catalog.");
            return FromJson(asset.text);
        }
    }
}
