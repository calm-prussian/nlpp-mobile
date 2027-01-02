using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using LovePlus.Diagnostics;
using UnityEngine;

namespace LovePlus.Demo
{
    /// <summary>
    /// Thread-safe ring buffer capturing recent runtime log messages for user-consented bug reports.
    /// Personal user-directory segments and local persistent/data paths are redacted before export.
    /// </summary>
    public static class LovePlusDiagnosticLogBuffer
    {
        private const int MaxBufferedEntries = 80;
        private const int MaxMessageLength = 500;
        private const int MaxStackLines = 5;

        private static readonly object Sync = new object();
        private static readonly Queue<string> Entries = new Queue<string>(MaxBufferedEntries);
        private static readonly Regex UnixUserHomePattern =
            new Regex(@"/(?:Users|home)/[^/\s""']+/", RegexOptions.Compiled);
        private static readonly Regex WindowsUserHomePattern =
            new Regex(@"[A-Za-z]:\\Users\\[^\\\s""']+\\", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static bool installed;
        private static string cachedPersistentDataPath;
        private static string cachedDataPath;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void EnsureInstalled()
        {
            lock (Sync)
            {
                if (installed) return;
                installed = true;
            }

            try { cachedPersistentDataPath = Application.persistentDataPath; } catch { cachedPersistentDataPath = null; }
            try { cachedDataPath = Application.dataPath; } catch { cachedDataPath = null; }

            if (Application.isPlaying)
                LovePlusDiagnosticLogger.EnsureInitialized();

            Application.logMessageReceivedThreaded -= OnLogMessageReceived;
            Application.logMessageReceivedThreaded += OnLogMessageReceived;
        }

        public static void RecordEntry(string condition, string stackTrace, LogType type, DateTime? timestamp = null)
        {
            if (string.IsNullOrWhiteSpace(condition)) return;
            var time = (timestamp ?? DateTime.Now).ToString("HH:mm:ss.fff");
            var tag = type switch
            {
                LogType.Error => "ERROR",
                LogType.Assert => "ASSERT",
                LogType.Warning => "WARN",
                LogType.Exception => "EXCEPTION",
                _ => "INFO"
            };

            var cleanMessage = SanitizeText(condition.Trim());
            if (cleanMessage.Length > MaxMessageLength)
                cleanMessage = cleanMessage.Substring(0, MaxMessageLength) + "…";

            var builder = new StringBuilder(cleanMessage.Length + 64);
            builder.Append('[').Append(time).Append("][").Append(tag).Append("] ").Append(cleanMessage);

            if ((type == LogType.Error || type == LogType.Exception || type == LogType.Assert) &&
                !string.IsNullOrWhiteSpace(stackTrace))
            {
                var lines = SanitizeText(stackTrace).Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                var take = Math.Min(MaxStackLines, lines.Length);
                for (var i = 0; i < take; i++)
                    builder.Append("\n  at ").Append(lines[i].Trim());
                if (lines.Length > take)
                    builder.Append("\n  ...");
            }

            var formatted = builder.ToString();
            lock (Sync)
            {
                while (Entries.Count >= MaxBufferedEntries)
                    Entries.Dequeue();
                Entries.Enqueue(formatted);
            }
        }

        public static string[] Snapshot(int maxEntries = 60)
        {
            if (maxEntries <= 0) return Array.Empty<string>();
            lock (Sync)
            {
                if (Entries.Count == 0) return Array.Empty<string>();
                var all = Entries.ToArray();
                if (all.Length <= maxEntries) return all;
                var slice = new string[maxEntries];
                Array.Copy(all, all.Length - maxEntries, slice, 0, maxEntries);
                return slice;
            }
        }

        public static string FormatRecentLogs(int maxEntries = 60)
        {
            var lines = Snapshot(maxEntries);
            return lines.Length == 0 ? "(当前会话暂无捕获到的日志)" : string.Join("\n", lines);
        }

        public static void Clear()
        {
            lock (Sync)
            {
                Entries.Clear();
            }
        }

        public static string SanitizeText(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;
            var result = raw;
            if (!string.IsNullOrEmpty(cachedPersistentDataPath))
                result = result.Replace(cachedPersistentDataPath, "<persistentDataPath>");
            if (!string.IsNullOrEmpty(cachedDataPath))
                result = result.Replace(cachedDataPath, "<dataPath>");
            if (result.IndexOf("/" + "Users/", StringComparison.Ordinal) >= 0 ||
                result.IndexOf("/" + "home/", StringComparison.Ordinal) >= 0)
            {
                result = UnixUserHomePattern.Replace(result, "/" + "Users/<redacted>/");
            }
            if (result.IndexOf(":\\Users\\", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                result = WindowsUserHomePattern.Replace(result, "C:\\" + "Users\\<redacted>\\");
            }
            var runtimeSvc = LovePlusDiagnosticLogger.RuntimeService;
            if (runtimeSvc != null)
                result = runtimeSvc.SanitizeText(result);
            return result;
        }

        private static void OnLogMessageReceived(string condition, string stackTrace, LogType type) =>
            RecordEntry(condition, stackTrace, type);
    }
}
