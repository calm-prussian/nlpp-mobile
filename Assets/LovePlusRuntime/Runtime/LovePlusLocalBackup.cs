using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json.Linq;

namespace LovePlus.Scenario
{
    // Only the local save tree is transferred. PlayerPrefs, LPKs and credentials live elsewhere.
    public static class LovePlusLocalBackup
    {
        private const int MaxFiles = 16384;
        private const long MaxBytes = 1024L * 1024 * 1024;
        private const string Index = "nlpp-local-v1.txt";
        private static string Work(string root) => root + ".transfer";
        private static string Ready(string root) => root + ".ready";
        public static string Previous(string root) => root + ".previous";
        public static bool Pending(string root) => Directory.Exists(Ready(root));
        private static void Check(bool valid)
        {
            if (!valid) throw new InvalidDataException("存档格式、大小或完整性校验失败。");
        }

        private static string PathKey(string key)
        {
            var parts = key.Split('/');
            Check(key.Length > 0 && key.Length <= 512 && parts.Length <= 16 &&
                !key.Any(c => char.IsControl(c) || c == '\\' || c == ':') &&
                parts.All(p => p.Length > 0 && p.Length <= 200 && p[0] != '.' && p.Trim() == p));
            Check(!key.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) &&
                !key.Equals("save-select-cache.json", StringComparison.OrdinalIgnoreCase));
            return key;
        }

        private static IEnumerable<string> Files(string root, string prefix = "")
        {
            var folder = Path.Combine(root, prefix);
            Check((File.GetAttributes(folder) & FileAttributes.ReparsePoint) == 0);
            foreach (string path in Directory.EnumerateFileSystemEntries(folder))
            {
                string name = Path.GetFileName(path);
                if (name.StartsWith(".", StringComparison.Ordinal) || name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)
                    || name == "save-select-cache.json") continue;
                string key = PathKey(prefix + name);
                var attr = File.GetAttributes(path);
                Check((attr & FileAttributes.ReparsePoint) == 0);
                if ((attr & FileAttributes.Directory) == 0) yield return key;
                else foreach (var child in Files(root, key + "/")) yield return child;
            }
        }

        private static string Copy(Stream input, Stream output, long size)
        {
            Check(size >= 0 && size <= MaxBytes);
            using var sha = SHA256.Create();
            var bytes = new byte[65536];
            int n;
            while ((n = input.Read(bytes, 0, bytes.Length)) > 0)
            {
                size -= n;
                Check(size >= 0);
                sha.TransformBlock(bytes, 0, n, bytes, 0);
                output.Write(bytes, 0, n);
            }
            Check(size == 0);
            sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
            return Convert.ToBase64String(sha.Hash);
        }

        private static string Validate(string root, out bool hasGames)
        {
            hasGames = false;
            var slots = new List<string>();
            for (int i=1; i<=LovePlusJsonSaveStore.StorySlotCount; i++)
            {
                string slot = i.ToString("00", System.Globalization.CultureInfo.InvariantCulture);
                string stem = Path.Combine(root, "save" + slot);
                string path = File.Exists(stem + ".json") ? stem + ".json" : stem + ".bak";
                if (!File.Exists(path)) continue;
                Check(new FileInfo(path).Length <= 64 * 1024 * 1024);
                var json = File.ReadAllText(path);
                var doc = LovePlusSaveCodec.Deserialize(json);
                hasGames |= doc.progression?.casual_games?.Any(g=>g!=null)==true ||
                    doc.scheduled_event_checkpoint?.progression?.casual_games?.Any(g=>g!=null)==true ||
                    File.Exists(Path.Combine(root,LovePlusSaveExtensions.Key("save"+slot,LovePlusSaveExtensions.Digest(json))));
                if (!hasGames && path != stem + ".bak" && File.Exists(stem + ".bak"))
                {
                    Check(new FileInfo(stem + ".bak").Length <= 64L*1024*1024);
                    string previous = File.ReadAllText(stem + ".bak");
                    hasGames = previous.Contains("\"casual_games\"") ||
                        File.Exists(Path.Combine(root,LovePlusSaveExtensions.Key("save"+slot,LovePlusSaveExtensions.Digest(previous))));
                }
                slots.Add(slot);
            }
            if (slots.Count == 0) throw new InvalidDataException("没有可用的游戏存档。");
            foreach (string path in Directory.EnumerateFiles(root, "*.json"))
            {
                Check(new FileInfo(path).Length <= 64 * 1024 * 1024);
                JToken.Parse(File.ReadAllText(path));
            }
            return string.Join("、", slots);
        }

        public static string Export(string root, string destination, bool includeExtensions = true)
        {
            if (!Directory.Exists(root)) throw new InvalidDataException("没有可用的游戏存档。");
            string slots = Validate(root, out _);
            using var file = new FileStream(destination, FileMode.CreateNew, FileAccess.Write);
            using var zip = new ZipArchive(file, ZipArchiveMode.Create);
            var index = new StringBuilder();
            long remaining = MaxBytes;
            int count = 0;
            var emitted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void Add(string key, Stream input)
            {
                Check(emitted.Add(key));
                Check(++count <= MaxFiles && (remaining -= input.Length) >= 0);
                using var output = zip.CreateEntry("saves/" + key, CompressionLevel.Fastest).Open();
                index.Append(Copy(input, output, input.Length)).Append(' ').Append(key).Append('\n');
            }
            void AddText(string key, string text)
            {
                using var input = new MemoryStream(Encoding.UTF8.GetBytes(text));
                Add(key, input);
            }
            // Only include journals that belong to an exported primary or backup.
            // A legacy inline document can be exported before its first new save.
            var files = new HashSet<string>(Files(root), StringComparer.Ordinal);
            foreach (string key in files)
            {
                if (key.StartsWith(LovePlusSaveExtensions.Folder+"/",StringComparison.OrdinalIgnoreCase)) continue;
                if (!includeExtensions && key.StartsWith("extensions/",StringComparison.OrdinalIgnoreCase)) continue;
                string path = Path.Combine(root,key);
                if (!key.Contains("/") && (key.EndsWith(".json") || key.EndsWith(".bak")))
                {
                    Check(new FileInfo(path).Length <= 64L*1024*1024);
                    string slot = Path.GetFileNameWithoutExtension(key);
                    string json = File.ReadAllText(path,Encoding.UTF8);
                    if (json.Contains("\"casual_games\"") || (!includeExtensions && json.Contains("\"extension_generation\"")))
                    {
                        var document = LovePlusSaveCodec.Deserialize(json);
                        json = LovePlusSaveCodec.Serialize(document.WithoutGames(includeExtensions));
                        AddText(key,json);
                        if (includeExtensions)
                        {
                            string hash = LovePlusSaveExtensions.Digest(json);
                            string companion = LovePlusSaveExtensions.Key(slot,hash);
                            var payload = LovePlusSaveExtensions.Encode(slot,hash,document);
                            if (payload!=null && !emitted.Contains(companion)) AddText(companion,payload);
                        }
                        continue;
                    }
                    if (includeExtensions)
                    {
                        string hash = LovePlusSaveExtensions.Digest(json);
                        string companion = LovePlusSaveExtensions.Key(slot,hash);
                        if (files.Contains(companion) && !emitted.Contains(companion))
                        {
                            var source = Path.Combine(root,companion);
                            LovePlusSaveExtensions.Validate(source,slot,hash);
                            using var extra = File.OpenRead(source);
                            Add(companion,extra);
                        }
                    }
                }
                using var input = File.OpenRead(path);
                Add(key,input);
            }
            using var writer = new StreamWriter(zip.CreateEntry(Index).Open(), new UTF8Encoding(false));
            writer.Write(index.ToString());
            return slots;
        }

        public static void Cancel(string root)
        {
            if (Directory.Exists(Work(root))) Directory.Delete(Work(root), true);
        }

        public static string Prepare(string root, string source, bool showContents = false)
        {
            Check(!Pending(root));
            Cancel(root);
            string work = Work(root);
            string data = Path.Combine(work, "data");
            Directory.CreateDirectory(data);
            try
            {
                using var file = File.OpenRead(source);
                Check(file.Length <= MaxBytes + 32 * 1024 * 1024);
                using var zip = new ZipArchive(file, ZipArchiveMode.Read);
                Check(zip.Entries.Count > 1 && zip.Entries.Count <= MaxFiles + 1);
                var index = zip.GetEntry(Index);
                Check(index != null && index.Length <= 16 * 1024 * 1024);
                using (var input = index.Open())
                using (var output = File.Create(Path.Combine(work, Index)))
                    Copy(input, output, index.Length);
                var entries = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                long remaining = MaxBytes;
                foreach (var e in zip.Entries)
                {
                    if (e == index) continue;
                    Check(e.FullName.StartsWith("saves/", StringComparison.Ordinal));
                    string key = PathKey(e.FullName.Substring(6));
                    Check(entries.Add(key) && e.Length >= 0 && (remaining -= e.Length) >= 0);
                    string target = Path.Combine(data, key);
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    using var input = e.Open();
                    using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write);
                    Copy(input, output, e.Length);
                }
                return Verify(work,showContents);
            }
            catch { Cancel(root); throw; }
        }

        private static string Verify(string work, bool showContents = false)
        {
            string data = Path.Combine(work, "data");
            var expected = new Dictionary<string,string>(StringComparer.Ordinal);
            foreach (string line in File.ReadLines(Path.Combine(work, Index)))
            {
                Check(line.Length > 45 && line[44] == ' ' && expected.Count < MaxFiles);
                expected.Add(PathKey(line.Substring(45)), line.Substring(0,44));
            }
            foreach (string key in Files(data))
            {
                using var input = File.OpenRead(Path.Combine(data, key));
                Check(expected.TryGetValue(key, out var hash) && Copy(input, Stream.Null, input.Length) == hash);
                expected.Remove(key);
            }
            Check(expected.Count == 0);
            foreach (string key in Files(data).Where(k=>k.StartsWith(LovePlusSaveExtensions.Folder+"/",StringComparison.OrdinalIgnoreCase)))
            {
                var parts = key.Split('/');
                Check(parts.Length==4);
                string slot = parts[2], hash = Path.GetFileNameWithoutExtension(parts[3]);
                Check(slot.Length<=32 && slot.All(c=>char.IsLetterOrDigit(c) || c=='-' || c=='_') &&
                    key==LovePlusSaveExtensions.Key(slot,hash) && hash.Length==64);
                Check(new[] { ".json", ".bak" }.Any(suffix =>
                {
                    var main = Path.Combine(data,slot+suffix);
                    return File.Exists(main) && new FileInfo(main).Length <= 64L*1024*1024 &&
                        LovePlusSaveExtensions.Digest(File.ReadAllText(main)) == hash;
                }));
                LovePlusSaveExtensions.Validate(Path.Combine(data,key),slot,hash);
            }
            var slots = Validate(data,out bool hasGames);
            if (!showContents) return slots;
            return slots + (hasGames ? "\n含小游戏扩展数据。" : "\n未检测到小游戏数据，现有棋谱和成长记录将被替换。");
        }

        // Confirm only stages the new tree. Swap on cold boot before constructing any live sessions.
        public static void Confirm(string root) => Directory.Move(Work(root), Ready(root));

        public static bool Activate(string root)
        {
            string ready = Ready(root);
            if (!Directory.Exists(ready)) return false;
            string data = Path.Combine(ready, "data");
            string old = Path.Combine(ready, "old");
            if (Directory.Exists(data))
            {
                try
                {
                    Verify(ready);
                    if (Directory.Exists(root)) Directory.Move(root, old);
                    Directory.Move(data, root);
                }
                catch
                {
                    if (!Directory.Exists(root) && Directory.Exists(old)) Directory.Move(old, root);
                    if (!Directory.Exists(old)) Directory.Delete(ready, true);
                    throw;
                }
            }
            // A crash after the second rename only leaves cleanup to finish.
            if (!Directory.Exists(root) && Directory.Exists(old))
            {
                Directory.Move(old, root);
                Directory.Delete(ready, true);
                throw new InvalidDataException("导入中断，已恢复原存档。");
            }
            if (Directory.Exists(old))
            {
                if (Directory.Exists(Previous(root))) Directory.Delete(Previous(root), true);
                Directory.Move(old, Previous(root));
            }
            Directory.Delete(ready, true);
            return true;
        }
    }
}
