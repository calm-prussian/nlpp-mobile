using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace LovePlus.Content
{
    public readonly struct LovePlusBilingualTranscript
    {
        public readonly string JapaneseText;
        public readonly float JapaneseConfidence;
        public readonly float JapaneseNoSpeech;
        public readonly string ChineseText;
        public readonly float ChineseConfidence;
        public readonly float ChineseNoSpeech;
        public readonly double ElapsedMilliseconds;
        public readonly int UtteranceSequence;
        public readonly float PeakAmplitude;
        public readonly int NativePeakVolume;

        public LovePlusBilingualTranscript(
            string japaneseText,
            float japaneseConfidence,
            float japaneseNoSpeech,
            string chineseText,
            float chineseConfidence,
            float chineseNoSpeech,
            double elapsedMilliseconds,
            int utteranceSequence,
            float peakAmplitude = -1f,
            int nativePeakVolume = -1)
        {
            JapaneseText = japaneseText ?? string.Empty;
            JapaneseConfidence = japaneseConfidence;
            JapaneseNoSpeech = japaneseNoSpeech;
            ChineseText = chineseText ?? string.Empty;
            ChineseConfidence = chineseConfidence;
            ChineseNoSpeech = chineseNoSpeech;
            ElapsedMilliseconds = elapsedMilliseconds;
            UtteranceSequence = utteranceSequence;
            PeakAmplitude = peakAmplitude;
            NativePeakVolume = nativePeakVolume;
        }

        public bool HasMeasuredLoudness => PeakAmplitude >= 0f || NativePeakVolume >= 0;

        public bool HasAnyText =>
            !string.IsNullOrWhiteSpace(JapaneseText) || !string.IsNullOrWhiteSpace(ChineseText);
    }

    /// <summary>
    /// Thread-safe offline bilingual (ZH + JA) Whisper engine with model path discovery,
    /// persistent model import, single-slot latest-utterance worker queue, and deterministic test hooks.
    /// </summary>
    public sealed class LovePlusOfflineAsrEngine : IDisposable
    {
        public const long MinimumValidModelBytes = 8L * 1024L * 1024L;
        public const string ImportedModelFileName = "ggml-model.bin";
        public const string BuiltInModelFileName = "ggml-tiny-q5_1.bin";
        public const string BuiltInExtractedModelFileName = "builtin-" + BuiltInModelFileName;
        private const string BuiltInAndroidApkEntry = "assets/asr/" + BuiltInModelFileName;

        private static readonly string[] PreferredModelFileNames =
        {
            ImportedModelFileName,
            "ggml-base-q5_1.bin",
            "ggml-tiny-q5_1.bin",
            "ggml-small-q5_1.bin",
            "ggml-base.bin",
            "ggml-tiny.bin",
        };

        private sealed class PendingRequest
        {
            public float[] Pcm16k;
            public int SampleCount;
            public string JapanesePrompt;
            public string ChinesePrompt;
            public int Sequence;
        }

        public const int MaxPendingUtterances = 3;
        private readonly object contextGate = new object();
        private readonly object loadGate = new object();
        private readonly object pendingQueueGate = new object();
        private readonly Queue<PendingRequest> pendingQueue = new Queue<PendingRequest>(MaxPendingUtterances);
        private readonly AutoResetEvent workSignal = new AutoResetEvent(false);
        private readonly ConcurrentQueue<LovePlusBilingualTranscript> completed =
            new ConcurrentQueue<LovePlusBilingualTranscript>();

        private IntPtr nativeContext;
        private volatile bool hasLoadedContext;
        private volatile bool workerBusy;
        private Thread workerThread;
        private Task<bool> asyncLoadTask;
        private volatile bool stopping;
        private int sequenceCounter;
        private long nextDiscoveryAttemptTimestamp;
        private volatile bool modelDiscoveryExhausted;
        private volatile string cachedDiscoveredModelPath = string.Empty;
        private long cachedDiscoveryTimestamp;
        private string customModelPath;
        private string cachedPersistentDataPath = string.Empty;
        private string cachedStreamingAssetsPath = string.Empty;
        private string cachedDataPath = string.Empty;
        private bool cachedIsAndroid;
        private int androidBuiltInApkProbeState; // 0 = unknown, 1 = present, -1 = absent
        private volatile int lastTranscriptSequence;
        private long lastTranscriptTimestampTicks;
        private volatile string lastRecognizedText = string.Empty;
        private volatile string lastMatchFeedback = string.Empty;

        public LovePlusOfflineAsrEngine()
        {
            CaptureRuntimePathsSafe();
        }

        private void CaptureRuntimePathsSafe()
        {
            if (string.IsNullOrEmpty(cachedPersistentDataPath))
            {
                try { cachedPersistentDataPath = Application.persistentDataPath ?? string.Empty; }
                catch { }
            }
            if (string.IsNullOrEmpty(cachedStreamingAssetsPath))
            {
                try { cachedStreamingAssetsPath = Application.streamingAssetsPath ?? string.Empty; }
                catch { }
            }
            if (string.IsNullOrEmpty(cachedDataPath))
            {
                try
                {
                    cachedDataPath = Application.dataPath ?? string.Empty;
                    cachedIsAndroid = Application.platform == RuntimePlatform.Android;
                }
                catch { }
            }
        }

        public int PendingUtteranceCount
        {
            get
            {
                lock (pendingQueueGate)
                    return pendingQueue.Count;
            }
        }

        public string ActiveModelPath { get; private set; } = string.Empty;
        public string LastStatusMessage { get; private set; } = string.Empty;
        public string LastTranscriptSummary { get; private set; } = string.Empty;
        public string LastRecognizedText => lastRecognizedText;
        public string LastMatchFeedback => lastMatchFeedback;
        public int LastTranscriptSequence => lastTranscriptSequence;
        public bool IsUsingBuiltInModel => hasLoadedContext && IsBuiltInModelPath(ActiveModelPath);
        public bool IsMultilingualModel { get; private set; }
        public bool IsBusy => workerBusy || PendingUtteranceCount > 0;
        public bool IsLoading
        {
            get
            {
                lock (loadGate)
                    return asyncLoadTask != null && !asyncLoadTask.IsCompleted;
            }
        }

        public string CustomModelPath
        {
            get => customModelPath;
            set
            {
                if (!string.Equals(customModelPath, value, StringComparison.Ordinal))
                {
                    customModelPath = value;
                    InvalidateModelDiscovery();
                }
            }
        }

        public void InvalidateModelDiscovery()
        {
            modelDiscoveryExhausted = false;
            cachedDiscoveredModelPath = string.Empty;
            Interlocked.Exchange(ref cachedDiscoveryTimestamp, 0L);
            Interlocked.Exchange(ref nextDiscoveryAttemptTimestamp, 0L);
        }

        public void ClearLastTranscriptSummary()
        {
            LastTranscriptSummary = string.Empty;
            lastRecognizedText = string.Empty;
            lastMatchFeedback = string.Empty;
            lastTranscriptSequence = 0;
            Interlocked.Exchange(ref lastTranscriptTimestampTicks, 0L);
        }

        public void RecordMatchResult(int utteranceSequence, bool matched, string matchedLabel = null)
        {
            if (utteranceSequence <= 0 || utteranceSequence != lastTranscriptSequence)
                return;
            if (matched)
            {
                lastMatchFeedback = string.IsNullOrWhiteSpace(matchedLabel)
                    ? "✓"
                    : "✓ " + matchedLabel.Trim();
            }
            else
            {
                lastMatchFeedback = string.IsNullOrWhiteSpace(matchedLabel)
                    ? "× 未匹配"
                    : "× " + matchedLabel.Trim();
            }
            Interlocked.Exchange(ref lastTranscriptTimestampTicks, Stopwatch.GetTimestamp());
        }

        public string FormatDebugHudText(bool isListeningSpeech, bool isBlowOnly, int blowVolume)
        {
            if (isBlowOnly)
                return $"吹气 {blowVolume}/10";
            if (IsBusy)
                return "识别中…";
            if (isListeningSpeech)
                return "收音中…";

            var observedTicks = Interlocked.Read(ref lastTranscriptTimestampTicks);
            var text = lastRecognizedText;
            var feedback = lastMatchFeedback;
            if (observedTicks > 0L && (!string.IsNullOrEmpty(text) || !string.IsNullOrEmpty(feedback)))
            {
                var elapsedSec = (double)(Stopwatch.GetTimestamp() - observedTicks) / Stopwatch.Frequency;
                if (elapsedSec <= 12.0)
                {
                    if (!string.IsNullOrEmpty(text) && !string.IsNullOrEmpty(feedback))
                        return $"{text} ({feedback})";
                    return !string.IsNullOrEmpty(text) ? text : feedback;
                }
            }

            if (!IsReady && IsLoading)
                return "模型加载中…";
            return "等待说话…";
        }

        private void ObserveTranscriptSummary(LovePlusBilingualTranscript transcript)
        {
            if (!transcript.HasAnyText)
            {
                if (transcript.HasMeasuredLoudness && transcript.NativePeakVolume >= 5)
                {
                    lastTranscriptSequence = transcript.UtteranceSequence;
                    lastRecognizedText = "(未识别出文字)";
                    lastMatchFeedback = string.Empty;
                    Interlocked.Exchange(ref lastTranscriptTimestampTicks, Stopwatch.GetTimestamp());
                }
                return;
            }
            var zh = (transcript.ChineseText ?? string.Empty).Trim();
            var ja = (transcript.JapaneseText ?? string.Empty).Trim();
            string label;
            if (!string.IsNullOrEmpty(zh) && !string.IsNullOrEmpty(ja) && !string.Equals(zh, ja, StringComparison.Ordinal))
                label = transcript.ChineseConfidence >= transcript.JapaneseConfidence ? $"{zh} / {ja}" : $"{ja} / {zh}";
            else
                label = !string.IsNullOrEmpty(zh) ? zh : ja;
            if (label.Length > 26)
                label = label.Substring(0, 26) + "…";
            lastTranscriptSequence = transcript.UtteranceSequence;
            lastRecognizedText = label;
            lastMatchFeedback = string.Empty;
            Interlocked.Exchange(ref lastTranscriptTimestampTicks, Stopwatch.GetTimestamp());
            LastTranscriptSummary = transcript.ElapsedMilliseconds > 0.5
                ? $"{label} ({transcript.ElapsedMilliseconds:F0}ms)"
                : label;
        }

        /// <summary>
        /// Optional deterministic transcriber hook used by headless smoke tests when no model file is mounted.
        /// </summary>
        public Func<float[], int, string, string, LovePlusBilingualTranscript> TestTranscriberOverride { get; set; }

        public bool IsNativePluginAvailable => LovePlusOfflineAsrNative.IsLibraryAvailable();

        public bool IsReady => TestTranscriberOverride != null || hasLoadedContext;

        public static string PersistentAsrDirectory =>
            Path.Combine(Application.persistentDataPath, "asr");

        public static string PersistentImportedModelPath =>
            Path.Combine(PersistentAsrDirectory, ImportedModelFileName);

        private string ResolvePersistentAsrDirectory() =>
            string.IsNullOrWhiteSpace(cachedPersistentDataPath)
                ? string.Empty
                : Path.Combine(cachedPersistentDataPath, "asr");

        private string ResolveBuiltInExtractedModelPath()
        {
            var dir = ResolvePersistentAsrDirectory();
            return string.IsNullOrEmpty(dir) ? string.Empty : Path.Combine(dir, BuiltInExtractedModelFileName);
        }

        private string ResolveDirectStreamingBuiltInModelPath()
        {
            if (string.IsNullOrWhiteSpace(cachedStreamingAssetsPath) || cachedIsAndroid)
                return string.Empty;
            var candidate = Path.Combine(cachedStreamingAssetsPath, "asr", BuiltInModelFileName);
            return IsCandidateModelFile(candidate) ? Path.GetFullPath(candidate) : string.Empty;
        }

        public bool IsBuiltInModelPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return false;
            var fileName = Path.GetFileName(path);
            if (string.Equals(fileName, BuiltInExtractedModelFileName, StringComparison.OrdinalIgnoreCase))
                return true;
            if (!string.IsNullOrWhiteSpace(cachedStreamingAssetsPath) && !cachedIsAndroid)
            {
                var streamingBuiltIn = Path.GetFullPath(Path.Combine(cachedStreamingAssetsPath, "asr", BuiltInModelFileName));
                if (string.Equals(Path.GetFullPath(path), streamingBuiltIn, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        public bool HasBuiltInPackagedModel()
        {
            CaptureRuntimePathsSafe();
            if (!string.IsNullOrEmpty(ResolveDirectStreamingBuiltInModelPath()))
                return true;
            var extracted = ResolveBuiltInExtractedModelPath();
            if (IsCandidateModelFile(extracted))
                return true;
            return ProbeAndroidApkBuiltInModel();
        }

        private bool ProbeAndroidApkBuiltInModel()
        {
            if (!cachedIsAndroid || string.IsNullOrWhiteSpace(cachedDataPath))
                return false;
            var state = androidBuiltInApkProbeState;
            if (state != 0)
                return state == 1;
            try
            {
                if (!File.Exists(cachedDataPath))
                {
                    androidBuiltInApkProbeState = -1;
                    return false;
                }
                using var archive = ZipFile.OpenRead(cachedDataPath);
                var entry = archive.GetEntry(BuiltInAndroidApkEntry);
                var present = entry != null && entry.Length >= MinimumValidModelBytes;
                androidBuiltInApkProbeState = present ? 1 : -1;
                return present;
            }
            catch
            {
                androidBuiltInApkProbeState = -1;
                return false;
            }
        }

        private string EnsureBuiltInModelExtracted()
        {
            var direct = ResolveDirectStreamingBuiltInModelPath();
            if (!string.IsNullOrEmpty(direct))
                return direct;

            var extractedPath = ResolveBuiltInExtractedModelPath();
            if (string.IsNullOrEmpty(extractedPath))
                return string.Empty;

            if (!cachedIsAndroid || string.IsNullOrWhiteSpace(cachedDataPath) || !File.Exists(cachedDataPath))
                return IsCandidateModelFile(extractedPath) ? Path.GetFullPath(extractedPath) : string.Empty;

            try
            {
                using var archive = ZipFile.OpenRead(cachedDataPath);
                var entry = archive.GetEntry(BuiltInAndroidApkEntry);
                if (entry == null || entry.Length < MinimumValidModelBytes)
                    return IsCandidateModelFile(extractedPath) ? Path.GetFullPath(extractedPath) : string.Empty;

                if (File.Exists(extractedPath) && new FileInfo(extractedPath).Length == entry.Length)
                    return Path.GetFullPath(extractedPath);

                var dir = Path.GetDirectoryName(extractedPath);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);
                var tempPath = extractedPath + ".extracting";
                using (var source = entry.Open())
                using (var dest = File.Create(tempPath))
                {
                    source.CopyTo(dest, 81920);
                }
                if (File.Exists(extractedPath))
                    File.Delete(extractedPath);
                File.Move(tempPath, extractedPath);
                return Path.GetFullPath(extractedPath);
            }
            catch
            {
                TryDeleteFile(extractedPath + ".extracting");
                return IsCandidateModelFile(extractedPath) ? Path.GetFullPath(extractedPath) : string.Empty;
            }
        }

        public string PeekDiscoveredModelPath()
        {
            CaptureRuntimePathsSafe();
            if (hasLoadedContext && !string.IsNullOrEmpty(ActiveModelPath))
                return ActiveModelPath;
            if (modelDiscoveryExhausted)
                return string.Empty;

            var nowTicks = Stopwatch.GetTimestamp();
            var cachedAt = Interlocked.Read(ref cachedDiscoveryTimestamp);
            var cachedPath = cachedDiscoveredModelPath;
            if (!string.IsNullOrEmpty(cachedPath) && cachedAt > 0 && nowTicks - cachedAt < Stopwatch.Frequency * 5L)
                return cachedPath;

            var discovered = DiscoverModelPath();
            if (string.IsNullOrEmpty(discovered) && !HasBuiltInPackagedModel())
                modelDiscoveryExhausted = true;
            return discovered;
        }

        public string DiscoverModelPath()
        {
            CaptureRuntimePathsSafe();
            if (!string.IsNullOrWhiteSpace(CustomModelPath) && IsCandidateModelFile(CustomModelPath))
            {
                var fullCustom = Path.GetFullPath(CustomModelPath);
                cachedDiscoveredModelPath = fullCustom;
                modelDiscoveryExhausted = false;
                Interlocked.Exchange(ref cachedDiscoveryTimestamp, Stopwatch.GetTimestamp());
                return fullCustom;
            }

            var candidateDirs = new List<string>();
            if (!string.IsNullOrWhiteSpace(cachedPersistentDataPath))
            {
                candidateDirs.Add(Path.Combine(cachedPersistentDataPath, "asr"));
                // Also support dropping ggml-*.bin directly into iOS Files / persistentDataPath root.
                foreach (var preferred in PreferredModelFileNames)
                {
                    var rootCandidate = Path.Combine(cachedPersistentDataPath, preferred);
                    if (IsCandidateModelFile(rootCandidate))
                    {
                        var foundRoot = Path.GetFullPath(rootCandidate);
                        cachedDiscoveredModelPath = foundRoot;
                        modelDiscoveryExhausted = false;
                        Interlocked.Exchange(ref cachedDiscoveryTimestamp, Stopwatch.GetTimestamp());
                        return foundRoot;
                    }
                }
                try
                {
                    if (Directory.Exists(cachedPersistentDataPath))
                    {
                        var rootGgml = Directory.GetFiles(cachedPersistentDataPath, "ggml*.bin", SearchOption.TopDirectoryOnly)
                            .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                            .FirstOrDefault(IsCandidateModelFile);
                        if (!string.IsNullOrEmpty(rootGgml))
                        {
                            var foundGgml = Path.GetFullPath(rootGgml);
                            cachedDiscoveredModelPath = foundGgml;
                            modelDiscoveryExhausted = false;
                            Interlocked.Exchange(ref cachedDiscoveryTimestamp, Stopwatch.GetTimestamp());
                            return foundGgml;
                        }
                    }
                }
                catch
                {
                }
            }

            var mounted = LovePlusResources.MountedRoot;
            if (!string.IsNullOrWhiteSpace(mounted))
            {
                candidateDirs.Add(Path.Combine(mounted, "extra", "ASR"));
                candidateDirs.Add(Path.Combine(mounted, "asr"));
                candidateDirs.Add(Path.Combine(mounted, "other", "ASR"));
            }

#if UNITY_EDITOR
            if (!string.IsNullOrWhiteSpace(cachedDataPath))
            {
                var projectRoot = Path.GetFullPath(Path.Combine(cachedDataPath, ".."));
                candidateDirs.Add(Path.Combine(projectRoot, "resource", "extra", "ASR"));
                candidateDirs.Add(Path.Combine(projectRoot, "Builds", "asr-native", "models"));
            }
#endif

            foreach (var dir in candidateDirs.Where(d => !string.IsNullOrWhiteSpace(d) && Directory.Exists(d)))
            {
                foreach (var preferred in PreferredModelFileNames)
                {
                    var full = Path.Combine(dir, preferred);
                    if (IsCandidateModelFile(full))
                    {
                        var foundPreferred = Path.GetFullPath(full);
                        cachedDiscoveredModelPath = foundPreferred;
                        modelDiscoveryExhausted = false;
                        Interlocked.Exchange(ref cachedDiscoveryTimestamp, Stopwatch.GetTimestamp());
                        return foundPreferred;
                    }
                }

                try
                {
                    var anyBin = Directory.GetFiles(dir, "*.bin", SearchOption.TopDirectoryOnly)
                        .Where(p => !string.Equals(Path.GetFileName(p), BuiltInExtractedModelFileName, StringComparison.OrdinalIgnoreCase))
                        .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                        .FirstOrDefault(IsCandidateModelFile);
                    if (!string.IsNullOrEmpty(anyBin))
                    {
                        var foundAny = Path.GetFullPath(anyBin);
                        cachedDiscoveredModelPath = foundAny;
                        modelDiscoveryExhausted = false;
                        Interlocked.Exchange(ref cachedDiscoveryTimestamp, Stopwatch.GetTimestamp());
                        return foundAny;
                    }
                }
                catch (IOException)
                {
                }
                catch (UnauthorizedAccessException)
                {
                }
            }

            // Built-in default model fallback (lower priority than any user-imported or extra/ASR model).
            var directBuiltIn = ResolveDirectStreamingBuiltInModelPath();
            if (!string.IsNullOrEmpty(directBuiltIn))
            {
                cachedDiscoveredModelPath = directBuiltIn;
                modelDiscoveryExhausted = false;
                Interlocked.Exchange(ref cachedDiscoveryTimestamp, Stopwatch.GetTimestamp());
                return directBuiltIn;
            }
            var extractedBuiltIn = ResolveBuiltInExtractedModelPath();
            if (IsCandidateModelFile(extractedBuiltIn))
            {
                var foundBuiltIn = Path.GetFullPath(extractedBuiltIn);
                cachedDiscoveredModelPath = foundBuiltIn;
                modelDiscoveryExhausted = false;
                Interlocked.Exchange(ref cachedDiscoveryTimestamp, Stopwatch.GetTimestamp());
                return foundBuiltIn;
            }

            cachedDiscoveredModelPath = string.Empty;
            Interlocked.Exchange(ref cachedDiscoveryTimestamp, Stopwatch.GetTimestamp());
            return string.Empty;
        }

        public static bool IsCandidateModelFile(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return false;
            try
            {
                var info = new FileInfo(path);
                return info.Exists && info.Length >= MinimumValidModelBytes;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Non-blocking model loader for main-thread gameplay and UI ticks.
        /// Caches "no model installed" without periodic main-thread Directory.GetFiles polling,
        /// and loads discovered GGML weights on a background worker thread.
        /// </summary>
        public bool RequestAsyncLoad()
        {
            if (TestTranscriberOverride != null)
            {
                LastStatusMessage = "已启用测试语音识别器";
                return true;
            }

            if (hasLoadedContext)
                return true;

            if (stopping)
                return false;

            if (!LovePlusOfflineAsrNative.IsLibraryAvailable())
            {
                var reason = LovePlusOfflineAsrNative.GetLastError();
                LastStatusMessage = string.IsNullOrWhiteSpace(reason)
                    ? "未检测到原生离线语音插件 (loveplus_asr)"
                    : reason;
                return false;
            }

            lock (loadGate)
            {
                if (hasLoadedContext)
                    return true;
                if (asyncLoadTask != null && !asyncLoadTask.IsCompleted)
                    return false;
            }

            var discovered = PeekDiscoveredModelPath();
            var needsBuiltInExtract = string.IsNullOrEmpty(discovered) && HasBuiltInPackagedModel();
            if (string.IsNullOrEmpty(discovered) && !needsBuiltInExtract)
            {
                LastStatusMessage = "未安装离线语音模型 (.bin)";
                return false;
            }

            lock (loadGate)
            {
                if (hasLoadedContext)
                    return true;
                if (asyncLoadTask == null || asyncLoadTask.IsCompleted)
                {
                    LastStatusMessage = needsBuiltInExtract
                        ? "正在准备内置离线语音模型…"
                        : "正在后台加载离线语音模型…";
                    asyncLoadTask = Task.Run(() =>
                    {
                        var modelPath = needsBuiltInExtract ? EnsureBuiltInModelExtracted() : discovered;
                        return !string.IsNullOrEmpty(modelPath) && ReloadFromFile(modelPath);
                    });
                }
            }
            return hasLoadedContext;
        }

        public bool EnsureLoaded()
        {
            if (TestTranscriberOverride != null)
            {
                LastStatusMessage = "已启用测试语音识别器";
                return true;
            }

            if (hasLoadedContext)
                return true;

            Task<bool> inflight = null;
            lock (loadGate)
            {
                if (asyncLoadTask != null && !asyncLoadTask.IsCompleted)
                    inflight = asyncLoadTask;
            }
            if (inflight != null)
                return inflight.GetAwaiter().GetResult();

            if (!LovePlusOfflineAsrNative.IsLibraryAvailable())
            {
                var reason = LovePlusOfflineAsrNative.GetLastError();
                LastStatusMessage = string.IsNullOrWhiteSpace(reason)
                    ? "未检测到原生离线语音插件 (loveplus_asr)"
                    : reason;
                return false;
            }

            var nowTicks = Stopwatch.GetTimestamp();
            var retryAt = Interlocked.Read(ref nextDiscoveryAttemptTimestamp);
            if (retryAt > 0 && nowTicks < retryAt)
                return false;

            var discovered = DiscoverModelPath();
            if (string.IsNullOrEmpty(discovered) && HasBuiltInPackagedModel())
                discovered = EnsureBuiltInModelExtracted();
            if (string.IsNullOrEmpty(discovered))
            {
                modelDiscoveryExhausted = true;
                Interlocked.Exchange(ref nextDiscoveryAttemptTimestamp, nowTicks + Stopwatch.Frequency * 3L);
                LastStatusMessage = "未安装离线语音模型 (.bin)";
                return false;
            }

            return ReloadFromFile(discovered);
        }

        public bool ReloadFromFile(string modelPath)
        {
            if (!IsCandidateModelFile(modelPath))
            {
                LastStatusMessage = "模型文件不存在或大小无效";
                return false;
            }
            if (!LovePlusOfflineAsrNative.IsLibraryAvailable())
            {
                var reason = LovePlusOfflineAsrNative.GetLastError();
                LastStatusMessage = string.IsNullOrWhiteSpace(reason)
                    ? "未检测到原生离线语音插件 (loveplus_asr)"
                    : reason;
                return false;
            }

            var loaded = LovePlusOfflineAsrNative.LoadFile(modelPath);
            if (loaded == IntPtr.Zero)
            {
                LastStatusMessage = "离线语音模型加载失败: " + LovePlusOfflineAsrNative.GetLastError();
                return false;
            }

            var multilingual = LovePlusOfflineAsrNative.IsMultilingual(loaded);
            if (!multilingual)
            {
                LovePlusOfflineAsrNative.Free(loaded);
                LastStatusMessage = "该模型仅支持英语，请导入多语种 Whisper GGML 模型 (.bin)";
                return false;
            }

            lock (contextGate)
            {
                if (stopping)
                {
                    LovePlusOfflineAsrNative.Free(loaded);
                    return false;
                }
                if (nativeContext != IntPtr.Zero)
                    LovePlusOfflineAsrNative.Free(nativeContext);
                nativeContext = loaded;
                hasLoadedContext = true;
                modelDiscoveryExhausted = false;
                cachedDiscoveredModelPath = Path.GetFullPath(modelPath);
                Interlocked.Exchange(ref cachedDiscoveryTimestamp, Stopwatch.GetTimestamp());
                Interlocked.Exchange(ref nextDiscoveryAttemptTimestamp, 0L);
                ActiveModelPath = cachedDiscoveredModelPath;
                IsMultilingualModel = true;
                LastStatusMessage = "已就绪 (" + Path.GetFileName(ActiveModelPath) + ")";
                EnsureWorkerStartedLocked();
            }
            return true;
        }

        /// <summary>
        /// Validates and atomically copies an external GGML .bin model into persistentDataPath/asr/ggml-model.bin.
        /// </summary>
        public bool TryImportModelFile(string sourcePath, out string message)
        {
            if (!IsCandidateModelFile(sourcePath))
            {
                message = "所选文件无效（需为大于 8 MB 的多语种 Whisper GGML .bin 模型）。";
                return false;
            }

            var targetDir = PersistentAsrDirectory;
            Directory.CreateDirectory(targetDir);
            var tempTarget = Path.Combine(targetDir, ImportedModelFileName + ".importing");
            var finalTarget = PersistentImportedModelPath;

            try
            {
                File.Copy(sourcePath, tempTarget, overwrite: true);
                if (LovePlusOfflineAsrNative.IsLibraryAvailable())
                {
                    var probe = LovePlusOfflineAsrNative.LoadFile(tempTarget);
                    if (probe == IntPtr.Zero)
                    {
                        TryDeleteFile(tempTarget);
                        message = "该文件不是有效的 Whisper GGML 模型: " + LovePlusOfflineAsrNative.GetLastError();
                        return false;
                    }
                    var multilingual = LovePlusOfflineAsrNative.IsMultilingual(probe);
                    LovePlusOfflineAsrNative.Free(probe);
                    if (!multilingual)
                    {
                        TryDeleteFile(tempTarget);
                        message = "该模型为仅英文版本 (.en)，请导入多语种模型（如 ggml-tiny-q5_1.bin 或 ggml-base-q5_1.bin）。";
                        return false;
                    }
                }

                if (File.Exists(finalTarget))
                    File.Delete(finalTarget);
                File.Move(tempTarget, finalTarget);
            }
            catch (Exception ex)
            {
                TryDeleteFile(tempTarget);
                message = "导入语音模型失败: " + ex.Message;
                return false;
            }

            CustomModelPath = null;
            InvalidateModelDiscovery();
            if (LovePlusOfflineAsrNative.IsLibraryAvailable())
            {
                if (!ReloadFromFile(finalTarget))
                {
                    message = LastStatusMessage;
                    return false;
                }
            }
            message = "离线语音模型导入成功！";
            return true;
        }

        public bool SubmitUtterance(float[] pcm16kMono, int sampleCount, string japanesePrompt = null, string chinesePrompt = null)
        {
            if (pcm16kMono == null || sampleCount <= 0)
                return false;

            var count = Math.Min(sampleCount, pcm16kMono.Length);
            var overrideHook = TestTranscriberOverride;
            if (overrideHook != null)
            {
                var copy = new float[count];
                Array.Copy(pcm16kMono, copy, count);
                var seq = Interlocked.Increment(ref sequenceCounter);
                var result = overrideHook(copy, count, japanesePrompt, chinesePrompt);
                ComputeUtteranceLoudness(pcm16kMono, count, out var overridePeak, out var overrideNativeVol);
                var produced = new LovePlusBilingualTranscript(
                    result.JapaneseText,
                    result.JapaneseConfidence,
                    result.JapaneseNoSpeech,
                    result.ChineseText,
                    result.ChineseConfidence,
                    result.ChineseNoSpeech,
                    result.ElapsedMilliseconds,
                    seq,
                    result.PeakAmplitude >= 0f ? result.PeakAmplitude : overridePeak,
                    result.NativePeakVolume >= 0 ? result.NativePeakVolume : overrideNativeVol);
                ObserveTranscriptSummary(produced);
                completed.Enqueue(produced);
                return true;
            }

            if (!EnsureLoaded())
                return false;

            var bufferCopy = new float[count];
            Array.Copy(pcm16kMono, bufferCopy, count);
            var nextSeq = Interlocked.Increment(ref sequenceCounter);
            lock (pendingQueueGate)
            {
                while (pendingQueue.Count >= MaxPendingUtterances)
                    pendingQueue.Dequeue();
                pendingQueue.Enqueue(new PendingRequest
                {
                    Pcm16k = bufferCopy,
                    SampleCount = count,
                    JapanesePrompt = japanesePrompt,
                    ChinesePrompt = chinesePrompt,
                    Sequence = nextSeq,
                });
            }
            workSignal.Set();
            return true;
        }

        public void InjectTranscript(
            string japaneseText,
            string chineseText,
            float confidence = 0.95f,
            float peakAmplitude = -1f,
            int nativePeakVolume = -1)
        {
            var seq = Interlocked.Increment(ref sequenceCounter);
            var injected = new LovePlusBilingualTranscript(
                japaneseText, confidence, 0f,
                chineseText, confidence, 0f,
                0.0, seq,
                peakAmplitude,
                nativePeakVolume);
            ObserveTranscriptSummary(injected);
            completed.Enqueue(injected);
        }

        public bool TryDequeueTranscript(out LovePlusBilingualTranscript transcript) =>
            completed.TryDequeue(out transcript);

        public void ClearPendingTranscripts()
        {
            lock (pendingQueueGate)
                pendingQueue.Clear();
            while (completed.TryDequeue(out _))
            {
            }
        }

        /// <summary>
        /// Synchronous bilingual transcription helper for deterministic Editor tests and offline CLI verification.
        /// </summary>
        public LovePlusBilingualTranscript TranscribeSynchronously(
            float[] pcm16kMono,
            int sampleCount,
            string japanesePrompt = null,
            string chinesePrompt = null)
        {
            var seq = Interlocked.Increment(ref sequenceCounter);
            var overrideHook = TestTranscriberOverride;
            if (overrideHook != null)
                return overrideHook(pcm16kMono, sampleCount, japanesePrompt, chinesePrompt);

            if (!EnsureLoaded())
                return new LovePlusBilingualTranscript(string.Empty, 0f, 1f, string.Empty, 0f, 1f, 0.0, seq);

            return RunNativeBilingual(pcm16kMono, sampleCount, japanesePrompt, chinesePrompt, seq);
        }

        private void EnsureWorkerStartedLocked()
        {
            if (workerThread != null && workerThread.IsAlive)
                return;
            stopping = false;
            workerThread = new Thread(WorkerLoop)
            {
                Name = "LovePlusOfflineAsrWorker",
                IsBackground = true,
                Priority = System.Threading.ThreadPriority.BelowNormal,
            };
            workerThread.Start();
        }

        private void WorkerLoop()
        {
            while (!stopping)
            {
                PendingRequest request = null;
                lock (pendingQueueGate)
                {
                    if (pendingQueue.Count > 0)
                        request = pendingQueue.Dequeue();
                }
                if (request == null)
                {
                    workSignal.WaitOne(250);
                    if (stopping)
                        break;
                    lock (pendingQueueGate)
                    {
                        if (pendingQueue.Count > 0)
                            request = pendingQueue.Dequeue();
                    }
                    if (request == null)
                        continue;
                }
                workerBusy = true;
                LovePlusBilingualTranscript transcript;
                try
                {
                    transcript = RunNativeBilingual(
                        request.Pcm16k,
                        request.SampleCount,
                        request.JapanesePrompt,
                        request.ChinesePrompt,
                        request.Sequence);
                }
                finally
                {
                    workerBusy = false;
                }
                if (!stopping)
                {
                    ObserveTranscriptSummary(transcript);
                    if (transcript.HasAnyText)
                        completed.Enqueue(transcript);
                }
            }
        }

        private static bool CanShortCircuitSecondPass(string text, float avgProb, float noSpeechProb) =>
            !string.IsNullOrWhiteSpace(text) &&
            text.Trim().Length >= 2 &&
            avgProb >= 0.80f &&
            noSpeechProb <= 0.25f;

        private LovePlusBilingualTranscript RunNativeBilingual(
            float[] pcm16kMono,
            int sampleCount,
            string japanesePrompt,
            string chinesePrompt,
            int sequence)
        {
            var watch = Stopwatch.StartNew();
            string jaText = string.Empty;
            float jaProb = 0f;
            float jaNoSpeech = 1f;
            string zhText = string.Empty;
            float zhProb = 0f;
            float zhNoSpeech = 1f;

            lock (contextGate)
            {
                if (nativeContext != IntPtr.Zero)
                {
                    LovePlusOfflineAsrNative.TranscribeBilingual(
                        nativeContext,
                        pcm16kMono,
                        sampleCount,
                        japanesePrompt,
                        chinesePrompt,
                        0,
                        out jaText,
                        out jaProb,
                        out jaNoSpeech,
                        out zhText,
                        out zhProb,
                        out zhNoSpeech);
                }
            }

            watch.Stop();
            ComputeUtteranceLoudness(pcm16kMono, sampleCount, out var peakAmplitude, out var nativePeakVolume);
            return new LovePlusBilingualTranscript(
                jaText,
                jaProb,
                jaNoSpeech,
                zhText,
                zhProb,
                zhNoSpeech,
                watch.Elapsed.TotalMilliseconds,
                sequence,
                peakAmplitude,
                nativePeakVolume);
        }

        public static void ComputeUtteranceLoudness(
            float[] pcm16kMono,
            int sampleCount,
            out float peakAmplitude,
            out int nativePeakVolume)
        {
            peakAmplitude = 0f;
            nativePeakVolume = 0;
            if (pcm16kMono == null || sampleCount <= 0)
                return;
            var end = Math.Min(sampleCount, pcm16kMono.Length);
            const int frameSize = LovePlus3dsMicProcessor.FrameSamples16k;
            for (var start = 0; start < end; start += frameSize)
            {
                var count = Math.Min(frameSize, end - start);
                long absQuotientSum = 0;
                for (var i = 0; i < count; i++)
                {
                    var sample = pcm16kMono[start + i];
                    var abs = sample >= 0f ? sample : -sample;
                    if (abs > peakAmplitude)
                        peakAmplitude = abs;
                    var scaled = sample * 32767f;
                    var pcm16 = scaled >= 32767f ? 32767 : (scaled <= -32768f ? -32768 : (int)Math.Round(scaled));
                    var q = pcm16 / 96;
                    absQuotientSum += q >= 0 ? q : -q;
                }
                var frameTick = (int)(absQuotientSum / count);
                if (frameTick > nativePeakVolume)
                    nativePeakVolume = Math.Min(LovePlus3dsMicProcessor.MaxNativeVolume, frameTick);
            }
        }

        private static void TryDeleteFile(string path)
        {
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch
            {
            }
        }

        public void Dispose()
        {
            stopping = true;
            Task<bool> inflight = null;
            lock (loadGate)
            {
                if (asyncLoadTask != null && !asyncLoadTask.IsCompleted)
                    inflight = asyncLoadTask;
            }
            if (inflight != null)
            {
                try { inflight.Wait(1000); }
                catch { }
            }
            lock (pendingQueueGate)
                pendingQueue.Clear();
            workSignal.Set();
            if (workerThread != null && workerThread.IsAlive)
                workerThread.Join(500);
            workerThread = null;

            lock (contextGate)
            {
                hasLoadedContext = false;
                if (nativeContext != IntPtr.Zero)
                {
                    LovePlusOfflineAsrNative.Free(nativeContext);
                    nativeContext = IntPtr.Zero;
                }
            }
        }
    }
}
