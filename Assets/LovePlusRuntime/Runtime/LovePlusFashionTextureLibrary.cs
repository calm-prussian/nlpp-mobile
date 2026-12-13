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

        private readonly string directory;
        private readonly Dictionary<string, Entry> entries;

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
            if (entry.offset < 0 || entry.length <= 0 || entry.length > 32 * 1024 * 1024 ||
                string.IsNullOrEmpty(entry.pack) || Path.GetFileName(entry.pack) != entry.pack)
            {
                throw new InvalidDataException("Invalid fashion texture range: " + texture.path);
            }
            var bytes = new byte[entry.length];
            using (var file = File.OpenRead(Path.Combine(directory, entry.pack)))
            {
                if (entry.offset > file.Length - entry.length)
                    throw new InvalidDataException("Fashion texture exceeds archive: " + texture.path);
                file.Position = entry.offset;
                var position = 0;
                while (position < bytes.Length)
                {
                    var count = file.Read(bytes, position, bytes.Length - position);
                    if (count == 0) throw new EndOfStreamException(texture.path);
                    position += count;
                }
            }
            using (var sha = SHA256.Create())
            {
                var actual = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
                if (!string.Equals(actual, entry.sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Fashion texture hash mismatch: " + texture.path);
            }
            return bytes;
        }

        public byte[][] ReadMipChain(LovePlusFashionTextureOverrideData texture) =>
            new[] { texture.path }.Concat(texture.mip_paths ?? Array.Empty<string>())
                .Select(path => Read(new LovePlusFashionTextureOverrideData { name = texture.name, path = path })).ToArray();

        public string MipChainIdentity(string name, IEnumerable<string> paths)
        {
            // Resource edits invalidate cached uploads without rebuilding APKs.
            // Include the whole mip chain and source name (used by tex_change).
            return name + "\n" + string.Join("\n", paths.Select(path =>
            {
                if (!entries.TryGetValue(path, out var entry))
                    throw new InvalidDataException("Fashion texture is missing: " + path);
                var file = new FileInfo(Path.Combine(directory, entry.pack));
                return $"{file.FullName}:{file.Length}:{file.LastWriteTimeUtc.Ticks}:{entry.offset}:{entry.length}:{entry.sha256}:{path}";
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
