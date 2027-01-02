using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using LovePlus.Scenario;

namespace LovePlus.Diagnostics
{
    public readonly struct LovePlusDiagnosticExportProgress
    {
        public readonly string Stage;
        public readonly int Percent;
        public readonly long ProcessedBytes;
        public readonly long TotalBytes;

        public LovePlusDiagnosticExportProgress(string stage, int percent, long processedBytes, long totalBytes)
        {
            Stage = stage ?? string.Empty;
            Percent = Math.Clamp(percent, 0, 100);
            ProcessedBytes = processedBytes;
            TotalBytes = totalBytes;
        }
    }

    public sealed class LovePlusDiagnosticExportResult
    {
        public string ArchivePath { get; internal set; }
        public string ArchiveFileName { get; internal set; }
        public long ArchiveBytes { get; internal set; }
        public int LogFileCount { get; internal set; }
        public int SaveFileCount { get; internal set; }
        public bool IncludedSaveData { get; internal set; }
    }

    /// <summary>
    /// Streams persistent rolling logs, sanitized diagnostic summary, and optional JSON-only save files
    /// (excluding photographs and .3ds media directories) into a compressed .zip archive off the main thread.
    /// </summary>
    public static class LovePlusDiagnosticArchiveExporter
    {
        private const int StreamCopyBufferBytes = 64 * 1024;
        private const long MaxSingleInputFileBytes = 64L * 1024 * 1024;

        public static Task<LovePlusDiagnosticExportResult> CreateArchiveAsync(
            LovePlusDiagnosticLogService logService,
            string destinationZipPath,
            string diagnosticSummaryText,
            bool includeSaveData,
            string saveRootDirectory,
            string activeSlotName = null,
            Action<LovePlusDiagnosticExportProgress> onProgress = null,
            CancellationToken cancellationToken = default)
        {
            return Task.Run(() => CreateArchive(
                logService,
                destinationZipPath,
                diagnosticSummaryText,
                includeSaveData,
                saveRootDirectory,
                activeSlotName,
                onProgress,
                cancellationToken), cancellationToken);
        }

        public static LovePlusDiagnosticExportResult CreateArchive(
            LovePlusDiagnosticLogService logService,
            string destinationZipPath,
            string diagnosticSummaryText,
            bool includeSaveData,
            string saveRootDirectory,
            string activeSlotName = null,
            Action<LovePlusDiagnosticExportProgress> onProgress = null,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(destinationZipPath))
                throw new ArgumentException("Destination archive path must not be empty.", nameof(destinationZipPath));

            onProgress?.Invoke(new LovePlusDiagnosticExportProgress("正在刷新日志缓冲区…", 2, 0, 0));
            cancellationToken.ThrowIfCancellationRequested();

            var logFiles = logService != null
                ? logService.GetOrderedLogFilesForExport()
                : Array.Empty<string>();

            var saveFiles = includeSaveData
                ? CollectJsonOnlySaveFiles(saveRootDirectory)
                : Array.Empty<(string EntryName, string FullPath, long Length)>();

            var validLogs = new List<(string EntryName, string FullPath, long Length)>(logFiles.Length);
            var totalSourceBytes = 0L;
            for (var i = 0; i < logFiles.Length; i++)
            {
                var info = new FileInfo(logFiles[i]);
                if (!info.Exists || info.Length <= 0 || info.Length > MaxSingleInputFileBytes)
                    continue;
                validLogs.Add(("logs/" + info.Name, info.FullName, info.Length));
                totalSourceBytes += info.Length;
            }

            for (var i = 0; i < saveFiles.Length; i++)
            {
                totalSourceBytes += saveFiles[i].Length;
            }

            var summaryContent = BuildFullSummaryManifest(
                logService,
                diagnosticSummaryText,
                includeSaveData,
                activeSlotName,
                validLogs,
                saveFiles);
            var summaryBytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(summaryContent);
            totalSourceBytes += summaryBytes.Length;

            var parentDir = Path.GetDirectoryName(Path.GetFullPath(destinationZipPath));
            if (!string.IsNullOrEmpty(parentDir))
                Directory.CreateDirectory(parentDir);
            if (File.Exists(destinationZipPath))
                File.Delete(destinationZipPath);

            var processedBytes = 0L;
            var buffer = new byte[StreamCopyBufferBytes];

            void Report(string stage)
            {
                var pct = totalSourceBytes > 0
                    ? 5 + (int)Math.Round(93.0 * Math.Min(processedBytes, totalSourceBytes) / totalSourceBytes)
                    : 50;
                onProgress?.Invoke(new LovePlusDiagnosticExportProgress(stage, Math.Clamp(pct, 5, 98), processedBytes, totalSourceBytes));
            }

            using (var outFile = new FileStream(destinationZipPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, StreamCopyBufferBytes))
            using (var zip = new ZipArchive(outFile, ZipArchiveMode.Create, leaveOpen: false))
            {
                Report("正在写入诊断摘要…");
                var summaryEntry = zip.CreateEntry("diagnostic-summary.txt", CompressionLevel.Fastest);
                using (var entryStream = summaryEntry.Open())
                {
                    entryStream.Write(summaryBytes, 0, summaryBytes.Length);
                }
                processedBytes += summaryBytes.Length;

                for (var i = 0; i < validLogs.Count; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var item = validLogs[i];
                    var stage = $"正在压缩运行日志 ({i + 1}/{validLogs.Count})…";
                    Report(stage);
                    CopyFileToZipEntry(zip, item.EntryName, item.FullPath, buffer, ref processedBytes, stage, Report, cancellationToken);
                }

                if (includeSaveData)
                {
                    var metaEntry = zip.CreateEntry("saves/active-slot.txt", CompressionLevel.Fastest);
                    using (var writer = new StreamWriter(metaEntry.Open(), new UTF8Encoding(false)))
                    {
                        writer.WriteLine($"activeSlot={(string.IsNullOrWhiteSpace(activeSlotName) ? "none" : activeSlotName)}");
                        writer.WriteLine($"exportedAt={DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}");
                        writer.WriteLine($"packagedSaveJsonCount={saveFiles.Length}");
                        writer.WriteLine("note=仅包含 JSON 状态文件，已排除 photographs/ 与 *.3ds/ 个人媒体目录");
                    }

                    for (var i = 0; i < saveFiles.Length; i++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var item = saveFiles[i];
                        var stage = $"正在压缩存档状态 ({i + 1}/{saveFiles.Length})…";
                        Report(stage);
                        CopyFileToZipEntry(zip, item.EntryName, item.FullPath, buffer, ref processedBytes, stage, Report, cancellationToken);
                    }
                }
            }

            var finalInfo = new FileInfo(destinationZipPath);
            onProgress?.Invoke(new LovePlusDiagnosticExportProgress("打包完成，准备保存…", 100, totalSourceBytes, totalSourceBytes));

            return new LovePlusDiagnosticExportResult
            {
                ArchivePath = finalInfo.FullName,
                ArchiveFileName = finalInfo.Name,
                ArchiveBytes = finalInfo.Exists ? finalInfo.Length : 0L,
                LogFileCount = validLogs.Count,
                SaveFileCount = saveFiles.Length,
                IncludedSaveData = includeSaveData
            };
        }

        private static void CopyFileToZipEntry(
            ZipArchive zip,
            string entryName,
            string sourceFullPath,
            byte[] buffer,
            ref long processedBytes,
            string stageLabel,
            Action<string> reportProgress,
            CancellationToken cancellationToken)
        {
            // Open with FileShare.ReadWrite so the live active log file can be streamed safely without locking the background writer.
            using var input = new FileStream(sourceFullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, StreamCopyBufferBytes);
            var entry = zip.CreateEntry(entryName, CompressionLevel.Fastest);
            using var output = entry.Open();
            var sinceLastReport = 0L;
            int read;
            while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                output.Write(buffer, 0, read);
                processedBytes += read;
                sinceLastReport += read;
                if (sinceLastReport >= 128 * 1024)
                {
                    sinceLastReport = 0L;
                    reportProgress(stageLabel);
                }
            }
        }

        private static (string EntryName, string FullPath, long Length)[] CollectJsonOnlySaveFiles(string saveRootDirectory)
        {
            if (string.IsNullOrWhiteSpace(saveRootDirectory) || !Directory.Exists(saveRootDirectory))
                return Array.Empty<(string, string, long)>();

            var results = new List<(string EntryName, string FullPath, long Length)>();
            var addedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // Top-level JSON files only (strictly skipping photographs/, *.3ds/, temporary files, and UI summary caches).
            foreach (var path in Directory.EnumerateFiles(saveRootDirectory, "*.json", SearchOption.TopDirectoryOnly)
                         .OrderBy(p => Path.GetFileName(p), StringComparer.Ordinal))
            {
                var info = new FileInfo(path);
                if (!info.Exists || info.Length <= 0 || info.Length > MaxSingleInputFileBytes)
                    continue;
                if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
                    continue;
                var name = info.Name;
                if (name.StartsWith(".", StringComparison.Ordinal) ||
                    name.Equals("save-select-cache.json", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (addedNames.Add(name))
                    results.Add(("saves/" + name, info.FullName, info.Length));
            }

            // Fallback to .bak for any story slot whose primary .json is missing.
            for (var slot = 1; slot <= LovePlusJsonSaveStore.StorySlotCount; slot++)
            {
                var slotStem = "save" + slot.ToString("00", CultureInfo.InvariantCulture);
                if (addedNames.Contains(slotStem + ".json"))
                    continue;
                var bakPath = Path.Combine(saveRootDirectory, slotStem + ".bak");
                var bakInfo = new FileInfo(bakPath);
                if (bakInfo.Exists && bakInfo.Length > 0 && bakInfo.Length <= MaxSingleInputFileBytes &&
                    (bakInfo.Attributes & FileAttributes.ReparsePoint) == 0 &&
                    addedNames.Add(bakInfo.Name))
                {
                    results.Add(("saves/" + bakInfo.Name, bakInfo.FullName, bakInfo.Length));
                }
            }

            return results.ToArray();
        }

        private static string BuildFullSummaryManifest(
            LovePlusDiagnosticLogService logService,
            string diagnosticSummaryText,
            bool includeSaveData,
            string activeSlotName,
            IReadOnlyList<(string EntryName, string FullPath, long Length)> logs,
            IReadOnlyList<(string EntryName, string FullPath, long Length)> saves)
        {
            var sb = new StringBuilder(4096);
            if (!string.IsNullOrWhiteSpace(diagnosticSummaryText))
            {
                sb.AppendLine(logService != null ? logService.SanitizeText(diagnosticSummaryText.Trim()) : diagnosticSummaryText.Trim());
                sb.AppendLine();
            }

            sb.AppendLine("=== 诊断压缩包文件清单 ===");
            if (logService != null)
            {
                var stats = logService.GetStorageStats();
                sb.AppendLine($"日志存储统计: 共 {stats.TotalFileCount} 个文件 (常规={stats.NormalFileCount}, 异常保护={stats.AbnormalFileCount}) | 占用={FormatBytes(stats.TotalBytes)} / 上限={FormatBytes(stats.MaxTotalBytes)}");
                if (stats.RecoveredPreviousAbnormalExit)
                {
                    sb.AppendLine($"上次异常退出标记: 是 ({logService.SanitizeText(stats.PreviousAbnormalSummary)})");
                }
            }
            sb.AppendLine($"附带存档数据: {(includeSaveData ? "是 (仅 JSON 状态，不含相册照片与 .3ds 媒体)" : "否 (用户未勾选)")} | 当前活跃槽位: {(string.IsNullOrWhiteSpace(activeSlotName) ? "无 (标题页或未读档)" : activeSlotName)}");

            sb.AppendLine($"打包日志文件 ({logs.Count}):");
            for (var i = 0; i < logs.Count; i++)
                sb.AppendLine($"  - {logs[i].EntryName} ({FormatBytes(logs[i].Length)})");

            if (includeSaveData)
            {
                sb.AppendLine($"打包存档文件 ({saves.Count}):");
                if (saves.Count == 0)
                {
                    sb.AppendLine("  (当前设备尚无任何已保存的存档 JSON)");
                }
                else
                {
                    for (var i = 0; i < saves.Count; i++)
                        sb.AppendLine($"  - {saves[i].EntryName} ({FormatBytes(saves[i].Length)})");
                }
            }

            return sb.ToString();
        }

        public static string FormatBytes(long bytes)
        {
            if (bytes < 1024L) return bytes.ToString(CultureInfo.InvariantCulture) + " B";
            if (bytes < 1024L * 1024L) return (bytes / 1024.0).ToString("F1", CultureInfo.InvariantCulture) + " KB";
            return (bytes / (1024.0 * 1024.0)).ToString("F2", CultureInfo.InvariantCulture) + " MB";
        }
    }
}
