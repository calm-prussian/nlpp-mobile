using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace LovePlus.Scenario
{
    [Serializable]
    public sealed class LovePlusPhotoRecord
    {
        public string schema = "loveplus-photo-v1";
        public string id;
        public string taken_at;
        public int girl;
        public int width;
        public int height;
        public string source;
        public int? camera_filter_item;
        public string title;
        public bool favorite;
        public bool? is_new;
        public int? background;
        public string image_extension;
        public bool date_unknown;
        public byte[] original_3ds_metadata;
        public int? mail_slot_index;
        public string original_source;
    }

    public sealed class LovePlusPhotoAlbumEntry
    {
        public string ResourcePath { get; private set; }
        public static LovePlusPhotoAlbumEntry Wallpaper(int id)
        {
            // Retail 728dc4 accepts exactly the three entries in the shipped s_list.
            if (id < 0 || id > 2) throw new ArgumentOutOfRangeException(nameof(id));
            return new LovePlusPhotoAlbumEntry { ResourcePath = "LovePlusDemo/UI/Wallpaper/WP0" + (id + 1) + "_SV",
                Record = new LovePlusPhotoRecord { id = "wallpaper-" + id, title = "壁纸 " + (id + 1), source = "wallpaper" } };
        }
        public LovePlusPhotoRecord Record { get; internal set; }
        public string ImagePath { get; internal set; }
        public string Error { get; internal set; }
        public bool HasFavoriteState { get; internal set; }
        public bool IsAvailable => Error == null;
    }

    //Portable backing for user-created photographs. The original uses the device
    //photo library; these PNG/JSON files are not represented as native DCIM data.
    //A directory rename publishes image and index together on the same volume.
    public enum LovePlusPhotoAlbumFilter { All, Today, PastWeek, PastMonth, Favorites, PhotoMail }

    public sealed class LovePlusPhotoAlbum
    {
        public const int MaxCameraPhotographs = 200;
        public const int MaxPhotoMailEntries = 120;
        private const string DeletedImportedPhotosFileName = ".deleted-3ds-photos.json";

        public static bool IsPhotoMailSource(string source) =>
            source == "3ds-photo-mail" || source == "photo-mail";
        private readonly struct CachedPhotoEntry
        {
            public readonly long JsonWriteTicks;
            public readonly bool ImageExists;
            public readonly LovePlusPhotoAlbumEntry Entry;
            public CachedPhotoEntry(long jsonWriteTicks, bool imageExists, LovePlusPhotoAlbumEntry entry)
            { JsonWriteTicks = jsonWriteTicks; ImageExists = imageExists; Entry = entry; }
        }
        private static readonly object CacheSync = new object();
        private static readonly object PendingSavesSync = new object();
        private static readonly List<Task> PendingSaves = new List<Task>();
        private static readonly Dictionary<string, CachedPhotoEntry> MetadataCache =
            new Dictionary<string, CachedPhotoEntry>(StringComparer.Ordinal);
        private static readonly Dictionary<string, (long Stamp, int TotalCount, int CameraCount, int PhotoMailCount)> CountCache =
            new Dictionary<string, (long Stamp, int TotalCount, int CameraCount, int PhotoMailCount)>(StringComparer.Ordinal);

        private readonly string root;
        private readonly string[] roots;
        private readonly string legacySharedRoot;
        private readonly int? legacySharedGirlFilter;
        public LovePlusPhotoAlbum(string root, params string[] additionalRoots)
            : this(root, additionalRoots, null, null)
        {
        }

        private LovePlusPhotoAlbum(string root, string[] additionalRoots, string legacySharedRoot, int? legacySharedGirlFilter)
        {
            if (string.IsNullOrWhiteSpace(root)) throw new ArgumentException("Photo album directory is empty.", nameof(root));
            this.root = Path.GetFullPath(root);
            roots = new[] { this.root }.Concat((additionalRoots ?? Array.Empty<string>())
                .Where(path => !string.IsNullOrWhiteSpace(path)).Select(Path.GetFullPath)).Distinct(StringComparer.Ordinal).ToArray();
            var normalizedLegacy = string.IsNullOrWhiteSpace(legacySharedRoot) ? null : Path.GetFullPath(legacySharedRoot);
            this.legacySharedRoot = normalizedLegacy != null && !roots.Contains(normalizedLegacy, StringComparer.Ordinal)
                ? normalizedLegacy : null;
            this.legacySharedGirlFilter = legacySharedGirlFilter;
        }

        public static LovePlusPhotoAlbum ForSlot(string slotPhotoRoot, string imported3dsPhotoRoot = null,
            string legacySharedRoot = null, int? legacySharedGirlFilter = null) =>
            new LovePlusPhotoAlbum(
                slotPhotoRoot,
                string.IsNullOrWhiteSpace(imported3dsPhotoRoot) ? Array.Empty<string>() : new[] { imported3dsPhotoRoot },
                legacySharedRoot,
                legacySharedGirlFilter);

        internal void SaveImported(byte[] jpeg, LovePlusPhotoRecord record)
        {
            if (jpeg == null || jpeg.Length < 4 || jpeg[0] != 255 || jpeg[1] != 216 || record == null ||
                !Guid.TryParseExact(record.id, "N", out _) || record.image_extension != ".jpg" ||
                record.source != "3ds-album" && record.source != "3ds-photo-mail")
                throw new ArgumentException("Invalid imported photograph.");
            var directory = Path.Combine(root, record.id);
            Directory.CreateDirectory(directory);
            WriteFlushed(Path.Combine(directory, "photo.jpg"), jpeg);
            var metadata = Newtonsoft.Json.Linq.JObject.FromObject(record);
            // 3ds-album favorite is ARM-verified (00365a90: index+5); 3ds-photo-mail
            // favorite flags remain unrecovered and stay omitted so bulk deletion protects them.
            if (record.source == "3ds-photo-mail") metadata.Remove("favorite");
            WriteFlushed(Path.Combine(directory, "photo.json"), Encoding.UTF8.GetBytes(metadata.ToString(Formatting.None)));
            lock (CacheSync)
            {
                MetadataCache.Remove(directory);
                CountCache.Clear();
            }
        }

        public Task<LovePlusPhotoRecord> EnqueueSave(
            Func<byte[]> encodePng,
            DateTime takenAt,
            int girl,
            int width,
            int height,
            string source,
            int? cameraFilterItem = null,
            int? background = null)
        {
            if (encodePng == null) throw new ArgumentNullException(nameof(encodePng));
            if (girl < 0 || girl > 2 || width < 1 || height < 1 || string.IsNullOrWhiteSpace(source) ||
                cameraFilterItem < -1 || cameraFilterItem > 17)
                throw new ArgumentException("Invalid photograph metadata.");
            lock (PendingSavesSync)
            {
                PendingSaves.RemoveAll(item => item.IsCompleted);
                var task = Task.Run(() =>
                {
                    var png = encodePng();
                    return Save(png, takenAt, girl, width, height, source, cameraFilterItem, background);
                });
                PendingSaves.Add(task);
                return task;
            }
        }

        public static void WaitPendingSaves()
        {
            Task[] snapshot;
            lock (PendingSavesSync)
            {
                if (PendingSaves.Count == 0) return;
                snapshot = PendingSaves.Where(item => !item.IsCompleted).ToArray();
                if (snapshot.Length == 0)
                {
                    PendingSaves.Clear();
                    return;
                }
            }
            try
            {
                Task.WaitAll(snapshot);
            }
            catch (AggregateException)
            {
                // Individual capture callers log/report their own storage errors; readers inspect published records.
            }
            finally
            {
                lock (PendingSavesSync)
                {
                    PendingSaves.RemoveAll(item => item.IsCompleted);
                }
            }
        }

        public LovePlusPhotoRecord Save(byte[] png, DateTime takenAt, int girl, int width, int height, string source, int? cameraFilterItem = null, int? background = null)
        {
            if (png == null || png.Length < 24 || png[0] != 137 || png[1] != 80 || png[2] != 78 || png[3] != 71 ||
                png[4] != 13 || png[5] != 10 || png[6] != 26 || png[7] != 10)
                throw new ArgumentException("Capture did not produce a PNG image.", nameof(png));
            if (girl < 0 || girl > 2 || width < 1 || height < 1 || string.IsNullOrWhiteSpace(source) || cameraFilterItem < -1 || cameraFilterItem > 17)
                throw new ArgumentException("Invalid photograph metadata.");
            var record = new LovePlusPhotoRecord { id = Guid.NewGuid().ToString("N"),
                taken_at = takenAt.ToString("O", CultureInfo.InvariantCulture), girl = girl,
                width = width, height = height, source = source, is_new = true, camera_filter_item = cameraFilterItem, background = background };
            Directory.CreateDirectory(root);
            var pending = Path.Combine(root, ".pending-" + record.id);
            var destination = Path.Combine(root, record.id);
            Directory.CreateDirectory(pending);
            try
            {
                WriteFlushed(Path.Combine(pending, "photo.png"), png);
                WriteFlushed(Path.Combine(pending, "photo.json"), Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(record)));
                Directory.Move(pending, destination);
                lock (CacheSync)
                {
                    MetadataCache.Remove(destination);
                    CountCache.Clear();
                }
            }
            catch
            {
                if (Directory.Exists(pending)) Directory.Delete(pending, true);
                throw;
            }
            return record;
        }

        /// <summary>
        /// Saves a newly generated native Photo Mail (写メール) attachment into the independent 120-entry
        /// photo-mail bank (source = "photo-mail", linked to mailSlotIndex). Returns null if the 120-entry
        /// photo-mail bank is already full.
        /// </summary>
        public LovePlusPhotoRecord SaveGeneratedPhotoMail(
            byte[] png,
            DateTime takenAt,
            int girl,
            int width,
            int height,
            int mailSlotIndex,
            string title = null,
            int? background = null)
        {
            if (png == null || png.Length < 24 || png[0] != 137 || png[1] != 80 || png[2] != 78 || png[3] != 71 ||
                png[4] != 13 || png[5] != 10 || png[6] != 26 || png[7] != 10)
                throw new ArgumentException("Photo mail capture did not produce a PNG image.", nameof(png));
            if (girl < 0 || girl > 2 || width < 1 || height < 1 || mailSlotIndex < 0)
                throw new ArgumentException("Invalid photo mail metadata.");
            if (CountPhotoMailEntries() >= MaxPhotoMailEntries)
                return null;

            var resolvedTitle = string.IsNullOrWhiteSpace(title)
                ? $"照片邮件 {takenAt.Month:D2}/{takenAt.Day:D2} {takenAt.Hour:D2}:{takenAt.Minute:D2}"
                : title.Trim();
            var record = new LovePlusPhotoRecord
            {
                id = Guid.NewGuid().ToString("N"),
                taken_at = takenAt.ToString("O", CultureInfo.InvariantCulture),
                girl = girl,
                width = width,
                height = height,
                source = "photo-mail",
                title = resolvedTitle,
                is_new = true,
                mail_slot_index = mailSlotIndex,
                background = background
            };
            Directory.CreateDirectory(root);
            var pending = Path.Combine(root, ".pending-" + record.id);
            var destination = Path.Combine(root, record.id);
            Directory.CreateDirectory(pending);
            try
            {
                WriteFlushed(Path.Combine(pending, "photo.png"), png);
                WriteFlushed(Path.Combine(pending, "photo.json"), Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(record)));
                Directory.Move(pending, destination);
                lock (CacheSync)
                {
                    MetadataCache.Remove(destination);
                    CountCache.Clear();
                }
            }
            catch
            {
                if (Directory.Exists(pending)) Directory.Delete(pending, true);
                throw;
            }
            return record;
        }
        public void Update(string id, string title, bool favorite) => Update(id, title, (bool?)favorite);

        public void Update(string id, string title, bool? favorite)
        {
            PatchMetadata(id, document =>
            {
                document["title"] = (title ?? string.Empty).Trim();
                if (favorite.HasValue) document["favorite"] = favorite.Value;
            });
        }

        /// <summary>A successful user open observes this photo; legacy missing flags stay unknown until then.</summary>
        public void MarkViewed(string id) => PatchMetadata(id, document => document["is_new"] = false);

        /// <summary>Marks a local album photograph as a Photo Mail entry (reversible, capped at original 120 photo-mail capacity).</summary>
        public void SetPhotoMail(string id, bool enabled)
        {
            if (!Guid.TryParseExact(id, "N", out _))
                throw new ArgumentException("Invalid photograph identifier.", nameof(id));
            var existing = Read().FirstOrDefault(e => e.Record?.id == id);
            if (existing?.Record?.source == "3ds-photo-mail")
                return;
            if (enabled)
            {
                if ((existing == null || !IsPhotoMailSource(existing.Record?.source)) &&
                    CountPhotoMailEntries() >= MaxPhotoMailEntries)
                {
                    throw new InvalidOperationException($"照片邮件已达 {MaxPhotoMailEntries} 张上限。");
                }
            }
            else if (existing != null && existing.Record?.source == "photo-mail" &&
                     CountCameraPhotographs() >= MaxCameraPhotographs)
            {
                throw new InvalidOperationException($"普通相册已达 {MaxCameraPhotographs} 张上限。");
            }

            PatchMetadata(id, document =>
            {
                var current = (string)document["source"];
                if (current == "3ds-photo-mail") return;
                if (enabled)
                {
                    if (current != "photo-mail")
                    {
                        if (!string.IsNullOrWhiteSpace(current) &&
                            string.IsNullOrWhiteSpace((string)document["original_source"]))
                        {
                            document["original_source"] = current;
                        }
                        document["source"] = "photo-mail";
                    }
                }
                else
                {
                    var restored = (string)document["original_source"];
                    if (string.IsNullOrWhiteSpace(restored) || IsPhotoMailSource(restored))
                    {
                        var isMigrated3ds = (string)document["image_extension"] == ".jpg" ||
                            (document["original_3ds_metadata"] != null &&
                             document["original_3ds_metadata"].Type != Newtonsoft.Json.Linq.JTokenType.Null);
                        restored = isMigrated3ds ? "3ds-album" : "camera";
                    }
                    document["source"] = restored;
                    document.Remove("original_source");
                }
            });
            lock (CacheSync)
            {
                CountCache.Clear();
            }
        }

        private void PatchMetadata(string id, Action<Newtonsoft.Json.Linq.JObject> change)
        {
            if (!Guid.TryParseExact(id, "N", out _))
                throw new ArgumentException("Invalid photograph identifier.", nameof(id));
            WaitPendingSaves();
            var primaryDir = Path.Combine(root, id);
            if (!Directory.Exists(primaryDir) && TryFindImportedDirectory(id, out var importedDir))
            {
                if (ReadDeletedImportedIds().Contains(id))
                    throw new FileNotFoundException("照片已删除。", Path.Combine(primaryDir, "photo.json"));
                var importedJsonPath = Path.Combine(importedDir, "photo.json");
                Newtonsoft.Json.Linq.JObject importedDoc;
                using (var reader = new JsonTextReader(new StringReader(File.ReadAllText(importedJsonPath))) { DateParseHandling = DateParseHandling.None })
                    importedDoc = Newtonsoft.Json.Linq.JObject.Load(reader);
                if ((string)importedDoc["id"] != id || (string)importedDoc["schema"] != "loveplus-photo-v1")
                    throw new FormatException("照片索引无法读取。");
                change(importedDoc);

                // Copy-on-write into writable primary root so <slot>.3ds stays strictly read-only.
                Directory.CreateDirectory(root);
                var pendingCow = Path.Combine(root, ".pending-cow-" + id + "-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(pendingCow);
                try
                {
                    foreach (var sourceFile in Directory.GetFiles(importedDir))
                    {
                        var fileName = Path.GetFileName(sourceFile);
                        if (string.IsNullOrEmpty(fileName) ||
                            fileName.StartsWith(".", StringComparison.Ordinal) ||
                            string.Equals(fileName, "photo.json", StringComparison.Ordinal))
                        {
                            continue;
                        }
                        WriteFlushed(Path.Combine(pendingCow, fileName), File.ReadAllBytes(sourceFile));
                    }
                    WriteFlushed(
                        Path.Combine(pendingCow, "photo.json"),
                        Encoding.UTF8.GetBytes(importedDoc.ToString(Formatting.None)));
                    Directory.Move(pendingCow, primaryDir);
                    lock (CacheSync)
                    {
                        MetadataCache.Remove(primaryDir);
                        CountCache.Clear();
                    }
                }
                catch
                {
                    if (Directory.Exists(pendingCow)) Directory.Delete(pendingCow, true);
                    throw;
                }
                return;
            }

            var directory = WritableEntryDirectory(id);
            var path = Path.Combine(directory, "photo.json");
            // Preserve every independent and future metadata field.
            Newtonsoft.Json.Linq.JObject document;
            using (var reader = new JsonTextReader(new StringReader(File.ReadAllText(path))) { DateParseHandling = DateParseHandling.None })
                document = Newtonsoft.Json.Linq.JObject.Load(reader);
            if ((string)document["id"] != id || (string)document["schema"] != "loveplus-photo-v1")
                throw new FormatException("照片索引无法读取。");
            change(document);
            var pending = Path.Combine(directory, ".metadata-" + Guid.NewGuid().ToString("N"));
            try
            {
                WriteFlushed(pending, Encoding.UTF8.GetBytes(document.ToString(Formatting.None)));
                File.Replace(pending, path, null);
                lock (CacheSync)
                {
                    MetadataCache.Remove(directory);
                    CountCache.Clear();
                }
            }
            finally { if (File.Exists(pending)) File.Delete(pending); }
        }

        public bool Delete(string id)
        {
            if (!Guid.TryParseExact(id, "N", out _))
                throw new ArgumentException("Invalid photograph identifier.", nameof(id));
            WaitPendingSaves();
            var deletedAny = false;
            var primaryDir = Path.Combine(root, id);
            if (Directory.Exists(primaryDir))
            {
                DeleteDirectoryAtomically(primaryDir);
                deletedAny = true;
            }
            if (TryFindImportedDirectory(id, out _))
            {
                // Preserve read-only <slot>.3ds isolation by recording a tombstone in primary root.
                if (RecordDeletedImportedId(id))
                    deletedAny = true;
            }
            else if (!deletedAny && legacySharedRoot != null)
            {
                var legacyDir = Path.Combine(legacySharedRoot, id);
                if (Directory.Exists(legacyDir))
                {
                    DeleteDirectoryAtomically(legacyDir);
                    deletedAny = true;
                }
            }
            if (deletedAny)
            {
                lock (CacheSync)
                {
                    CountCache.Clear();
                }
            }
            return deletedAny;
        }

        private static void DeleteDirectoryAtomically(string directory)
        {
            // Unpublish the complete record before removing its files.
            var id = Path.GetFileName(directory);
            var deleted = Path.Combine(Path.GetDirectoryName(directory), ".deleted-" + id + "-" + Guid.NewGuid().ToString("N"));
            Directory.Move(directory, deleted);
            lock (CacheSync)
            {
                MetadataCache.Remove(directory);
                CountCache.Clear();
            }
            Directory.Delete(deleted, true);
        }

        /// <summary>Bulk deletion protects favorites and records whose favorite state is unknown.</summary>
        public int DeleteUnfavorited()
        {
            var count = 0;
            foreach (var entry in Read())
            {
                if (entry.Record == null || !entry.HasFavoriteState || entry.Record.favorite) continue;
                if (Delete(entry.Record.id)) count++;
            }
            return count;
        }

        private string WritableEntryDirectory(string id)
        {
            var primaryDir = Path.Combine(root, id);
            if (Directory.Exists(primaryDir)) return primaryDir;
            if (legacySharedRoot != null && Directory.Exists(Path.Combine(legacySharedRoot, id)))
                return Path.Combine(legacySharedRoot, id);
            return primaryDir;
        }

        private bool TryFindImportedDirectory(string id, out string directory)
        {
            for (var i = 1; i < roots.Length; i++)
            {
                var candidate = Path.Combine(roots[i], id);
                if (Directory.Exists(candidate))
                {
                    directory = candidate;
                    return true;
                }
            }
            directory = null;
            return false;
        }

        private HashSet<string> ReadDeletedImportedIds()
        {
            var result = new HashSet<string>(StringComparer.Ordinal);
            var tombstonePath = Path.Combine(root, DeletedImportedPhotosFileName);
            if (!File.Exists(tombstonePath))
                return result;
            try
            {
                var raw = JsonConvert.DeserializeObject<string[]>(File.ReadAllText(tombstonePath));
                if (raw != null)
                {
                    for (var i = 0; i < raw.Length; i++)
                    {
                        if (!string.IsNullOrWhiteSpace(raw[i]) && Guid.TryParseExact(raw[i], "N", out _))
                            result.Add(raw[i]);
                    }
                }
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is JsonException)
            {
            }
            return result;
        }

        private bool RecordDeletedImportedId(string id)
        {
            var deleted = ReadDeletedImportedIds();
            if (!deleted.Add(id))
                return false;
            Directory.CreateDirectory(root);
            var tombstonePath = Path.Combine(root, DeletedImportedPhotosFileName);
            var pending = Path.Combine(root, ".deleted-3ds-photos-" + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                var ordered = deleted.OrderBy(v => v, StringComparer.Ordinal).ToArray();
                WriteFlushed(pending, Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(ordered)));
                if (File.Exists(tombstonePath))
                    File.Replace(pending, tombstonePath, null);
                else
                    File.Move(pending, tombstonePath);
                return true;
            }
            finally
            {
                if (File.Exists(pending)) File.Delete(pending);
            }
        }

        public static IReadOnlyList<LovePlusPhotoAlbumEntry> Filter(IEnumerable<LovePlusPhotoAlbumEntry> entries,
            LovePlusPhotoAlbumFilter filter, DateTime now)
        {
            // Local album dates are recorded in the same device clock used by Capture.
            // Windows include today and exclude photographs dated in the future.
            var today = now.Date;
            var start = filter == LovePlusPhotoAlbumFilter.PastWeek ? today.AddDays(-6) :
                filter == LovePlusPhotoAlbumFilter.PastMonth ? today.AddMonths(-1).AddDays(1) : today;
            return entries.Where(entry =>
            {
                if (filter == LovePlusPhotoAlbumFilter.All) return true;
                if (filter == LovePlusPhotoAlbumFilter.PhotoMail) return entry.Record?.source == "3ds-photo-mail" || entry.Record?.source == "photo-mail";
                if (filter == LovePlusPhotoAlbumFilter.Favorites) return entry.Record != null && entry.HasFavoriteState && entry.Record.favorite;
                if (entry.Record == null || !DateTime.TryParse(entry.Record.taken_at, CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind, out var date)) return false;
                return date.Date >= start && date.Date <= today;
            }).ToArray();
        }

        // Calendar uses the same timestamp written by Capture, without a
        // "not in future" filter: navigating dates never changes the clock.
        public static IReadOnlyList<LovePlusPhotoAlbumEntry> OnDate(
            IEnumerable<LovePlusPhotoAlbumEntry> entries, DateTime date)
        {
            return entries.Where(entry => entry.Record != null &&
                DateTime.TryParse(entry.Record.taken_at, CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind, out var captured) && captured.Date == date.Date).ToArray();
        }

        private static void WriteFlushed(string path, byte[] bytes)
        {
            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
        }
        private long ComputeDirectoryStamp(out string key)
        {
            key = string.Join("|", roots) + "||" + (legacySharedRoot ?? string.Empty) + ":" +
                (legacySharedGirlFilter.HasValue ? legacySharedGirlFilter.Value.ToString(CultureInfo.InvariantCulture) : "*");
            long stamp = 17;
            unchecked
            {
                for (var i = 0; i < roots.Length; i++)
                {
                    var exists = Directory.Exists(roots[i]);
                    stamp = stamp * 31 + (exists ? Directory.GetLastWriteTimeUtc(roots[i]).Ticks : -1L);
                }
                if (legacySharedRoot != null)
                {
                    var exists = Directory.Exists(legacySharedRoot);
                    stamp = stamp * 31 + (exists ? Directory.GetLastWriteTimeUtc(legacySharedRoot).Ticks : -1L);
                }
                var tombstonePath = Path.Combine(root, DeletedImportedPhotosFileName);
                stamp = stamp * 31 + (File.Exists(tombstonePath) ? File.GetLastWriteTimeUtc(tombstonePath).Ticks : -1L);
            }
            return stamp;
        }

        public int CountEntries() => ReadCachedCounts().TotalCount;

        /// <summary>
        /// Counts photographs occupying the original 200-slot camera album (LP_PHOTO),
        /// excluding photo-mail attachments (LP_MAIL, separately capped at 120).
        /// </summary>
        public int CountCameraPhotographs() => ReadCachedCounts().CameraCount;

        /// <summary>
        /// Counts photo-mail attachments (imported 3ds-photo-mail and user-marked photo-mail),
        /// corresponding to the separate 120-entry original photo-mail bank.
        /// </summary>
        public int CountPhotoMailEntries() => ReadCachedCounts().PhotoMailCount;

        private (int TotalCount, int CameraCount, int PhotoMailCount) ReadCachedCounts()
        {
            WaitPendingSaves();
            var stamp = ComputeDirectoryStamp(out var key);
            lock (CacheSync)
            {
                if (CountCache.TryGetValue(key, out var cached) && cached.Stamp == stamp)
                    return (cached.TotalCount, cached.CameraCount, cached.PhotoMailCount);
            }
            _ = Read();
            lock (CacheSync)
            {
                if (CountCache.TryGetValue(key, out var refreshed))
                    return (refreshed.TotalCount, refreshed.CameraCount, refreshed.PhotoMailCount);
            }
            return (0, 0, 0);
        }

        public IReadOnlyList<LovePlusPhotoAlbumEntry> Read()
        {
            WaitPendingSaves();
            var entries = new List<LovePlusPhotoAlbumEntry>();
            var seenIds = new HashSet<string>(StringComparer.Ordinal);
            var deletedImportedIds = roots.Length > 1 ? ReadDeletedImportedIds() : null;
            for (var rootIndex = 0; rootIndex < roots.Length; rootIndex++)
            {
                var candidateRoot = roots[rootIndex];
                if (!Directory.Exists(candidateRoot)) continue;
                var isImportedRoot = rootIndex > 0;
                foreach (var directory in Directory.EnumerateDirectories(candidateRoot)
                    .OrderBy(value => value, StringComparer.Ordinal))
                {
                    var dirId = Path.GetFileName(directory);
                    if (isImportedRoot && deletedImportedIds != null && deletedImportedIds.Contains(dirId))
                        continue;
                    var entry = ReadDirectory(directory);
                    if (entry == null) continue;
                    var id = entry.Record?.id ?? dirId;
                    if (isImportedRoot && deletedImportedIds != null && deletedImportedIds.Contains(id))
                        continue;
                    if (seenIds.Add(id)) entries.Add(entry);
                }
            }
            if (legacySharedRoot != null && Directory.Exists(legacySharedRoot))
            {
                foreach (var directory in Directory.EnumerateDirectories(legacySharedRoot)
                    .OrderBy(value => value, StringComparer.Ordinal))
                {
                    var entry = ReadDirectory(directory);
                    if (entry == null) continue;
                    if (legacySharedGirlFilter.HasValue &&
                        (entry.Record == null || entry.Record.girl != legacySharedGirlFilter.Value))
                        continue;
                    var id = entry.Record?.id ?? Path.GetFileName(directory);
                    if (seenIds.Add(id)) entries.Add(entry);
                }
            }
            var ordered = entries.OrderByDescending(entry => entry.Record?.taken_at ?? "", StringComparer.Ordinal).ToArray();
            var photoMailCount = ordered.Count(entry => IsPhotoMailSource(entry.Record?.source));
            var cameraCount = ordered.Length - photoMailCount;
            var stamp = ComputeDirectoryStamp(out var cacheKey);
            lock (CacheSync)
            {
                CountCache[cacheKey] = (stamp, ordered.Length, cameraCount, photoMailCount);
            }
            return ordered;
        }

        private static LovePlusPhotoAlbumEntry ReadDirectory(string directory)
        {
            var id = Path.GetFileName(directory);
            if (!Guid.TryParseExact(id, "N", out _)) return null; //unpublished capture or per-slot subdirectory
            var jsonPath = Path.Combine(directory, "photo.json");
            var jsonTicks = File.Exists(jsonPath) ? File.GetLastWriteTimeUtc(jsonPath).Ticks : -1L;
            if (jsonTicks > 0)
            {
                CachedPhotoEntry cached;
                bool found;
                lock (CacheSync)
                {
                    found = MetadataCache.TryGetValue(directory, out cached);
                }
                if (found && cached.JsonWriteTicks == jsonTicks && cached.Entry != null &&
                    File.Exists(cached.Entry.ImagePath) == cached.ImageExists)
                    return cached.Entry;
            }
            var entry = new LovePlusPhotoAlbumEntry { ImagePath = Path.Combine(directory, "photo.png") };
            try
            {
                Newtonsoft.Json.Linq.JObject document;
                using (var reader = new JsonTextReader(new StringReader(File.ReadAllText(jsonPath))) { DateParseHandling = DateParseHandling.None })
                    document = Newtonsoft.Json.Linq.JObject.Load(reader);
                var record = document.ToObject<LovePlusPhotoRecord>();
                if (record == null || record.schema != "loveplus-photo-v1" || record.id != id ||
                    record.girl < -1 || record.girl > 2 || record.width < 1 || record.height < 1 || record.camera_filter_item < -1 || record.camera_filter_item > 17 ||
                    record.image_extension != null && record.image_extension != ".jpg" && record.image_extension != ".png" ||
                    (record.girl == -1 || record.date_unknown) && !AllowsUnknown3dsMetadata(record) ||
                    !record.date_unknown && !DateTime.TryParse(record.taken_at, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out _))
                    throw new FormatException("照片索引无法读取。");
                entry.ImagePath = Path.Combine(directory, "photo" + (record.image_extension ?? ".png"));
                entry.Record = record;
                entry.HasFavoriteState = document["favorite"]?.Type == Newtonsoft.Json.Linq.JTokenType.Boolean;
                var imageExists = File.Exists(entry.ImagePath);
                if (!imageExists) entry.Error = "照片文件不存在。";
                if (jsonTicks > 0)
                {
                    lock (CacheSync)
                    {
                        MetadataCache[directory] = new CachedPhotoEntry(jsonTicks, imageExists, entry);
                    }
                }
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException ||
                error is JsonException || error is FormatException)
            { entry.Error = error.Message; }
            return entry;
        }

        private static bool AllowsUnknown3dsMetadata(LovePlusPhotoRecord record) =>
            record.source == "3ds-photo-mail" ||
            record.source == "3ds-album" ||
            ((record.source == "photo-mail" || record.source == "camera") &&
             (record.original_source == "3ds-album" ||
              record.original_3ds_metadata != null ||
              record.image_extension == ".jpg"));
    }
}
