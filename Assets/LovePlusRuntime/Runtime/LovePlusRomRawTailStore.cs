using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Newtonsoft.Json;

namespace LovePlus.Content
{
    [Serializable]
    public sealed class LovePlusRomRawTailIndex
    {
        public const string Schema = "loveplus-rom-raw-tail-v1";
        public string schema;
        public int entryCount;
        public long rawBytes;
        public long storedBytes;
        public LovePlusRomRawTailPack[] packs = Array.Empty<LovePlusRomRawTailPack>();
        public LovePlusRomRawTailEntry[] entries = Array.Empty<LovePlusRomRawTailEntry>();
    }

    [Serializable]
    public sealed class LovePlusRomRawTailPack
    {
        public string path;
        public long size;
        public int entryCount;
        public string sha256;
    }

    [Serializable]
    public sealed class LovePlusRomRawTailEntry
    {
        public string key;
        public string pack;
        public long offset;
        public long length;
        public long uncompressedLength;
        public string compression;
        public string sha256;
    }

    /// <summary>
    /// Lazy-mounted read-only runtime store for `rom/raw-archive/` (100% fallback raw 3DS ROM assets:
    /// NLP_01/02 .sbin2 scripts, all .bclyt layouts, all .bclan animations, .dmst, dictionary, and
    /// proprietary img.bin binary tables). Costs zero startup time and zero RAM until first queried.
    /// </summary>
    public sealed class LovePlusRomRawTailStore : IDisposable
    {
        public const string IndexRelativePath = "rom/raw-archive/index.json";
        private const string RomLocalIndexRelativePath = "raw-archive/index.json";
        private const long MaxCacheBytes = 16L * 1024L * 1024L;
        private const int MaxSingleCachedEntryBytes = 4 * 1024 * 1024;

        private readonly Dictionary<string, LovePlusRomRawTailEntry> entries;
        private readonly Dictionary<string, string> packPaths;
        private readonly Dictionary<string, byte[]> cache = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        private readonly LinkedList<string> lru = new LinkedList<string>();
        private readonly Dictionary<string, LinkedListNode<string>> lruNodes =
            new Dictionary<string, LinkedListNode<string>>(StringComparer.Ordinal);
        private long cachedBytes;
        private bool disposed;

        private LovePlusRomRawTailStore(
            Dictionary<string, LovePlusRomRawTailEntry> entries,
            Dictionary<string, string> packPaths)
        {
            this.entries = entries;
            this.packPaths = packPaths;
        }

        public int EntryCount => entries.Count;

        public static LovePlusRomRawTailStore TryMount(string root)
        {
            if (string.IsNullOrWhiteSpace(root)) return null;
            var fullRoot = Path.GetFullPath(root);
            string indexPath = null;
            var candidateOuter = LovePlusOfflineContent.SafeCombine(fullRoot, IndexRelativePath);
            if (File.Exists(candidateOuter))
            {
                indexPath = candidateOuter;
            }
            else
            {
                var candidateInner = LovePlusOfflineContent.SafeCombine(fullRoot, RomLocalIndexRelativePath);
                if (File.Exists(candidateInner))
                    indexPath = candidateInner;
            }
            if (indexPath == null) return null;

            var index = JsonConvert.DeserializeObject<LovePlusRomRawTailIndex>(File.ReadAllText(indexPath, Encoding.UTF8));
            if (index == null || index.schema != LovePlusRomRawTailIndex.Schema || index.entries == null)
                throw new InvalidDataException("ROM raw-archive index is missing or incompatible.");

            var romDir = Path.GetDirectoryName(Path.GetDirectoryName(indexPath));
            var contentOuter = Path.GetDirectoryName(romDir) ?? fullRoot;

            var packs = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var pack in index.packs ?? Array.Empty<LovePlusRomRawTailPack>())
            {
                if (pack == null || string.IsNullOrWhiteSpace(pack.path))
                    throw new InvalidDataException("ROM raw-archive contains an empty pack path.");
                if (packs.ContainsKey(pack.path))
                    throw new InvalidDataException("Duplicate ROM raw-archive pack: " + pack.path);
                var resolved = ResolvePackFilePath(contentOuter, romDir, pack.path);
                if (!File.Exists(resolved) || new FileInfo(resolved).Length != pack.size)
                    throw new InvalidDataException("Missing or incomplete ROM raw-archive pack: " + pack.path);
                packs.Add(pack.path, resolved);
            }

            var lookup = new Dictionary<string, LovePlusRomRawTailEntry>(index.entries.Length, StringComparer.Ordinal);
            foreach (var entry in index.entries)
            {
                if (entry == null || string.IsNullOrWhiteSpace(entry.key) || string.IsNullOrWhiteSpace(entry.pack))
                    throw new InvalidDataException("ROM raw-archive contains an invalid entry.");
                if (lookup.ContainsKey(entry.key))
                    throw new InvalidDataException("Duplicate ROM raw-archive key: " + entry.key);
                if (!packs.TryGetValue(entry.pack, out var fullPack))
                    throw new InvalidDataException("ROM raw-archive entry references unknown pack: " + entry.pack);
                var packLen = new FileInfo(fullPack).Length;
                if (entry.offset < 0 || entry.length < 0 || entry.offset > packLen || entry.length > packLen - entry.offset)
                    throw new InvalidDataException("ROM raw-archive entry slice is out of bounds: " + entry.key);
                if (!string.IsNullOrEmpty(entry.compression) &&
                    entry.compression != "none" && entry.compression != "deflate" && entry.compression != "gzip")
                    throw new InvalidDataException("Unsupported ROM raw-archive compression: " + entry.compression);
                lookup.Add(entry.key, entry);
            }

            return new LovePlusRomRawTailStore(lookup, packs);
        }

        private static string ResolvePackFilePath(string contentOuter, string romDir, string packRel)
        {
            var primary = LovePlusOfflineContent.SafeCombine(contentOuter, packRel);
            if (File.Exists(primary)) return primary;
            if (packRel.StartsWith("rom/", StringComparison.Ordinal))
            {
                var stripped = packRel.Substring(4);
                var secondary = LovePlusOfflineContent.SafeCombine(romDir, stripped);
                if (File.Exists(secondary)) return secondary;
            }
            return primary;
        }

        public bool Contains(string key) =>
            !disposed && !string.IsNullOrEmpty(key) && entries.ContainsKey(NormalizeKey(key));

        public IReadOnlyList<string> ListKeys(string prefix = null)
        {
            if (disposed) return Array.Empty<string>();
            if (string.IsNullOrEmpty(prefix))
                return entries.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray();
            var norm = NormalizeKey(prefix);
            return entries.Keys
                .Where(k => k.StartsWith(norm, StringComparison.Ordinal))
                .OrderBy(k => k, StringComparer.Ordinal)
                .ToArray();
        }

        public bool TryReadBytes(string key, out byte[] bytes)
        {
            bytes = null;
            if (disposed || string.IsNullOrEmpty(key)) return false;
            var norm = NormalizeKey(key);
            if (!entries.TryGetValue(norm, out var entry)) return false;

            lock (cache)
            {
                if (cache.TryGetValue(norm, out var hit))
                {
                    if (lruNodes.TryGetValue(norm, out var node))
                    {
                        lru.Remove(node);
                        lru.AddFirst(node);
                    }
                    bytes = hit;
                    return true;
                }
            }

            bytes = ReadAndDecompress(entry);
            if (bytes.Length <= MaxSingleCachedEntryBytes)
            {
                lock (cache)
                {
                    if (!cache.ContainsKey(norm))
                    {
                        cache[norm] = bytes;
                        lruNodes[norm] = lru.AddFirst(norm);
                        cachedBytes += bytes.Length;
                        while (cachedBytes > MaxCacheBytes && lru.Last != null)
                        {
                            var victim = lru.Last.Value;
                            lru.RemoveLast();
                            lruNodes.Remove(victim);
                            if (cache.TryGetValue(victim, out var old))
                            {
                                cachedBytes -= old.Length;
                                cache.Remove(victim);
                            }
                        }
                    }
                }
            }
            return true;
        }

        private byte[] ReadAndDecompress(LovePlusRomRawTailEntry entry)
        {
            var fullPack = packPaths[entry.pack];
            var stored = new byte[checked((int)entry.length)];
            using (var fs = new FileStream(fullPack, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                fs.Seek(entry.offset, SeekOrigin.Begin);
                var offset = 0;
                while (offset < stored.Length)
                {
                    var count = fs.Read(stored, offset, stored.Length - offset);
                    if (count <= 0) throw new EndOfStreamException("Unexpected EOF reading ROM raw-archive: " + entry.key);
                    offset += count;
                }
            }

            if (string.IsNullOrEmpty(entry.compression) || entry.compression == "none")
                return stored;

            using var input = new MemoryStream(stored, writable: false);
            using Stream decompressor = entry.compression == "gzip"
                ? (Stream)new GZipStream(input, CompressionMode.Decompress)
                : new DeflateStream(input, CompressionMode.Decompress);

            if (entry.uncompressedLength > 0 && entry.uncompressedLength <= 256L * 1024L * 1024L)
            {
                var expected = new byte[(int)entry.uncompressedLength];
                var readTotal = 0;
                while (readTotal < expected.Length)
                {
                    var count = decompressor.Read(expected, readTotal, expected.Length - readTotal);
                    if (count <= 0) break;
                    readTotal += count;
                }
                if (readTotal != expected.Length)
                    throw new InvalidDataException("Decompressed length mismatch for ROM raw-archive entry: " + entry.key);
                return expected;
            }

            using var output = new MemoryStream();
            decompressor.CopyTo(output);
            return output.ToArray();
        }

        private static string NormalizeKey(string key) => key.Trim().Replace('\\', '/').TrimStart('/');

        public void TrimCaches()
        {
            lock (cache)
            {
                cache.Clear();
                lru.Clear();
                lruNodes.Clear();
                cachedBytes = 0;
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            TrimCaches();
        }
    }
}
