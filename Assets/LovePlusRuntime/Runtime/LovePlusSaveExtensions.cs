using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;

namespace LovePlus.Scenario
{
    // The slot JSON remains a normal v3 document. Its exact contents select
    // the companion file, so a failed publication cannot attach a newer
    // journal to an older save or to a replacement in the same slot.
    internal static class LovePlusSaveExtensions
    {
        internal const string Folder = "extensions/minigames";
        private const string Schema = "nlpp-minigames-v1";

        [Serializable]
        private sealed class Data
        {
            public string schema, slot, digest;
            public LovePlusGameJournal[] games, checkpoint;
        }

        internal static string Digest(string json)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(json))).Replace("-", "").ToLowerInvariant();
        }

        internal static string Key(string slot, string digest) => Folder + "/" + slot + "/" + digest + ".json";

        internal static string Encode(string slot, string digest, LovePlusSaveDocument document)
        {
            var games = document.progression?.casual_games;
            var checkpoint = document.scheduled_event_checkpoint?.progression?.casual_games;
            if (games?.Any(g => g != null) != true && checkpoint?.Any(g => g != null) != true) return null;
            return JsonConvert.SerializeObject(new Data {
                schema = Schema, slot = slot, digest = digest, games = games, checkpoint = checkpoint
            });
        }

        internal static void Attach(string root, string slot, string json, LovePlusSaveDocument document)
        {
            if (document.progression == null || document.progression.casual_games != null) return;
            var digest = Digest(json);
            var path = Path.Combine(root, Key(slot, digest));
            if (!File.Exists(path)) return;
            var data = Read(path, slot, digest);
            document.progression.casual_games = data.games;
            if (document.scheduled_event_checkpoint?.progression != null)
                document.scheduled_event_checkpoint.progression.casual_games = data.checkpoint;
        }

        internal static void Validate(string path, string slot, string digest) => Read(path, slot, digest);

        private static Data Read(string path, string slot, string digest)
        {
            if (new FileInfo(path).Length > 64L*1024*1024) throw new InvalidDataException("小游戏数据过大。");
            Data data;
            try { data = JsonConvert.DeserializeObject<Data>(File.ReadAllText(path, Encoding.UTF8)); }
            catch (JsonException e) { throw new InvalidDataException("小游戏数据格式错误。", e); }
            if (data == null || data.schema != Schema || data.slot != slot || data.digest != digest ||
                data.games?.Length > 3 || data.checkpoint?.Length > 3)
                throw new InvalidDataException("小游戏数据与存档不匹配。");
            return data;
        }

        internal static void Publish(string root, string slot, string json, LovePlusSaveDocument document)
        {
            var digest = Digest(json);
            var payload = Encode(slot, digest, document);
            var path = Path.Combine(root, Key(slot, digest));
            if (payload == null)
            {
                if (File.Exists(path)) File.Delete(path);
                return;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    var bytes = Encoding.UTF8.GetBytes(payload);
                    if (bytes.Length > 64L*1024*1024) throw new IOException("小游戏数据过大。");
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        // Only prune after the primary and title have committed. Interrupted
        // writes may leave an unreferenced file, which must never be loaded.
        internal static void Prune(string root, string slot, string json)
        {
            try
            {
                var dir = Path.Combine(root, Folder, slot);
                if (!Directory.Exists(dir)) return;
                var current = Digest(json);
                var backup = Path.Combine(root, slot + ".bak");
                var previous = File.Exists(backup) ? Digest(File.ReadAllText(backup, Encoding.UTF8)) : null;
                foreach (var path in Directory.EnumerateFiles(dir,"*.json"))
                {
                    string id = Path.GetFileNameWithoutExtension(path);
                    if (id.Length==64 && id!=current && id!=previous) File.Delete(path);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
