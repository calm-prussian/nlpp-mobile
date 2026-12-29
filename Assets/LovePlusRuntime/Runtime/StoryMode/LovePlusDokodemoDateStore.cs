using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Newtonsoft.Json;

namespace LovePlus.Scenario
{
    [Serializable]
    public sealed class LovePlusDokodemoSpot
    {
        public string SpotId = Guid.NewGuid().ToString("N");
        public string Title = "お気に入りスポット";
        public string Comment = string.Empty;
        public string CreatedAtUtc = DateTime.UtcNow.ToString("O");
        public byte GuideId = 1;          // 1..46 (45 = dining, 46 = feeding)
        public byte PoseIndex = 0;        // 0..3 (0-based pose within guide; +1 in STAT 285)
        public byte CameraZoom = 0;       // 0..2
        public byte Season = 1;           // 1 = Spring, 2 = Summer, 3 = Autumn, 4 = Winter
        public byte TimeSlot = 3;         // 1..7 -> hours 6, 9, 12, 15, 18, 21, 0
        public byte Weather = 1;          // 1..6 (Sunny, Cloudy, Rain, Snow, Fine, Windy)
        public byte Environment = 1;      // 1..6
        public byte SituationId = 1;      // 0..18
        public byte SpotCategory = 0;     // 0..29
        public int MaskWidth = LovePlusDokodemoDateStore.DefaultMaskWidth;
        public int MaskHeight = LovePlusDokodemoDateStore.DefaultMaskHeight;
        public string PhotoFileName = string.Empty;
        public string MaskFileName = string.Empty;

        // Populated only inside portable .lpdate share packages or in-memory tests.
        public string InlinePhotoBase64;
        public string InlineMaskBase64;

        public LovePlusDokodemoSpot Clone() => new LovePlusDokodemoSpot
        {
            SpotId = string.IsNullOrWhiteSpace(SpotId) ? Guid.NewGuid().ToString("N") : SpotId,
            Title = Title ?? string.Empty,
            Comment = Comment ?? string.Empty,
            CreatedAtUtc = string.IsNullOrWhiteSpace(CreatedAtUtc) ? DateTime.UtcNow.ToString("O") : CreatedAtUtc,
            GuideId = (byte)Math.Clamp((int)GuideId, 1, 46),
            PoseIndex = (byte)Math.Clamp((int)PoseIndex, 0, 3),
            CameraZoom = (byte)Math.Clamp((int)CameraZoom, 0, 2),
            Season = (byte)Math.Clamp((int)Season, 1, 4),
            TimeSlot = (byte)Math.Clamp((int)TimeSlot, 1, 7),
            Weather = (byte)Math.Clamp((int)Weather, 1, 6),
            Environment = (byte)Math.Clamp((int)Environment, 1, 6),
            SituationId = (byte)Math.Clamp((int)SituationId, 0, 18),
            SpotCategory = (byte)Math.Clamp((int)SpotCategory, 0, 29),
            MaskWidth = MaskWidth > 0 ? MaskWidth : LovePlusDokodemoDateStore.DefaultMaskWidth,
            MaskHeight = MaskHeight > 0 ? MaskHeight : LovePlusDokodemoDateStore.DefaultMaskHeight,
            PhotoFileName = PhotoFileName ?? string.Empty,
            MaskFileName = MaskFileName ?? string.Empty,
            InlinePhotoBase64 = InlinePhotoBase64,
            InlineMaskBase64 = InlineMaskBase64,
        };
    }

    [Serializable]
    public sealed class LovePlusDokodemoCourse
    {
        public string CourseId = Guid.NewGuid().ToString("N");
        public string Title = "マイデートコース";
        public string Catchphrase = "ふたりだけの特別な散歩道";
        public string AuthorName = "カレシ";
        public string CreatedAtUtc = DateTime.UtcNow.ToString("O");
        public bool IsReceived;
        public byte Transportation = 0;   // 0..6 (walk, bicycle, bus, train, car, ship, other)
        public bool SkipStartScene;       // 1072 dateEditIsSkipStartScene
        public bool SkipEndScene;         // 1073 dateEditIsSkipEndScene
        public bool CanPutOnSkirt = true; // 1074 dateEditCanPutOnSkirt
        public List<LovePlusDokodemoSpot> Spots = new List<LovePlusDokodemoSpot>();

        public LovePlusDokodemoCourse Clone() => new LovePlusDokodemoCourse
        {
            CourseId = string.IsNullOrWhiteSpace(CourseId) ? Guid.NewGuid().ToString("N") : CourseId,
            Title = Title ?? string.Empty,
            Catchphrase = Catchphrase ?? string.Empty,
            AuthorName = AuthorName ?? string.Empty,
            CreatedAtUtc = CreatedAtUtc ?? DateTime.UtcNow.ToString("O"),
            IsReceived = IsReceived,
            Transportation = (byte)Math.Clamp((int)Transportation, 0, 6),
            SkipStartScene = SkipStartScene,
            SkipEndScene = SkipEndScene,
            CanPutOnSkirt = CanPutOnSkirt,
            Spots = (Spots ?? new List<LovePlusDokodemoSpot>()).Select(s => s.Clone()).ToList(),
        };
    }

    /// <summary>
    /// Pure C# foreground occlusion mask editor canvas backing DateEditMaskEdit (Package_04189):
    /// supports Pen, Eraser, Line, Rectangle, Ellipse/Circle, Flood-Fill Bucket, Clear, and Undo/Redo.
    /// Non-zero pixels (255) occlude the 3D heroine and her depth outline; 0 renders behind her.
    /// </summary>
    public sealed class LovePlusDokodemoMaskCanvas
    {
        private readonly List<byte[]> undoStack = new List<byte[]>();
        private readonly List<byte[]> redoStack = new List<byte[]>();
        private readonly int maxUndoSteps;

        public int Width { get; }
        public int Height { get; }
        public byte[] Pixels { get; private set; }

        public bool CanUndo => undoStack.Count > 0;
        public bool CanRedo => redoStack.Count > 0;

        public LovePlusDokodemoMaskCanvas(
            int width = LovePlusDokodemoDateStore.DefaultMaskWidth,
            int height = LovePlusDokodemoDateStore.DefaultMaskHeight,
            byte[] initialMask = null,
            int maxUndoSteps = 20)
        {
            if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
            if (height <= 0) throw new ArgumentOutOfRangeException(nameof(height));
            Width = width;
            Height = height;
            this.maxUndoSteps = Math.Max(2, maxUndoSteps);
            Pixels = new byte[width * height];
            if (initialMask != null)
            {
                var copyLen = Math.Min(Pixels.Length, initialMask.Length);
                for (var i = 0; i < copyLen; i++)
                    Pixels[i] = initialMask[i] != 0 ? (byte)255 : (byte)0;
            }
        }

        public void PushUndoSnapshot()
        {
            var copy = new byte[Pixels.Length];
            Buffer.BlockCopy(Pixels, 0, copy, 0, Pixels.Length);
            undoStack.Add(copy);
            if (undoStack.Count > maxUndoSteps)
                undoStack.RemoveAt(0);
            redoStack.Clear();
        }

        public bool Undo()
        {
            if (undoStack.Count == 0) return false;
            var current = new byte[Pixels.Length];
            Buffer.BlockCopy(Pixels, 0, current, 0, Pixels.Length);
            redoStack.Add(current);
            Pixels = undoStack[undoStack.Count - 1];
            undoStack.RemoveAt(undoStack.Count - 1);
            return true;
        }

        public bool Redo()
        {
            if (redoStack.Count == 0) return false;
            var current = new byte[Pixels.Length];
            Buffer.BlockCopy(Pixels, 0, current, 0, Pixels.Length);
            undoStack.Add(current);
            Pixels = redoStack[redoStack.Count - 1];
            redoStack.RemoveAt(redoStack.Count - 1);
            return true;
        }

        public void Clear(bool recordUndo = true)
        {
            if (recordUndo) PushUndoSnapshot();
            Array.Clear(Pixels, 0, Pixels.Length);
        }

        public void PaintDisc(int cx, int cy, int radius, bool erase)
        {
            var value = erase ? (byte)0 : (byte)255;
            var r = Math.Max(0, radius);
            var r2 = r * r;
            var minY = Math.Max(0, cy - r);
            var maxY = Math.Min(Height - 1, cy + r);
            var minX = Math.Max(0, cx - r);
            var maxX = Math.Min(Width - 1, cx + r);
            for (var y = minY; y <= maxY; y++)
            {
                var dy = y - cy;
                var row = y * Width;
                for (var x = minX; x <= maxX; x++)
                {
                    var dx = x - cx;
                    if (dx * dx + dy * dy <= r2)
                        Pixels[row + x] = value;
                }
            }
        }

        public void DrawLine(int x0, int y0, int x1, int y1, int radius, bool erase, bool recordUndo = false)
        {
            if (recordUndo) PushUndoSnapshot();
            var dx = Math.Abs(x1 - x0);
            var dy = Math.Abs(y1 - y0);
            var sx = x0 < x1 ? 1 : -1;
            var sy = y0 < y1 ? 1 : -1;
            var err = dx - dy;
            while (true)
            {
                PaintDisc(x0, y0, radius, erase);
                if (x0 == x1 && y0 == y1) break;
                var e2 = err * 2;
                if (e2 > -dy) { err -= dy; x0 += sx; }
                if (e2 < dx) { err += dx; y0 += sy; }
            }
        }

        public void FillRect(int x0, int y0, int x1, int y1, bool erase, bool recordUndo = true)
        {
            if (recordUndo) PushUndoSnapshot();
            var value = erase ? (byte)0 : (byte)255;
            var minX = Math.Clamp(Math.Min(x0, x1), 0, Width - 1);
            var maxX = Math.Clamp(Math.Max(x0, x1), 0, Width - 1);
            var minY = Math.Clamp(Math.Min(y0, y1), 0, Height - 1);
            var maxY = Math.Clamp(Math.Max(y0, y1), 0, Height - 1);
            for (var y = minY; y <= maxY; y++)
            {
                var row = y * Width;
                for (var x = minX; x <= maxX; x++)
                    Pixels[row + x] = value;
            }
        }

        public void FillEllipse(int x0, int y0, int x1, int y1, bool erase, bool recordUndo = true)
        {
            if (recordUndo) PushUndoSnapshot();
            var value = erase ? (byte)0 : (byte)255;
            var minX = Math.Clamp(Math.Min(x0, x1), 0, Width - 1);
            var maxX = Math.Clamp(Math.Max(x0, x1), 0, Width - 1);
            var minY = Math.Clamp(Math.Min(y0, y1), 0, Height - 1);
            var maxY = Math.Clamp(Math.Max(y0, y1), 0, Height - 1);
            var cx = (minX + maxX) * 0.5f;
            var cy = (minY + maxY) * 0.5f;
            var rx = Math.Max(0.5f, (maxX - minX) * 0.5f);
            var ry = Math.Max(0.5f, (maxY - minY) * 0.5f);
            for (var y = minY; y <= maxY; y++)
            {
                var ny = (y - cy) / ry;
                var row = y * Width;
                for (var x = minX; x <= maxX; x++)
                {
                    var nx = (x - cx) / rx;
                    if (nx * nx + ny * ny <= 1.0f)
                        Pixels[row + x] = value;
                }
            }
        }

        public int FloodFill(int startX, int startY, bool erase, bool recordUndo = true)
        {
            if ((uint)startX >= (uint)Width || (uint)startY >= (uint)Height)
                return 0;
            var target = Pixels[startY * Width + startX] != 0 ? (byte)255 : (byte)0;
            var replacement = erase ? (byte)0 : (byte)255;
            if (target == replacement)
                return 0;
            if (recordUndo) PushUndoSnapshot();

            var filled = 0;
            var queue = new Queue<int>();
            var startIdx = startY * Width + startX;
            Pixels[startIdx] = replacement;
            queue.Enqueue(startIdx);
            while (queue.Count > 0)
            {
                var idx = queue.Dequeue();
                filled++;
                var x = idx % Width;
                var y = idx / Width;
                if (x > 0 && ((Pixels[idx - 1] != 0 ? (byte)255 : (byte)0) == target))
                {
                    Pixels[idx - 1] = replacement;
                    queue.Enqueue(idx - 1);
                }
                if (x + 1 < Width && ((Pixels[idx + 1] != 0 ? (byte)255 : (byte)0) == target))
                {
                    Pixels[idx + 1] = replacement;
                    queue.Enqueue(idx + 1);
                }
                if (y > 0 && ((Pixels[idx - Width] != 0 ? (byte)255 : (byte)0) == target))
                {
                    Pixels[idx - Width] = replacement;
                    queue.Enqueue(idx - Width);
                }
                if (y + 1 < Height && ((Pixels[idx + Width] != 0 ? (byte)255 : (byte)0) == target))
                {
                    Pixels[idx + Width] = replacement;
                    queue.Enqueue(idx + Width);
                }
            }
            return filled;
        }

        public int CountForegroundPixels()
        {
            var count = 0;
            for (var i = 0; i < Pixels.Length; i++)
                if (Pixels[i] != 0) count++;
            return count;
        }

        public byte[] ToNormalizedCopy()
        {
            var copy = new byte[Pixels.Length];
            for (var i = 0; i < Pixels.Length; i++)
                copy[i] = Pixels[i] != 0 ? (byte)255 : (byte)0;
            return copy;
        }
    }

    /// <summary>
    /// Persistent course & spot-album store for どこでもデート (0x89 DateEditMenu / 0x8e DateEditPlay):
    /// manages up to 50 self-made courses, 50 received courses, and 100 reusable masked spot album entries,
    /// portable .lpdate share packages, and read-only 3DS ExtData (LP_NET_MY_DATEEDIT / LP_NET_DATEEDIT) import.
    /// </summary>
    public sealed class LovePlusDokodemoDateStore
    {
        public const int MaxCourses = 50;
        public const int MaxSelfCourses = 50;
        public const int MaxReceivedCourses = 50;
        public const int MaxSpotAlbumEntries = 100;
        public const int MaxSpotsPerCourse = 5;
        public const int DefaultMaskWidth = 256;
        public const int DefaultMaskHeight = 192;

        public sealed class CourseImportResult
        {
            public int ImportedCount;
            public int TotalInFile;
            public int SkippedDueToFull;
            public int RemainingFreeSlots;
            public bool SlotsFull;
            public List<string> ImportedTitles = new List<string>();
        }

        // 3DS ExtData constants (FUN_004987d4 / FUN_00485964)
        public const int NativeCourseRecordBytes = 0xE6E00; // 945,664 bytes
        public const int NativeSpotStrideBytes = 0x17E7C;   // 97,916 bytes
        public const int NativeAlbumSpotBytes = 0x17E82;    // 97,922 bytes
        private const int NativePhotoMaxBytes = 0xA000;     // 40,960 bytes
        private const int NativeMaskBytes = 0xC000;         // 256 * 192 = 49,152 bytes

        [Serializable]
        private sealed class StoreManifest
        {
            public int Version = 1;
            public bool IntroSeen;
            public bool AlbumHintSeen;
            public List<LovePlusDokodemoCourse> Courses = new List<LovePlusDokodemoCourse>();
            public List<LovePlusDokodemoSpot> SpotAlbum = new List<LovePlusDokodemoSpot>();
        }

        [Serializable]
        private sealed class PortableCoursePackage
        {
            public string Schema = "loveplus-dokodemo-course-v1";
            public LovePlusDokodemoCourse Course;
            public List<LovePlusDokodemoCourse> Courses;
        }

        private readonly string rootDirectory;
        private readonly string mediaDirectory;
        private readonly string manifestPath;
        private StoreManifest manifest;

        public LovePlusDokodemoDateStore(string persistentDataRoot)
        {
            if (string.IsNullOrWhiteSpace(persistentDataRoot))
                throw new ArgumentException("Persistent root is empty.", nameof(persistentDataRoot));
            rootDirectory = Path.Combine(persistentDataRoot, "dokodemo-date");
            mediaDirectory = Path.Combine(rootDirectory, "media");
            manifestPath = Path.Combine(rootDirectory, "courses.json");
            LoadOrCreateManifest();
        }

        public string RootDirectory => rootDirectory;
        public bool HasSeenIntro => manifest.IntroSeen;
        public bool HasSeenAlbumHint => manifest.AlbumHintSeen;
        public int CourseCount => manifest.Courses.Count;
        public int FreeCourseSlots => Math.Max(0, MaxCourses - manifest.Courses.Count);

        public void MarkIntroSeen()
        {
            if (manifest.IntroSeen) return;
            manifest.IntroSeen = true;
            SaveManifest();
        }

        public void MarkAlbumHintSeen()
        {
            if (manifest.AlbumHintSeen) return;
            manifest.AlbumHintSeen = true;
            SaveManifest();
        }

        public IReadOnlyList<LovePlusDokodemoCourse> GetSelfCourses() =>
            manifest.Courses.Where(c => !c.IsReceived).Select(c => c.Clone()).ToArray();

        public IReadOnlyList<LovePlusDokodemoCourse> GetReceivedCourses() =>
            manifest.Courses.Where(c => c.IsReceived).Select(c => c.Clone()).ToArray();

        public IReadOnlyList<LovePlusDokodemoCourse> GetAllCourses() =>
            manifest.Courses.Select(c => c.Clone()).ToArray();

        public IReadOnlyList<LovePlusDokodemoSpot> GetSpotAlbum() =>
            manifest.SpotAlbum.Select(s => s.Clone()).ToArray();

        public LovePlusDokodemoCourse FindCourse(string courseId) =>
            manifest.Courses.FirstOrDefault(c => string.Equals(c.CourseId, courseId, StringComparison.Ordinal))?.Clone();

        public LovePlusDokodemoCourse SaveCourse(
            LovePlusDokodemoCourse course,
            IReadOnlyDictionary<string, byte[]> spotPhotoBytes = null,
            IReadOnlyDictionary<string, byte[]> spotMaskBytes = null)
        {
            if (course == null) throw new ArgumentNullException(nameof(course));
            var normalized = course.Clone();
            if (string.IsNullOrWhiteSpace(normalized.CourseId))
                normalized.CourseId = Guid.NewGuid().ToString("N");
            if (normalized.Spots == null || normalized.Spots.Count == 0)
                throw new InvalidOperationException("约会路线至少需要包含 1 个实景景点。");
            if (normalized.Spots.Count > MaxSpotsPerCourse)
                normalized.Spots = normalized.Spots.Take(MaxSpotsPerCourse).ToList();

            var existingIdx = manifest.Courses.FindIndex(c =>
                string.Equals(c.CourseId, normalized.CourseId, StringComparison.Ordinal));
            if (existingIdx < 0 && manifest.Courses.Count >= MaxCourses)
            {
                throw new InvalidOperationException($"约会路线槽位已满（{MaxCourses} 条），请先删除不需要的路线。");
            }

            Directory.CreateDirectory(mediaDirectory);
            for (var i = 0; i < normalized.Spots.Count; i++)
            {
                var spot = normalized.Spots[i];
                if (string.IsNullOrWhiteSpace(spot.SpotId))
                    spot.SpotId = Guid.NewGuid().ToString("N");
                PersistSpotMedia(normalized.CourseId, spot, spotPhotoBytes, spotMaskBytes);
            }

            if (existingIdx >= 0)
                manifest.Courses[existingIdx] = normalized;
            else
                manifest.Courses.Add(normalized);

            SaveManifest();
            return normalized.Clone();
        }

        public bool DeleteCourse(string courseId)
        {
            var existing = manifest.Courses.FirstOrDefault(c =>
                string.Equals(c.CourseId, courseId, StringComparison.Ordinal));
            if (existing == null) return false;
            manifest.Courses.Remove(existing);
            foreach (var spot in existing.Spots)
            {
                if (!IsMediaFileReferenced(spot.PhotoFileName))
                    TryDeleteMediaFile(spot.PhotoFileName);
                if (!IsMediaFileReferenced(spot.MaskFileName))
                    TryDeleteMediaFile(spot.MaskFileName);
            }
            SaveManifest();
            return true;
        }

        public LovePlusDokodemoSpot SaveSpotToAlbum(
            LovePlusDokodemoSpot spot,
            byte[] photoBytes,
            byte[] maskBytes)
        {
            if (spot == null) throw new ArgumentNullException(nameof(spot));
            var normalized = spot.Clone();
            if (string.IsNullOrWhiteSpace(normalized.SpotId))
                normalized.SpotId = Guid.NewGuid().ToString("N");

            var existingIdx = manifest.SpotAlbum.FindIndex(s =>
                string.Equals(s.SpotId, normalized.SpotId, StringComparison.Ordinal));
            if (existingIdx < 0 && manifest.SpotAlbum.Count >= MaxSpotAlbumEntries)
                throw new InvalidOperationException($"景点相册已达上限（{MaxSpotAlbumEntries} 张）。");

            Directory.CreateDirectory(mediaDirectory);
            var photos = photoBytes != null
                ? new Dictionary<string, byte[]>(StringComparer.Ordinal) { [normalized.SpotId] = photoBytes }
                : null;
            var masks = maskBytes != null
                ? new Dictionary<string, byte[]>(StringComparer.Ordinal) { [normalized.SpotId] = maskBytes }
                : null;
            PersistSpotMedia("album", normalized, photos, masks);

            if (existingIdx >= 0)
                manifest.SpotAlbum[existingIdx] = normalized;
            else
                manifest.SpotAlbum.Add(normalized);

            SaveManifest();
            return normalized.Clone();
        }

        public bool DeleteSpotFromAlbum(string spotId)
        {
            if (string.IsNullOrWhiteSpace(spotId)) return false;
            var existing = manifest.SpotAlbum.FirstOrDefault(s =>
                string.Equals(s.SpotId, spotId, StringComparison.Ordinal));
            if (existing == null) return false;
            manifest.SpotAlbum.Remove(existing);
            if (!IsMediaFileReferenced(existing.PhotoFileName))
                TryDeleteMediaFile(existing.PhotoFileName);
            if (!IsMediaFileReferenced(existing.MaskFileName))
                TryDeleteMediaFile(existing.MaskFileName);
            SaveManifest();
            return true;
        }

        private bool IsMediaFileReferenced(string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName)) return false;
            foreach (var s in manifest.SpotAlbum)
            {
                if (string.Equals(s.PhotoFileName, fileName, StringComparison.Ordinal) ||
                    string.Equals(s.MaskFileName, fileName, StringComparison.Ordinal))
                    return true;
            }
            foreach (var c in manifest.Courses)
            {
                foreach (var s in c.Spots)
                {
                    if (string.Equals(s.PhotoFileName, fileName, StringComparison.Ordinal) ||
                        string.Equals(s.MaskFileName, fileName, StringComparison.Ordinal))
                        return true;
                }
            }
            return false;
        }

        public byte[] ReadSpotPhotoBytes(LovePlusDokodemoSpot spot)
        {
            if (spot == null) return null;
            if (!string.IsNullOrWhiteSpace(spot.InlinePhotoBase64))
                return Convert.FromBase64String(spot.InlinePhotoBase64);
            if (string.IsNullOrWhiteSpace(spot.PhotoFileName)) return null;
            var path = Path.Combine(mediaDirectory, Path.GetFileName(spot.PhotoFileName));
            return File.Exists(path) ? File.ReadAllBytes(path) : null;
        }

        public byte[] ReadSpotMaskBytes(LovePlusDokodemoSpot spot)
        {
            if (spot == null) return null;
            var expectedLength = Math.Max(1, spot.MaskWidth) * Math.Max(1, spot.MaskHeight);
            byte[] raw = null;
            if (!string.IsNullOrWhiteSpace(spot.InlineMaskBase64))
                raw = Convert.FromBase64String(spot.InlineMaskBase64);
            else if (!string.IsNullOrWhiteSpace(spot.MaskFileName))
            {
                var path = Path.Combine(mediaDirectory, Path.GetFileName(spot.MaskFileName));
                if (File.Exists(path))
                    raw = File.ReadAllBytes(path);
            }
            if (raw == null)
                return new byte[expectedLength];
            if (raw.Length == expectedLength)
                return raw;
            var resized = new byte[expectedLength];
            Buffer.BlockCopy(raw, 0, resized, 0, Math.Min(raw.Length, resized.Length));
            return resized;
        }

        private LovePlusDokodemoCourse PreparePortableCourseClone(LovePlusDokodemoCourse source)
        {
            var clone = source.Clone();
            foreach (var spot in clone.Spots)
            {
                var photo = ReadSpotPhotoBytes(spot);
                if (photo != null && photo.Length > 0)
                    spot.InlinePhotoBase64 = Convert.ToBase64String(photo);
                var mask = ReadSpotMaskBytes(spot);
                if (mask != null && mask.Any(b => b != 0))
                    spot.InlineMaskBase64 = Convert.ToBase64String(mask);
            }
            return clone;
        }

        private static byte[] CompressPortablePackage(PortableCoursePackage pkg)
        {
            var json = JsonConvert.SerializeObject(pkg);
            var utf8 = Encoding.UTF8.GetBytes(json);
            using var output = new MemoryStream();
            using (var gzip = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true))
                gzip.Write(utf8, 0, utf8.Length);
            return output.ToArray();
        }

        private static List<LovePlusDokodemoCourse> ParsePortableCourses(byte[] packageBytes)
        {
            if (packageBytes == null || packageBytes.Length == 0)
                throw new ArgumentException("导入路线文件为空。", nameof(packageBytes));
            string json;
            if (packageBytes.Length >= 2 && packageBytes[0] == 0x1F && packageBytes[1] == 0x8B)
            {
                using var input = new MemoryStream(packageBytes);
                using var gzip = new GZipStream(input, CompressionMode.Decompress);
                using var reader = new StreamReader(gzip, Encoding.UTF8);
                json = reader.ReadToEnd();
            }
            else
            {
                json = Encoding.UTF8.GetString(packageBytes);
            }

            var pkg = JsonConvert.DeserializeObject<PortableCoursePackage>(json);
            var result = new List<LovePlusDokodemoCourse>();
            if (pkg?.Courses != null && pkg.Courses.Count > 0)
            {
                foreach (var c in pkg.Courses)
                    if (c != null && c.Spots != null && c.Spots.Count > 0)
                        result.Add(c);
            }
            else if (pkg?.Course != null && pkg.Course.Spots != null && pkg.Course.Spots.Count > 0)
            {
                result.Add(pkg.Course);
            }
            if (result.Count == 0)
                throw new FormatException("路线文件格式无效或不包含任何景点。");
            return result;
        }

        public byte[] ExportCoursePackageBytes(string courseId)
        {
            var course = FindCourse(courseId) ??
                throw new FileNotFoundException("找不到要导出的约会路线：" + courseId);
            return CompressPortablePackage(new PortableCoursePackage
            {
                Schema = "loveplus-dokodemo-course-v1",
                Course = PreparePortableCourseClone(course),
            });
        }

        /// <summary>Exports all saved courses into a single portable .lpdate archive.</summary>
        public byte[] ExportAllCoursesPackageBytes()
        {
            if (manifest.Courses.Count == 0)
                throw new InvalidOperationException("当前没有可导出的约会路线。");
            var portableList = new List<LovePlusDokodemoCourse>(manifest.Courses.Count);
            foreach (var course in manifest.Courses)
                portableList.Add(PreparePortableCourseClone(course));
            return CompressPortablePackage(new PortableCoursePackage
            {
                Schema = "loveplus-dokodemo-courses-v2",
                Course = portableList[0],
                Courses = portableList,
            });
        }

        /// <summary>
        /// Imports all courses from a single-course (v1) or multi-course (v2) .lpdate file into
        /// remaining empty course slots without overwriting existing courses.
        /// </summary>
        public CourseImportResult ImportCoursePackageBundleBytes(byte[] packageBytes)
        {
            var incoming = ParsePortableCourses(packageBytes);
            var freeSlots = FreeCourseSlots;
            var result = new CourseImportResult
            {
                TotalInFile = incoming.Count,
                RemainingFreeSlots = freeSlots,
                SlotsFull = freeSlots <= 0,
                SkippedDueToFull = freeSlots <= 0 ? incoming.Count : 0,
            };
            if (freeSlots <= 0)
                return result;

            foreach (var rawCourse in incoming)
            {
                if (FreeCourseSlots <= 0)
                {
                    result.SkippedDueToFull++;
                    continue;
                }
                var saved = SaveImportedPortableCourse(rawCourse, markAsReceived: false);
                result.ImportedCount++;
                result.ImportedTitles.Add(saved.Title);
            }
            result.RemainingFreeSlots = FreeCourseSlots;
            result.SlotsFull = result.SkippedDueToFull > 0;
            return result;
        }

        public LovePlusDokodemoCourse ImportCoursePackageBytes(byte[] packageBytes, bool markAsReceived = true)
        {
            var incoming = ParsePortableCourses(packageBytes);
            return SaveImportedPortableCourse(incoming[0], markAsReceived);
        }

        private LovePlusDokodemoCourse SaveImportedPortableCourse(LovePlusDokodemoCourse rawCourse, bool markAsReceived)
        {
            var imported = rawCourse.Clone();
            imported.CourseId = Guid.NewGuid().ToString("N");
            imported.IsReceived = markAsReceived;
            var photos = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            var masks = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (var spot in imported.Spots)
            {
                spot.SpotId = Guid.NewGuid().ToString("N");
                if (!string.IsNullOrWhiteSpace(spot.InlinePhotoBase64))
                    photos[spot.SpotId] = Convert.FromBase64String(spot.InlinePhotoBase64);
                if (!string.IsNullOrWhiteSpace(spot.InlineMaskBase64))
                    masks[spot.SpotId] = Convert.FromBase64String(spot.InlineMaskBase64);
                spot.InlinePhotoBase64 = null;
                spot.InlineMaskBase64 = null;
            }
            return SaveCourse(imported, photos, masks);
        }

        /// <summary>
        /// Read-only importer for 3DS SD ExtData custom date courses:
        /// LP_NET_MY_DATEEDIT / LP_NET_MY_DATEE (self courses), LP_NET_DATEEDIT (received courses),
        /// and LP_DATEEDIT_ALBUM (masked spot album). Never mutates the source directory.
        /// </summary>
        public bool TryImport3dsExtData(
            string sourcePath,
            out int importedCourses,
            out int importedAlbumSpots,
            out string message)
        {
            importedCourses = 0;
            importedAlbumSpots = 0;
            if (string.IsNullOrWhiteSpace(sourcePath))
            {
                message = "未指定 3DS ExtData 路径。";
                return false;
            }

            var candidateFiles = new List<(string path, bool received)>();
            if (File.Exists(sourcePath))
            {
                var upper = Path.GetFileName(sourcePath).ToUpperInvariant();
                candidateFiles.Add((sourcePath, !upper.Contains("MY_DATE")));
            }
            else if (Directory.Exists(sourcePath))
            {
                foreach (var file in Directory.GetFiles(sourcePath, "*", SearchOption.AllDirectories))
                {
                    var fullUpper = file.Replace('\\', '/').ToUpperInvariant();
                    if (fullUpper.Contains("LP_NET_MY_DATEE") || fullUpper.Contains("LP_NET_MY_DATEEDIT"))
                        candidateFiles.Add((file, false));
                    else if (fullUpper.Contains("LP_NET_DATEEDIT"))
                        candidateFiles.Add((file, true));
                    else if (fullUpper.Contains("LP_DATEEDIT_ALBUM"))
                        importedAlbumSpots += TryImportNativeSpotAlbumFile(file);
                }
            }
            else
            {
                message = "指定的 3DS ExtData 路径不存在。";
                return false;
            }

            foreach (var (filePath, received) in candidateFiles)
                importedCourses += TryImportNativeCourseArchiveFile(filePath, received);

            if (importedCourses == 0 && importedAlbumSpots == 0)
            {
                message = "未在该路径中发现有效的 3DS 随时随地约会（LP_NET_DATEEDIT）路线数据。";
                return false;
            }

            message = $"已只读导入 {importedCourses} 条 3DS 约会路线、{importedAlbumSpots} 张遮罩景点照片。";
            return true;
        }

        private int TryImportNativeCourseArchiveFile(string filePath, bool received)
        {
            var info = new FileInfo(filePath);
            if (!info.Exists || info.Length < NativeCourseRecordBytes)
                return 0;

            var bytes = File.ReadAllBytes(filePath);
            var imported = 0;
            // Archives are either raw concatenated 0xE6E00 records or prefixed by a 4-byte archive version.
            var startOffset = (bytes.Length % NativeCourseRecordBytes) == 4 ? 4 : 0;
            for (var offset = startOffset; offset + NativeCourseRecordBytes <= bytes.Length; offset += NativeCourseRecordBytes)
            {
                var version = BitConverter.ToUInt32(bytes, offset);
                if (version != 1) continue;

                // RAM +0x00 begins at record +0x04 after u32 version = 1 (or +0x00 when version sits in header).
                var ramBase = offset + 4;
                if (ramBase + 0x9C + NativeSpotStrideBytes > offset + NativeCourseRecordBytes)
                    continue;

                var spots = new List<LovePlusDokodemoSpot>();
                var photos = new Dictionary<string, byte[]>(StringComparer.Ordinal);
                var masks = new Dictionary<string, byte[]>(StringComparer.Ordinal);

                for (var s = 0; s < MaxSpotsPerCourse; s++)
                {
                    var spotOffset = ramBase + 0x9C + s * NativeSpotStrideBytes;
                    var season = bytes[spotOffset + 0x63];
                    if (season == 0 || season > 4)
                        break;

                    var jpegLen = (int)BitConverter.ToUInt32(bytes, spotOffset + 0x6C);
                    if (jpegLen <= 0 || jpegLen > NativePhotoMaxBytes)
                        continue;

                    var jpeg = new byte[jpegLen];
                    Buffer.BlockCopy(bytes, spotOffset + 0x70, jpeg, 0, jpegLen);
                    if (jpeg.Length < 4 || jpeg[0] != 0xFF || jpeg[1] != 0xD8)
                        continue;

                    var mask = new byte[NativeMaskBytes];
                    for (var px = 0; px < NativeMaskBytes; px++)
                        mask[px] = (bytes[spotOffset + 0xA076 + px] & 1) != 0 ? (byte)255 : (byte)0;

                    var spotId = Guid.NewGuid().ToString("N");
                    var spotTitle = DecodeFixedCString(bytes, spotOffset, 0x23);
                    var spotComment = DecodeFixedCString(bytes, spotOffset + 0x28, 0x32);
                    spots.Add(new LovePlusDokodemoSpot
                    {
                        SpotId = spotId,
                        Title = string.IsNullOrWhiteSpace(spotTitle) ? $"スポット {s + 1}" : spotTitle,
                        Comment = spotComment,
                        GuideId = (byte)Math.Clamp((int)bytes[spotOffset + 0x60], 1, 46),
                        PoseIndex = (byte)Math.Clamp((int)bytes[spotOffset + 0x61], 0, 3),
                        CameraZoom = (byte)Math.Clamp((int)bytes[spotOffset + 0x62], 0, 2),
                        Season = season,
                        TimeSlot = (byte)Math.Clamp((int)bytes[spotOffset + 0x64], 1, 7),
                        Weather = (byte)Math.Clamp((int)bytes[spotOffset + 0x65], 1, 6),
                        Environment = (byte)Math.Clamp((int)bytes[spotOffset + 0x66], 1, 6),
                        SituationId = (byte)Math.Clamp((int)bytes[spotOffset + 0x67], 0, 18),
                        SpotCategory = (byte)Math.Clamp((int)bytes[spotOffset + 0x68], 0, 29),
                        MaskWidth = DefaultMaskWidth,
                        MaskHeight = DefaultMaskHeight,
                    });
                    photos[spotId] = jpeg;
                    masks[spotId] = mask;
                }

                if (spots.Count == 0)
                    continue;

                var flags = bytes[ramBase + 0x88];
                var transport = (byte)Math.Clamp((int)bytes[ramBase + 0x98], 0, 6);
                var title = DecodeFixedCString(bytes, ramBase, 0x23);
                var catchphrase = DecodeFixedCString(bytes, ramBase + 0x23, 0x32);

                var bucketLimit = received ? MaxReceivedCourses : MaxSelfCourses;
                if (manifest.Courses.Count(c => c.IsReceived == received) >= bucketLimit)
                    break;

                SaveCourse(new LovePlusDokodemoCourse
                {
                    CourseId = Guid.NewGuid().ToString("N"),
                    Title = string.IsNullOrWhiteSpace(title) ? $"3DS インポートコース {imported + 1}" : title,
                    Catchphrase = catchphrase,
                    AuthorName = "3DS ExtData",
                    IsReceived = received,
                    Transportation = transport,
                    SkipStartScene = ((flags >> 5) & 1) != 0,
                    SkipEndScene = ((flags >> 6) & 1) != 0,
                    CanPutOnSkirt = ((flags >> 7) & 1) != 0,
                    Spots = spots,
                }, photos, masks);
                imported++;
            }
            return imported;
        }

        private int TryImportNativeSpotAlbumFile(string filePath)
        {
            var info = new FileInfo(filePath);
            if (!info.Exists || info.Length < NativeAlbumSpotBytes)
                return 0;

            var bytes = File.ReadAllBytes(filePath);
            var imported = 0;
            var startOffset = (bytes.Length % NativeAlbumSpotBytes) == 4 ? 4 : 0;
            for (var offset = startOffset; offset + NativeAlbumSpotBytes <= bytes.Length; offset += NativeAlbumSpotBytes)
            {
                if (manifest.SpotAlbum.Count >= MaxSpotAlbumEntries) break;
                var version = BitConverter.ToUInt32(bytes, offset);
                if (version != 1) continue;
                var jpegLen = (int)BitConverter.ToUInt32(bytes, offset + 4);
                if (jpegLen <= 0 || jpegLen > NativePhotoMaxBytes) continue;
                var jpeg = new byte[jpegLen];
                Buffer.BlockCopy(bytes, offset + 8, jpeg, 0, jpegLen);
                if (jpeg.Length < 4 || jpeg[0] != 0xFF || jpeg[1] != 0xD8) continue;

                var mask = new byte[NativeMaskBytes];
                for (var px = 0; px < NativeMaskBytes; px++)
                    mask[px] = (bytes[offset + 8 + NativePhotoMaxBytes + 6 + px] & 1) != 0 ? (byte)255 : (byte)0;

                SaveSpotToAlbum(new LovePlusDokodemoSpot
                {
                    SpotId = Guid.NewGuid().ToString("N"),
                    Title = $"3DS スポット写真 {manifest.SpotAlbum.Count + 1}",
                    MaskWidth = DefaultMaskWidth,
                    MaskHeight = DefaultMaskHeight,
                }, jpeg, mask);
                imported++;
            }
            return imported;
        }

        private static string DecodeFixedCString(byte[] buffer, int offset, int maxBytes)
        {
            if (offset < 0 || offset >= buffer.Length) return string.Empty;
            var len = Math.Min(maxBytes, buffer.Length - offset);
            var zero = Array.IndexOf(buffer, (byte)0, offset, len);
            var actualLen = zero >= 0 ? zero - offset : len;
            if (actualLen <= 0) return string.Empty;
            return Encoding.UTF8.GetString(buffer, offset, actualLen).Trim('\0', ' ');
        }

        private void PersistSpotMedia(
            string prefix,
            LovePlusDokodemoSpot spot,
            IReadOnlyDictionary<string, byte[]> spotPhotoBytes,
            IReadOnlyDictionary<string, byte[]> spotMaskBytes)
        {
            if (spotPhotoBytes != null && spotPhotoBytes.TryGetValue(spot.SpotId, out var photo) && photo != null && photo.Length > 0)
            {
                var ext = photo.Length >= 4 && photo[0] == 0x89 && photo[1] == 0x50 ? ".png" : ".jpg";
                spot.PhotoFileName = $"{prefix}_{spot.SpotId}_photo{ext}";
                File.WriteAllBytes(Path.Combine(mediaDirectory, spot.PhotoFileName), photo);
            }
            if (spotMaskBytes != null && spotMaskBytes.TryGetValue(spot.SpotId, out var mask) && mask != null)
            {
                spot.MaskFileName = $"{prefix}_{spot.SpotId}_mask.bin";
                File.WriteAllBytes(Path.Combine(mediaDirectory, spot.MaskFileName), mask);
            }
            spot.InlinePhotoBase64 = null;
            spot.InlineMaskBase64 = null;
        }

        private void TryDeleteMediaFile(string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName)) return;
            var path = Path.Combine(mediaDirectory, Path.GetFileName(fileName));
            if (File.Exists(path))
                File.Delete(path);
        }

        private void LoadOrCreateManifest()
        {
            if (File.Exists(manifestPath))
            {
                try
                {
                    var loaded = JsonConvert.DeserializeObject<StoreManifest>(File.ReadAllText(manifestPath, Encoding.UTF8));
                    if (loaded != null)
                    {
                        loaded.Courses ??= new List<LovePlusDokodemoCourse>();
                        loaded.SpotAlbum ??= new List<LovePlusDokodemoSpot>();
                        manifest = loaded;
                        return;
                    }
                }
                catch
                {
                    // Fall back to empty manifest if corrupted.
                }
            }
            manifest = new StoreManifest();
        }

        private void SaveManifest()
        {
            Directory.CreateDirectory(rootDirectory);
            var tmp = manifestPath + ".tmp";
            File.WriteAllText(tmp, JsonConvert.SerializeObject(manifest, Formatting.Indented), Encoding.UTF8);
            if (File.Exists(manifestPath))
                File.Delete(manifestPath);
            File.Move(tmp, manifestPath);
        }
    }
}
