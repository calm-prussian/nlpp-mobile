using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Profiling;

namespace LovePlus.Diagnostics
{
    public enum DiagnosticLevel : byte
    {
        Info = 0,
        Warn = 1,
        Error = 2,
        Exception = 3,
        Crash = 4,
        Watchdog = 5
    }

    public enum DiagnosticVmAction : byte
    {
        Start = 0,
        Call = 1,
        Return = 2,
        Complete = 3,
        Suspend = 4,
        Resume = 5,
        Fault = 6
    }

    public enum DiagnosticSceneRecordKind : byte
    {
        Dialogue = 0,
        ChoiceGroup = 1,
        ChoiceSelected = 2
    }

    public enum DiagnosticAssetSource : byte
    {
        LooseExtra = 0,
        AssetBundle = 1,
        RomDirect = 2,
        RawTail = 3,
        UnityResources = 4,
        Missing = 5,
        Error = 6
    }

    public sealed class LovePlusDiagnosticQuotaOptions
    {
        public const long DefaultMaxTotalBytes = 20L * 1024 * 1024;       // 20 MB total hard cap
        public const long DefaultMaxNormalPoolBytes = 15L * 1024 * 1024;  // 15 MB normal rolling pool
        public const long DefaultMaxAbnormalPoolBytes = 5L * 1024 * 1024; // 5 MB crash/freeze protected pool
        public const long DefaultMaxSegmentBytes = 2560L * 1024;          // 2.5 MB per segment file

        public long MaxTotalBytes { get; set; } = DefaultMaxTotalBytes;
        public long MaxNormalPoolBytes { get; set; } = DefaultMaxNormalPoolBytes;
        public long MaxAbnormalPoolBytes { get; set; } = DefaultMaxAbnormalPoolBytes;
        public long MaxSegmentBytes { get; set; } = DefaultMaxSegmentBytes;
        public int FlushIntervalMs { get; set; } = 500;
        public int DeduplicateWindowMs { get; set; } = 2000;
        public int WatchdogFreezeThresholdMs { get; set; } = 3000;
        public int WatchdogEscalationThresholdMs { get; set; } = 10000;
        public bool EnableWatchdog { get; set; } = true;
    }

    public readonly struct LovePlusDiagnosticStorageStats
    {
        public readonly string LogDirectory;
        public readonly int TotalFileCount;
        public readonly int NormalFileCount;
        public readonly int AbnormalFileCount;
        public readonly long TotalBytes;
        public readonly long MaxTotalBytes;
        public readonly bool RecoveredPreviousAbnormalExit;
        public readonly string PreviousAbnormalSummary;

        public LovePlusDiagnosticStorageStats(
            string logDirectory,
            int totalFileCount,
            int normalFileCount,
            int abnormalFileCount,
            long totalBytes,
            long maxTotalBytes,
            bool recoveredPreviousAbnormalExit,
            string previousAbnormalSummary)
        {
            LogDirectory = logDirectory ?? string.Empty;
            TotalFileCount = totalFileCount;
            NormalFileCount = normalFileCount;
            AbnormalFileCount = abnormalFileCount;
            TotalBytes = totalBytes;
            MaxTotalBytes = maxTotalBytes;
            RecoveredPreviousAbnormalExit = recoveredPreviousAbnormalExit;
            PreviousAbnormalSummary = previousAbnormalSummary ?? string.Empty;
        }
    }

    /// <summary>
    /// Lock-minimized, zero-main-thread-IO persistent flight recorder with dual-pool rolling quotas
    /// (normal session pool + protected crash/freeze pool), log-storm deduplication, privacy redaction,
    /// and a background main-thread freeze watchdog.
    /// </summary>
    public sealed class LovePlusDiagnosticLogService : IDisposable
    {
        private const int RingCapacity = 8192;
        private const int DrainBatchSize = 256;
        private const int WriteBufferCapacity = 32 * 1024;
        private const int MaxMessageChars = 1600;
        private const int MaxStackTraceLines = 32;
        private const int MaxRecentMemoryLines = 120;
        private const int MaxDedupBurstCount = 500;
        private const string SentinelFileName = "session-sentinel.txt";
        private const string NormalFilePrefix = "session-";
        private const string AbnormalFilePrefix = "abnormal-";

        private enum RecordKind : byte
        {
            Text = 0,
            VmLifecycle = 1,
            VmNativeCall = 2,
            VmBranch = 3,
            VmSceneRecord = 4,
            Asset = 5,
            PerfHitch = 6,
            PerfHeartbeat = 7
        }

        private struct DiagnosticRecord
        {
            public RecordKind Kind;
            public DiagnosticLevel Level;
            public long TimestampUtcTicks;
            public int Frame;
            public int ThreadId;
            public string Category;
            public string Text0;
            public string Text1;
            public string Text2;
            public long Scalar0;
            public long Scalar1;
            public uint U0;
            public uint U1;
            public uint U2;
            public uint U3;
            public uint U4;
            public int I0;
            public int I1;
        }

        private static readonly Regex UnixUserHomePattern =
            new Regex(@"/(?:Users|home)/[^/\s""']+/", RegexOptions.Compiled);
        private static readonly Regex WindowsUserHomePattern =
            new Regex(@"[A-Za-z]:\\Users\\[^\\\s""']+\\", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private readonly string logDirectory;
        private readonly LovePlusDiagnosticQuotaOptions options;
        private readonly DiagnosticRecord[] ring = new DiagnosticRecord[RingCapacity];
        private readonly DiagnosticRecord[] drainBatch = new DiagnosticRecord[DrainBatchSize];
        private readonly object queueSync = new object();
        private readonly object flushSync = new object();
        private readonly object recentSync = new object();
        private readonly object redactionSync = new object();
        private readonly Queue<string> recentMemoryLines = new Queue<string>(MaxRecentMemoryLines);
        private readonly AutoResetEvent wakeEvent = new AutoResetEvent(false);
        private readonly StringBuilder lineBuilder = new StringBuilder(1024);
        private readonly byte[] encodeScratch = new byte[16 * 1024];
        private readonly TimeSpan localUtcOffset;

        private string cachedPersistentDataPath;
        private string cachedDataPath;
        private string cachedTempCachePath;
        private string[] redactedPlayerTokens = Array.Empty<string>();

        private int readIndex;
        private int writeIndex;
        private int queuedCount;
        private long droppedCount;
        private long enqueuedSequence;
        private long processedSequence;
        private volatile bool flushToDiskRequested;
        private volatile bool stopping;
        private volatile bool disposed;
        private volatile bool sessionMarkedAbnormal;

        // Atomic main-thread heartbeat state read by the background watchdog.
        private long lastHeartbeatUtcTicks;
        private int latestFrameCount;
        private volatile bool appPaused;
        private volatile bool systemModalOpen;
        private volatile string latestModeLabel = "Boot";
        private volatile string latestUiLabel = "Startup";
        private volatile string latestScriptLabel = "-";
        private volatile string latestLoadingPhase = "-";
        private long latestManagedHeapBytes;
        private long activeFreezeDetectedAtTicks;
        private bool activeFreezeEscalated;

        // Background writer file state (owned exclusively by writerThread).
        private readonly Thread writerThread;
        private readonly string sessionPrefix;
        private readonly DateTime sessionStartedUtc;
        private int currentSegmentIndex;
        private string currentSegmentPath;
        private FileStream activeStream;
        private long activeSegmentBytes;
        private long lastSentinelUpdateUtcTicks;

        // Background deduplication state (owned exclusively by writerThread).
        private string dedupSignature;
        private DiagnosticLevel dedupLevel;
        private string dedupCategory;
        private long dedupFirstUtcTicks;
        private long dedupLastUtcTicks;
        private int dedupLastFrame;
        private int dedupCount;

        public string LogDirectory => logDirectory;
        public string SessionPrefix => sessionPrefix;
        public bool RecoveredPreviousAbnormalExit { get; private set; }
        public string PreviousAbnormalSummary { get; private set; } = string.Empty;
        public bool IsCurrentSessionMarkedAbnormal => sessionMarkedAbnormal;
        public long DroppedEventCount => Interlocked.Read(ref droppedCount);

        public LovePlusDiagnosticLogService(
            string logDirectory,
            LovePlusDiagnosticQuotaOptions quotaOptions = null,
            string persistentDataPath = null,
            string dataPath = null,
            string tempCachePath = null,
            string sessionHeaderBlock = null,
            int androidExitReasonCode = -1,
            long androidExitTimestampMs = 0L,
            string androidExitReport = null)
        {
            if (string.IsNullOrWhiteSpace(logDirectory))
                throw new ArgumentException("Log directory must be non-empty.", nameof(logDirectory));

            this.logDirectory = Path.GetFullPath(logDirectory);
            options = quotaOptions ?? new LovePlusDiagnosticQuotaOptions();
            cachedPersistentDataPath = NormalizePathToken(persistentDataPath);
            cachedDataPath = NormalizePathToken(dataPath);
            cachedTempCachePath = NormalizePathToken(tempCachePath);
            localUtcOffset = TimeZoneInfo.Local.GetUtcOffset(DateTime.UtcNow);

            sessionStartedUtc = DateTime.UtcNow;
            var localStart = sessionStartedUtc + localUtcOffset;
            var shortGuid = Guid.NewGuid().ToString("N").Substring(0, 6);
            sessionPrefix = $"{localStart:yyyyMMdd-HHmmss}-{shortGuid}";
            Interlocked.Exchange(ref lastHeartbeatUtcTicks, sessionStartedUtc.Ticks);

            Directory.CreateDirectory(this.logDirectory);
            RecoverPreviousSessionIfNeeded(androidExitReasonCode, androidExitTimestampMs, androidExitReport);
            OpenNextSegmentOnStartup(sessionHeaderBlock, androidExitReport);
            WriteSentinelFile(clean: false);

            writerThread = new Thread(WriterLoop)
            {
                Name = "LovePlusDiagWriter",
                IsBackground = true,
                Priority = System.Threading.ThreadPriority.BelowNormal
            };
            writerThread.Start();
        }

        public void ConfigurePathRedaction(string persistentDataPath, string dataPath, string tempCachePath)
        {
            lock (redactionSync)
            {
                var p = NormalizePathToken(persistentDataPath);
                var d = NormalizePathToken(dataPath);
                var t = NormalizePathToken(tempCachePath);
                if (!string.IsNullOrEmpty(p)) cachedPersistentDataPath = p;
                if (!string.IsNullOrEmpty(d)) cachedDataPath = d;
                if (!string.IsNullOrEmpty(t)) cachedTempCachePath = t;
            }
        }

        public void SetPlayerNameRedaction(params string[] names)
        {
            if (names == null || names.Length == 0)
            {
                lock (redactionSync) { redactedPlayerTokens = Array.Empty<string>(); }
                return;
            }

            var tokens = new List<string>(names.Length);
            for (var i = 0; i < names.Length; i++)
            {
                var trimmed = names[i]?.Trim();
                // Avoid corrupting common single-character digits/punctuation; 2+ chars or CJK name tokens are safe.
                if (!string.IsNullOrEmpty(trimmed) && trimmed.Length >= 2 && !tokens.Contains(trimmed))
                    tokens.Add(trimmed);
            }
            tokens.Sort((a, b) => b.Length.CompareTo(a.Length));
            lock (redactionSync)
            {
                redactedPlayerTokens = tokens.ToArray();
            }
        }

        public void Heartbeat(
            int frameCount,
            string modeLabel,
            string uiLabel,
            string scriptLabel,
            string loadingPhase = null,
            long managedHeapBytes = 0L)
        {
            var nowTicks = DateTime.UtcNow.Ticks;
            Volatile.Write(ref latestFrameCount, frameCount);
            if (!string.IsNullOrEmpty(modeLabel)) latestModeLabel = modeLabel;
            if (!string.IsNullOrEmpty(uiLabel)) latestUiLabel = uiLabel;
            if (!string.IsNullOrEmpty(scriptLabel)) latestScriptLabel = scriptLabel;
            if (loadingPhase != null) latestLoadingPhase = loadingPhase;
            if (managedHeapBytes > 0L) Interlocked.Exchange(ref latestManagedHeapBytes, managedHeapBytes);
            Interlocked.Exchange(ref lastHeartbeatUtcTicks, nowTicks);
        }

        public void SetApplicationPaused(bool paused)
        {
            appPaused = paused;
            Interlocked.Exchange(ref lastHeartbeatUtcTicks, DateTime.UtcNow.Ticks);
            Log("LIFE", DiagnosticLevel.Info, paused ? "OnApplicationPause(true) -> 切入后台并刷盘" : "OnApplicationPause(false) -> 回到前台");
            if (paused)
            {
                Flush(timeoutMs: 1200, flushToDisk: true);
            }
        }

        public void SetSystemModalOpen(bool open, string modalName = null)
        {
            systemModalOpen = open;
            Interlocked.Exchange(ref lastHeartbeatUtcTicks, DateTime.UtcNow.Ticks);
            if (!string.IsNullOrEmpty(modalName))
            {
                Log("LIFE", DiagnosticLevel.Info, open ? $"打开系统弹窗: {modalName}" : $"关闭系统弹窗: {modalName}");
            }
        }

        public void MarkSessionAbnormal(string reason = null)
        {
            sessionMarkedAbnormal = true;
            if (!string.IsNullOrEmpty(reason))
            {
                Log("CRASH", DiagnosticLevel.Crash, reason);
            }
        }

        public void Log(string category, DiagnosticLevel level, string message, string stackTrace = null)
        {
            if (string.IsNullOrWhiteSpace(message) || disposed) return;
            if (level == DiagnosticLevel.Exception || level == DiagnosticLevel.Crash || level == DiagnosticLevel.Watchdog)
                sessionMarkedAbnormal = true;

            var record = new DiagnosticRecord
            {
                Kind = RecordKind.Text,
                Level = level,
                TimestampUtcTicks = DateTime.UtcNow.Ticks,
                Frame = Volatile.Read(ref latestFrameCount),
                ThreadId = Environment.CurrentManagedThreadId,
                Category = category ?? "GEN",
                Text0 = message,
                Text1 = stackTrace
            };
            Enqueue(ref record, urgent: level >= DiagnosticLevel.Error);
        }

        public void LogVmLifecycle(
            DiagnosticVmAction action,
            string scriptId,
            int objectIndex,
            int entryOrStep,
            string blockOrDetail = null,
            ulong token = 0UL,
            uint returnOrPayload = 0u)
        {
            if (disposed) return;
            var level = action == DiagnosticVmAction.Fault ? DiagnosticLevel.Error : DiagnosticLevel.Info;
            if (action == DiagnosticVmAction.Fault)
                sessionMarkedAbnormal = true;

            var record = new DiagnosticRecord
            {
                Kind = RecordKind.VmLifecycle,
                Level = level,
                TimestampUtcTicks = DateTime.UtcNow.Ticks,
                Frame = Volatile.Read(ref latestFrameCount),
                ThreadId = Environment.CurrentManagedThreadId,
                Category = "VM",
                Text0 = scriptId ?? "<unknown>",
                Text1 = blockOrDetail,
                I0 = objectIndex,
                I1 = entryOrStep,
                Scalar0 = unchecked((long)token),
                U0 = returnOrPayload,
                U4 = (uint)action
            };
            Enqueue(ref record, urgent: action == DiagnosticVmAction.Fault);
        }

        public void LogVmNativeCommand(
            string scriptId,
            int objectIndex,
            string blockLabel,
            int sourceOffset,
            long functionId,
            string functionName,
            uint[] args,
            uint returnValue,
            string suspendedTicketKind = null)
        {
            if (disposed) return;
            var argCount = args?.Length ?? 0;
            var record = new DiagnosticRecord
            {
                Kind = RecordKind.VmNativeCall,
                Level = DiagnosticLevel.Info,
                TimestampUtcTicks = DateTime.UtcNow.Ticks,
                Frame = Volatile.Read(ref latestFrameCount),
                ThreadId = Environment.CurrentManagedThreadId,
                Category = "VM.CMD",
                Text0 = scriptId ?? "<script>",
                Text1 = blockLabel ?? "-",
                Text2 = functionName,
                I0 = objectIndex,
                I1 = sourceOffset,
                Scalar0 = functionId,
                Scalar1 = suspendedTicketKind != null ? 1L : 0L,
                U0 = argCount > 0 ? args[0] : 0u,
                U1 = argCount > 1 ? args[1] : 0u,
                U2 = argCount > 2 ? args[2] : 0u,
                U3 = argCount > 3 ? args[3] : 0u,
                U4 = returnValue
            };
            // Encode argCount in upper 16 bits of Scalar1, and ticket presence in bit 0.
            record.Scalar1 = ((long)Math.Min(argCount, 255) << 16) | (suspendedTicketKind != null ? 1L : 0L);
            Enqueue(ref record, urgent: false);
        }

        public void LogVmBranch(
            string scriptId,
            int objectIndex,
            string fromBlock,
            string toBlock,
            uint conditionFlag,
            uint accumulator,
            bool taken)
        {
            if (disposed) return;
            var record = new DiagnosticRecord
            {
                Kind = RecordKind.VmBranch,
                Level = DiagnosticLevel.Info,
                TimestampUtcTicks = DateTime.UtcNow.Ticks,
                Frame = Volatile.Read(ref latestFrameCount),
                ThreadId = Environment.CurrentManagedThreadId,
                Category = "VM.BR",
                Text0 = scriptId ?? "<script>",
                Text1 = fromBlock ?? "-",
                Text2 = toBlock ?? "-",
                I0 = objectIndex,
                I1 = taken ? 1 : 0,
                U0 = conditionFlag,
                U1 = accumulator
            };
            Enqueue(ref record, urgent: false);
        }

        public void LogVmSceneRecord(
            DiagnosticSceneRecordKind recordKind,
            string sceneObjectId,
            int recordIndex,
            uint primaryVoiceId = 0u,
            int voiceCount = 0,
            uint choiceCountOrPicked = 0u)
        {
            if (disposed) return;
            var record = new DiagnosticRecord
            {
                Kind = RecordKind.VmSceneRecord,
                Level = DiagnosticLevel.Info,
                TimestampUtcTicks = DateTime.UtcNow.Ticks,
                Frame = Volatile.Read(ref latestFrameCount),
                ThreadId = Environment.CurrentManagedThreadId,
                Category = "SCENE",
                Text0 = sceneObjectId ?? "<scene>",
                I0 = recordIndex,
                I1 = voiceCount,
                U0 = primaryVoiceId,
                U1 = choiceCountOrPicked,
                U4 = (uint)recordKind
            };
            Enqueue(ref record, urgent: false);
        }

        public void LogAssetEvent(
            string subsystem,
            string logicalId,
            DiagnosticAssetSource source,
            string extraNote = null,
            int selectorOrCode = -1)
        {
            if (disposed || string.IsNullOrEmpty(logicalId)) return;
            var level = (source == DiagnosticAssetSource.Missing || source == DiagnosticAssetSource.Error)
                ? DiagnosticLevel.Warn
                : DiagnosticLevel.Info;
            var record = new DiagnosticRecord
            {
                Kind = RecordKind.Asset,
                Level = level,
                TimestampUtcTicks = DateTime.UtcNow.Ticks,
                Frame = Volatile.Read(ref latestFrameCount),
                ThreadId = Environment.CurrentManagedThreadId,
                Category = "ASSET",
                Text0 = subsystem ?? "RES",
                Text1 = logicalId,
                Text2 = extraNote,
                I0 = selectorOrCode,
                U4 = (uint)source
            };
            Enqueue(ref record, urgent: source == DiagnosticAssetSource.Error);
        }

        public void LogPerfHitch(
            double frameMilliseconds,
            int gcGen0Delta,
            int gcGen1Delta,
            int gcGen2Delta,
            string modeLabel,
            string detailLabel = null)
        {
            if (disposed) return;
            var record = new DiagnosticRecord
            {
                Kind = RecordKind.PerfHitch,
                Level = frameMilliseconds >= 250.0 ? DiagnosticLevel.Warn : DiagnosticLevel.Info,
                TimestampUtcTicks = DateTime.UtcNow.Ticks,
                Frame = Volatile.Read(ref latestFrameCount),
                ThreadId = Environment.CurrentManagedThreadId,
                Category = "PERF",
                Text0 = modeLabel ?? latestModeLabel,
                Text1 = detailLabel ?? latestScriptLabel,
                Scalar0 = (long)Math.Round(frameMilliseconds * 10.0),
                I0 = gcGen0Delta,
                I1 = (gcGen1Delta << 16) | (gcGen2Delta & 0xFFFF)
            };
            Enqueue(ref record, urgent: false);
        }

        public void LogPerfHeartbeat(
            float avgFps,
            float onePercentLowFps,
            float maxFrameMs,
            long managedHeapMb,
            long allocatedTotalMb,
            int gcGen0Delta,
            string cacheSummary = null)
        {
            if (disposed) return;
            var record = new DiagnosticRecord
            {
                Kind = RecordKind.PerfHeartbeat,
                Level = DiagnosticLevel.Info,
                TimestampUtcTicks = DateTime.UtcNow.Ticks,
                Frame = Volatile.Read(ref latestFrameCount),
                ThreadId = Environment.CurrentManagedThreadId,
                Category = "PERF",
                Text0 = latestModeLabel,
                Text1 = cacheSummary,
                U0 = (uint)Math.Max(0, Mathf.RoundToInt(avgFps * 10f)),
                U1 = (uint)Math.Max(0, Mathf.RoundToInt(onePercentLowFps * 10f)),
                U2 = (uint)Math.Max(0, Mathf.RoundToInt(maxFrameMs * 10f)),
                Scalar0 = managedHeapMb,
                Scalar1 = allocatedTotalMb,
                I0 = gcGen0Delta
            };
            Enqueue(ref record, urgent: false);
        }

        public bool Flush(int timeoutMs = 1500, bool flushToDisk = false)
        {
            if (disposed) return true;
            long targetSeq;
            lock (queueSync)
            {
                targetSeq = enqueuedSequence;
                if (flushToDisk) flushToDiskRequested = true;
            }

            wakeEvent.Set();
            if (Thread.CurrentThread == writerThread)
                return true;

            var deadline = Environment.TickCount + Math.Max(20, timeoutMs);
            lock (flushSync)
            {
                while (!disposed && (Interlocked.Read(ref processedSequence) < targetSeq || (flushToDisk && flushToDiskRequested)))
                {
                    var remaining = deadline - Environment.TickCount;
                    if (remaining <= 0) return false;
                    Monitor.Wait(flushSync, Math.Min(remaining, 50));
                }
            }
            return true;
        }

        public string[] SnapshotRecentLines(int maxEntries = 80)
        {
            if (maxEntries <= 0) return Array.Empty<string>();
            lock (recentSync)
            {
                if (recentMemoryLines.Count == 0) return Array.Empty<string>();
                var all = recentMemoryLines.ToArray();
                if (all.Length <= maxEntries) return all;
                var slice = new string[maxEntries];
                Array.Copy(all, all.Length - maxEntries, slice, 0, maxEntries);
                return slice;
            }
        }

        public LovePlusDiagnosticStorageStats GetStorageStats()
        {
            try
            {
                if (!Directory.Exists(logDirectory))
                {
                    return new LovePlusDiagnosticStorageStats(
                        logDirectory, 0, 0, 0, 0L, options.MaxTotalBytes,
                        RecoveredPreviousAbnormalExit, PreviousAbnormalSummary);
                }

                var files = Directory.GetFiles(logDirectory, "*.log", SearchOption.TopDirectoryOnly);
                var normalCount = 0;
                var abnormalCount = 0;
                var totalBytes = 0L;
                for (var i = 0; i < files.Length; i++)
                {
                    var info = new FileInfo(files[i]);
                    if (!info.Exists) continue;
                    totalBytes += info.Length;
                    var name = info.Name;
                    if (name.StartsWith(AbnormalFilePrefix, StringComparison.OrdinalIgnoreCase))
                        abnormalCount++;
                    else
                        normalCount++;
                }

                return new LovePlusDiagnosticStorageStats(
                    logDirectory,
                    normalCount + abnormalCount,
                    normalCount,
                    abnormalCount,
                    totalBytes,
                    options.MaxTotalBytes,
                    RecoveredPreviousAbnormalExit,
                    PreviousAbnormalSummary);
            }
            catch
            {
                return new LovePlusDiagnosticStorageStats(
                    logDirectory, 0, 0, 0, 0L, options.MaxTotalBytes,
                    RecoveredPreviousAbnormalExit, PreviousAbnormalSummary);
            }
        }

        public string[] GetOrderedLogFilesForExport()
        {
            Flush(timeoutMs: 1500, flushToDisk: true);
            if (!Directory.Exists(logDirectory))
                return Array.Empty<string>();

            return Directory.GetFiles(logDirectory, "*.log", SearchOption.TopDirectoryOnly)
                .Select(p => new FileInfo(p))
                .Where(f => f.Exists && f.Length > 0)
                .OrderBy(f => f.LastWriteTimeUtc)
                .ThenBy(f => f.Name, StringComparer.Ordinal)
                .Select(f => f.FullName)
                .ToArray();
        }

        public void ClearHistoricalLogs()
        {
            Flush(timeoutMs: 1000, flushToDisk: false);
            lock (recentSync)
            {
                recentMemoryLines.Clear();
            }

            try
            {
                if (!Directory.Exists(logDirectory)) return;
                var activeFull = string.IsNullOrEmpty(currentSegmentPath) ? null : Path.GetFullPath(currentSegmentPath);
                foreach (var file in Directory.GetFiles(logDirectory, "*.log", SearchOption.TopDirectoryOnly))
                {
                    var full = Path.GetFullPath(file);
                    if (activeFull != null && string.Equals(full, activeFull, StringComparison.Ordinal))
                        continue;
                    try { File.Delete(full); } catch { /* ignore locked file */ }
                }
                RecoveredPreviousAbnormalExit = false;
                PreviousAbnormalSummary = string.Empty;
                Log("LIFE", DiagnosticLevel.Info, "用户手动清空了历史日志文件");
                Flush(timeoutMs: 600, flushToDisk: true);
            }
            catch
            {
                // Ignore best-effort cleanup errors.
            }
        }

        public void ShutdownClean()
        {
            if (disposed) return;
            Log("EXIT", DiagnosticLevel.Info, "会话正常关闭 (OnApplicationQuit)");
            stopping = true;
            flushToDiskRequested = true;
            wakeEvent.Set();
            if (writerThread != null && writerThread.IsAlive && Thread.CurrentThread != writerThread)
            {
                writerThread.Join(1800);
            }
            FinalizeFilesOnShutdown(cleanQuit: true);
            disposed = true;
        }

        public void Dispose()
        {
            if (disposed) return;
            stopping = true;
            wakeEvent.Set();
            if (writerThread != null && writerThread.IsAlive && Thread.CurrentThread != writerThread)
            {
                writerThread.Join(1200);
            }
            FinalizeFilesOnShutdown(cleanQuit: false);
            disposed = true;
            try { wakeEvent.Dispose(); } catch { }
        }

        /// <summary>Simulates an abrupt OS kill/crash in unit tests without running clean shutdown or sentinel removal.</summary>
        internal void SimulateAbruptCrashForTests()
        {
            if (disposed) return;
            Flush(timeoutMs: 1000, flushToDisk: true);
            stopping = true;
            disposed = true;
            wakeEvent.Set();
            if (writerThread != null && writerThread.IsAlive && Thread.CurrentThread != writerThread)
                writerThread.Join(1000);
            try { activeStream?.Flush(true); activeStream?.Dispose(); activeStream = null; } catch { }
            try { wakeEvent.Dispose(); } catch { }
        }

        public string SanitizeText(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;
            var result = raw;

            string pPath, dPath, tPath;
            string[] tokens;
            lock (redactionSync)
            {
                pPath = cachedPersistentDataPath;
                dPath = cachedDataPath;
                tPath = cachedTempCachePath;
                tokens = redactedPlayerTokens;
            }

            if (!string.IsNullOrEmpty(pPath) && result.IndexOf(pPath, StringComparison.OrdinalIgnoreCase) >= 0)
                result = ReplaceIgnoreCase(result, pPath, "<persistentDataPath>");
            if (!string.IsNullOrEmpty(dPath) && result.IndexOf(dPath, StringComparison.OrdinalIgnoreCase) >= 0)
                result = ReplaceIgnoreCase(result, dPath, "<dataPath>");
            if (!string.IsNullOrEmpty(tPath) && result.IndexOf(tPath, StringComparison.OrdinalIgnoreCase) >= 0)
                result = ReplaceIgnoreCase(result, tPath, "<tempCachePath>");

            if (result.IndexOf("/" + "Users/", StringComparison.Ordinal) >= 0 ||
                result.IndexOf("/" + "home/", StringComparison.Ordinal) >= 0)
            {
                result = UnixUserHomePattern.Replace(result, "/" + "Users/<redacted>/");
            }
            if (result.IndexOf(":\\Users\\", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                result = WindowsUserHomePattern.Replace(result, "C:\\" + "Users\\<redacted>\\");
            }

            for (var i = 0; i < tokens.Length; i++)
            {
                var token = tokens[i];
                if (result.IndexOf(token, StringComparison.Ordinal) >= 0)
                    result = result.Replace(token, "<Player>");
            }

            return result;
        }

        private static string ReplaceIgnoreCase(string input, string search, string replacement)
        {
            var idx = input.IndexOf(search, StringComparison.Ordinal);
            if (idx >= 0) return input.Replace(search, replacement);
            return Regex.Replace(input, Regex.Escape(search), replacement, RegexOptions.IgnoreCase);
        }

        private static string NormalizePathToken(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            return path.Trim().TrimEnd('/', '\\');
        }

        private void Enqueue(ref DiagnosticRecord record, bool urgent)
        {
            var shouldWake = urgent;
            lock (queueSync)
            {
                if (disposed || stopping) return;
                if (queuedCount >= RingCapacity)
                {
                    Interlocked.Increment(ref droppedCount);
                    return;
                }

                ring[writeIndex] = record;
                writeIndex = (writeIndex + 1) % RingCapacity;
                queuedCount++;
                enqueuedSequence++;
                if (queuedCount == 1 || queuedCount >= 64)
                    shouldWake = true;
            }

            if (shouldWake)
                wakeEvent.Set();
        }

        private void WriterLoop()
        {
            var writeBuffer = new byte[WriteBufferCapacity];
            var bufferedBytes = 0;
            var waitMs = Math.Clamp(options.FlushIntervalMs, 50, 2000);

            while (true)
            {
                wakeEvent.WaitOne(waitMs);

                try
                {
                    CheckMainThreadWatchdog(ref writeBuffer, ref bufferedBytes);

                    while (true)
                    {
                        int batchCount;
                        long batchEndSeq;
                        long droppedNow;
                        lock (queueSync)
                        {
                            batchCount = Math.Min(queuedCount, DrainBatchSize);
                            for (var i = 0; i < batchCount; i++)
                            {
                                drainBatch[i] = ring[readIndex];
                                ring[readIndex] = default;
                                readIndex = (readIndex + 1) % RingCapacity;
                            }
                            queuedCount -= batchCount;
                            batchEndSeq = enqueuedSequence - queuedCount;
                            droppedNow = Interlocked.Exchange(ref droppedCount, 0L);
                        }

                        if (droppedNow > 0)
                        {
                            FlushDedupIfPending(DateTime.UtcNow.Ticks, ref writeBuffer, ref bufferedBytes);
                            AppendRawLineToBuffer(
                                FormatTimestampPrefix(DateTime.UtcNow.Ticks, Volatile.Read(ref latestFrameCount), "WARN", "DIAG") +
                                $"日志队列瞬时满载，已跳过 {droppedNow} 条低优先级日志以保护帧率\n",
                                storeInRecent: true,
                                ref writeBuffer,
                                ref bufferedBytes);
                        }

                        if (batchCount == 0)
                            break;

                        for (var i = 0; i < batchCount; i++)
                        {
                            FormatAndProcessRecord(ref drainBatch[i], ref writeBuffer, ref bufferedBytes);
                            drainBatch[i] = default;
                        }

                        FlushBufferToStream(ref writeBuffer, ref bufferedBytes, forceOsDiskFlush: false);
                        Interlocked.Exchange(ref processedSequence, batchEndSeq);
                        lock (flushSync)
                        {
                            Monitor.PulseAll(flushSync);
                        }
                    }

                    var nowTicks = DateTime.UtcNow.Ticks;
                    if (dedupCount > 0 &&
                        (flushToDiskRequested || stopping ||
                         (nowTicks - dedupFirstUtcTicks) >= options.DeduplicateWindowMs * TimeSpan.TicksPerMillisecond))
                    {
                        FlushDedupIfPending(nowTicks, ref writeBuffer, ref bufferedBytes);
                    }

                    var forceDisk = flushToDiskRequested || stopping;
                    if (bufferedBytes > 0 || forceDisk)
                    {
                        FlushBufferToStream(ref writeBuffer, ref bufferedBytes, forceOsDiskFlush: forceDisk);
                    }

                    if (forceDisk)
                    {
                        flushToDiskRequested = false;
                        WriteSentinelFile(clean: false);
                        lock (flushSync)
                        {
                            Monitor.PulseAll(flushSync);
                        }
                    }
                    else if ((nowTicks - lastSentinelUpdateUtcTicks) >= 2500L * TimeSpan.TicksPerMillisecond)
                    {
                        WriteSentinelFile(clean: false);
                    }
                }
                catch
                {
                    // Never allow an unexpected background logging exception to tear down the game process.
                }

                if (stopping)
                {
                    lock (queueSync)
                    {
                        if (queuedCount == 0) break;
                    }
                }
            }

            try
            {
                FlushDedupIfPending(DateTime.UtcNow.Ticks, ref writeBuffer, ref bufferedBytes);
                FlushBufferToStream(ref writeBuffer, ref bufferedBytes, forceOsDiskFlush: true);
                lock (flushSync)
                {
                    Interlocked.Exchange(ref processedSequence, enqueuedSequence);
                    flushToDiskRequested = false;
                    Monitor.PulseAll(flushSync);
                }
            }
            catch
            {
                // Best effort final flush.
            }
        }

        private void CheckMainThreadWatchdog(ref byte[] writeBuffer, ref int bufferedBytes)
        {
            if (!options.EnableWatchdog || stopping) return;
            var nowTicks = DateTime.UtcNow.Ticks;
            var lastTicks = Interlocked.Read(ref lastHeartbeatUtcTicks);
            var elapsedMs = (nowTicks - lastTicks) / TimeSpan.TicksPerMillisecond;

            if (appPaused || systemModalOpen)
            {
                activeFreezeDetectedAtTicks = 0L;
                activeFreezeEscalated = false;
                return;
            }

            if (activeFreezeDetectedAtTicks != 0L && lastTicks > activeFreezeDetectedAtTicks)
            {
                var recoveredTotalMs = (lastTicks - activeFreezeDetectedAtTicks) / TimeSpan.TicksPerMillisecond;
                activeFreezeDetectedAtTicks = 0L;
                activeFreezeEscalated = false;
                FlushDedupIfPending(nowTicks, ref writeBuffer, ref bufferedBytes);
                var recLine = FormatTimestampPrefix(nowTicks, Volatile.Read(ref latestFrameCount), "WATCHDOG", "RECOVER") +
                              $"主线程已恢复响应 | 冻结时长={recoveredTotalMs}ms | mode={latestModeLabel} | script={latestScriptLabel}";
                AppendRawLineToBuffer(recLine + "\n", storeInRecent: true, ref writeBuffer, ref bufferedBytes);
                FlushBufferToStream(ref writeBuffer, ref bufferedBytes, forceOsDiskFlush: true);
            }

            if (elapsedMs >= options.WatchdogFreezeThresholdMs && activeFreezeDetectedAtTicks == 0L)
            {
                activeFreezeDetectedAtTicks = lastTicks;
                activeFreezeEscalated = false;
                sessionMarkedAbnormal = true;
                FlushDedupIfPending(nowTicks, ref writeBuffer, ref bufferedBytes);
                var heapMb = Interlocked.Read(ref latestManagedHeapBytes) / (1024L * 1024L);
                if (heapMb <= 0L)
                {
                    try { heapMb = GC.GetTotalMemory(false) / (1024L * 1024L); } catch { }
                }
                var stallLine = FormatTimestampPrefix(nowTicks, Volatile.Read(ref latestFrameCount), "WATCHDOG", "FREEZE") +
                                $"主线程无响应已达 {elapsedMs}ms! lastFrame={Volatile.Read(ref latestFrameCount)} | mode={latestModeLabel} | ui={latestUiLabel} | script={latestScriptLabel} | loading={latestLoadingPhase} | managedHeap={heapMb}MB";
                AppendRawLineToBuffer(stallLine + "\n", storeInRecent: true, ref writeBuffer, ref bufferedBytes);
                FlushBufferToStream(ref writeBuffer, ref bufferedBytes, forceOsDiskFlush: true);
                WriteSentinelFile(clean: false);
            }
            else if (activeFreezeDetectedAtTicks != 0L && !activeFreezeEscalated &&
                     elapsedMs >= options.WatchdogEscalationThresholdMs)
            {
                activeFreezeEscalated = true;
                var escLine = FormatTimestampPrefix(nowTicks, Volatile.Read(ref latestFrameCount), "WATCHDOG", "FREEZE_10S") +
                              $"主线程持续卡死已达 {elapsedMs}ms | mode={latestModeLabel} | ui={latestUiLabel} | script={latestScriptLabel} | loading={latestLoadingPhase}";
                AppendRawLineToBuffer(escLine + "\n", storeInRecent: true, ref writeBuffer, ref bufferedBytes);
                FlushBufferToStream(ref writeBuffer, ref bufferedBytes, forceOsDiskFlush: true);
            }
        }

        private void FormatAndProcessRecord(ref DiagnosticRecord rec, ref byte[] writeBuffer, ref int bufferedBytes)
        {
            lineBuilder.Clear();
            switch (rec.Kind)
            {
                case RecordKind.Text:
                    FormatTextBody(ref rec, lineBuilder);
                    break;
                case RecordKind.VmLifecycle:
                    FormatVmLifecycleBody(ref rec, lineBuilder);
                    break;
                case RecordKind.VmNativeCall:
                    FormatVmNativeCallBody(ref rec, lineBuilder);
                    break;
                case RecordKind.VmBranch:
                    FormatVmBranchBody(ref rec, lineBuilder);
                    break;
                case RecordKind.VmSceneRecord:
                    FormatVmSceneRecordBody(ref rec, lineBuilder);
                    break;
                case RecordKind.Asset:
                    FormatAssetBody(ref rec, lineBuilder);
                    break;
                case RecordKind.PerfHitch:
                    FormatPerfHitchBody(ref rec, lineBuilder);
                    break;
                case RecordKind.PerfHeartbeat:
                    FormatPerfHeartbeatBody(ref rec, lineBuilder);
                    break;
            }

            var body = SanitizeText(lineBuilder.ToString());
            var category = rec.Category ?? "GEN";
            var levelTag = LevelToString(rec.Level);

            if (dedupSignature != null &&
                rec.Level == dedupLevel &&
                string.Equals(category, dedupCategory, StringComparison.Ordinal) &&
                string.Equals(body, dedupSignature, StringComparison.Ordinal) &&
                (rec.TimestampUtcTicks - dedupFirstUtcTicks) <= options.DeduplicateWindowMs * TimeSpan.TicksPerMillisecond &&
                dedupCount < MaxDedupBurstCount)
            {
                dedupCount++;
                dedupLastUtcTicks = rec.TimestampUtcTicks;
                dedupLastFrame = rec.Frame;
                return;
            }

            FlushDedupIfPending(rec.TimestampUtcTicks, ref writeBuffer, ref bufferedBytes);

            dedupSignature = body;
            dedupLevel = rec.Level;
            dedupCategory = category;
            dedupFirstUtcTicks = rec.TimestampUtcTicks;
            dedupLastUtcTicks = rec.TimestampUtcTicks;
            dedupLastFrame = rec.Frame;
            dedupCount = 0;

            var prefix = FormatTimestampPrefix(rec.TimestampUtcTicks, rec.Frame, levelTag, category, rec.ThreadId);
            var fullLine = prefix + body;
            AppendRawLineToBuffer(fullLine + "\n", storeInRecent: ShouldMirrorToRecentBuffer(rec.Kind, rec.Level), ref writeBuffer, ref bufferedBytes);
        }

        private static bool ShouldMirrorToRecentBuffer(RecordKind kind, DiagnosticLevel level)
        {
            if (level >= DiagnosticLevel.Warn) return true;
            // Keep high-frequency per-instruction VM calls/branches out of the 80-line clipboard summary
            // so the clipboard summary retains broader mode/script/error context while the file keeps 100% detail.
            return kind != RecordKind.VmNativeCall && kind != RecordKind.VmBranch;
        }

        private void FlushDedupIfPending(long nowTicks, ref byte[] writeBuffer, ref int bufferedBytes)
        {
            if (dedupCount <= 0) return;
            var spanMs = Math.Max(1L, (dedupLastUtcTicks - dedupFirstUtcTicks) / TimeSpan.TicksPerMillisecond);
            var summary = FormatTimestampPrefix(dedupLastUtcTicks, dedupLastFrame, LevelToString(dedupLevel), dedupCategory) +
                          $"(上一条相同日志在 {spanMs}ms 内重复了 {dedupCount} 次)";
            dedupCount = 0;
            dedupSignature = null;
            AppendRawLineToBuffer(summary + "\n", storeInRecent: false, ref writeBuffer, ref bufferedBytes);
        }

        private void FormatTextBody(ref DiagnosticRecord rec, StringBuilder sb)
        {
            var msg = rec.Text0?.Trim() ?? string.Empty;
            if (msg.Length > MaxMessageChars)
                msg = msg.Substring(0, MaxMessageChars) + "…";
            sb.Append(msg);

            if (rec.Level >= DiagnosticLevel.Error && !string.IsNullOrWhiteSpace(rec.Text1))
            {
                var lines = rec.Text1.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                var take = Math.Min(MaxStackTraceLines, lines.Length);
                for (var i = 0; i < take; i++)
                    sb.Append("\n  at ").Append(lines[i].Trim());
                if (lines.Length > take)
                    sb.Append("\n  ... (+").Append(lines.Length - take).Append(" stack lines)");
            }
        }

        private static void FormatVmLifecycleBody(ref DiagnosticRecord rec, StringBuilder sb)
        {
            var action = (DiagnosticVmAction)rec.U4;
            switch (action)
            {
                case DiagnosticVmAction.Start:
                    sb.Append("SCRIPT_START ").Append(rec.Text0)
                      .Append(" obj=").Append(rec.I0)
                      .Append(" entry=").Append(rec.I1);
                    if (!string.IsNullOrEmpty(rec.Text1)) sb.Append(' ').Append(rec.Text1);
                    break;
                case DiagnosticVmAction.Call:
                    sb.Append("SCRIPT_CALL ").Append(rec.Text0)
                      .Append(" -> obj=").Append(rec.I0)
                      .Append(" entry=").Append(rec.I1)
                      .Append(" token=0x").Append( unchecked((ulong)rec.Scalar0).ToString("x16", CultureInfo.InvariantCulture));
                    if (!string.IsNullOrEmpty(rec.Text1)) sb.Append(" target=").Append(rec.Text1);
                    break;
                case DiagnosticVmAction.Return:
                    sb.Append("SCRIPT_RET ").Append(rec.Text0)
                      .Append(" obj=").Append(rec.I0)
                      .Append(" ret=").Append(rec.U0);
                    if (!string.IsNullOrEmpty(rec.Text1)) sb.Append(" -> caller=").Append(rec.Text1);
                    break;
                case DiagnosticVmAction.Complete:
                    sb.Append("SCRIPT_DONE ").Append(rec.Text0)
                      .Append(" obj=").Append(rec.I0)
                      .Append(" steps=").Append(rec.I1)
                      .Append(" ret=").Append(rec.U0);
                    break;
                case DiagnosticVmAction.Suspend:
                    sb.Append("VM_SUSPEND ").Append(rec.Text0)
                      .Append('#').Append(rec.I0)
                      .Append(" ticket=").Append(rec.Text1 ?? "?")
                      .Append(" payload=").Append(rec.U0);
                    break;
                case DiagnosticVmAction.Resume:
                    sb.Append("VM_RESUME ").Append(rec.Text0)
                      .Append('#').Append(rec.I0)
                      .Append(" ticket=").Append(rec.Text1 ?? "?")
                      .Append(" val=").Append(rec.U0);
                    break;
                case DiagnosticVmAction.Fault:
                    sb.Append("SCRIPT_FAULT ").Append(rec.Text0)
                      .Append(" obj=").Append(rec.I0)
                      .Append(" step=").Append(rec.I1)
                      .Append(" err=").Append(rec.Text1 ?? "unknown");
                    break;
            }
        }

        private static void FormatVmNativeCallBody(ref DiagnosticRecord rec, StringBuilder sb)
        {
            var argCount = (int)((rec.Scalar1 >> 16) & 0xFF);
            var suspended = (rec.Scalar1 & 1L) != 0L;
            sb.Append(rec.Text0).Append('#').Append(rec.I0)
              .Append('@').Append(rec.Text1)
              .Append("+0x").Append(rec.I1.ToString("x", CultureInfo.InvariantCulture))
              .Append(" fn=").Append(rec.Scalar0);
            if (!string.IsNullOrEmpty(rec.Text2))
                sb.Append('(').Append(rec.Text2).Append(')');
            sb.Append(" args=[");
            if (argCount > 0) sb.Append(rec.U0);
            if (argCount > 1) sb.Append(',').Append(rec.U1);
            if (argCount > 2) sb.Append(',').Append(rec.U2);
            if (argCount > 3) sb.Append(',').Append(rec.U3);
            if (argCount > 4) sb.Append(",+").Append(argCount - 4);
            sb.Append("] -> ").Append(rec.U4);
            if (suspended) sb.Append(" [SUSPEND]");
        }

        private static void FormatVmBranchBody(ref DiagnosticRecord rec, StringBuilder sb)
        {
            sb.Append(rec.Text0).Append('#').Append(rec.I0)
              .Append(' ').Append(rec.Text1).Append(" -> ").Append(rec.Text2)
              .Append(" (cond=").Append(rec.U0)
              .Append(" acc=").Append(rec.U1)
              .Append(rec.I1 != 0 ? " taken)" : " fallthrough)");
        }

        private static void FormatVmSceneRecordBody(ref DiagnosticRecord rec, StringBuilder sb)
        {
            var kind = (DiagnosticSceneRecordKind)rec.U4;
            switch (kind)
            {
                case DiagnosticSceneRecordKind.Dialogue:
                    sb.Append("DIALOGUE ").Append(rec.Text0)
                      .Append(" rec=").Append(rec.I0);
                    if (rec.I1 > 0)
                    {
                        sb.Append(" voice=").Append(rec.U0.ToString("D6", CultureInfo.InvariantCulture));
                        if (rec.I1 > 1) sb.Append("(+").Append(rec.I1 - 1).Append(')');
                    }
                    break;
                case DiagnosticSceneRecordKind.ChoiceGroup:
                    sb.Append("CHOICE_SHOW ").Append(rec.Text0)
                      .Append(" firstRec=").Append(rec.I0)
                      .Append(" options=").Append(rec.U1);
                    break;
                case DiagnosticSceneRecordKind.ChoiceSelected:
                    sb.Append("CHOICE_PICK ").Append(rec.Text0)
                      .Append(" selected=").Append(rec.U1);
                    break;
            }
        }

        private static void FormatAssetBody(ref DiagnosticRecord rec, StringBuilder sb)
        {
            var src = (DiagnosticAssetSource)rec.U4;
            sb.Append('[').Append(rec.Text0).Append("] ").Append(rec.Text1)
              .Append(" => ").Append(src);
            if (rec.I0 >= 0) sb.Append(" (sel=").Append(rec.I0).Append(')');
            if (!string.IsNullOrEmpty(rec.Text2)) sb.Append(' ').Append(rec.Text2);
        }

        private static void FormatPerfHitchBody(ref DiagnosticRecord rec, StringBuilder sb)
        {
            var ms = rec.Scalar0 / 10.0;
            var gc1 = (rec.I1 >> 16) & 0xFFFF;
            var gc2 = rec.I1 & 0xFFFF;
            sb.Append("FRAME_HITCH dt=").Append(ms.ToString("F1", CultureInfo.InvariantCulture)).Append("ms")
              .Append(" gcDelta=(").Append(rec.I0).Append(',').Append(gc1).Append(',').Append(gc2).Append(')')
              .Append(" mode=").Append(rec.Text0);
            if (!string.IsNullOrEmpty(rec.Text1)) sb.Append(" ctx=").Append(rec.Text1);
        }

        private static void FormatPerfHeartbeatBody(ref DiagnosticRecord rec, StringBuilder sb)
        {
            sb.Append("HEARTBEAT fps=").Append((rec.U0 / 10.0).ToString("F1", CultureInfo.InvariantCulture))
              .Append(" 1%low=").Append((rec.U1 / 10.0).ToString("F1", CultureInfo.InvariantCulture))
              .Append(" maxDt=").Append((rec.U2 / 10.0).ToString("F1", CultureInfo.InvariantCulture)).Append("ms")
              .Append(" heap=").Append(rec.Scalar0).Append("MB")
              .Append(" alloc=").Append(rec.Scalar1).Append("MB")
              .Append(" gc0+=").Append(rec.I0)
              .Append(" mode=").Append(rec.Text0);
            if (!string.IsNullOrEmpty(rec.Text1)) sb.Append(" | ").Append(rec.Text1);
        }

        private string FormatTimestampPrefix(long utcTicks, int frame, string levelTag, string category, int threadId = 1)
        {
            var localDt = new DateTime(utcTicks, DateTimeKind.Utc) + localUtcOffset;
            var timeStr = localDt.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture);
            if (threadId <= 1)
                return $"[{timeStr}][F{frame:D5}][{levelTag}][{category}] ";
            return $"[{timeStr}][F{frame:D5}:T{threadId}][{levelTag}][{category}] ";
        }

        private static string LevelToString(DiagnosticLevel level) => level switch
        {
            DiagnosticLevel.Warn => "WARN",
            DiagnosticLevel.Error => "ERROR",
            DiagnosticLevel.Exception => "EXCEPTION",
            DiagnosticLevel.Crash => "CRASH",
            DiagnosticLevel.Watchdog => "WATCHDOG",
            _ => "INFO"
        };

        private void AppendRawLineToBuffer(string lineWithNewline, bool storeInRecent, ref byte[] writeBuffer, ref int bufferedBytes)
        {
            if (storeInRecent)
            {
                var trimmed = lineWithNewline.TrimEnd('\r', '\n');
                lock (recentSync)
                {
                    while (recentMemoryLines.Count >= MaxRecentMemoryLines)
                        recentMemoryLines.Dequeue();
                    recentMemoryLines.Enqueue(trimmed);
                }
            }

            var maxByteCount = Encoding.UTF8.GetMaxByteCount(lineWithNewline.Length);
            byte[] encodedBytes;
            int byteCount;
            if (maxByteCount <= encodeScratch.Length)
            {
                byteCount = Encoding.UTF8.GetBytes(lineWithNewline, 0, lineWithNewline.Length, encodeScratch, 0);
                encodedBytes = encodeScratch;
            }
            else
            {
                encodedBytes = Encoding.UTF8.GetBytes(lineWithNewline);
                byteCount = encodedBytes.Length;
            }

            if (bufferedBytes + byteCount > writeBuffer.Length)
            {
                FlushBufferToStream(ref writeBuffer, ref bufferedBytes, forceOsDiskFlush: false);
            }

            if (byteCount >= writeBuffer.Length)
            {
                WriteDirectToActiveSegment(encodedBytes, 0, byteCount);
            }
            else
            {
                Buffer.BlockCopy(encodedBytes, 0, writeBuffer, bufferedBytes, byteCount);
                bufferedBytes += byteCount;
            }
        }

        private void FlushBufferToStream(ref byte[] writeBuffer, ref int bufferedBytes, bool forceOsDiskFlush)
        {
            if (bufferedBytes > 0)
            {
                WriteDirectToActiveSegment(writeBuffer, 0, bufferedBytes);
                bufferedBytes = 0;
            }

            if (activeStream != null)
            {
                activeStream.Flush(forceOsDiskFlush);
            }
        }

        private void WriteDirectToActiveSegment(byte[] bytes, int offset, int count)
        {
            if (count <= 0) return;
            if (activeStream == null)
            {
                RotateToNextSegment();
            }
            else if (activeSegmentBytes > 0 && activeSegmentBytes + count > options.MaxSegmentBytes)
            {
                RotateToNextSegment();
            }

            if (activeStream == null) return;
            activeStream.Write(bytes, offset, count);
            activeSegmentBytes += count;
        }

        private void OpenNextSegmentOnStartup(string sessionHeaderBlock, string androidExitReport)
        {
            currentSegmentIndex = 1;
            currentSegmentPath = Path.Combine(logDirectory, $"{NormalFilePrefix}{sessionPrefix}-p01.log");
            EnforcePoolQuotas(reserveBytesForActive: Math.Min(options.MaxSegmentBytes, 64 * 1024));
            activeStream = new FileStream(currentSegmentPath, FileMode.Create, FileAccess.Write, FileShare.Read, 16 * 1024);
            activeSegmentBytes = 0;

            var header = new StringBuilder(1024);
            header.AppendLine("================================================================================");
            header.AppendLine($"nlpp-mobile 诊断飞行记录仪 (Session: {sessionPrefix} | Segment: #1)");
            header.AppendLine($"启动时间: {(sessionStartedUtc + localUtcOffset):yyyy-MM-dd HH:mm:ss.fff} (UTC{FormatOffset(localUtcOffset)})");
            if (!string.IsNullOrWhiteSpace(sessionHeaderBlock))
            {
                header.AppendLine(SanitizeText(sessionHeaderBlock.Trim()));
            }
            if (RecoveredPreviousAbnormalExit && !string.IsNullOrWhiteSpace(PreviousAbnormalSummary))
            {
                header.AppendLine($"[上次会话异常检测] {SanitizeText(PreviousAbnormalSummary)}");
            }
            if (!string.IsNullOrWhiteSpace(androidExitReport))
            {
                header.AppendLine("[Android 系统历史进程退出记录 (ApplicationExitInfo)]");
                header.AppendLine(SanitizeText(androidExitReport.TrimEnd()));
            }
            header.AppendLine("================================================================================");

            var bytes = Encoding.UTF8.GetBytes(header.ToString());
            activeStream.Write(bytes, 0, bytes.Length);
            activeStream.Flush(false);
            activeSegmentBytes = bytes.Length;
        }

        private void RotateToNextSegment()
        {
            try
            {
                activeStream?.Flush(false);
                activeStream?.Dispose();
            }
            catch { }
            activeStream = null;

            currentSegmentIndex++;
            currentSegmentPath = Path.Combine(
                logDirectory,
                $"{NormalFilePrefix}{sessionPrefix}-p{currentSegmentIndex:D2}.log");
            EnforcePoolQuotas(reserveBytesForActive: Math.Min(options.MaxSegmentBytes, 128 * 1024));

            activeStream = new FileStream(currentSegmentPath, FileMode.Create, FileAccess.Write, FileShare.Read, 16 * 1024);
            var contHeader =
                $"=== [Session {sessionPrefix} 续篇 Segment #{currentSegmentIndex} | mode={latestModeLabel} | script={latestScriptLabel}] ===\n";
            var headerBytes = Encoding.UTF8.GetBytes(contHeader);
            activeStream.Write(headerBytes, 0, headerBytes.Length);
            activeSegmentBytes = headerBytes.Length;
        }

        private void RecoverPreviousSessionIfNeeded(
            int androidExitReasonCode,
            long androidExitTimestampMs,
            string androidExitReport)
        {
            var sentinelPath = Path.Combine(logDirectory, SentinelFileName);
            Dictionary<string, string> sentinel = null;
            if (File.Exists(sentinelPath))
            {
                try
                {
                    sentinel = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var rawLine in File.ReadAllLines(sentinelPath, Encoding.UTF8))
                    {
                        var eq = rawLine.IndexOf('=');
                        if (eq <= 0) continue;
                        sentinel[rawLine.Substring(0, eq).Trim()] = rawLine.Substring(eq + 1).Trim();
                    }
                }
                catch
                {
                    sentinel = null;
                }
                try { File.Delete(sentinelPath); } catch { }
            }

            if (sentinel == null || !sentinel.TryGetValue("prefix", out var prevPrefix) || string.IsNullOrWhiteSpace(prevPrefix))
            {
                EnforcePoolQuotas(reserveBytesForActive: 0L);
                return;
            }

            var clean = sentinel.TryGetValue("clean", out var cleanStr) && cleanStr == "1";
            var paused = sentinel.TryGetValue("paused", out var pausedStr) && pausedStr == "1";
            var markedAbnormal = sentinel.TryGetValue("abnormal", out var abnStr) && abnStr == "1";
            sentinel.TryGetValue("mode", out var prevMode);
            sentinel.TryGetValue("ui", out var prevUi);
            sentinel.TryGetValue("script", out var prevScript);
            sentinel.TryGetValue("lastBeatUtc", out var prevBeatStr);

            // Android ApplicationExitInfo reasons: 2=SIGNALED, 3=LOW_MEMORY, 4=CRASH, 5=CRASH_NATIVE, 6=ANR, 7=INIT_FAILURE, 9=EXCESSIVE_RESOURCE
            var androidReportedCrash = false;
            if (androidExitReasonCode is 2 or 3 or 4 or 5 or 6 or 7 or 9)
            {
                if (sentinel.TryGetValue("startedUtcMs", out var startedMsStr) &&
                    long.TryParse(startedMsStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out var prevStartedMs))
                {
                    androidReportedCrash = androidExitTimestampMs <= 0L || androidExitTimestampMs >= prevStartedMs - 5000L;
                }
                else
                {
                    androidReportedCrash = true;
                }
            }

            // On mobile, swiping an already-paused background app is normal unless an error/freeze occurred or OS reported a crash/ANR/OOM.
            var isAbnormalExit = markedAbnormal || androidReportedCrash || (!clean && !paused);
            if (!isAbnormalExit)
            {
                EnforcePoolQuotas(reserveBytesForActive: 0L);
                return;
            }

            var reasonTag = androidReportedCrash
                ? $"AndroidExitReason={androidExitReasonCode}"
                : markedAbnormal
                    ? "SessionExceptionOrFreeze"
                    : "ForegroundAbruptTermination";

            RecoveredPreviousAbnormalExit = true;
            PreviousAbnormalSummary =
                $"session={prevPrefix} reason={reasonTag} lastBeat={prevBeatStr ?? "?"} mode={prevMode ?? "?"} ui={prevUi ?? "?"} script={prevScript ?? "?"}";

            try
            {
                var prevFiles = Directory.GetFiles(logDirectory, $"{NormalFilePrefix}{prevPrefix}-p*.log", SearchOption.TopDirectoryOnly)
                    .OrderBy(p => p, StringComparer.Ordinal)
                    .ToArray();
                if (prevFiles.Length > 0)
                {
                    var lastSeg = prevFiles[prevFiles.Length - 1];
                    var footer = new StringBuilder(512);
                    footer.AppendLine();
                    footer.AppendLine($"=== [ABNORMAL_EXIT_RECOVERED] 下次启动检测到本会话未正常结束 ===");
                    footer.AppendLine($"reason={reasonTag} | pausedInBackground={paused} | lastBeatUtc={prevBeatStr ?? "?"}");
                    footer.AppendLine($"lastMode={prevMode ?? "?"} | lastUi={prevUi ?? "?"} | lastScript={prevScript ?? "?"}");
                    if (androidReportedCrash && !string.IsNullOrWhiteSpace(androidExitReport))
                    {
                        footer.AppendLine(SanitizeText(androidExitReport.TrimEnd()));
                    }
                    File.AppendAllText(lastSeg, footer.ToString(), Encoding.UTF8);

                    for (var i = 0; i < prevFiles.Length; i++)
                    {
                        var fileName = Path.GetFileName(prevFiles[i]);
                        var promotedName = AbnormalFilePrefix + fileName.Substring(NormalFilePrefix.Length);
                        var promotedPath = Path.Combine(logDirectory, promotedName);
                        if (File.Exists(promotedPath)) File.Delete(promotedPath);
                        File.Move(prevFiles[i], promotedPath);
                    }
                }
            }
            catch
            {
                // Ignore file move failures on read-only/corrupt storage.
            }

            EnforcePoolQuotas(reserveBytesForActive: 0L);
        }

        private void FinalizeFilesOnShutdown(bool cleanQuit)
        {
            try
            {
                activeStream?.Flush(true);
                activeStream?.Dispose();
            }
            catch { }
            activeStream = null;

            try
            {
                if (sessionMarkedAbnormal)
                {
                    var myFiles = Directory.GetFiles(logDirectory, $"{NormalFilePrefix}{sessionPrefix}-p*.log", SearchOption.TopDirectoryOnly);
                    for (var i = 0; i < myFiles.Length; i++)
                    {
                        var fileName = Path.GetFileName(myFiles[i]);
                        var promotedPath = Path.Combine(logDirectory, AbnormalFilePrefix + fileName.Substring(NormalFilePrefix.Length));
                        if (File.Exists(promotedPath)) File.Delete(promotedPath);
                        File.Move(myFiles[i], promotedPath);
                    }
                }

                if (cleanQuit)
                {
                    var sentinelPath = Path.Combine(logDirectory, SentinelFileName);
                    if (File.Exists(sentinelPath)) File.Delete(sentinelPath);
                }
                else
                {
                    WriteSentinelFile(clean: false);
                }

                EnforcePoolQuotas(reserveBytesForActive: 0L);
            }
            catch
            {
                // Ignore shutdown IO errors.
            }
        }

        private void WriteSentinelFile(bool clean)
        {
            try
            {
                lastSentinelUpdateUtcTicks = DateTime.UtcNow.Ticks;
                var startedMs = new DateTimeOffset(sessionStartedUtc).ToUnixTimeMilliseconds();
                var beatUtc = new DateTime(Interlocked.Read(ref lastHeartbeatUtcTicks), DateTimeKind.Utc);
                var sentinelPath = Path.Combine(logDirectory, SentinelFileName);
                var tmpPath = sentinelPath + ".tmp";
                var content =
                    $"prefix={sessionPrefix}\n" +
                    $"startedUtcMs={startedMs.ToString(CultureInfo.InvariantCulture)}\n" +
                    $"lastBeatUtc={beatUtc:yyyy-MM-ddTHH:mm:ss.fffZ}\n" +
                    $"clean={(clean ? "1" : "0")}\n" +
                    $"paused={(appPaused ? "1" : "0")}\n" +
                    $"abnormal={(sessionMarkedAbnormal ? "1" : "0")}\n" +
                    $"mode={SanitizeSingleLine(latestModeLabel)}\n" +
                    $"ui={SanitizeSingleLine(latestUiLabel)}\n" +
                    $"script={SanitizeSingleLine(latestScriptLabel)}\n";
                File.WriteAllText(tmpPath, content, Encoding.UTF8);
                if (File.Exists(sentinelPath)) File.Delete(sentinelPath);
                File.Move(tmpPath, sentinelPath);
            }
            catch
            {
                // Ignore sentinel write errors.
            }
        }

        private string SanitizeSingleLine(string value)
        {
            if (string.IsNullOrEmpty(value)) return "-";
            return SanitizeText(value.Replace('\n', ' ').Replace('\r', ' '));
        }

        private void EnforcePoolQuotas(long reserveBytesForActive)
        {
            try
            {
                if (!Directory.Exists(logDirectory)) return;
                var activeFull = string.IsNullOrEmpty(currentSegmentPath) ? null : Path.GetFullPath(currentSegmentPath);
                var allFiles = Directory.GetFiles(logDirectory, "*.log", SearchOption.TopDirectoryOnly)
                    .Select(p => new FileInfo(p))
                    .Where(f => f.Exists)
                    .OrderBy(f => f.LastWriteTimeUtc)
                    .ThenBy(f => f.Name, StringComparer.Ordinal)
                    .ToList();

                var normalFiles = allFiles
                    .Where(f => !f.Name.StartsWith(AbnormalFilePrefix, StringComparison.OrdinalIgnoreCase))
                    .ToList();
                var abnormalFiles = allFiles
                    .Where(f => f.Name.StartsWith(AbnormalFilePrefix, StringComparison.OrdinalIgnoreCase))
                    .ToList();

                var normalCap = Math.Max(0L, Math.Min(options.MaxNormalPoolBytes, options.MaxTotalBytes) - reserveBytesForActive);
                PruneOldestFilesToCap(normalFiles, normalCap, activeFull);

                var abnormalCap = Math.Max(0L, Math.Min(options.MaxAbnormalPoolBytes, options.MaxTotalBytes));
                PruneOldestFilesToCap(abnormalFiles, abnormalCap, activeFull);

                var remaining = Directory.GetFiles(logDirectory, "*.log", SearchOption.TopDirectoryOnly)
                    .Select(p => new FileInfo(p))
                    .Where(f => f.Exists)
                    .OrderBy(f => f.Name.StartsWith(AbnormalFilePrefix, StringComparison.OrdinalIgnoreCase) ? 1 : 0)
                    .ThenBy(f => f.LastWriteTimeUtc)
                    .ThenBy(f => f.Name, StringComparer.Ordinal)
                    .ToList();
                var totalCap = Math.Max(0L, options.MaxTotalBytes - reserveBytesForActive);
                PruneOldestFilesToCap(remaining, totalCap, activeFull);
            }
            catch
            {
                // Ignore best-effort quota cleanup errors.
            }
        }

        private static void PruneOldestFilesToCap(List<FileInfo> orderedFiles, long capBytes, string protectedActiveFullPath)
        {
            var sum = 0L;
            for (var i = 0; i < orderedFiles.Count; i++)
                sum += orderedFiles[i].Length;

            for (var i = 0; i < orderedFiles.Count && sum > capBytes; i++)
            {
                var candidate = orderedFiles[i];
                if (protectedActiveFullPath != null &&
                    string.Equals(Path.GetFullPath(candidate.FullName), protectedActiveFullPath, StringComparison.Ordinal))
                {
                    continue;
                }

                var len = candidate.Length;
                try
                {
                    candidate.Delete();
                    sum -= len;
                }
                catch
                {
                    // File might be open temporarily; skip.
                }
            }
        }

        private static string FormatOffset(TimeSpan offset)
        {
            var sign = offset < TimeSpan.Zero ? "-" : "+";
            var abs = offset.Duration();
            return $"{sign}{abs.Hours:D2}:{abs.Minutes:D2}";
        }
    }

    /// <summary>
    /// Global static entry point for runtime persistent logging across LovePlus.Runtime and LovePlus.Demo.
    /// Automatically hooks Unity threaded log callbacks, AppDomain unhandled exceptions, and Task exceptions.
    /// </summary>
    public static class LovePlusDiagnosticLogger
    {
        private static readonly object InitSync = new object();
        private static LovePlusDiagnosticLogService defaultService;
        private static volatile LovePlusDiagnosticLogService testOverrideService;
        private static bool hooksInstalled;

        /// <summary>
        /// Fast runtime accessor: returns active service in PlayMode / device builds (or when a test override is pushed),
        /// while staying null in headless EditMode unit tests so pure VM unit tests do not spawn background writers.
        /// </summary>
        public static LovePlusDiagnosticLogService RuntimeService
        {
            get
            {
                var overridden = testOverrideService;
                if (overridden != null) return overridden;
                if (defaultService != null) return defaultService;
                if (Application.isPlaying)
                {
                    EnsureInitialized();
                    return defaultService;
                }
                return null;
            }
        }

        public static LovePlusDiagnosticLogService ActiveService
        {
            get
            {
                var overridden = testOverrideService;
                if (overridden != null) return overridden;
                EnsureInitialized();
                return defaultService;
            }
        }

        public static IDisposable PushTestService(LovePlusDiagnosticLogService service)
        {
            var previous = testOverrideService;
            testOverrideService = service;
            return new TestServiceScope(previous);
        }

        private sealed class TestServiceScope : IDisposable
        {
            private readonly LovePlusDiagnosticLogService previous;
            private bool disposed;

            public TestServiceScope(LovePlusDiagnosticLogService previous) => this.previous = previous;

            public void Dispose()
            {
                if (disposed) return;
                disposed = true;
                testOverrideService = previous;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void EnsureInitialized()
        {
            if (defaultService != null) return;
            lock (InitSync)
            {
                if (defaultService != null) return;

                string persistentPath = null;
                string dataPath = null;
                string tempPath = null;
                try { persistentPath = Application.persistentDataPath; } catch { }
                try { dataPath = Application.dataPath; } catch { }
                try { tempPath = Application.temporaryCachePath; } catch { }

                if (string.IsNullOrWhiteSpace(persistentPath))
                {
                    persistentPath = Path.Combine(Path.GetTempPath(), "nlpp-fallback-logs");
                }

                var logDir = Path.Combine(persistentPath, "logs");
                var header = BuildDefaultEnvironmentHeader();
                QueryAndroidHistoricalExitInfo(out var exitCode, out var exitTimeMs, out var exitReport);

                defaultService = new LovePlusDiagnosticLogService(
                    logDir,
                    new LovePlusDiagnosticQuotaOptions(),
                    persistentPath,
                    dataPath,
                    tempPath,
                    header,
                    exitCode,
                    exitTimeMs,
                    exitReport);

                InstallGlobalHooksLocked();
            }
        }

        private static void InstallGlobalHooksLocked()
        {
            if (hooksInstalled) return;
            hooksInstalled = true;

            Application.logMessageReceivedThreaded -= OnUnityLogMessageReceived;
            Application.logMessageReceivedThreaded += OnUnityLogMessageReceived;

            AppDomain.CurrentDomain.UnhandledException -= OnDomainUnhandledException;
            AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;

            TaskScheduler.UnobservedTaskException -= OnUnobservedTaskException;
            TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
        }

        private static string BuildDefaultEnvironmentHeader()
        {
            try
            {
                var sb = new StringBuilder(512);
                sb.Append("版本: v").Append(Application.version)
                  .Append(" | Unity ").Append(Application.unityVersion)
                  .Append(" | 平台: ").Append(Application.platform)
                  .Append(" | DebugBuild: ").Append(Debug.isDebugBuild ? "Yes" : "No").AppendLine();
                sb.Append("设备: ").Append(SystemInfo.deviceModel)
                  .Append(" | 系统: ").Append(SystemInfo.operatingSystem)
                  .Append(" | CPU: ").Append(SystemInfo.processorType).Append(" (").Append(SystemInfo.processorCount).Append("核)")
                  .Append(" | RAM: ").Append(SystemInfo.systemMemorySize).AppendLine(" MB");
                sb.Append("图形: ").Append(SystemInfo.graphicsDeviceName)
                  .Append(" (").Append(SystemInfo.graphicsDeviceType).Append(", ").Append(SystemInfo.graphicsMemorySize).Append(" MB)")
                  .Append(" | 屏幕: ").Append(Screen.width).Append('x').Append(Screen.height)
                  .Append(" @ ").Append(Screen.currentResolution.refreshRateRatio.value.ToString("0.#", CultureInfo.InvariantCulture)).Append("Hz");
                return sb.ToString();
            }
            catch
            {
                return "环境信息读取失败";
            }
        }

        private static void QueryAndroidHistoricalExitInfo(out int reasonCode, out long timestampMs, out string report)
        {
            reasonCode = -1;
            timestampMs = 0L;
            report = null;
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var bridge = new AndroidJavaClass("dev.loveplus.content.DiagnosticExitBridge"))
                {
                    reasonCode = bridge.CallStatic<int>("getLatestExitReasonCode");
                    timestampMs = bridge.CallStatic<long>("getLatestExitTimestampMillis");
                    report = bridge.CallStatic<string>("describeRecentProcessExits", 4);
                }
            }
            catch
            {
                reasonCode = -1;
                timestampMs = 0L;
                report = null;
            }
#endif
        }

        private static void OnUnityLogMessageReceived(string condition, string stackTrace, LogType type)
        {
            var svc = defaultService;
            if (svc == null || string.IsNullOrWhiteSpace(condition)) return;

            var level = type switch
            {
                LogType.Warning => DiagnosticLevel.Warn,
                LogType.Error => DiagnosticLevel.Error,
                LogType.Assert => DiagnosticLevel.Error,
                LogType.Exception => DiagnosticLevel.Exception,
                _ => DiagnosticLevel.Info
            };

            svc.Log("UNITY", level, condition, stackTrace);
            if (type == LogType.Exception)
            {
                svc.Flush(timeoutMs: 800, flushToDisk: true);
            }
        }

        private static void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs args)
        {
            var svc = defaultService;
            if (svc == null) return;
            var ex = args?.ExceptionObject as Exception;
            var msg = ex != null
                ? $"AppDomain 未捕获异常 (terminating={args.IsTerminating}): {ex.GetType().FullName}: {ex.Message}"
                : $"AppDomain 未捕获非托管异常对象 (terminating={args?.IsTerminating}): {args?.ExceptionObject}";
            svc.Log("CRASH", DiagnosticLevel.Crash, msg, ex?.StackTrace);
            svc.Flush(timeoutMs: 1500, flushToDisk: true);
        }

        private static void OnUnobservedTaskException(object sender, UnobservedTaskExceptionEventArgs args)
        {
            var svc = defaultService;
            if (svc == null || args?.Exception == null) return;
            var flat = args.Exception.Flatten();
            svc.Log("TASK", DiagnosticLevel.Error,
                $"后台 Task 未观察异常: {flat.GetBaseException().GetType().FullName}: {flat.GetBaseException().Message}",
                flat.ToString());
        }

        public static void Flow(string message) => RuntimeService?.Log("FLOW", DiagnosticLevel.Info, message);
        public static void Info(string category, string message) => RuntimeService?.Log(category, DiagnosticLevel.Info, message);
        public static void Warn(string category, string message) => RuntimeService?.Log(category, DiagnosticLevel.Warn, message);
        public static void Error(string category, string message, string stackTrace = null) =>
            RuntimeService?.Log(category, DiagnosticLevel.Error, message, stackTrace);

        public static void SetPlayerNameRedaction(params string[] names) =>
            RuntimeService?.SetPlayerNameRedaction(names);

        public static void Heartbeat(
            int frameCount,
            string modeLabel,
            string uiLabel,
            string scriptLabel,
            string loadingPhase = null,
            long managedHeapBytes = 0L) =>
            (testOverrideService ?? defaultService)?.Heartbeat(frameCount, modeLabel, uiLabel, scriptLabel, loadingPhase, managedHeapBytes);

        public static void NotifyApplicationPaused(bool paused) =>
            RuntimeService?.SetApplicationPaused(paused);

        public static void NotifySystemModalOpen(bool open, string modalName = null) =>
            RuntimeService?.SetSystemModalOpen(open, modalName);

        public static void ShutdownClean()
        {
            lock (InitSync)
            {
                defaultService?.ShutdownClean();
                defaultService = null;
            }
        }

        public static string SanitizeText(string raw)
        {
            var svc = ActiveService;
            return svc != null ? svc.SanitizeText(raw) : (raw ?? string.Empty);
        }
    }
}
