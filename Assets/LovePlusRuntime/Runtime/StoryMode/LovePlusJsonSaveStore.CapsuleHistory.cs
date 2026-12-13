using System;
using System.IO;
using System.Text;
using Newtonsoft.Json;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusJsonSaveStore
    {
        private string CapsuleHistoryPath => Path.Combine(rootDirectory, "common-capsule-history.json");

        //Missing old common data remains absent. Loading JSON is not the
        //native43b8c8 complete binary-reader event and must not set loaded_mark.
        public LovePlusCapsuleHistory LoadCapsuleHistory()
        {
            foreach (var path in new[] { CapsuleHistoryPath, CapsuleHistoryPath + ".bak" })
                if (TryReadCapsuleHistory(path, out var history)) return history;
            if (File.Exists(CapsuleHistoryPath) || File.Exists(CapsuleHistoryPath + ".bak"))
                throw new FormatException("No valid common Capsule history remains; original files were preserved.");
            return null;
        }

        public void SaveCapsuleHistory(LovePlusCapsuleHistory history)
        {
            if (history == null) throw new ArgumentNullException(nameof(history));
            var json = JsonConvert.SerializeObject(history.Capture());
            Directory.CreateDirectory(rootDirectory);
            var primary = CapsuleHistoryPath;
            var backup = primary + ".bak";
            var temporary = primary + ".tmp";
            if (Directory.Exists(primary) || Directory.Exists(backup) || Directory.Exists(temporary))
                throw new IOException("A common Capsule history path is occupied by a directory.");
            try
            {
                using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
                using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                { writer.Write(json); writer.Flush(); stream.Flush(true); }
                if (TryReadCapsuleHistory(primary, out _)) File.Copy(primary, backup, true);
                File.Copy(temporary, primary, true);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }

        private static bool TryReadCapsuleHistory(string path, out LovePlusCapsuleHistory history)
        {
            history = null;
            if (!File.Exists(path)) return false;
            try
            {
                history = LovePlusCapsuleHistory.Restore(JsonConvert.DeserializeObject<LovePlusCapsuleHistory.Snapshot>(File.ReadAllText(path)));
                return history != null;
            }
            catch (Exception error) when (error is JsonException || error is FormatException || error is IOException) { return false; }
        }
    }
}
