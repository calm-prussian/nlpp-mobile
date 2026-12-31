using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using LovePlus.Content;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.Networking;

namespace LovePlus.Demo
{
    public sealed class LovePlusExternalScenarioVoiceLoader : MonoBehaviour
    {
        private const string FullVoiceIndexSchema = "loveplus-full-resource-index-v1";
        private const uint BinaryVoiceCacheMagic = 0x4C505649u; // "LPVI"
        private const int BinaryVoiceCacheVersion = 1;
        private const byte VoiceCodecRaw = 0;
        private const byte VoiceCodecPcm16 = 1;
        private const byte VoiceCodecVorbis = 2;
        private const int MaximumCachedPackedVoices = 128;
        private static readonly Unity.Profiling.ProfilerMarker PreloadFileMarker =
            new Unity.Profiling.ProfilerMarker("LovePlus.Appearance.VoicePreloadFile");
        private static readonly Unity.Profiling.ProfilerMarker PreloadRequestMarker =
            new Unity.Profiling.ProfilerMarker("LovePlus.Appearance.VoicePreloadRequest");
        private static readonly Unity.Profiling.ProfilerMarker PreloadSendMarker =
            new Unity.Profiling.ProfilerMarker("LovePlus.Appearance.VoicePreloadSend");
        private static readonly Unity.Profiling.ProfilerMarker PreloadContentMarker =
            new Unity.Profiling.ProfilerMarker("LovePlus.Appearance.VoicePreloadContent");

        [Serializable]
        private sealed class FullVoiceIndex
        {
            public string schema;
            public string kind;
            public List<FullVoiceEntry> entries = new List<FullVoiceEntry>();
        }

        [Serializable]
        private sealed class FullVoiceEntry
        {
            public string id;
            public string pack;
            public long offset;
            public long length;
            public string codec;
            public int frames;
            public int channels;
            public int sampleRate;
        }

        private readonly struct PackedVoiceRecord
        {
            public readonly long Offset;
            public readonly int Length;
            public readonly int Frames;
            public readonly int SampleRate;
            public readonly ushort PackIndex;
            public readonly byte Channels;
            public readonly byte Codec;

            public PackedVoiceRecord(
                long offset,
                int length,
                int frames,
                int sampleRate,
                ushort packIndex,
                byte channels,
                byte codec)
            {
                Offset = offset;
                Length = length;
                Frames = frames;
                SampleRate = sampleRate;
                PackIndex = packIndex;
                Channels = channels;
                Codec = codec;
            }
        }

        private sealed class LoadedVoiceIndexTable
        {
            public string[] PackNames = Array.Empty<string>();
            public Dictionary<uint, PackedVoiceRecord> Voices =
                new Dictionary<uint, PackedVoiceRecord>();
        }

        private static readonly uint[] ScheduleReactionVoiceIds =
        {
            27770, 27775, 27780, 27785,
            55943, 55948, 55953, 55958,
            84045, 84050, 84055, 84060
        };

        private readonly Dictionary<uint, AudioClip> clips =
            new Dictionary<uint, AudioClip>();
        private Dictionary<uint, PackedVoiceRecord> packedVoices =
            new Dictionary<uint, PackedVoiceRecord>();
        private string[] voicePackNames = Array.Empty<string>();
        private readonly Queue<uint> packedVoiceCacheOrder = new Queue<uint>();
        private UnityScenarioPresentationSink presentation;
        private string packedVoiceDirectory;

        private Task<LoadedVoiceIndexTable> indexPreparation;

        public Task PrepareIndexAsync(string contentRoot = null, bool synchronous = false)
        {
            if (indexPreparation == null)
            {
                packedVoiceDirectory = Path.Combine(contentRoot ?? LovePlusExternalContentRoot.DefaultPath,
                    "audio", "voice", "all");
                var path = Path.Combine(packedVoiceDirectory, "index.json");
                string cacheRoot = null;
                try
                {
                    if (!string.IsNullOrWhiteSpace(Application.temporaryCachePath))
                        cacheRoot = Path.Combine(Application.temporaryCachePath, "loveplus-voiceidx-v1");
                }
                catch
                {
                }
                indexPreparation = synchronous
                    ? Task.FromResult(ReadOrLoadCachedVoiceIndex(path, cacheRoot))
                    : Task.Run(() => ReadOrLoadCachedVoiceIndex(path, cacheRoot));
            }
            return indexPreparation;
        }

        public void Initialize(UnityScenarioPresentationSink presentationSink)
        {
            presentation = presentationSink ??
                throw new ArgumentNullException(nameof(presentationSink));
            LoadFullVoiceIndex();
            presentation.VoiceResolver = Resolve;
            StartCoroutine(Preload());
        }

        private sealed class ShardStreamHandle : IDisposable
        {
            public readonly object Sync = new object();
            public readonly FileStream Stream;
            public readonly long Length;

            public ShardStreamHandle(string path)
            {
                Stream = new FileStream(
                    path,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.Read,
                    bufferSize: 4096,
                    FileOptions.RandomAccess);
                Length = Stream.Length;
            }

            public void Dispose() => Stream.Dispose();
        }

        private readonly object predecodedPcmLock = new object();
        private readonly Dictionary<uint, LovePlusVorbisDecoder.DecodedPcm> predecodedVorbisPcm =
            new Dictionary<uint, LovePlusVorbisDecoder.DecodedPcm>();
        private readonly Queue<uint> predecodedVorbisOrder = new Queue<uint>();
        private readonly Dictionary<uint, Task<LovePlusVorbisDecoder.DecodedPcm>> predecodingTasks =
            new Dictionary<uint, Task<LovePlusVorbisDecoder.DecodedPcm>>();
        private readonly object shardStreamsLock = new object();
        private readonly Dictionary<string, ShardStreamHandle> openShardStreams =
            new Dictionary<string, ShardStreamHandle>(StringComparer.Ordinal);
        private bool destroyed;
        private const int MaxPredecodedVoices = 4;

        /// <summary>
        /// Pre-reads and Vorbis-decodes an upcoming voice line on a worker thread so
        /// main-thread dialogue advance only performs AudioClip.Create + SetData.
        /// </summary>
        public void PreloadVoice(uint voiceId)
        {
            if (voiceId == 0 || clips.ContainsKey(voiceId)) return;
            if (!packedVoices.TryGetValue(voiceId, out var entry) || entry.Codec != VoiceCodecVorbis) return;
            var dir = packedVoiceDirectory;
            var packName = GetVoicePackName(entry.PackIndex);
            if (string.IsNullOrEmpty(packName)) return;
            lock (predecodedPcmLock)
            {
                if (predecodedVorbisPcm.ContainsKey(voiceId) || predecodingTasks.ContainsKey(voiceId))
                    return;

                Task<LovePlusVorbisDecoder.DecodedPcm> decodeTask = null;
                decodeTask = Task.Run(() =>
                {
                    try
                    {
                        var bytes = ReadPackedVoiceBytesPooled(dir, packName, entry.Offset, entry.Length);
                        var pcm = LovePlusVorbisDecoder.DecodeToPcm(bytes, entry.Frames, entry.Channels, entry.SampleRate);
                        lock (predecodedPcmLock)
                        {
                            if (!predecodedVorbisPcm.ContainsKey(voiceId))
                            {
                                predecodedVorbisPcm[voiceId] = pcm;
                                predecodedVorbisOrder.Enqueue(voiceId);
                                while (predecodedVorbisOrder.Count > MaxPredecodedVoices)
                                {
                                    var evicted = predecodedVorbisOrder.Dequeue();
                                    predecodedVorbisPcm.Remove(evicted);
                                }
                            }
                        }
                        return pcm;
                    }
                    finally
                    {
                        lock (predecodedPcmLock)
                        {
                            if (predecodingTasks.TryGetValue(voiceId, out var registered) && ReferenceEquals(registered, decodeTask))
                                predecodingTasks.Remove(voiceId);
                        }
                    }
                });
                predecodingTasks[voiceId] = decodeTask;
            }
        }

        internal AudioClip ResolveCompanionVoice(uint voiceId)
        {
            if (packedVoices.Count == 0) LoadFullVoiceIndex();
            return Resolve(voiceId);
        }

        private AudioClip Resolve(uint voiceId)
        {
            if (clips.TryGetValue(voiceId, out var clip))
            {
                return clip;
            }
            if (!packedVoices.TryGetValue(voiceId, out var entry))
            {
                return null;
            }

            try
            {
                var hasPredecoded = false;
                LovePlusVorbisDecoder.DecodedPcm predecoded = default;
                Task<LovePlusVorbisDecoder.DecodedPcm> inflightTask = null;
                lock (predecodedPcmLock)
                {
                    if (predecodedVorbisPcm.TryGetValue(voiceId, out predecoded))
                    {
                        predecodedVorbisPcm.Remove(voiceId);
                        hasPredecoded = true;
                    }
                    else
                    {
                        predecodingTasks.TryGetValue(voiceId, out inflightTask);
                    }
                }

                if (!hasPredecoded && inflightTask != null)
                {
                    try
                    {
                        predecoded = inflightTask.GetAwaiter().GetResult();
                        hasPredecoded = true;
                        lock (predecodedPcmLock)
                            predecodedVorbisPcm.Remove(voiceId);
                    }
                    catch
                    {
                        hasPredecoded = false;
                    }
                }

                clip = hasPredecoded
                    ? LovePlusVorbisDecoder.CreateClip($"voice_{voiceId:D6}", predecoded)
                    : LoadPackedVoice(voiceId, entry);
                clips[voiceId] = clip;
                packedVoiceCacheOrder.Enqueue(voiceId);
                TrimPackedVoiceCache();
                return clip;
            }
            catch (Exception exception)
            {
                Debug.LogWarning(
                    $"LOVEPLUS_PACKED_VOICE_FAILED: voice={voiceId:D6}, " +
                    $"error={exception.Message}");
                return null;
            }
        }

        private string GetVoicePackName(ushort packIndex)
        {
            var names = voicePackNames;
            return names != null && packIndex < names.Length ? names[packIndex] : string.Empty;
        }

        private void LoadFullVoiceIndex()
        {
            try
            {
                PrepareIndexAsync();
                var loadedTable = indexPreparation.GetAwaiter().GetResult();
                voicePackNames = loadedTable?.PackNames ?? Array.Empty<string>();
                packedVoices = loadedTable?.Voices ?? new Dictionary<uint, PackedVoiceRecord>();
                Debug.Log($"LOVEPLUS_FULL_VOICE_INDEX_READY: voices={packedVoices.Count}");
            }
            catch (Exception exception)
            {
                voicePackNames = Array.Empty<string>();
                packedVoices.Clear();
                Debug.LogWarning($"LOVEPLUS_FULL_VOICE_INDEX_FAILED: error={exception.Message}");
            }
        }

        private static LoadedVoiceIndexTable ReadOrLoadCachedVoiceIndex(string indexPath, string cacheRoot)
        {
            var empty = new LoadedVoiceIndexTable();
            if (!File.Exists(indexPath))
                return empty;

            FileInfo sourceInfo = null;
            string cacheFile = null;
            if (!string.IsNullOrWhiteSpace(cacheRoot))
            {
                try
                {
                    sourceInfo = new FileInfo(indexPath);
                    var pathHash = ComputeStableFnva64(Path.GetFullPath(indexPath));
                    cacheFile = Path.Combine(cacheRoot, $"voice-index-v1-{pathHash:x16}.bin");
                    if (TryReadBinaryVoiceCache(cacheFile, indexPath, sourceInfo.Length, sourceInfo.LastWriteTimeUtc.Ticks, out var cached))
                        return cached;
                }
                catch
                {
                }
            }

            var parsed = ParseFullVoiceIndexJson(indexPath);
            if (cacheFile != null && sourceInfo != null)
            {
                try
                {
                    Directory.CreateDirectory(cacheRoot);
                    WriteBinaryVoiceCache(cacheFile, indexPath, sourceInfo.Length, sourceInfo.LastWriteTimeUtc.Ticks, parsed);
                }
                catch
                {
                }
            }
            return parsed;
        }

        private static ulong ComputeStableFnva64(string text)
        {
            var hash = 14695981039346656037UL;
            if (string.IsNullOrEmpty(text)) return hash;
            for (var i = 0; i < text.Length; i++)
            {
                hash ^= text[i];
                hash *= 1099511628211UL;
            }
            return hash;
        }

        private static bool TryReadBinaryVoiceCache(
            string cacheFile,
            string expectedSourcePath,
            long expectedSourceLength,
            long expectedLastWriteTicks,
            out LoadedVoiceIndexTable table)
        {
            table = null;
            if (!File.Exists(cacheFile))
                return false;

            using var stream = new FileStream(cacheFile, FileMode.Open, FileAccess.Read, FileShare.Read, 65536);
            using var reader = new BinaryReader(stream);
            if (reader.ReadUInt32() != BinaryVoiceCacheMagic || reader.ReadInt32() != BinaryVoiceCacheVersion)
                return false;
            var recordedPath = reader.ReadString();
            var recordedLength = reader.ReadInt64();
            var recordedTicks = reader.ReadInt64();
            if (!string.Equals(recordedPath, Path.GetFullPath(expectedSourcePath), StringComparison.Ordinal) ||
                recordedLength != expectedSourceLength ||
                recordedTicks != expectedLastWriteTicks)
            {
                return false;
            }

            var packCount = reader.ReadInt32();
            if (packCount < 0 || packCount > ushort.MaxValue)
                return false;
            var packs = new string[packCount];
            for (var i = 0; i < packCount; i++)
            {
                var name = reader.ReadString();
                if (string.IsNullOrWhiteSpace(name) || Path.GetFileName(name) != name)
                    return false;
                packs[i] = name;
            }

            var entryCount = reader.ReadInt32();
            if (entryCount < 0 || entryCount > 500000)
                return false;
            var map = new Dictionary<uint, PackedVoiceRecord>(entryCount);
            for (var i = 0; i < entryCount; i++)
            {
                var voiceId = reader.ReadUInt32();
                var offset = reader.ReadInt64();
                var length = reader.ReadInt32();
                var frames = reader.ReadInt32();
                var sampleRate = reader.ReadInt32();
                var packIdx = reader.ReadUInt16();
                var channels = reader.ReadByte();
                var codec = reader.ReadByte();
                if (packIdx >= packCount || offset < 0 || length <= 0)
                    return false;
                map[voiceId] = new PackedVoiceRecord(offset, length, frames, sampleRate, packIdx, channels, codec);
            }

            table = new LoadedVoiceIndexTable
            {
                PackNames = packs,
                Voices = map,
            };
            return true;
        }

        private static void WriteBinaryVoiceCache(
            string cacheFile,
            string sourcePath,
            long sourceLength,
            long lastWriteTicks,
            LoadedVoiceIndexTable table)
        {
            var tempFile = cacheFile + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(tempFile, FileMode.Create, FileAccess.Write, FileShare.None, 65536))
                using (var writer = new BinaryWriter(stream))
                {
                    writer.Write(BinaryVoiceCacheMagic);
                    writer.Write(BinaryVoiceCacheVersion);
                    writer.Write(Path.GetFullPath(sourcePath));
                    writer.Write(sourceLength);
                    writer.Write(lastWriteTicks);
                    writer.Write(table.PackNames.Length);
                    for (var i = 0; i < table.PackNames.Length; i++)
                        writer.Write(table.PackNames[i]);
                    writer.Write(table.Voices.Count);
                    foreach (var pair in table.Voices)
                    {
                        var rec = pair.Value;
                        writer.Write(pair.Key);
                        writer.Write(rec.Offset);
                        writer.Write(rec.Length);
                        writer.Write(rec.Frames);
                        writer.Write(rec.SampleRate);
                        writer.Write(rec.PackIndex);
                        writer.Write(rec.Channels);
                        writer.Write(rec.Codec);
                    }
                }
                if (File.Exists(cacheFile))
                    File.Delete(cacheFile);
                File.Move(tempFile, cacheFile);
            }
            catch
            {
                try { if (File.Exists(tempFile)) File.Delete(tempFile); }
                catch { }
            }
        }

        private static LoadedVoiceIndexTable ParseFullVoiceIndexJson(string indexPath)
        {
            var table = new LoadedVoiceIndexTable();
            if (!File.Exists(indexPath)) return table;
            var index = JsonConvert.DeserializeObject<FullVoiceIndex>(File.ReadAllText(indexPath));
            if (index == null || index.schema != FullVoiceIndexSchema || index.kind != "voice")
                throw new FormatException("Unsupported full voice index.");

            var packMap = new Dictionary<string, ushort>(StringComparer.Ordinal);
            var packList = new List<string>(8);
            var result = new Dictionary<uint, PackedVoiceRecord>(index.entries.Count);
            foreach (var entry in index.entries)
            {
                if (entry == null || !uint.TryParse(entry.id, out var voiceId) ||
                    string.IsNullOrWhiteSpace(entry.pack) || entry.offset < 0 ||
                    entry.length <= 0 || entry.length > int.MaxValue)
                    throw new FormatException("Full voice index has an invalid entry.");
                if (Path.GetFileName(entry.pack) != entry.pack || entry.pack.Contains("\\") || entry.pack.Contains(":"))
                    throw new FormatException("Invalid voice pack path.");
                byte codecCode;
                if (string.IsNullOrEmpty(entry.codec)) codecCode = VoiceCodecRaw;
                else if (entry.codec == "pcm16") codecCode = VoiceCodecPcm16;
                else if (entry.codec == "vorbis") codecCode = VoiceCodecVorbis;
                else throw new FormatException("Unsupported packed voice codec.");
                if (codecCode == VoiceCodecVorbis && (entry.frames <= 0 || entry.channels <= 0 || entry.sampleRate <= 0 || entry.channels > byte.MaxValue))
                    throw new FormatException("Vorbis entry is missing PCM metadata.");

                if (!packMap.TryGetValue(entry.pack, out var packIdx))
                {
                    if (packList.Count >= ushort.MaxValue)
                        throw new FormatException("Too many voice pack shards.");
                    packIdx = (ushort)packList.Count;
                    packList.Add(entry.pack);
                    packMap.Add(entry.pack, packIdx);
                }

                result.Add(voiceId, new PackedVoiceRecord(
                    entry.offset,
                    (int)entry.length,
                    entry.frames,
                    entry.sampleRate,
                    packIdx,
                    (byte)Math.Clamp(entry.channels, 0, byte.MaxValue),
                    codecCode));
            }
            table.PackNames = packList.ToArray();
            table.Voices = result;
            return table;
        }

        private static byte[] ReadPackedVoiceBytes(string directory, string packName, long offset, int length)
        {
            var packPath = Path.Combine(directory, packName);
            var bytes = new byte[length];
            using (var stream = new FileStream(
                       packPath,
                       FileMode.Open,
                       FileAccess.Read,
                       FileShare.Read))
            {
                if (offset > stream.Length || length > stream.Length - offset)
                    throw new EndOfStreamException("Packed voice lies outside its shard.");
                stream.Seek(offset, SeekOrigin.Begin);
                var position = 0;
                while (position < bytes.Length)
                {
                    var read = stream.Read(bytes, position, bytes.Length - position);
                    if (read <= 0)
                    {
                        throw new EndOfStreamException("Packed voice data is truncated.");
                    }
                    position += read;
                }
            }
            return bytes;
        }

        private ShardStreamHandle AcquireShardStream(string packPath)
        {
            lock (shardStreamsLock)
            {
                if (destroyed)
                    return null;
                if (!openShardStreams.TryGetValue(packPath, out var handle))
                {
                    handle = new ShardStreamHandle(packPath);
                    openShardStreams[packPath] = handle;
                }
                return handle;
            }
        }

        private void CloseAllShardStreams()
        {
            List<ShardStreamHandle> toClose = null;
            lock (shardStreamsLock)
            {
                if (openShardStreams.Count > 0)
                {
                    toClose = new List<ShardStreamHandle>(openShardStreams.Values);
                    openShardStreams.Clear();
                }
            }
            if (toClose == null)
                return;
            for (var i = 0; i < toClose.Count; i++)
            {
                var handle = toClose[i];
                lock (handle.Sync)
                    handle.Dispose();
            }
        }

        private byte[] ReadPackedVoiceBytesPooled(string directory, string packName, long offset, int length)
        {
            var packPath = Path.Combine(directory, packName);
            var handle = AcquireShardStream(packPath);
            if (handle == null)
                return ReadPackedVoiceBytes(directory, packName, offset, length);

            var bytes = new byte[length];
            lock (handle.Sync)
            {
                if (offset > handle.Length || length > handle.Length - offset)
                    throw new EndOfStreamException("Packed voice lies outside its shard.");
                handle.Stream.Seek(offset, SeekOrigin.Begin);
                var position = 0;
                while (position < bytes.Length)
                {
                    var read = handle.Stream.Read(bytes, position, bytes.Length - position);
                    if (read <= 0)
                        throw new EndOfStreamException("Packed voice data is truncated.");
                    position += read;
                }
            }
            return bytes;
        }

        private AudioClip LoadPackedVoice(uint voiceId, PackedVoiceRecord entry)
        {
            var packName = GetVoicePackName(entry.PackIndex);
            if (string.IsNullOrEmpty(packName))
                throw new FormatException("Invalid voice pack index.");
            var bytes = ReadPackedVoiceBytesPooled(packedVoiceDirectory, packName, entry.Offset, entry.Length);
            return entry.Codec == VoiceCodecVorbis
                ? LovePlusVorbisDecoder.Decode(bytes, $"voice_{voiceId:D6}", entry.Frames, entry.Channels, entry.SampleRate)
                : DecodePcm16Wave(bytes, $"voice_{voiceId:D6}");
        }

        private static AudioClip DecodePcm16Wave(byte[] bytes, string clipName)
        {
            if (bytes.Length < 44 ||
                !HasTag(bytes, 0, "RIFF") ||
                !HasTag(bytes, 8, "WAVE"))
            {
                throw new FormatException("Packed voice is not a RIFF/WAVE file.");
            }

            var channels = 0;
            var sampleRate = 0;
            var bitsPerSample = 0;
            var audioFormat = 0;
            var dataOffset = -1;
            var dataLength = 0;
            var cursor = 12;
            while (cursor + 8 <= bytes.Length)
            {
                var chunkLength = ReadInt32(bytes, cursor + 4);
                if (chunkLength < 0 || cursor + 8L + chunkLength > bytes.Length)
                {
                    throw new FormatException("WAV chunk is truncated.");
                }
                if (HasTag(bytes, cursor, "fmt "))
                {
                    if (chunkLength < 16)
                    {
                        throw new FormatException("WAV format chunk is too short.");
                    }
                    audioFormat = ReadUInt16(bytes, cursor + 8);
                    channels = ReadUInt16(bytes, cursor + 10);
                    sampleRate = ReadInt32(bytes, cursor + 12);
                    bitsPerSample = ReadUInt16(bytes, cursor + 22);
                }
                else if (HasTag(bytes, cursor, "data"))
                {
                    dataOffset = cursor + 8;
                    dataLength = chunkLength;
                }
                cursor += 8 + chunkLength + (chunkLength & 1);
            }

            if (audioFormat != 1 ||
                (channels != 1 && channels != 2) ||
                sampleRate <= 0 ||
                bitsPerSample != 16 ||
                dataOffset < 0 ||
                dataLength <= 0 ||
                dataLength % (channels * 2) != 0)
            {
                throw new FormatException("Only mono/stereo PCM16 WAV is supported.");
            }

            var samples = new float[dataLength / 2];
            for (var index = 0; index < samples.Length; index++)
            {
                var offset = dataOffset + index * 2;
                var sample = (short)(bytes[offset] | (bytes[offset + 1] << 8));
                samples[index] = sample / 32768f;
            }
            var clip = AudioClip.Create(
                clipName,
                samples.Length / channels,
                channels,
                sampleRate,
                false);
            if (!clip.SetData(samples, 0))
            {
                ReleaseClip(clip);
                throw new InvalidOperationException("Unity rejected decoded WAV samples.");
            }
            return clip;
        }

        private static void ReleaseClip(AudioClip clip)
        {
            if (Application.isPlaying) Destroy(clip);
            else DestroyImmediate(clip);
        }

        private void TrimPackedVoiceCache()
        {
            var remaining = packedVoiceCacheOrder.Count;
            while (packedVoiceCacheOrder.Count > MaximumCachedPackedVoices && remaining-- > 0)
            {
                var voiceId = packedVoiceCacheOrder.Dequeue();
                if (!clips.TryGetValue(voiceId, out var clip))
                {
                    continue;
                }
                if (presentation != null && presentation.ReferencesVoiceClip(clip))
                {
                    packedVoiceCacheOrder.Enqueue(voiceId);
                    continue;
                }
                clips.Remove(voiceId);
                ReleaseClip(clip);
            }
        }

        private static bool HasTag(byte[] bytes, int offset, string value) =>
            offset >= 0 &&
            offset + value.Length <= bytes.Length &&
            bytes[offset] == value[0] &&
            bytes[offset + 1] == value[1] &&
            bytes[offset + 2] == value[2] &&
            bytes[offset + 3] == value[3];

        private static ushort ReadUInt16(byte[] bytes, int offset) =>
            (ushort)(bytes[offset] | (bytes[offset + 1] << 8));

        private static int ReadInt32(byte[] bytes, int offset) =>
            bytes[offset] |
            (bytes[offset + 1] << 8) |
            (bytes[offset + 2] << 16) |
            (bytes[offset + 3] << 24);

        private IEnumerator Preload()
        {
            foreach (var voiceId in ScheduleReactionVoiceIds)
            {
                var path = ResolvePath(voiceId);
                bool exists;
                using (PreloadFileMarker.Auto()) exists = File.Exists(path);
                if (!exists)
                {
                    continue;
                }
                Task<byte[]> readTask;
                using (PreloadSendMarker.Auto()) readTask = Task.Run(() => File.ReadAllBytes(path));
                while (!readTask.IsCompleted)
                {
                    yield return null;
                }
                if (readTask.IsFaulted)
                {
                    Debug.LogWarning(
                        $"LOVEPLUS_STORY_REACTION_VOICE_FAILED: " +
                        $"voice={voiceId:D6}, error={readTask.Exception?.GetBaseException().Message}");
                    continue;
                }
                try
                {
                    using (PreloadContentMarker.Auto())
                    {
                        var clip = DecodePcm16Wave(readTask.Result, $"voice_{voiceId:D6}");
                        clips[voiceId] = clip;
                    }
                }
                catch (Exception exception)
                {
                    Debug.LogWarning(
                        $"LOVEPLUS_STORY_REACTION_VOICE_FAILED: " +
                        $"voice={voiceId:D6}, error={exception.Message}");
                }
            }
            Debug.Log(
                $"LOVEPLUS_STORY_REACTION_VOICES_READY: " +
                $"loaded={clips.Count}/{ScheduleReactionVoiceIds.Length}");
        }

        private static string ResolvePath(uint voiceId)
        {
            var bucket = checked((voiceId / 1000) * 1000);
            var relative = Path.Combine(
                "audio",
                "voice",
                "wav",
                $"{bucket:D6}-{bucket + 999:D6}",
                $"voice_{voiceId:D6}.wav");
#if UNITY_EDITOR
            return Path.GetFullPath(Path.Combine(
                Application.dataPath,
                "..",
                "resource",
                relative));
#else
            return Path.Combine(LovePlusExternalContentRoot.DefaultPath, relative);
#endif
        }

        private void OnEnable()
        {
            AudioSettings.OnAudioConfigurationChanged += OnAudioConfigurationChanged;
        }

        private void OnDisable()
        {
            AudioSettings.OnAudioConfigurationChanged -= OnAudioConfigurationChanged;
        }

        private void OnAudioConfigurationChanged(bool deviceWasChanged)
        {
            if (!deviceWasChanged) return;
            // Clear cached AudioClip.Create(..., stream: false) voice clips whose FMOD
            // buffers are zeroed by an Android audio device/route reset so replays re-decode.
            clips.Clear();
            packedVoiceCacheOrder.Clear();
        }

        private void OnDestroy()
        {
            lock (shardStreamsLock)
                destroyed = true;
            if (presentation != null)
            {
                presentation.RetireVoicePlayback();
                presentation.VoiceResolver = null;
            }
            Task<LovePlusVorbisDecoder.DecodedPcm>[] pendingTasks;
            lock (predecodedPcmLock)
            {
                pendingTasks = new Task<LovePlusVorbisDecoder.DecodedPcm>[predecodingTasks.Count];
                predecodingTasks.Values.CopyTo(pendingTasks, 0);
                predecodingTasks.Clear();
                predecodedVorbisPcm.Clear();
                predecodedVorbisOrder.Clear();
            }
            if (pendingTasks.Length > 0)
            {
                try { Task.WaitAll(pendingTasks, millisecondsTimeout: 250); }
                catch { }
            }
            CloseAllShardStreams();
            foreach (var clip in clips.Values)
            {
                ReleaseClip(clip);
            }
            clips.Clear();
            voicePackNames = Array.Empty<string>();
            packedVoices.Clear();
            packedVoiceCacheOrder.Clear();
        }
    }
}
