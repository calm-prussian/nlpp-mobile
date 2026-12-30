using System;
using System.IO;
using System.Text;
using Newtonsoft.Json;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusJsonSaveStore
    {
        private string CapsuleProgressPath => Path.Combine(rootDirectory, "common-capsule-progress.json");
        public LovePlusCapsuleGalleryProgress LoadCapsuleProgress(LovePlusCapsuleGalleryCatalog catalog)
        {
            if (catalog == null) throw new ArgumentNullException(nameof(catalog));
            foreach (var path in new[] { CapsuleProgressPath, CapsuleProgressPath + ".bak" })
                if (TryReadCapsuleProgress(path, catalog, out var progress)) return progress;
            if (File.Exists(CapsuleProgressPath) || File.Exists(CapsuleProgressPath + ".bak"))
                throw new FormatException("No valid common Capsule progress remains; originals were preserved.");
            return null;
        }

        public void SaveCapsuleProgress(LovePlusCapsuleGalleryCatalog catalog, LovePlusCapsuleGalleryProgress.Snapshot snapshot)
        {
            if (catalog == null || snapshot == null) throw new ArgumentNullException();
            var copy = LovePlusCapsuleGalleryProgress.Restore(catalog, snapshot);
            var json = JsonConvert.SerializeObject(copy.Capture());
            Directory.CreateDirectory(rootDirectory);
            var primary = CapsuleProgressPath; var backup = primary + ".bak"; var temporary = primary + ".tmp";
            if (Directory.Exists(primary) || Directory.Exists(backup) || Directory.Exists(temporary))
                throw new IOException("A common Capsule progress path is occupied by a directory.");
            try
            {
                using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
                using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                { writer.Write(json); writer.Flush(); stream.Flush(true); }
                if (TryReadCapsuleProgress(primary, catalog, out _)) File.Copy(primary, backup, true);
                File.Copy(temporary, primary, true);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }

        private static bool TryReadCapsuleProgress(string path, LovePlusCapsuleGalleryCatalog catalog, out LovePlusCapsuleGalleryProgress progress)
        {
            progress = null;
            if (!File.Exists(path)) return false;
            try
            {
                progress = LovePlusCapsuleGalleryProgress.Restore(catalog, JsonConvert.DeserializeObject<LovePlusCapsuleGalleryProgress.Snapshot>(File.ReadAllText(path)));
                return progress != null;
            }
            catch (Exception error) when (error is JsonException || error is FormatException || error is IOException) { return false; }
        }

        private string SpecialGalleryProgressPath => Path.Combine(rootDirectory, "special-gallery.json");

        internal void MergeImportedCommonData(bool[] capsuleUnlocked, bool[] capsuleNew,
            LovePlusCapsuleHistory capsuleHistory, byte? band,
            bool[,] specialGalleryUnlocked = null, bool[,] specialGalleryNew = null,
            byte[] passwordClaims = null, int legacyPasswordVoiceCode = -1)
        {
            if (capsuleUnlocked != null && capsuleUnlocked.Length == LovePlusCapsuleGalleryProgress.BankBits &&
                capsuleNew != null && capsuleNew.Length == LovePlusCapsuleGalleryProgress.BankBits)
            {
                MergeImportedCapsuleProgress(capsuleUnlocked, capsuleNew);
            }
            if (capsuleHistory != null)
            {
                MergeImportedCapsuleHistory(capsuleHistory);
            }
            if (band.HasValue)
            {
                MergeImportedSharedBand(band.Value);
            }
            if (specialGalleryUnlocked != null && specialGalleryNew != null)
            {
                MergeImportedSpecialGalleryProgress(specialGalleryUnlocked, specialGalleryNew);
            }
            if (passwordClaims != null)
            {
                MergeImportedPasswordClaims(passwordClaims, legacyPasswordVoiceCode);
            }
        }

        private void MergeImportedSpecialGalleryProgress(bool[,] unlockedBits, bool[,] newBits)
        {
            try
            {
                LovePlusSpecialGalleryCatalog catalog;
                try { catalog = LovePlusSpecialGalleryCatalog.LoadResource(); }
                catch (Exception) { return; } // Skip gracefully in headless unit tests without mounted content catalog.
                var progress = LovePlusSpecialGalleryProgress.Load(catalog, SpecialGalleryProgressPath);
                if (progress.MergeNativeBitmaps(unlockedBits, newBits))
                    progress.Save(SpecialGalleryProgressPath);
            }
            catch (Exception error) when (error is FormatException || error is IOException || error is UnauthorizedAccessException)
            {
                // Keep any corrupt existing special-gallery.json untouched.
            }
        }

        private void MergeImportedCapsuleProgress(bool[] importedUnlocked, bool[] importedNew)
        {
            LovePlusCapsuleGalleryProgress.Snapshot existing = null;
            foreach (var path in new[] { CapsuleProgressPath, CapsuleProgressPath + ".bak" })
            {
                if (!File.Exists(path)) continue;
                try
                {
                    var parsed = JsonConvert.DeserializeObject<LovePlusCapsuleGalleryProgress.Snapshot>(File.ReadAllText(path));
                    if (parsed != null && parsed.schema == LovePlusCapsuleGalleryProgress.Schema &&
                        (parsed.unlocked == null || parsed.unlocked.Length == LovePlusCapsuleGalleryProgress.BankBits) &&
                        (parsed.new_markers == null || parsed.new_markers.Length == LovePlusCapsuleGalleryProgress.BankBits))
                    {
                        existing = parsed;
                        break;
                    }
                }
                catch (Exception error) when (error is JsonException || error is FormatException || error is IOException) { }
            }
            if (existing == null && (File.Exists(CapsuleProgressPath) || File.Exists(CapsuleProgressPath + ".bak")))
                return; // Keep corrupt existing file intact.

            var unlocked = new bool?[LovePlusCapsuleGalleryProgress.BankBits];
            var newMarkers = new bool?[LovePlusCapsuleGalleryProgress.BankBits];
            for (var i = 0; i < LovePlusCapsuleGalleryProgress.BankBits; i++)
            {
                var exU = existing?.unlocked?[i];
                var exN = existing?.new_markers?[i];
                if (exU == true)
                {
                    unlocked[i] = true;
                    newMarkers[i] = exN ?? false;
                }
                else if (importedUnlocked[i])
                {
                    unlocked[i] = true;
                    newMarkers[i] = importedNew[i];
                }
                else
                {
                    unlocked[i] = exU ?? false;
                    newMarkers[i] = exN ?? false;
                }
            }
            var merged = new LovePlusCapsuleGalleryProgress.Snapshot
            {
                schema = LovePlusCapsuleGalleryProgress.Schema,
                unlocked = unlocked,
                new_markers = newMarkers
            };
            Directory.CreateDirectory(rootDirectory);
            var primary = CapsuleProgressPath; var backup = primary + ".bak"; var temporary = primary + ".tmp";
            if (Directory.Exists(primary) || Directory.Exists(backup) || Directory.Exists(temporary)) return;
            try
            {
                using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
                using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                { writer.Write(JsonConvert.SerializeObject(merged)); writer.Flush(); stream.Flush(true); }
                if (File.Exists(primary) && existing != null) File.Copy(primary, backup, true);
                File.Copy(temporary, primary, true);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }

        private void MergeImportedCapsuleHistory(LovePlusCapsuleHistory imported)
        {
            LovePlusCapsuleHistory target;
            try
            {
                target = LoadCapsuleHistory();
            }
            catch (FormatException)
            {
                return; // Keep corrupt existing file intact.
            }
            if (target == null)
            {
                target = LovePlusCapsuleHistory.CreateNativeConstructed();
                target.Reset();
            }
            var importedSnap = imported.Capture();
            var targetSnap = target.Capture();
            var changed = targetSnap.loaded_mark == null && importedSnap.loaded_mark.HasValue;
            if (targetSnap.loaded_mark == null && importedSnap.loaded_mark.HasValue)
                targetSnap.loaded_mark = importedSnap.loaded_mark;
            for (var i = 0; i < LovePlusCapsuleHistory.GirlCount * LovePlusCapsuleHistory.EntriesPerGirl; i++)
            {
                var src = importedSnap.records?[i];
                if (src == null || src.used != 1) continue;
                var dst = targetSnap.records?[i];
                if (dst != null && dst.used == 1) continue; // Keep existing Unity replay history.
                targetSnap.records[i] = new LovePlusCapsuleHistory.Record
                {
                    appearance = src.appearance == null ? null : (byte?[])src.appearance.Clone(),
                    clock = src.clock,
                    used = src.used
                };
                changed = true;
            }
            if (changed || !File.Exists(CapsuleHistoryPath))
                SaveCapsuleHistory(LovePlusCapsuleHistory.Restore(targetSnap));
        }

        private void MergeImportedSharedBand(byte importedBand)
        {
            LovePlusSharedBandSettingsSnapshot existing;
            try
            {
                existing = LoadSharedBandSettings(allowNativeConstructor: false);
            }
            catch (FormatException)
            {
                return; // Keep corrupt existing file intact.
            }
            if (existing != null && existing.band.HasValue && (existing.band.Value != 0 || importedBand == 0))
                return;
            WriteSharedBand(new LovePlusSharedBandSettingsSnapshot { band = importedBand });
        }
    }
}
