using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using LovePlus.Scenario;
using Newtonsoft.Json;

namespace LovePlus.Models
{
    /// <summary>Reads the selected base Image archive PNG, with bounds and hash checks.</summary>
    public sealed class LovePlusFashionTextureLibrary
    {
        public sealed class Index
        {
            public string schema;
            public string kind;
            public Entry[] entries;
        }

        public sealed class Entry
        {
            public string path;
            public string pack;
            public long offset;
            public int length;
            public string sha256;
        }

        private sealed class CachedLibrary
        {
            public string IndexFullPath;
            public long Length;
            public long LastWriteTicks;
            public LovePlusFashionTextureLibrary Instance;
        }

        private static readonly object SharedCacheLock = new object();
        private static readonly List<CachedLibrary> SharedCache = new List<CachedLibrary>(2);

        public static LovePlusFashionTextureLibrary AcquireShared(string contentRoot)
        {
            if (string.IsNullOrWhiteSpace(contentRoot))
                throw new ArgumentException("Content root is required.", nameof(contentRoot));
            var indexPath = Path.GetFullPath(Path.Combine(contentRoot, "images", "all", "index.json"));
            var info = new FileInfo(indexPath);
            var length = info.Exists ? info.Length : -1L;
            var ticks = info.Exists ? info.LastWriteTimeUtc.Ticks : -1L;
            if (info.Exists)
            {
                lock (SharedCacheLock)
                {
                    for (var i = 0; i < SharedCache.Count; i++)
                    {
                        var cached = SharedCache[i];
                        if (string.Equals(cached.IndexFullPath, indexPath, StringComparison.Ordinal) &&
                            cached.Length == length &&
                            cached.LastWriteTicks == ticks)
                        {
                            return cached.Instance;
                        }
                    }
                }
            }
            var created = new LovePlusFashionTextureLibrary(contentRoot);
            if (info.Exists)
            {
                lock (SharedCacheLock)
                {
                    for (var i = SharedCache.Count - 1; i >= 0; i--)
                    {
                        if (string.Equals(SharedCache[i].IndexFullPath, indexPath, StringComparison.Ordinal))
                            SharedCache.RemoveAt(i);
                    }
                    if (SharedCache.Count >= 2)
                        SharedCache.RemoveAt(0);
                    SharedCache.Add(new CachedLibrary
                    {
                        IndexFullPath = indexPath,
                        Length = length,
                        LastWriteTicks = ticks,
                        Instance = created,
                    });
                }
            }
            return created;
        }

        public static void ClearSharedCache()
        {
            lock (SharedCacheLock)
                SharedCache.Clear();
        }

        private readonly string directory;
        private readonly Dictionary<string, Entry> entries;
        private readonly object packIdentityLock = new object();
        private readonly Dictionary<string, (string IdentityPrefix, long Length, long LastWriteTicks, long ExpiresAtTicks)> packIdentityCache =
            new Dictionary<string, (string, long, long, long)>(StringComparer.Ordinal);
        private readonly object verifiedEntriesLock = new object();
        private readonly Dictionary<string, (long PackLength, long PackLastWriteTicks)> verifiedEntries =
            new Dictionary<string, (long, long)>(StringComparer.Ordinal);

        public LovePlusFashionTextureLibrary(string contentRoot)
        {
            directory = Path.Combine(contentRoot, "images", "all");
            Index index;
            using (var input = File.OpenText(Path.Combine(directory, "index.json")))
            using (var reader = new JsonTextReader(input))
            {
                var serializer = LovePlus.Content.LovePlusCatalogJson.CreateSerializer();
                index = serializer.Deserialize<Index>(reader);
            }
            if (index?.schema != "loveplus-full-resource-index-v1" ||
                index.kind != "image" || index.entries == null)
            {
                throw new InvalidDataException("Unsupported fashion image archive.");
            }
            entries = index.entries.ToDictionary(value => value.path, StringComparer.Ordinal);
        }

        public byte[] Read(LovePlusFashionTextureOverrideData texture)
        {
            if (texture == null || string.IsNullOrEmpty(texture.path) ||
                !entries.TryGetValue(texture.path, out var entry))
            {
                throw new InvalidDataException("Fashion texture is missing: " + texture?.path);
            }
            return ReadEntryWithOptionalStream(entry, texture.path, sharedStream: null, sharedPackName: null);
        }

        public byte[][] ReadMipChain(LovePlusFashionTextureOverrideData texture)
        {
            if (texture == null || string.IsNullOrEmpty(texture.path))
                throw new InvalidDataException("Fashion texture is missing: " + texture?.path);
            var mipPaths = texture.mip_paths;
            var count = 1 + (mipPaths?.Length ?? 0);
            var resolvedEntries = new Entry[count];
            var resolvedPaths = new string[count];
            resolvedPaths[0] = texture.path;
            if (!entries.TryGetValue(texture.path, out resolvedEntries[0]))
                throw new InvalidDataException("Fashion texture is missing: " + texture.path);
            var sharedPack = resolvedEntries[0].pack;
            var singlePack = !string.IsNullOrEmpty(sharedPack) && Path.GetFileName(sharedPack) == sharedPack;
            for (var i = 1; i < count; i++)
            {
                var mipPath = mipPaths[i - 1];
                resolvedPaths[i] = mipPath;
                if (string.IsNullOrEmpty(mipPath) || !entries.TryGetValue(mipPath, out resolvedEntries[i]))
                    throw new InvalidDataException("Fashion texture is missing: " + mipPath);
                if (!string.Equals(resolvedEntries[i].pack, sharedPack, StringComparison.Ordinal))
                    singlePack = false;
            }
            var result = new byte[count][];
            if (singlePack && count > 1)
            {
                var packPath = Path.Combine(directory, sharedPack);
                using (var stream = new FileStream(packPath, FileMode.Open, FileAccess.Read, FileShare.Read, 32768, FileOptions.RandomAccess))
                {
                    for (var i = 0; i < count; i++)
                        result[i] = ReadEntryWithOptionalStream(resolvedEntries[i], resolvedPaths[i], stream, sharedPack);
                }
                return result;
            }
            for (var i = 0; i < count; i++)
                result[i] = ReadEntryWithOptionalStream(resolvedEntries[i], resolvedPaths[i], sharedStream: null, sharedPackName: null);
            return result;
        }

        private byte[] ReadEntryWithOptionalStream(Entry entry, string requestedPath, FileStream sharedStream, string sharedPackName)
        {
            if (entry.offset < 0 || entry.length <= 0 || entry.length > 32 * 1024 * 1024 ||
                string.IsNullOrEmpty(entry.pack) || Path.GetFileName(entry.pack) != entry.pack)
            {
                throw new InvalidDataException("Invalid fashion texture range: " + requestedPath);
            }
            var (_, packLength, packTicks) = GetPackIdentity(entry.pack);
            var bytes = new byte[entry.length];
            if (sharedStream != null && string.Equals(sharedPackName, entry.pack, StringComparison.Ordinal))
            {
                ReadRangeFromStream(sharedStream, entry, requestedPath, bytes);
            }
            else
            {
                var packPath = Path.Combine(directory, entry.pack);
                using (var file = new FileStream(packPath, FileMode.Open, FileAccess.Read, FileShare.Read, 32768, FileOptions.RandomAccess))
                {
                    ReadRangeFromStream(file, entry, requestedPath, bytes);
                }
            }

            var alreadyVerified = false;
            lock (verifiedEntriesLock)
            {
                if (verifiedEntries.TryGetValue(entry.path, out var verified) &&
                    verified.PackLength == packLength &&
                    verified.PackLastWriteTicks == packTicks)
                {
                    alreadyVerified = true;
                }
            }
            if (!alreadyVerified)
            {
                VerifyEntrySha256(bytes, entry.sha256, requestedPath);
                lock (verifiedEntriesLock)
                {
                    verifiedEntries[entry.path] = (packLength, packTicks);
                }
            }
            return bytes;
        }

        private static void ReadRangeFromStream(FileStream file, Entry entry, string requestedPath, byte[] destination)
        {
            if (entry.offset > file.Length - entry.length)
                throw new InvalidDataException("Fashion texture exceeds archive: " + requestedPath);
            file.Position = entry.offset;
            var position = 0;
            while (position < destination.Length)
            {
                var count = file.Read(destination, position, destination.Length - position);
                if (count == 0) throw new EndOfStreamException(requestedPath);
                position += count;
            }
        }

        private static void VerifyEntrySha256(byte[] bytes, string expectedHex, string requestedPath)
        {
            if (string.IsNullOrEmpty(expectedHex) || expectedHex.Length != 64)
                throw new InvalidDataException("Fashion texture hash mismatch: " + requestedPath);
            byte[] hash;
            using (var sha = SHA256.Create())
            {
                hash = sha.ComputeHash(bytes);
            }
            for (var i = 0; i < 32; i++)
            {
                var b = hash[i];
                var hi = NibbleToHexLower(b >> 4);
                var lo = NibbleToHexLower(b & 0xF);
                var c0 = char.ToLowerInvariant(expectedHex[i * 2]);
                var c1 = char.ToLowerInvariant(expectedHex[i * 2 + 1]);
                if (hi != c0 || lo != c1)
                    throw new InvalidDataException("Fashion texture hash mismatch: " + requestedPath);
            }
        }

        private static char NibbleToHexLower(int value) =>
            (char)(value < 10 ? ('0' + value) : ('a' + (value - 10)));

        private (string IdentityPrefix, long Length, long LastWriteTicks) GetPackIdentity(string pack)
        {
            var nowTicks = System.Diagnostics.Stopwatch.GetTimestamp();
            var ttlTicks = System.Diagnostics.Stopwatch.Frequency * 2L;
            lock (packIdentityLock)
            {
                if (packIdentityCache.TryGetValue(pack, out var cached) && nowTicks < cached.ExpiresAtTicks)
                    return (cached.IdentityPrefix, cached.Length, cached.LastWriteTicks);
            }
            var file = new FileInfo(Path.Combine(directory, pack));
            var length = file.Exists ? file.Length : -1L;
            var writeTicks = file.Exists ? file.LastWriteTimeUtc.Ticks : -1L;
            var prefix = $"{file.FullName}:{length}:{writeTicks}";
            lock (packIdentityLock)
            {
                packIdentityCache[pack] = (prefix, length, writeTicks, nowTicks + ttlTicks);
            }
            return (prefix, length, writeTicks);
        }

        public string MipChainIdentity(string name, IEnumerable<string> paths)
        {
            // Resource edits invalidate cached uploads without rebuilding APKs.
            // Include the whole mip chain and source name (used by tex_change).
            return name + "\n" + string.Join("\n", paths.Select(path =>
            {
                if (!entries.TryGetValue(path, out var entry))
                    throw new InvalidDataException("Fashion texture is missing: " + path);
                var (packPrefix, _, _) = GetPackIdentity(entry.pack);
                return $"{packPrefix}:{entry.offset}:{entry.length}:{entry.sha256}:{path}";
            }));
        }

        public static string NormalizeName(string name)
        {
            if (string.IsNullOrEmpty(name)) return string.Empty;
            var value = Path.GetFileNameWithoutExtension(name);
            return value.StartsWith("Textures__", StringComparison.Ordinal)
                ? value.Substring("Textures__".Length)
                : value;
        }
    }
}
