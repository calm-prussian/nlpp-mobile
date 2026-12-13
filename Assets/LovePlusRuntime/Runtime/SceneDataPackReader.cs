using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;

namespace LovePlus.Scenario
{
    [Serializable]
    public sealed class SceneDataIndexDocument
    {
        public string schema;
        public string pack;
        public string pack_sha256;
        public int scene_count;
        public SceneDataIndexEntry[] entries = Array.Empty<SceneDataIndexEntry>();

        public static SceneDataIndexDocument FromJson(string json)
        {
            var index = LovePlus.Content.LovePlusCatalogJson.Deserialize<SceneDataIndexDocument>(json);
            if (index == null || index.schema != "loveplus-scene-data-index-v1")
            {
                throw new FormatException($"Unsupported SceneData index schema: {index?.schema ?? "<missing>"}");
            }

            index.entries ??= Array.Empty<SceneDataIndexEntry>();
            if (index.scene_count != index.entries.Length)
            {
                throw new FormatException(
                    $"SceneData index declares {index.scene_count} scenes but contains {index.entries.Length} entries.");
            }

            return index;
        }
    }

    [Serializable]
    public sealed class SceneDataIndexEntry
    {
        public string scene_id;
        public string bank;
        public string name;
        public long offset;
        public int length;
        public int uncompressed_length;
        public int object_count;
        public string sha256;
    }

    [Serializable]
    public sealed class SceneDataDocument
    {
        public string schema;
        public string id;
        public string bank;
        public string name;
        public string pairing_status;
        public SceneDataObject[] objects = Array.Empty<SceneDataObject>();

        public SceneDataObject RequireObject(int objectIndex)
        {
            foreach (var candidate in objects ?? Array.Empty<SceneDataObject>())
            {
                if (candidate != null && candidate.index == objectIndex)
                {
                    return candidate;
                }
            }

            throw new FormatException($"SceneData {id} has no object {objectIndex}.");
        }
    }

    [Serializable]
    public sealed class SceneDataObject
    {
        private static readonly UTF8Encoding NativeUtf8 = new UTF8Encoding(false, true);
        public string id;
        public int index;
        public SceneDataText[] texts = Array.Empty<SceneDataText>();
        public SceneDataRecord[] records = Array.Empty<SceneDataRecord>();

        public string TextAt(int index)
        {
            foreach (var text in texts ?? Array.Empty<SceneDataText>())
            {
                if (text != null && text.index == index)
                {
                    return text.value;
                }
            }

            throw new FormatException($"SceneData object {id} has no text {index}.");
        }

        public byte[] NativeTextBytesAt(int index)
        {
            var text = (texts ?? Array.Empty<SceneDataText>()).FirstOrDefault(value => value?.index == index);
            if (text == null) throw new FormatException($"SceneData object {id} has no text {index}.");
            if (text.native_utf8_base64 == null && !text.native_utf8_byte_length.HasValue) return null;
            if (text.native_utf8_base64 == null || !text.native_utf8_byte_length.HasValue)
                throw new FormatException("Incomplete native dialogue byte metadata.");
            var bytes = Convert.FromBase64String(text.native_utf8_base64);
            string decoded;
            try { decoded = NativeUtf8.GetString(bytes); }
            catch (DecoderFallbackException error) { throw new FormatException("Invalid native dialogue UTF-8.", error); }
            if (bytes.Length != text.native_utf8_byte_length.Value ||
                !string.Equals(decoded, text.value, StringComparison.Ordinal))
                throw new FormatException("Native dialogue bytes do not match their source text.");
            return bytes;
        }
    }

    [Serializable]
    public sealed class SceneDataText
    {
        public string id;
        public int index;
        public string value;
        public string native_utf8_base64;
        public int? native_utf8_byte_length;
    }

    [Serializable]
    public sealed class SceneDataRecord
    {
        public string id;
        public int index;
        public int record_type;
        public string kind;
        public int speaker_text_index;
        public int dialogue_text_index;
        public int option_text_index;
        public int next_text_index_candidate;
        public int next_token_type_candidate;
        public long raw_next_or_flags;
        public SceneDataValue[] values = Array.Empty<SceneDataValue>();
    }

    [Serializable]
    public sealed class SceneDataValue
    {
        public string id;
        public int index;
        // Existing packs preserve these even when the normal Siren lookup
        // has no voice object. Missing raw metadata is not voice/timing zero.
        public long? raw_value0;
        public long? raw_value1;
        public SceneDataVoice voice;
    }

    [Serializable]
    public sealed class SceneDataVoice
    {
        public long voice_id;
        public long timing_value;
        public string wav;
        public string evidence;
    }

    public sealed class SceneDataPackReader : IDisposable
    {
        private const int HeaderSize = 12;
        private const int RecordHeaderSize = 8;
        private readonly Stream packStream;
        private readonly bool ownsStream;
        private readonly Dictionary<string, SceneDataIndexEntry> entries;
        private readonly object streamLock = new object();

        public SceneDataPackReader(string indexJson, string packPath)
            : this(indexJson, File.OpenRead(packPath), true)
        {
        }

        public SceneDataPackReader(string indexJson, Stream stream, bool ownsStream = false)
            : this(SceneDataIndexDocument.FromJson(indexJson), stream, ownsStream)
        {
        }

        public SceneDataPackReader(SceneDataIndexDocument index, Stream stream, bool ownsStream = false)
        {
            if (stream == null || !stream.CanRead || !stream.CanSeek)
            {
                throw new ArgumentException("SceneData pack stream must be readable and seekable.", nameof(stream));
            }

            Index = index ?? throw new ArgumentNullException(nameof(index));
            packStream = stream;
            this.ownsStream = ownsStream;
            entries = Index.entries.ToDictionary(entry => entry.scene_id, StringComparer.Ordinal);
            ValidatePackHeader();
        }

        public SceneDataIndexDocument Index { get; }

        public SceneDataDocument ReadScene(string sceneId)
        {
            if (!entries.TryGetValue(sceneId, out var entry))
            {
                throw new KeyNotFoundException($"SceneData index has no scene {sceneId}.");
            }

            byte[] compressed;
            lock (streamLock)
            {
                packStream.Seek(entry.offset - RecordHeaderSize, SeekOrigin.Begin);
                var storedCompressedLength = ReadInt32LittleEndian(packStream);
                var storedJsonLength = ReadInt32LittleEndian(packStream);
                if (storedCompressedLength != entry.length || storedJsonLength != entry.uncompressed_length)
                {
                    throw new FormatException($"SceneData record header disagrees with index for {sceneId}.");
                }

                compressed = ReadExactly(packStream, storedCompressedLength);
            }

            var jsonBytes = DecompressZlib(compressed, entry.uncompressed_length);
            using (var sha256 = SHA256.Create())
            {
                var actualHash = BytesToHex(sha256.ComputeHash(jsonBytes));
                if (!string.Equals(actualHash, entry.sha256, StringComparison.OrdinalIgnoreCase))
                {
                    throw new FormatException($"SceneData JSON checksum mismatch for {sceneId}.");
                }
            }

            var scene = LovePlus.Content.LovePlusCatalogJson.Deserialize<SceneDataDocument>(Encoding.UTF8.GetString(jsonBytes));
            if (scene == null || scene.schema != "loveplus-scene-data-v1" || scene.id != sceneId)
            {
                throw new FormatException($"Invalid SceneData payload for {sceneId}.");
            }

            scene.objects ??= Array.Empty<SceneDataObject>();
            if (scene.objects.Length != entry.object_count)
            {
                throw new FormatException(
                    $"SceneData {sceneId} contains {scene.objects.Length} objects; index declares {entry.object_count}.");
            }

            return scene;
        }

        public void Dispose()
        {
            if (ownsStream)
            {
                packStream.Dispose();
            }
        }

        private void ValidatePackHeader()
        {
            lock (streamLock)
            {
                packStream.Seek(0, SeekOrigin.Begin);
                var header = ReadExactly(packStream, HeaderSize);
                if (header[0] != (byte)'L' || header[1] != (byte)'P' ||
                    header[2] != (byte)'S' || header[3] != (byte)'D')
                {
                    throw new FormatException("SceneData pack has an invalid magic value.");
                }

                var version = ReadInt32LittleEndian(header, 4);
                var count = ReadInt32LittleEndian(header, 8);
                if (version != 1 || count != Index.scene_count)
                {
                    throw new FormatException(
                        $"SceneData pack header is version {version}, count {count}; expected version 1, count {Index.scene_count}.");
                }
            }
        }

        private static byte[] DecompressZlib(byte[] compressed, int expectedLength)
        {
            if (compressed.Length < 6)
            {
                throw new FormatException("Truncated zlib stream.");
            }

            var cmf = compressed[0];
            var flg = compressed[1];
            if ((cmf & 0x0f) != 8 || ((cmf << 8) + flg) % 31 != 0 || (flg & 0x20) != 0)
            {
                throw new FormatException("Unsupported zlib header.");
            }

            byte[] output;
            using (var source = new MemoryStream(compressed, 2, compressed.Length - 6, false))
            using (var deflate = new DeflateStream(source, CompressionMode.Decompress))
            using (var target = new MemoryStream(expectedLength))
            {
                deflate.CopyTo(target);
                output = target.ToArray();
            }

            if (output.Length != expectedLength)
            {
                throw new FormatException(
                    $"SceneData zlib payload expands to {output.Length} bytes; expected {expectedLength}.");
            }

            var storedAdler = ((uint)compressed[compressed.Length - 4] << 24) |
                              ((uint)compressed[compressed.Length - 3] << 16) |
                              ((uint)compressed[compressed.Length - 2] << 8) |
                              compressed[compressed.Length - 1];
            if (Adler32(output) != storedAdler)
            {
                throw new FormatException("SceneData zlib Adler-32 mismatch.");
            }

            return output;
        }

        private static uint Adler32(byte[] data)
        {
            const uint modulus = 65521;
            uint a = 1;
            uint b = 0;
            foreach (var value in data)
            {
                a = (a + value) % modulus;
                b = (b + a) % modulus;
            }
            return (b << 16) | a;
        }

        private static byte[] ReadExactly(Stream stream, int count)
        {
            var result = new byte[count];
            var offset = 0;
            while (offset < count)
            {
                var read = stream.Read(result, offset, count - offset);
                if (read <= 0)
                {
                    throw new EndOfStreamException($"Expected {count} bytes, received {offset}.");
                }
                offset += read;
            }
            return result;
        }

        private static int ReadInt32LittleEndian(Stream stream)
        {
            return ReadInt32LittleEndian(ReadExactly(stream, 4), 0);
        }

        private static int ReadInt32LittleEndian(byte[] data, int offset)
        {
            return data[offset] |
                   (data[offset + 1] << 8) |
                   (data[offset + 2] << 16) |
                   (data[offset + 3] << 24);
        }

        private static string BytesToHex(byte[] value)
        {
            var builder = new StringBuilder(value.Length * 2);
            foreach (var item in value)
            {
                builder.Append(item.ToString("x2"));
            }
            return builder.ToString();
        }
    }
}
