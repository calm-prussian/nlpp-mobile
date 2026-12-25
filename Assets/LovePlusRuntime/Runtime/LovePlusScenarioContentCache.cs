using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace LovePlus.Scenario
{
    // Parsed input only. Resolvers, presentation cursors and VM state belong to
    // each playback. A small LRU avoids retaining the complete script bank.
    internal static class LovePlusScenarioContentCache
    {
        internal sealed class Content
        {
            public ScenarioIrDocument Document;
            public ScenarioReadableSource Readable;
            public SceneDataDocument Scene;
            public long TextBytes;
        }

        private sealed class Entry
        {
            public string Key;
            public Content Content;
        }

        private static readonly object gate = new object();
        private static readonly LinkedList<Entry> entries = new LinkedList<Entry>();
        // The largest ordinary heroine scripts use 22-24 MiB of UTF16 input.
        // Keep room for two of them so scene alternation does not evict every
        // preceding load. This remains an input-size bound, not a heap estimate.
        private const long TextBudget = 48 * 1024 * 1024;
        private static string indexKey;
        private static SceneDataIndexDocument index;
        private static long parseCount;
        private static string binaryCacheRoot;
        internal static long ParseCount { get { lock (gate) return parseCount; } }

        internal static void ConfigureBinaryCacheRoot(string root)
        {
            binaryCacheRoot = string.IsNullOrWhiteSpace(root) ? null : root;
        }

        internal static string Stamp(string path)
        {
            if (path == null) return string.Empty;
            var file = new FileInfo(path);
            return file.FullName + ":" + file.Length + ":" + file.LastWriteTimeUtc.Ticks;
        }

        internal static Content Get(string scriptPath, string readablePath, string readableIdentity,
            string sceneId, string indexPath, string packPath, Func<string, string> readText)
        {
            var scriptStamp = Stamp(scriptPath);
            var key = string.Join("\n", scriptStamp, Stamp(readablePath), readableIdentity,
                sceneId, Stamp(indexPath), Stamp(packPath));
            lock (gate)
            {
                var cached = entries.FirstOrDefault(value => value.Key == key);
                if (cached != null)
                {
                    entries.Remove(cached);
                    entries.AddFirst(cached);
                    return cached.Content;
                }
            }

            // Perform I/O and binary/JSON decoding outside the global cache lock
            // so background lookahead never blocks foreground script resolution.
            var document = LoadScenarioDocument(scriptPath, scriptStamp, readText, out var documentBytes);
            var readableText = readablePath == null ? null : readText(readablePath);
            var content = new Content
            {
                Document = document,
                Readable = readableText == null ? null : ScenarioReadableSource.FromText(readableIdentity, readableText),
                TextBytes = documentBytes + 2L * (readableText?.Length ?? 0)
            };

            if (!string.IsNullOrEmpty(sceneId))
            {
                SceneDataIndexDocument resolvedIndex;
                var stamp = Stamp(indexPath);
                lock (gate)
                {
                    if (indexKey != stamp)
                    {
                        index = SceneDataIndexDocument.FromJson(readText(indexPath));
                        indexKey = stamp;
                    }
                    resolvedIndex = index;
                }
                using (var reader = new SceneDataPackReader(resolvedIndex, File.OpenRead(packPath), true))
                    content.Scene = reader.ReadScene(sceneId);
            }

            lock (gate)
            {
                parseCount++;
                var existing = entries.FirstOrDefault(value => value.Key == key);
                if (existing != null)
                {
                    entries.Remove(existing);
                    entries.AddFirst(existing);
                    return existing.Content;
                }
                // An exceptional oversized script may run, but must not flush
                // the useful working set only to immediately evict itself.
                if (content.TextBytes > TextBudget) return content;
                entries.AddFirst(new Entry { Key = key, Content = content });
                while (entries.Count > 6 || entries.Sum(value => value.Content.TextBytes) > TextBudget)
                    entries.RemoveLast();
                return content;
            }
        }

        private static ScenarioIrDocument LoadScenarioDocument(
            string scriptPath, string scriptStamp, Func<string, string> readText, out long estimatedBytes)
        {
            // 1. Direct precompiled .sbinir path or sibling .sbinir beside .scenario.json(.gz).
            if (scriptPath.EndsWith(".sbinir", StringComparison.OrdinalIgnoreCase) && File.Exists(scriptPath))
            {
                var binBytes = File.ReadAllBytes(scriptPath);
                estimatedBytes = Math.Max(binBytes.Length * 2L, 1024L);
                return ScenarioBinaryIrCodec.Decode(binBytes);
            }
            var siblingBinary = SiblingBinaryPath(scriptPath);
            if (siblingBinary != null && File.Exists(siblingBinary))
            {
                try
                {
                    var binBytes = File.ReadAllBytes(siblingBinary);
                    if (ScenarioBinaryIrCodec.HasValidHeader(binBytes))
                    {
                        estimatedBytes = Math.Max(binBytes.Length * 2L, 1024L);
                        return ScenarioBinaryIrCodec.Decode(binBytes);
                    }
                }
                catch
                {
                    // Fall back cleanly to JSON if a precompiled binary is unreadable.
                }
            }

            // 2. Derived local binary cache keyed by source file stamp.
            var derivedCachePath = DerivedBinaryCachePath(scriptStamp);
            if (derivedCachePath != null && File.Exists(derivedCachePath))
            {
                try
                {
                    var binBytes = File.ReadAllBytes(derivedCachePath);
                    if (ScenarioBinaryIrCodec.HasValidHeader(binBytes))
                    {
                        estimatedBytes = Math.Max(binBytes.Length * 2L, 1024L);
                        return ScenarioBinaryIrCodec.Decode(binBytes);
                    }
                }
                catch
                {
                    // Corrupt derived cache is ignored and overwritten on next parse.
                }
            }

            // 3. Fallback: read JSON / JSON.gz and persist derived .sbinir asynchronously.
            var json = readText(scriptPath);
            estimatedBytes = 2L * json.Length;
            var document = ScenarioIrDocument.FromJson(json);
            if (derivedCachePath != null)
            {
                _ = Task.Run(() => TryWriteDerivedBinaryCache(derivedCachePath, document));
            }
            return document;
        }

        private static string SiblingBinaryPath(string scriptPath)
        {
            if (string.IsNullOrEmpty(scriptPath)) return null;
            if (scriptPath.EndsWith(".scenario.json.gz", StringComparison.OrdinalIgnoreCase))
                return scriptPath.Substring(0, scriptPath.Length - ".scenario.json.gz".Length) + ".sbinir";
            if (scriptPath.EndsWith(".scenario.json", StringComparison.OrdinalIgnoreCase))
                return scriptPath.Substring(0, scriptPath.Length - ".scenario.json".Length) + ".sbinir";
            return null;
        }

        private static string DerivedBinaryCachePath(string stamp)
        {
            if (string.IsNullOrEmpty(binaryCacheRoot) || string.IsNullOrEmpty(stamp)) return null;
            using var sha = SHA256.Create();
            var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(stamp));
            var sb = new StringBuilder(32);
            for (var i = 0; i < 16; i++) sb.Append(hash[i].ToString("x2"));
            return Path.Combine(binaryCacheRoot, sb.ToString() + ".sbinir");
        }

        private static void TryWriteDerivedBinaryCache(string targetPath, ScenarioIrDocument document)
        {
            try
            {
                var directory = Path.GetDirectoryName(targetPath);
                if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                var bytes = ScenarioBinaryIrCodec.Encode(document);
                var temp = targetPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                File.WriteAllBytes(temp, bytes);
                try
                {
                    if (File.Exists(targetPath)) File.Delete(targetPath);
                    File.Move(temp, targetPath);
                }
                finally
                {
                    if (File.Exists(temp)) File.Delete(temp);
                }
            }
            catch
            {
                // Derived cache write failures are non-fatal.
            }
        }

        internal static void Clear()
        {
            lock (gate)
            {
                entries.Clear();
                index = null;
                indexKey = null;
            }
        }

        internal static void ClearBinaryDiskCache(string fallbackRoot = null)
        {
            Clear();
            try
            {
                var targetDir = !string.IsNullOrEmpty(binaryCacheRoot) ? binaryCacheRoot : fallbackRoot;
                if (!string.IsNullOrEmpty(targetDir))
                {
                    if (string.IsNullOrEmpty(binaryCacheRoot))
                        binaryCacheRoot = targetDir;
                    if (Directory.Exists(targetDir))
                    {
                        foreach (var file in Directory.GetFiles(targetDir, "*.sbinir"))
                        {
                            try { File.Delete(file); } catch { }
                        }
                    }
                }
            }
            catch { }
        }
    }
}
