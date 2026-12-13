using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;

namespace LovePlus.Scenario
{
    [Serializable]
    public sealed class LovePlusDreamGalleryProgressDocument
    {
        public const string Schema = "loveplus-dream-gallery-progress-v1";
        public string schema = Schema;
        public string[] unlocked = Array.Empty<string>();
        public string[] read = Array.Empty<string>();
    }

    /// <summary>
    /// Gallery system progress, independent of a playthrough's save slot.
    /// Native 0x25260c matches command 76 against the twenty-row dream history tables
    /// at 0x7ac954 / 0x7ac9a4 / 0x7ac9f4, even when its value is zero.
    /// A repeated history write must never restore a dismissed NEW marker.
    /// </summary>
    public sealed class LovePlusDreamGalleryProgress
    {
        private readonly LovePlusDreamGalleryCatalog catalog;
        private readonly HashSet<string> unlocked = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> read = new HashSet<string>(StringComparer.Ordinal);
        private string storagePath;

        public LovePlusDreamGalleryProgress(LovePlusDreamGalleryCatalog catalog)
        {
            this.catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        }

        public bool IsUnlocked(LovePlusDreamGalleryEntry entry) =>
            entry != null && unlocked.Contains(entry.Id);

        public bool IsNew(LovePlusDreamGalleryEntry entry) =>
            IsUnlocked(entry) && !read.Contains(entry.Id);

        public bool MarkRead(LovePlusDreamGalleryEntry entry)
        {
            if (!IsUnlocked(entry)) return false;
            return read.Add(entry.Id);
        }

        public bool ObserveHistoryId(uint historyId, bool isReplay = false)
        {
            if (isReplay) return false;
            var changed = false;
            foreach (var entry in catalog.MatchingHistory(historyId))
                changed |= unlocked.Add(entry.Id);
            return changed;
        }

        public bool MergeFrom(ScenarioGameState state, bool isReplay = false)
        {
            if (state == null || isReplay) return false;
            var changed = false;
            // SnapshotBitFlags preserves explicit zero writes. Testing ReadBitFlag
            // for nonzero would wrongly omit native command 76's clear operation.
            // This also imports pre-gallery portable saves without granting unseen rows.
            foreach (var historyId in state.SnapshotBitFlags().Keys)
                changed |= ObserveHistoryId(historyId);
            return changed;
        }

        public LovePlusDreamGalleryProgressDocument CaptureSnapshot() =>
            new LovePlusDreamGalleryProgressDocument
            {
                unlocked = unlocked.OrderBy(value => value, StringComparer.Ordinal).ToArray(),
                read = read.OrderBy(value => value, StringComparer.Ordinal).ToArray()
            };

        public void RestoreSnapshot(LovePlusDreamGalleryProgressDocument document)
        {
            if (document == null || document.schema != LovePlusDreamGalleryProgressDocument.Schema)
                throw new FormatException("Unsupported dream gallery progress schema.");
            var restoredUnlocked = ValidateIds(document.unlocked, "unlocked");
            var restoredRead = ValidateIds(document.read, "read");
            if (!restoredRead.IsSubsetOf(restoredUnlocked))
                throw new FormatException("Event gallery read markers include locked entries.");
            unlocked.Clear();
            unlocked.UnionWith(restoredUnlocked);
            read.Clear();
            read.UnionWith(restoredRead);
        }

        public static LovePlusDreamGalleryProgress Load(
            LovePlusDreamGalleryCatalog catalog, string path)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Gallery progress path is empty.", nameof(path));
            var progress = new LovePlusDreamGalleryProgress(catalog) { storagePath = Path.GetFullPath(path) };
            if (progress.TryRead(progress.storagePath, out var document) ||
                progress.TryRead(progress.storagePath + ".bak", out document))
            {
                progress.RestoreSnapshot(document);
            }
            else if (File.Exists(progress.storagePath) || File.Exists(progress.storagePath + ".bak"))
            {
                throw new FormatException("Event gallery progress and its backup cannot be read.");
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

        private bool TryRead(string path, out LovePlusDreamGalleryProgressDocument document)
        {
            document = null;
            if (!File.Exists(path)) return false;
            try
            {
                var candidate = JsonConvert.DeserializeObject<LovePlusDreamGalleryProgressDocument>(File.ReadAllText(path));
                var validation = new LovePlusDreamGalleryProgress(catalog);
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
