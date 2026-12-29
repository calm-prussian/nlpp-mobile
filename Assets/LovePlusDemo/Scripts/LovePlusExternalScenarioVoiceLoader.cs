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

        private static readonly uint[] ScheduleReactionVoiceIds =
        {
            27770, 27775, 27780, 27785,
            55943, 55948, 55953, 55958,
            84045, 84050, 84055, 84060
        };

        private readonly Dictionary<uint, AudioClip> clips =
            new Dictionary<uint, AudioClip>();
        private Dictionary<uint, FullVoiceEntry> packedVoices =
            new Dictionary<uint, FullVoiceEntry>();
        private readonly Queue<uint> packedVoiceCacheOrder = new Queue<uint>();
        private UnityScenarioPresentationSink presentation;
        private string packedVoiceDirectory;

        private Task<Dictionary<uint, FullVoiceEntry>> indexPreparation;

        public Task PrepareIndexAsync(string contentRoot = null, bool synchronous = false)
        {
            if (indexPreparation == null)
            {
                packedVoiceDirectory = Path.Combine(contentRoot ?? LovePlusExternalContentRoot.DefaultPath,
                    "audio", "voice", "all");
                var path = Path.Combine(packedVoiceDirectory, "index.json");
                indexPreparation = synchronous
                    ? Task.FromResult(ReadFullVoiceIndex(path))
                    : Task.Run(() => ReadFullVoiceIndex(path));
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
            if (!packedVoices.TryGetValue(voiceId, out var entry) || entry.codec != "vorbis") return;
            var dir = packedVoiceDirectory;
            lock (predecodedPcmLock)
            {
                if (predecodedVorbisPcm.ContainsKey(voiceId) || predecodingTasks.ContainsKey(voiceId))
                    return;

                Task<LovePlusVorbisDecoder.DecodedPcm> decodeTask = null;
                decodeTask = Task.Run(() =>
                {
                    try
                    {
                        var bytes = ReadPackedVoiceBytesPooled(dir, entry);
                        var pcm = LovePlusVorbisDecoder.DecodeToPcm(bytes, entry.frames, entry.channels, entry.sampleRate);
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

        private void LoadFullVoiceIndex()
        {
            try
            {
                PrepareIndexAsync();
                packedVoices = indexPreparation.GetAwaiter().GetResult();
                Debug.Log($"LOVEPLUS_FULL_VOICE_INDEX_READY: voices={packedVoices.Count}");
            }
            catch (Exception exception)
            {
                packedVoices.Clear();
                Debug.LogWarning($"LOVEPLUS_FULL_VOICE_INDEX_FAILED: error={exception.Message}");
            }
        }

        private static Dictionary<uint, FullVoiceEntry> ReadFullVoiceIndex(string indexPath)
        {
            var result = new Dictionary<uint, FullVoiceEntry>();
            if (!File.Exists(indexPath)) return result;
            var index = JsonConvert.DeserializeObject<FullVoiceIndex>(File.ReadAllText(indexPath));
            if (index == null || index.schema != FullVoiceIndexSchema || index.kind != "voice")
                throw new FormatException("Unsupported full voice index.");
            foreach (var entry in index.entries)
            {
                if (entry == null || !uint.TryParse(entry.id, out var voiceId) ||
                    string.IsNullOrWhiteSpace(entry.pack) || entry.offset < 0 || entry.length <= 0)
                    throw new FormatException("Full voice index has an invalid entry.");
                if (Path.GetFileName(entry.pack) != entry.pack || entry.pack.Contains("\\") || entry.pack.Contains(":"))
                    throw new FormatException("Invalid voice pack path.");
                if (!string.IsNullOrEmpty(entry.codec) && entry.codec != "pcm16" && entry.codec != "vorbis")
                    throw new FormatException("Unsupported packed voice codec.");
                if (entry.codec == "vorbis" && (entry.frames <= 0 || entry.channels <= 0 || entry.sampleRate <= 0))
                    throw new FormatException("Vorbis entry is missing PCM metadata.");
                result.Add(voiceId, entry);
            }
            return result;
        }

        private static byte[] ReadPackedVoiceBytes(string directory, FullVoiceEntry entry)
        {
            if (entry.length > int.MaxValue)
            {
                throw new FormatException("Packed voice is too large.");
            }
            var packPath = Path.Combine(directory, entry.pack);
            var bytes = new byte[checked((int)entry.length)];
            using (var stream = new FileStream(
                       packPath,
                       FileMode.Open,
                       FileAccess.Read,
                       FileShare.Read))
            {
                if (entry.offset > stream.Length || entry.length > stream.Length - entry.offset)
                    throw new EndOfStreamException("Packed voice lies outside its shard.");
                stream.Seek(entry.offset, SeekOrigin.Begin);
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

        private byte[] ReadPackedVoiceBytesPooled(string directory, FullVoiceEntry entry)
        {
            if (entry.length > int.MaxValue)
                throw new FormatException("Packed voice is too large.");
            var packPath = Path.Combine(directory, entry.pack);
            var handle = AcquireShardStream(packPath);
            if (handle == null)
                return ReadPackedVoiceBytes(directory, entry);

            var bytes = new byte[checked((int)entry.length)];
            lock (handle.Sync)
            {
                if (entry.offset > handle.Length || entry.length > handle.Length - entry.offset)
                    throw new EndOfStreamException("Packed voice lies outside its shard.");
                handle.Stream.Seek(entry.offset, SeekOrigin.Begin);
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

        private AudioClip LoadPackedVoice(uint voiceId, FullVoiceEntry entry)
        {
            var bytes = ReadPackedVoiceBytesPooled(packedVoiceDirectory, entry);
            return entry.codec == "vorbis"
                ? LovePlusVorbisDecoder.Decode(bytes, $"voice_{voiceId:D6}", entry.frames, entry.channels, entry.sampleRate)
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
            packedVoices.Clear();
            packedVoiceCacheOrder.Clear();
        }
    }
}
