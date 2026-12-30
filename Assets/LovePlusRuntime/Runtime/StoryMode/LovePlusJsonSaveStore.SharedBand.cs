using System;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusJsonSaveStore
    {
        //Native common section2 is fixed savedata3; U8 section9 is per slot.
        //This JSON file is only the recovered Band subfield of common settings.
        [Serializable]
        private sealed class SharedBandDocument
        {
            [JsonProperty(Required = Required.Always)] public string schema = "loveplus-common-band-v1";
            public byte? band;
        }
        private string SharedBandPath => Path.Combine(rootDirectory, "common-band-settings.json");

        public LovePlusSharedBandSettingsSnapshot LoadSharedBandSettings(bool allowNativeConstructor = false)
        {
            WaitForPendingBackgroundWrites();
            foreach (var path in new[] { SharedBandPath, SharedBandPath + ".bak" })
            {
                if (!File.Exists(path)) continue;
                try
                {
                    var value = JsonConvert.DeserializeObject<SharedBandDocument>(File.ReadAllText(path));
                    if (value == null || value.schema != "loveplus-common-band-v1") continue;
                    return new LovePlusSharedBandSettingsSnapshot { band = value.band };
                }
                catch (Exception error) when (error is JsonException || error is IOException) { }
            }
            if (File.Exists(SharedBandPath) || File.Exists(SharedBandPath + ".bak"))
                throw new FormatException("No valid common Band settings record remains; the original files were preserved.");
            var oldRecords = Directory.Exists(rootDirectory) && Directory.EnumerateFiles(rootDirectory)
                .Where(path => path != PasswordClaimsPath && path != PasswordClaimsPath + ".bak" && path != PasswordClaimsPath + ".tmp")
                .Any(path => path.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ||
                    path.EndsWith(".bak", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase));
            if (!allowNativeConstructor || oldRecords) return null;
            WriteSharedBand(new LovePlusSharedBandSettingsSnapshot { band = 0 });
            return new LovePlusSharedBandSettingsSnapshot { band = 0 };
        }

        public void SaveWithSharedBandSettings(string slot, LovePlusSaveDocument document, LovePlusSharedBandSettings settings,
            bool updateTitleSelection = true)
        {
            WaitForPendingBackgroundWrites();
            var snapshot = settings?.Capture();
            if (snapshot?.pending_write != true || !snapshot.band.HasValue) { Save(slot, document, updateTitleSelection); return; }
            ValidateSlot(slot);
            //Validate both documents before publishing either file. An unknown
            //old record is never initialized by a normal read/save.
            LovePlusSaveCodec.Serialize(document);
            LoadSharedBandSettings();
            var paths = new[] { PathFor(slot, ".json"), PathFor(slot, ".bak"), SharedBandPath, SharedBandPath + ".bak" };
            var before = paths.Select(path => File.Exists(path) ? File.ReadAllBytes(path) : null).ToArray();
            try
            {
                WriteSharedBand(snapshot);
                Save(slot, document, updateTitleSelection);
            }
            catch
            {
                //Synchronous publication failure restores both domains. Full
                //process-death/long-interruption validation remains separate.
                for (var i = 0; i < paths.Length; i++)
                    if (before[i] == null) { if (File.Exists(paths[i])) File.Delete(paths[i]); }
                    else File.WriteAllBytes(paths[i], before[i]);
                throw;
            }
            settings.MarkSaved();
        }

        //Gallery child exit publishes only common section2's recovered Band;
        //the associated slot and its private replay state are never serialized.
        public void SaveCapsuleBandSettings(LovePlusSharedBandSettingsSnapshot snapshot)
        {
            WaitForPendingBackgroundWrites();
            if (snapshot == null || !snapshot.band.HasValue)
                throw new ArgumentException("Capsule exit needs an observed common Band byte.");
            var frozen = new LovePlusSharedBandSettingsSnapshot { band = snapshot.band };
            LoadSharedBandSettings(); //Keep corrupt existing records intact.
            var paths = new[] { SharedBandPath, SharedBandPath + ".bak" };
            var before = paths.Select(path => File.Exists(path) ? File.ReadAllBytes(path) : null).ToArray();
            try { WriteSharedBand(frozen); }
            catch
            {
                for (var i = 0; i < paths.Length; i++)
                    if (before[i] == null) { if (File.Exists(paths[i])) File.Delete(paths[i]); }
                    else File.WriteAllBytes(paths[i], before[i]);
                throw;
            }
        }

        private void WriteSharedBand(LovePlusSharedBandSettingsSnapshot settings)
        {
            var temporary = SharedBandPath + ".tmp";
            //Mono File.Copy(source, directory, true) can copy inside that
            //directory and report success. These are exact file identities.
            if (Directory.Exists(SharedBandPath) || Directory.Exists(SharedBandPath + ".bak") || Directory.Exists(temporary))
                throw new IOException("A common Band storage path is occupied by a directory.");
            Directory.CreateDirectory(rootDirectory);
            var json = JsonConvert.SerializeObject(new SharedBandDocument { band = settings.band });
            try
            {
                using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
                using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                { writer.Write(json); writer.Flush(); stream.Flush(true); }
                if (IsValidSharedBandFile(SharedBandPath)) File.Copy(SharedBandPath, SharedBandPath + ".bak", true);
                File.Copy(temporary, SharedBandPath, true);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }

        private static bool IsValidSharedBandFile(string path)
        {
            if (!File.Exists(path)) return false;
            try { return JsonConvert.DeserializeObject<SharedBandDocument>(File.ReadAllText(path))?.schema == "loveplus-common-band-v1"; }
            catch (Exception error) when (error is JsonException || error is IOException) { return false; }
        }
    }
}
