using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Content;
using Newtonsoft.Json;

namespace LovePlus.Scenario
{
    [Serializable]
    public sealed class LovePlusVoiceCatalogDocument
    {
        public const string Schema = "loveplus-audio-voice-catalog-v1";

        public string schema;
        public string catalog_version;
        public LovePlusVoiceCatalogEntry[] entries = Array.Empty<LovePlusVoiceCatalogEntry>();

        public static LovePlusVoiceCatalogDocument FromJson(string json)
        {
            LovePlusVoiceCatalogDocument document;
            try
            {
                document = JsonConvert.DeserializeObject<LovePlusVoiceCatalogDocument>(json);
            }
            catch (JsonException exception)
            {
                throw new FormatException("LovePlus voice catalog JSON is malformed.", exception);
            }
            if (document == null || document.schema != Schema ||
                document.catalog_version != "m5-v1" || document.entries == null ||
                document.entries.Length != 12)
            {
                throw new FormatException("LovePlus M5 voice catalog does not match the verified layout.");
            }

            var ids = new HashSet<string>(StringComparer.Ordinal);
            var voiceIds = new HashSet<uint>();
            foreach (var entry in document.entries)
            {
                if (entry == null || string.IsNullOrWhiteSpace(entry.id) ||
                    string.IsNullOrWhiteSpace(entry.scene_id) ||
                    string.IsNullOrWhiteSpace(entry.script) ||
                    string.IsNullOrWhiteSpace(entry.path) || entry.bytes <= 44 ||
                    entry.duration_seconds <= 0 || !IsSha256(entry.sha256) ||
                    !ids.Add(entry.id) || !voiceIds.Add(entry.voice_id))
                {
                    throw new FormatException("LovePlus M5 voice catalog contains an invalid row.");
                }
            }
            return document;
        }

        private static bool IsSha256(string value) =>
            value != null && value.Length == 64 && value.All(character =>
                character >= '0' && character <= '9' ||
                character >= 'a' && character <= 'f');
    }

    [Serializable]
    public sealed class LovePlusVoiceCatalogEntry
    {
        public string id;
        public uint voice_id;
        public string scene_id;
        public string script;
        public string speaker;
        public string dialogue;
        public string path;
        public long bytes;
        public string sha256;
        public double duration_seconds;
    }

    public enum LovePlusAudioCatalogKind
    {
        Archive,
        DialogueVoice
    }

    public enum LovePlusAudioResourceStatus
    {
        Available,
        Missing,
        Corrupt,
        Unavailable
    }

    public sealed class LovePlusAudioCatalogItem
    {
        internal LovePlusAudioCatalogItem(
            LovePlusAudioEntryData entry,
            LovePlusVoiceCatalogEntry voice,
            LovePlusAudioResourceStatus status,
            string detail)
        {
            Entry = entry;
            Voice = voice;
            ResourceStatus = status;
            ResourceDetail = detail;
        }

        public LovePlusAudioEntryData Entry { get; }
        public LovePlusVoiceCatalogEntry Voice { get; }
        public LovePlusAudioResourceStatus ResourceStatus { get; }
        public string ResourceDetail { get; }
        public LovePlusAudioCatalogKind Kind => Voice == null
            ? LovePlusAudioCatalogKind.Archive
            : LovePlusAudioCatalogKind.DialogueVoice;
        public string Key => Voice == null ? "selector:" + Entry.selector : "voice:" + Voice.voice_id;
        public string Name => Voice == null ? Entry.name : $"VOICE_{Voice.voice_id:D6}";
        public string Family => Voice == null ? Entry.semantic_family : "dialogue_voice";
        public string Bus => Voice == null
            ? Entry.semantic_family == "background_music" ? "BGM"
            : Entry.semantic_family == "environment" ? "ENV"
            : Entry.semantic_family == "archive_voice_or_vocal" ? "VOICE/VOCAL"
            : "SE"
            : "VOICE";
        public string PlaybackStatus => Voice == null ? Entry.playback_status : "scene_voice_wav";
        public string SourceKind => Voice == null ? Entry.source_kind : "wav";
        public double DurationSeconds => Voice == null
            ? LovePlusAudioContentLibrary.MaximumDuration(Entry)
            : Voice.duration_seconds;
    }

    public sealed class LovePlusAudioAssetInspection
    {
        internal LovePlusAudioAssetInspection(
            LovePlusAudioAssetData asset,
            LovePlusContentFileResult contentFile,
            LovePlusAudioResourceStatus status)
        {
            Asset = asset;
            ContentFile = contentFile;
            Status = status;
        }

        public LovePlusAudioAssetData Asset { get; }
        public LovePlusContentFileResult ContentFile { get; }
        public LovePlusAudioResourceStatus Status { get; }
        public string FullPath => ContentFile?.FullPath;
    }

    /// <summary>Joins the recovered audio contract to verified external OGG and scene voice files.</summary>
    public sealed class LovePlusAudioContentLibrary
    {
        public const string DataPackageId = "audio-data";
        public const string SequencesPackageId = "audio-sequences";
        public const string StreamsPackageId = "audio-streams";
        public const string VoicesPackageId = "audio-voices";
        public const string ContractFileId = "audio-contract";
        public const string VoiceCatalogFileId = "voice-catalog";

        private const string BuiltInAudioContractResource = "LovePlusDemo/Runtime/unity_audio_v1";
        private const string BuiltInVoiceCatalogResource = "LovePlusDemo/Runtime/voice_catalog_m5";

        private static string cachedBuiltInAudioContractJson;
        private static string cachedBuiltInVoiceCatalogJson;
        private static bool builtInCatalogsPreloaded;

        public static void PreloadBuiltInCatalogs()
        {
            if (builtInCatalogsPreloaded) return;
            var contractAsset = LovePlusResources.Load<UnityEngine.TextAsset>(BuiltInAudioContractResource);
            if (contractAsset != null) cachedBuiltInAudioContractJson = contractAsset.text;
            var voiceAsset = LovePlusResources.Load<UnityEngine.TextAsset>(BuiltInVoiceCatalogResource);
            if (voiceAsset != null) cachedBuiltInVoiceCatalogJson = voiceAsset.text;
            builtInCatalogsPreloaded = true;
        }

        public static void ReleasePreloadedBuiltInCatalogs()
        {
            cachedBuiltInAudioContractJson = null;
            cachedBuiltInVoiceCatalogJson = null;
            builtInCatalogsPreloaded = false;
        }
        public const string SourcePortablePrefix = "resource/audio/portable/";
        public const string ContentPortablePrefix = "audio/portable/";
        public const string SourceVoicePrefix = "resource/audio/voice/wav/";
        public const string ContentVoicePrefix = "audio/voice/";

        private readonly Dictionary<string, LovePlusContentFileResult> filesByPath;
        private readonly Dictionary<string, LovePlusAudioCatalogItem> itemsByKey;

        private LovePlusAudioContentLibrary(
            LovePlusAudioDocument document,
            LovePlusVoiceCatalogDocument voiceCatalog,
            LovePlusContentScanResult scan)
        {
            Document = document;
            VoiceCatalog = voiceCatalog;
            filesByPath = scan.Files.ToDictionary(file => file.RelativePath, StringComparer.Ordinal);
            var items = new List<LovePlusAudioCatalogItem>(
                document.entries.Length + voiceCatalog.entries.Length);
            foreach (var entry in document.entries)
            {
                items.Add(CreateArchiveItem(entry));
            }
            foreach (var voice in voiceCatalog.entries)
            {
                items.Add(CreateVoiceItem(voice));
            }
            Items = items
                .OrderBy(item => FamilyOrder(item.Family))
                .ThenBy(item => item.Name, StringComparer.Ordinal)
                .ToArray();
            itemsByKey = Items.ToDictionary(item => item.Key, StringComparer.Ordinal);
            ValidateBindings();
        }

        public LovePlusAudioDocument Document { get; }
        public LovePlusVoiceCatalogDocument VoiceCatalog { get; }
        public IReadOnlyList<LovePlusAudioCatalogItem> Items { get; }

        public static bool TryCreate(
            LovePlusContentScanResult scan,
            out LovePlusAudioContentLibrary library,
            out string error)
        {
            library = null;
            error = null;
            if (scan == null)
            {
                error = "Content scan is missing.";
                return false;
            }
            var resolver = new LovePlusExternalContentResolver(scan);
            string contractJson = null;
            if (resolver.TryResolve(DataPackageId, ContractFileId, out var contractPath, out _))
            {
                contractJson = File.ReadAllText(contractPath);
            }
            else if (!string.IsNullOrEmpty(cachedBuiltInAudioContractJson))
            {
                contractJson = cachedBuiltInAudioContractJson;
            }
            else
            {
                var asset = LovePlusResources.Load<UnityEngine.TextAsset>(BuiltInAudioContractResource);
                if (asset != null) contractJson = cachedBuiltInAudioContractJson = asset.text;
            }
            string voiceJson = null;
            if (resolver.TryResolve(DataPackageId, VoiceCatalogFileId, out var voicePath, out _))
            {
                voiceJson = File.ReadAllText(voicePath);
            }
            else if (!string.IsNullOrEmpty(cachedBuiltInVoiceCatalogJson))
            {
                voiceJson = cachedBuiltInVoiceCatalogJson;
            }
            else
            {
                var asset = LovePlusResources.Load<UnityEngine.TextAsset>(BuiltInVoiceCatalogResource);
                if (asset != null) voiceJson = cachedBuiltInVoiceCatalogJson = asset.text;
            }
            if (string.IsNullOrEmpty(contractJson) || string.IsNullOrEmpty(voiceJson))
            {
                error = "Audio contract or voice catalog is unavailable.";
                return false;
            }
            try
            {
                library = new LovePlusAudioContentLibrary(
                    LovePlusAudioDocument.FromJson(contractJson),
                    LovePlusVoiceCatalogDocument.FromJson(voiceJson),
                    scan);
                return true;
            }
            catch (Exception exception) when (
                exception is IOException || exception is UnauthorizedAccessException ||
                exception is FormatException || exception is InvalidOperationException ||
                exception is ArgumentException)
            {
                error = exception.Message;
                return false;
            }
        }

        public bool TryGet(string key, out LovePlusAudioCatalogItem item) =>
            itemsByKey.TryGetValue(key, out item);

        public LovePlusAudioAssetInspection Inspect(LovePlusAudioAssetData asset)
        {
            var path = ContentPathFor(asset);
            filesByPath.TryGetValue(path, out var file);
            return new LovePlusAudioAssetInspection(asset, file, StatusForFile(file));
        }

        public LovePlusContentFileResult ResolveVoiceFile(LovePlusVoiceCatalogEntry voice)
        {
            filesByPath.TryGetValue(ContentPathFor(voice), out var file);
            return file;
        }

        public LovePlusAudioLayerData[] PlaybackLayersFor(
            LovePlusAudioCatalogItem item,
            int variantIndex,
            out int selectedVariant)
        {
            selectedVariant = -1;
            if (item?.Entry == null)
            {
                return Array.Empty<LovePlusAudioLayerData>();
            }
            if (item.Entry.playback_status == "rendered")
            {
                return item.Entry.layers;
            }
            if (item.Entry.variants.Length > 0)
            {
                selectedVariant = Math.Abs(variantIndex % item.Entry.variants.Length);
                return item.Entry.variants[selectedVariant].layers;
            }
            return Array.Empty<LovePlusAudioLayerData>();
        }

        public string ArchiveName(LovePlusAudioEntryData entry) =>
            entry != null && Document.archive_codes.TryGetValue(
                entry.archive_code.ToString(), out var name)
                ? name
                : "archive-" + entry?.archive_code;

        public static string ContentPathFor(LovePlusAudioAssetData asset)
        {
            if (asset == null || string.IsNullOrWhiteSpace(asset.path) ||
                !asset.path.StartsWith(SourcePortablePrefix, StringComparison.Ordinal))
            {
                throw new FormatException("Audio asset path is outside the portable audio root.");
            }
            return ContentPortablePrefix + asset.path.Substring(SourcePortablePrefix.Length);
        }

        public static string ContentPathFor(LovePlusVoiceCatalogEntry voice)
        {
            if (voice == null || string.IsNullOrWhiteSpace(voice.path) ||
                !voice.path.StartsWith(SourceVoicePrefix, StringComparison.Ordinal))
            {
                throw new FormatException("Voice asset path is outside the recovered voice root.");
            }
            return $"{ContentVoicePrefix}{voice.script}/{Path.GetFileName(voice.path)}";
        }

        public static LovePlusAudioResourceStatus StatusForFile(LovePlusContentFileResult file)
        {
            if (file == null)
            {
                return LovePlusAudioResourceStatus.Missing;
            }
            return StatusForFileStatus(file.Status);
        }

        public static LovePlusAudioResourceStatus StatusForFileStatus(
            LovePlusContentFileStatus status)
        {
            switch (status)
            {
                case LovePlusContentFileStatus.Available:
                    return LovePlusAudioResourceStatus.Available;
                case LovePlusContentFileStatus.Missing:
                    return LovePlusAudioResourceStatus.Missing;
                case LovePlusContentFileStatus.SizeMismatch:
                case LovePlusContentFileStatus.HashMismatch:
                    return LovePlusAudioResourceStatus.Corrupt;
                default:
                    throw new ArgumentOutOfRangeException(nameof(status));
            }
        }

        public static double MaximumDuration(LovePlusAudioEntryData entry)
        {
            if (entry == null)
            {
                return 0;
            }
            var layers = entry.layers.Length > 0
                ? entry.layers
                : entry.variants.FirstOrDefault()?.layers ?? Array.Empty<LovePlusAudioLayerData>();
            return layers.Select(layer => layer.assets.Sum(asset => asset.duration_seconds))
                .DefaultIfEmpty(0).Max();
        }

        private LovePlusAudioCatalogItem CreateArchiveItem(LovePlusAudioEntryData entry)
        {
            var assets = entry.layers.SelectMany(layer => layer.assets)
                .Concat(entry.variants.SelectMany(variant =>
                    variant.layers.SelectMany(layer => layer.assets))).ToArray();
            if (assets.Length == 0)
            {
                var detail = entry.playback_status == "intentional_silence"
                    ? "Native entry is intentionally silent."
                    : "Portable audio is unavailable: " + entry.playback_status;
                return new LovePlusAudioCatalogItem(
                    entry, null, LovePlusAudioResourceStatus.Unavailable, detail);
            }
            var statuses = assets.Select(asset => Inspect(asset).Status).ToArray();
            var status = CombineStatuses(statuses);
            return new LovePlusAudioCatalogItem(
                entry, null, status,
                status == LovePlusAudioResourceStatus.Available
                    ? $"{assets.Length} external asset(s) verified."
                    : "One or more external OGG assets are missing or corrupt.");
        }

        private LovePlusAudioCatalogItem CreateVoiceItem(LovePlusVoiceCatalogEntry voice)
        {
            var status = StatusForFile(ResolveVoiceFile(voice));
            return new LovePlusAudioCatalogItem(
                null, voice, status,
                status == LovePlusAudioResourceStatus.Available
                    ? "Scene closure voice WAV is verified."
                    : "Scene closure voice WAV is missing or corrupt.");
        }

        private void ValidateBindings()
        {
            foreach (var entry in Document.entries)
            {
                var assets = entry.layers.SelectMany(layer => layer.assets)
                    .Concat(entry.variants.SelectMany(variant =>
                        variant.layers.SelectMany(layer => layer.assets)));
                foreach (var asset in assets)
                {
                    var path = ContentPathFor(asset);
                    if (!filesByPath.TryGetValue(path, out var file) ||
                        file.ExpectedSize != asset.bytes || file.ExpectedSha256 != asset.sha256 ||
                        (file.PackageId != SequencesPackageId && file.PackageId != StreamsPackageId))
                    {
                        throw new FormatException(
                            "External audio catalog diverges from the recovered contract: " + path);
                    }
                }
            }
            foreach (var voice in VoiceCatalog.entries)
            {
                var path = ContentPathFor(voice);
                if (!filesByPath.TryGetValue(path, out var file) ||
                    file.PackageId != VoicesPackageId || file.FileId != voice.id ||
                    file.ExpectedSize != voice.bytes || file.ExpectedSha256 != voice.sha256)
                {
                    throw new FormatException(
                        "External voice catalog diverges from the scene closure: " + path);
                }
            }
        }

        private static LovePlusAudioResourceStatus CombineStatuses(
            IEnumerable<LovePlusAudioResourceStatus> statuses)
        {
            var values = statuses.ToArray();
            if (values.Any(value => value == LovePlusAudioResourceStatus.Missing))
            {
                return LovePlusAudioResourceStatus.Missing;
            }
            if (values.Any(value => value == LovePlusAudioResourceStatus.Corrupt))
            {
                return LovePlusAudioResourceStatus.Corrupt;
            }
            return values.All(value => value == LovePlusAudioResourceStatus.Available)
                ? LovePlusAudioResourceStatus.Available
                : LovePlusAudioResourceStatus.Unavailable;
        }

        private static int FamilyOrder(string family)
        {
            switch (family)
            {
                case "background_music": return 0;
                case "sound_effect": return 1;
                case "environment": return 2;
                case "dialogue_voice": return 3;
                case "archive_voice_or_vocal": return 4;
                default: return 5;
            }
        }
    }
}
