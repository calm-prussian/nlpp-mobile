using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;

namespace LovePlus.Scenario
{
    [Serializable]
    public sealed class LovePlusSpecialGalleryProgressDocument
    {
        public const string Schema = "loveplus-special-gallery-progress-v1";
        public string schema = Schema;
        public string[] unlocked = Array.Empty<string>();
        public string[] read = Array.Empty<string>();
    }

    /// <summary>
    /// Global illustration unlock and NEW state, separate from gameplay save slots.
    /// Repeated unlock observations never restore a dismissed NEW marker.
    /// </summary>
    public sealed class LovePlusSpecialGalleryProgress
    {
        private readonly LovePlusSpecialGalleryCatalog catalog;
        private readonly HashSet<string> unlocked = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> read = new HashSet<string>(StringComparer.Ordinal);
        private string storagePath;

        public LovePlusSpecialGalleryProgress(LovePlusSpecialGalleryCatalog catalog)
        {
            this.catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        }

        public bool IsUnlocked(LovePlusSpecialGalleryEntry entry) =>
            entry != null && unlocked.Contains(entry.Id);

        public bool IsNew(LovePlusSpecialGalleryEntry entry) =>
            IsUnlocked(entry) && !read.Contains(entry.Id);

        public bool MarkRead(LovePlusSpecialGalleryEntry entry)
        {
            if (!IsUnlocked(entry)) return false;
            return read.Add(entry.Id);
        }

        public bool ObserveEntryIndex(int girl, int index, bool isReplay = false)
        {
            if (isReplay || !catalog.TryGetEntry(girl, index, out var entry)) return false;
            return unlocked.Add(entry.Id);
        }

        /// <summary>
        /// Native 0x410778: showing a CG unlocks its original row and, for the
        /// specific grouped selectors, all matching seasonal/personality variants.
        /// Calls from isolated replay never grant normal progress.
        /// </summary>
        public bool ObserveCg(uint selector, uint season, uint girl, int personality, bool isReplay = false)
        {
            if (isReplay || girl >= 3u) return false;
            var first = catalog.FindCg(selector, season, girl, personality);
            if (first == null || first.index < 0) return false;
            var changed = ObserveEntryIndex((int)girl, first.index);
            if (!ExpandsCgVariants(selector)) return changed;

            var seasons = Enumerable.Range(0, 4)
                .Select(value => catalog.FindCg(selector, (uint)value, girl, personality))
                .Where(row => row != null).Distinct().ToArray();
            var personalities = Enumerable.Range(0, 3)
                .Select(value => catalog.FindCg(selector, season, girl, value))
                .Where(row => row != null).Distinct().ToArray();
            var varySeason = seasons.Length > 1;
            var varyPersonality = personalities.Length > 1;
            if (varyPersonality)
            {
                for (var variant = 0; variant < 3; variant++)
                {
                    if (varySeason)
                    {
                        for (uint seasonIndex = 0; seasonIndex < 4; seasonIndex++)
                            changed |= ObserveMapping(catalog.FindCg(selector, seasonIndex, girl, variant), (int)girl);
                    }
                    else changed |= ObserveMapping(catalog.FindCg(selector, season, girl, variant), (int)girl);
                }
            }
            else if (varySeason)
            {
                foreach (var row in seasons) changed |= ObserveMapping(row, (int)girl);
            }
            return changed;
        }

        // Scenario snapshots have no CG observation history. Importing script flags
        // would invent unlocks: native CG state is separate from command 76 history.
        public bool MergeFrom(ScenarioGameState state, bool isReplay = false) => false;

        /// <summary>
        /// Merges 3DS savedata3 SpecialGallery bitmaps (+0x35e, 3 x 192 unlocked + NEW bits).
        /// Existing Unity unlocks retain their local read/NEW state; newly imported unlocks
        /// adopt the 3DS NEW marker so previously viewed 3DS CGs do not falsely reappear as NEW.
        /// </summary>
        public bool MergeNativeBitmaps(bool[,] unlockedBits, bool[,] newBits)
        {
            if (unlockedBits == null || newBits == null ||
                unlockedBits.GetLength(0) < 3 || newBits.GetLength(0) < 3)
                return false;
            var maxIndex = Math.Min(unlockedBits.GetLength(1), newBits.GetLength(1));
            var changed = false;
            for (var girl = 0; girl < 3; girl++)
            {
                for (var index = 0; index < maxIndex; index++)
                {
                    if (!unlockedBits[girl, index] || !catalog.TryGetEntry(girl, index, out var entry))
                        continue;
                    if (unlocked.Add(entry.Id))
                    {
                        changed = true;
                        if (!newBits[girl, index])
                            read.Add(entry.Id);
                    }
                }
            }
            return changed;
        }

        private bool ObserveMapping(LovePlusSpecialGalleryCgMapping row, int girl) =>
            row != null && row.index >= 0 && ObserveEntryIndex(girl, row.index);

        private static bool ExpandsCgVariants(uint selector) =>
            selector >= 0x800u && selector <= 0x824u && !(selector >= 0x815u && selector <= 0x817u) ||
            selector == 0x1003u || selector == 0x1004u || selector == 0x1006u ||
            selector == 0x1007u || selector == 0x1008u || selector == 0x100fu || selector == 0x1010u;

        public LovePlusSpecialGalleryProgressDocument CaptureSnapshot() =>
            new LovePlusSpecialGalleryProgressDocument
            {
                unlocked = unlocked.OrderBy(value => value, StringComparer.Ordinal).ToArray(),
                read = read.OrderBy(value => value, StringComparer.Ordinal).ToArray()
            };

        public void RestoreSnapshot(LovePlusSpecialGalleryProgressDocument document)
        {
            if (document == null || document.schema != LovePlusSpecialGalleryProgressDocument.Schema)
                throw new FormatException("Unsupported special gallery progress schema.");
            var restoredUnlocked = ValidateIds(document.unlocked, "unlocked");
            var restoredRead = ValidateIds(document.read, "read");
            if (!restoredRead.IsSubsetOf(restoredUnlocked))
                throw new FormatException("Special gallery read markers include locked entries.");
            unlocked.Clear();
            unlocked.UnionWith(restoredUnlocked);
            read.Clear();
            read.UnionWith(restoredRead);
        }

        public static LovePlusSpecialGalleryProgress Load(
            LovePlusSpecialGalleryCatalog catalog, string path)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Gallery progress path is empty.", nameof(path));
            var progress = new LovePlusSpecialGalleryProgress(catalog) { storagePath = Path.GetFullPath(path) };
            if (progress.TryRead(progress.storagePath, out var document) ||
                progress.TryRead(progress.storagePath + ".bak", out document))
            {
                progress.RestoreSnapshot(document);
            }
            else if (File.Exists(progress.storagePath) || File.Exists(progress.storagePath + ".bak"))
            {
                throw new FormatException("Special gallery progress and its backup cannot be read.");
            }
            return progress;
        }

        public void Save()
        {
            if (storagePath == null)
                throw new InvalidOperationException("Gallery progress has no storage path; call Save(path) first.");
            Save(storagePath);
        }

        public void Save(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Gallery progress path is empty.", nameof(path));
            var primary = Path.GetFullPath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(primary));
            var temporary = primary + ".tmp";
            var backup = primary + ".bak";
            var json = JsonConvert.SerializeObject(CaptureSnapshot(), Formatting.Indented) + "\n";
            try
            {
                using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
                using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                {
                    writer.Write(json);
                    writer.Flush();
                    stream.Flush(true);
                }
                if (TryRead(primary, out _)) File.Copy(primary, backup, true);
                File.Copy(temporary, primary, true);
                storagePath = primary;
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }

        private HashSet<string> ValidateIds(string[] values, string field)
        {
            if (values == null) throw new FormatException("Missing gallery progress field: " + field);
            var result = new HashSet<string>(StringComparer.Ordinal);
            foreach (var id in values)
            {
                if (id == null || !result.Add(id))
                    throw new FormatException("Null or duplicate gallery progress ID in " + field);
                try { catalog.RequireEntry(id); }
                catch (KeyNotFoundException exception)
                {
                    throw new FormatException("Unknown gallery progress ID: " + id, exception);
                }
            }
            return result;
        }

        private bool TryRead(string path, out LovePlusSpecialGalleryProgressDocument document)
        {
            document = null;
            if (!File.Exists(path)) return false;
            try
            {
                var candidate = JsonConvert.DeserializeObject<LovePlusSpecialGalleryProgressDocument>(File.ReadAllText(path));
                var validation = new LovePlusSpecialGalleryProgress(catalog);
                validation.RestoreSnapshot(candidate);
                document = candidate;
                return true;
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException ||
                                               exception is JsonException || exception is FormatException)
            {
                return false;
            }
        }
    }
}
