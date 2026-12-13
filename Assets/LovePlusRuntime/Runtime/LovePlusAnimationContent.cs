using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using LovePlus.Content;
using Newtonsoft.Json;

namespace LovePlus.Models
{
    [Serializable]
    public sealed class LovePlusAnimationDebugCatalog
    {
        public const string SupportedSchema = "loveplus-animation-debug-catalog-v1";

        public string schema;
        public string animation_pack_file_id;
        public int entry_count;
        public int valid_count;
        public int unavailable_count;
        public int model_preview_count;
        public int timeline_only_count;
        public LovePlusAnimationPreviewProfile[] profiles =
            Array.Empty<LovePlusAnimationPreviewProfile>();
        public LovePlusAnimationPreviewEntry[] entries =
            Array.Empty<LovePlusAnimationPreviewEntry>();
    }

    [Serializable]
    public sealed class LovePlusAnimationPreviewProfile
    {
        public string signature;
        public int[] slot_bone_ids = Array.Empty<int>();
        public int[] parent_slots = Array.Empty<int>();
    }

    [Serializable]
    public sealed class LovePlusAnimationPreviewEntry
    {
        public string id;
        public string preview_kind;
        public string profile_signature;
        public string preview_model_id;
        public string reason;
    }

    [Serializable]
    public sealed class LovePlusAnimationPackIndex
    {
        public const string SupportedSchema = "loveplus-animation-pack-v1";

        public string schema;
        public LovePlusAnimationPackEntry[] entries = Array.Empty<LovePlusAnimationPackEntry>();
        public Dictionary<string, LovePlusAnimationCharacterBundle> character_bundles =
            new Dictionary<string, LovePlusAnimationCharacterBundle>(StringComparer.Ordinal);
        public int[] runtime_auxiliary_channel_ids = Array.Empty<int>();
    }

    [Serializable]
    public sealed class LovePlusAnimationPackEntry
    {
        public string id;
        public string format;
        public string source_relative_path;
        public string name;
        public string package;
        public string status;
        public string layer;
        public string character;
        public int duration_frames;
        public int track_count;
        public int target_count;
        public int key_count;
        public int[] bone_ids = Array.Empty<int>();
        public long offset;
        public int size;
        public int compressed_size;
        public string compression;
        public string sha256;
        public LovePlusAnimationCompatibility compatibility;
    }

    [Serializable]
    public sealed class LovePlusAnimationCompatibility
    {
        public string status;
        public string[] profile_signatures = Array.Empty<string>();
        public string same_package_profile;
    }

    [Serializable]
    public sealed class LovePlusAnimationCharacterBundle
    {
        public string reference_skeleton;
        public string reference_model;
        public int[] reference_bone_ids = Array.Empty<int>();
        public string reference_skeleton_profile;
        public Dictionary<string, int> bone_id_aliases =
            new Dictionary<string, int>(StringComparer.Ordinal);
        public string[] shared_layers = Array.Empty<string>();
        public string[] character_layers = Array.Empty<string>();
    }

    public sealed class LovePlusAnimationPackLibrary
    {
        public const string PackageId = LovePlusPerformanceLibrary.PackageId;
        public const string CatalogFileId = "animation-debug-catalog-all";
        public const string PackFileId = "animation-pack-all";

        private const uint PackVersion = 1;
        private readonly LovePlusContentScanResult scan;
        private readonly LovePlusContentFileResult packFile;
        private readonly Dictionary<string, LovePlusAnimationPackEntry> entriesById;
        private readonly Dictionary<string, LovePlusAnimationPackEntry> facialEntriesByName;
        private readonly Dictionary<string, LovePlusAnimationPreviewEntry> previewsById;
        private readonly Dictionary<string, LovePlusAnimationPreviewProfile> profilesById;

        private LovePlusAnimationPackLibrary(
            LovePlusContentScanResult scan,
            LovePlusContentFileResult packFile,
            LovePlusAnimationPackIndex index,
            LovePlusAnimationDebugCatalog catalog)
        {
            this.scan = scan;
            this.packFile = packFile;
            Index = index;
            Catalog = catalog;
            Entries = index.entries;
            entriesById = Entries.ToDictionary(value => value.id, StringComparer.Ordinal);
            facialEntriesByName = new Dictionary<string, LovePlusAnimationPackEntry>(StringComparer.Ordinal);
            foreach (var entry in Entries)
            {
                if (entry == null || entry.format != "MOT" || entry.status != "valid" || string.IsNullOrEmpty(entry.name))
                    continue;
                if ((entry.name.Contains("__brow__") || entry.name.Contains("__eye__") || entry.name.Contains("__mouth__")) &&
                    !facialEntriesByName.ContainsKey(entry.name))
                {
                    facialEntriesByName.Add(entry.name, entry);
                }
            }
            previewsById = catalog.entries.ToDictionary(value => value.id, StringComparer.Ordinal);
            profilesById = catalog.profiles.ToDictionary(value => value.signature, StringComparer.Ordinal);
        }

        public LovePlusAnimationPackIndex Index { get; }
        public LovePlusAnimationDebugCatalog Catalog { get; }
        public IReadOnlyList<LovePlusAnimationPackEntry> Entries { get; }

        public LovePlusAnimationPackEntry Find(string id) =>
            id != null && entriesById.TryGetValue(id, out var value) ? value : null;

        public LovePlusAnimationPackEntry FindFacialMotion(string clipName) =>
            clipName != null && facialEntriesByName.TryGetValue(clipName, out var value) ? value : null;

        public LovePlusAnimationPackEntry FindMotion(int packageId, string clipName)
        {
            if (packageId < 0 || string.IsNullOrWhiteSpace(clipName))
            {
                return null;
            }
            var id = "mot:Package_" +
                packageId.ToString("D5", CultureInfo.InvariantCulture) +
                "/" + clipName + ".mot";
            return Find(id);
        }

        public LovePlusAnimationPreviewEntry PreviewFor(string id) =>
            id != null && previewsById.TryGetValue(id, out var value) ? value : null;

        public LovePlusAnimationPreviewProfile FindProfile(string signature) =>
            signature != null && profilesById.TryGetValue(signature, out var value) ? value : null;

        public LovePlusAnimationCharacterBundle CharacterBundle(string character) =>
            character != null && Index.character_bundles.TryGetValue(character, out var value)
                ? value
                : null;

        public LovePlusContentFileResult CharacterSkeletonFile(string character) =>
            string.IsNullOrWhiteSpace(character)
                ? null
                : scan.FindFile(PackageId, "animation-skeleton-" + character);

        private sealed class PreparedClip
        {
            public LovePlusAnimationPackEntry Entry;
            public LovePlusMotClip Motion;
            public LovePlusManmClip Material;
        }

        private readonly object preparationGate = new object();
        private readonly LinkedList<PreparedClip> preparedClips = new LinkedList<PreparedClip>();
        private readonly Dictionary<string, LovePlusBoneSkeleton> skeletons =
            new Dictionary<string, LovePlusBoneSkeleton>(StringComparer.Ordinal);

        public LovePlusAnimationRuntimePlayer CreatePlayer(LovePlusAnimationPackEntry entry)
        {
            var clip = PrepareClip(entry);
            return new LovePlusAnimationRuntimePlayer(entry, clip.Motion, clip.Material);
        }

        public System.Threading.Tasks.Task PrepareAsync(IEnumerable<LovePlusAnimationPackEntry> entries)
        {
            var selected = entries.Where(value => value != null && value.status == "valid")
                .GroupBy(value => value.id).Select(group => group.First()).ToArray();
            return System.Threading.Tasks.Task.Run(() =>
            {
                foreach (var entry in selected) PrepareClip(entry);
                foreach (var character in Index.character_bundles.Keys) PreparedSkeleton(character);
            });
        }

        public LovePlusBoneSkeleton PreparedSkeleton(string character)
        {
            lock (preparationGate)
            {
                if (skeletons.TryGetValue(character, out var skeleton)) return skeleton;
                var file = CharacterSkeletonFile(character);
                if (!IsAvailable(file)) throw new InvalidDataException("Character skeleton is unavailable: " + character);
                skeleton = LovePlusBoneSkeleton.Read(file.FullPath);
                skeletons.Add(character, skeleton);
                return skeleton;
            }
        }

        private PreparedClip PrepareClip(LovePlusAnimationPackEntry entry)
        {
            if (entry == null) throw new ArgumentNullException(nameof(entry));
            lock (preparationGate)
            {
                var cached = preparedClips.FirstOrDefault(value => value.Entry.id == entry.id);
                if (cached != null)
                {
                    preparedClips.Remove(cached);
                    preparedClips.AddFirst(cached);
                    return cached;
                }
                var bytes = ReadEntryBytes(entry);
                var clip = new PreparedClip { Entry = entry };
                if (entry.format == "MOT") clip.Motion = LovePlusMotClip.Parse(bytes);
                else if (entry.format == "MANM") clip.Material = LovePlusManmClip.Parse(bytes);
                else throw new InvalidDataException("Unsupported animation format " + entry.format);
                preparedClips.AddFirst(clip);
                // Source-byte budget plus entry limit bounds decoded data retention.
                // Active players keep their immutable clip if it is evicted here.
                while (preparedClips.Count > 128 || preparedClips.Sum(value => (long)value.Entry.size) > 4 * 1024 * 1024)
                    preparedClips.RemoveLast();
                return clip;
            }
        }

        public void ClearPreparedContent()
        {
            lock (preparationGate)
            {
                preparedClips.Clear();
                skeletons.Clear();
            }
        }

        public byte[] ReadEntryBytes(LovePlusAnimationPackEntry entry)
        {
            if (entry == null) throw new InvalidDataException("Animation pack entry is missing.");
            var isCompressed = !string.IsNullOrEmpty(entry.compression) && entry.compression != "none";
            var storedSize = isCompressed ? entry.compressed_size : entry.size;
            if (entry.offset < 32 || storedSize < 0 || entry.size < 0 ||
                entry.offset + storedSize > (packFile.ActualSize ?? -1))
            {
                throw new InvalidDataException("Animation pack entry range is invalid.");
            }
            var bytes = new byte[storedSize];
            using (var stream = new FileStream(
                       packFile.FullPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                stream.Seek(entry.offset, SeekOrigin.Begin);
                ReadFully(stream, bytes, entry.id);
            }
            if (isCompressed)
            {
                return LovePlusRomDirectStore.Decompress(bytes, entry.compression, entry.size, entry.id);
            }
            return bytes;
        }

        public static bool TryCreate(
            LovePlusContentScanResult scan,
            out LovePlusAnimationPackLibrary library,
            out string error)
        {
            library = null;
            error = null;
            try
            {
                if (scan == null)
                {
                    throw new InvalidDataException("Content scan is required.");
                }
                var package = scan.FindPackage(PackageId);
                if (package == null || package.Status != LovePlusContentPackageStatus.Available)
                {
                    throw new InvalidDataException("The performance-debug package is unavailable.");
                }
                var catalogFile = scan.FindFile(PackageId, CatalogFileId);
                var packFile = scan.FindFile(PackageId, PackFileId);
                if (!IsAvailable(catalogFile) || !IsAvailable(packFile))
                {
                    throw new InvalidDataException("The complete animation catalog or pack is unavailable.");
                }
                var catalog = LovePlusCatalogJson.Deserialize<LovePlusAnimationDebugCatalog>(
                    File.ReadAllText(catalogFile.FullPath));
                var index = ReadIndex(packFile.FullPath, out var entryCount);
                Validate(catalog, index, entryCount, packFile.ActualSize ?? -1);
                library = new LovePlusAnimationPackLibrary(scan, packFile, index, catalog);
                return true;
            }
            catch (Exception exception) when (
                exception is IOException ||
                exception is UnauthorizedAccessException ||
                exception is JsonException ||
                exception is InvalidDataException ||
                exception is OverflowException)
            {
                error = exception.Message;
                return false;
            }
        }

        public static LovePlusAnimationPackIndex ReadIndex(string path, out int entryCount)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var reader = new BinaryReader(stream))
            {
                var magic = new string(reader.ReadChars(4));
                var version = reader.ReadUInt32();
                entryCount = checked((int)reader.ReadUInt32());
                var flags = reader.ReadUInt32();
                var indexOffset = checked((long)reader.ReadUInt64());
                var indexSize = checked((int)reader.ReadUInt64());
                if (magic != "LPAP" || version != PackVersion || flags != 0)
                {
                    throw new InvalidDataException("Unsupported LovePlus animation pack header.");
                }
                if (indexOffset < 32 || indexSize <= 0 || indexOffset + indexSize != stream.Length)
                {
                    throw new InvalidDataException("Animation pack index range is invalid.");
                }
                stream.Seek(indexOffset, SeekOrigin.Begin);
                var bytes = new byte[indexSize];
                ReadFully(stream, bytes, "animation pack index");
                return LovePlusCatalogJson.Deserialize<LovePlusAnimationPackIndex>(
                    System.Text.Encoding.UTF8.GetString(bytes));
            }
        }

        private static void Validate(
            LovePlusAnimationDebugCatalog catalog,
            LovePlusAnimationPackIndex index,
            int entryCount,
            long packSize)
        {
            if (catalog == null || catalog.schema != LovePlusAnimationDebugCatalog.SupportedSchema ||
                index == null || index.schema != LovePlusAnimationPackIndex.SupportedSchema)
            {
                throw new InvalidDataException("Unsupported complete animation catalog schema.");
            }
            if (entryCount != 2227 || catalog.entry_count != entryCount ||
                catalog.valid_count != 2214 || catalog.unavailable_count != 13 ||
                index.entries == null || index.entries.Length != entryCount ||
                catalog.entries == null || catalog.entries.Length != entryCount)
            {
                throw new InvalidDataException("Complete animation inventory counts are invalid.");
            }
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in index.entries)
            {
                if (entry == null || string.IsNullOrWhiteSpace(entry.id) || !ids.Add(entry.id))
                {
                    throw new InvalidDataException("Animation pack contains an invalid entry.");
                }
                var isCompressed = !string.IsNullOrEmpty(entry.compression) && entry.compression != "none";
                if (isCompressed && entry.compression != "deflate" && entry.compression != "gzip")
                {
                    throw new InvalidDataException("Animation pack entry uses unsupported compression.");
                }
                var storedSize = isCompressed ? entry.compressed_size : entry.size;
                if (entry.offset < 32 || entry.size < 0 || storedSize < 0 || entry.offset + storedSize > packSize)
                {
                    throw new InvalidDataException("Animation pack contains an invalid entry.");
                }
            }
            if (!ids.SetEquals(catalog.entries.Select(value => value.id)) ||
                index.character_bundles == null || index.character_bundles.Count != 3)
            {
                throw new InvalidDataException("Animation preview mappings do not match the pack.");
            }
        }

        private static void ReadFully(Stream stream, byte[] bytes, string label)
        {
            var cursor = 0;
            while (cursor < bytes.Length)
            {
                var read = stream.Read(bytes, cursor, bytes.Length - cursor);
                if (read <= 0)
                {
                    throw new EndOfStreamException(label + " ended early.");
                }
                cursor += read;
            }
        }

        private static bool IsAvailable(LovePlusContentFileResult file) =>
            file != null && file.Status == LovePlusContentFileStatus.Available;
    }
}
