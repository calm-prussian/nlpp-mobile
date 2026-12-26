using System;
using System.IO;
using System.Text;
using Newtonsoft.Json;

namespace LovePlus.Scenario
{
    /// <summary>
    /// Portable per-slot room wallpaper store (separate from photo history and native save banks).
    /// Story save slots (save01..save06) isolate their wallpaper into room-wallpaper-&lt;slot&gt;.png
    /// and track any source album photo ID so deleting the underlying photograph resets the wallpaper.
    /// Non-story preview hosts retain the root room-wallpaper.png path.
    /// </summary>
    public sealed class LovePlusRoomWallpaperStore
    {
        [Serializable]
        private sealed class WallpaperMetadata
        {
            public string source_photo_id;
        }

        public string Path { get; }
        public string MetadataPath => Path + ".meta.json";
        public bool HasWallpaper => File.Exists(Path);

        public LovePlusRoomWallpaperStore(string galleryRoot)
            : this(galleryRoot, null)
        {
        }

        public LovePlusRoomWallpaperStore(string galleryRoot, string slotName)
        {
            if (string.IsNullOrWhiteSpace(galleryRoot)) throw new ArgumentException(nameof(galleryRoot));
            var normalizedSlot = NormalizeStorySlot(slotName);
            var fileName = normalizedSlot == null
                ? "room-wallpaper.png"
                : $"room-wallpaper-{normalizedSlot}.png";
            Path = System.IO.Path.Combine(galleryRoot, fileName);
        }

        public static LovePlusRoomWallpaperStore ForSlot(string galleryRoot, string slotName) =>
            new LovePlusRoomWallpaperStore(galleryRoot, slotName);

        private static string NormalizeStorySlot(string slotName)
        {
            if (string.IsNullOrWhiteSpace(slotName)) return null;
            var trimmed = slotName.Trim();
            for (var i = 1; i <= LovePlusJsonSaveStore.StorySlotCount; i++)
            {
                var candidate = $"save{i:00}";
                if (string.Equals(trimmed, candidate, StringComparison.Ordinal))
                    return candidate;
            }
            return null;
        }

        public byte[] Read() => HasWallpaper ? File.ReadAllBytes(Path) : null;

        public string ReadSourcePhotoId()
        {
            if (!HasWallpaper || !File.Exists(MetadataPath))
                return null;
            try
            {
                var meta = JsonConvert.DeserializeObject<WallpaperMetadata>(File.ReadAllText(MetadataPath, Encoding.UTF8));
                return string.IsNullOrWhiteSpace(meta?.source_photo_id) ? null : meta.source_photo_id;
            }
            catch
            {
                return null;
            }
        }

        public void Save(byte[] png, string sourcePhotoId = null)
        {
            if (!IsValidPng(png)) throw new ArgumentException("Invalid wallpaper PNG.");
            WriteWallpaperBytes(png, sourcePhotoId);
        }

        public void SaveImportedImage(byte[] imageBytes, string sourcePhotoId = null)
        {
            if (!IsValidPng(imageBytes) && !IsValidJpeg(imageBytes))
                throw new ArgumentException("Invalid imported wallpaper image.");
            WriteWallpaperBytes(imageBytes, sourcePhotoId);
        }

        private static bool IsValidPng(byte[] bytes) =>
            bytes != null && bytes.Length >= 24 &&
            bytes[0] == 137 && bytes[1] == 80 && bytes[2] == 78 && bytes[3] == 71 &&
            bytes[4] == 13 && bytes[5] == 10 && bytes[6] == 26 && bytes[7] == 10;

        private static bool IsValidJpeg(byte[] bytes) =>
            bytes != null && bytes.Length >= 4 &&
            bytes[0] == 0xff && bytes[1] == 0xd8 &&
            bytes[bytes.Length - 2] == 0xff && bytes[bytes.Length - 1] == 0xd9;

        private void WriteWallpaperBytes(byte[] bytes, string sourcePhotoId)
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path));
            var pending = Path + ".pending-" + Guid.NewGuid().ToString("N");
            try
            {
                using (var file = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                { file.Write(bytes, 0, bytes.Length); file.Flush(true); }
                if (HasWallpaper) File.Replace(pending, Path, null); else File.Move(pending, Path);
            }
            finally { if (File.Exists(pending)) File.Delete(pending); }

            if (string.IsNullOrWhiteSpace(sourcePhotoId))
            {
                if (File.Exists(MetadataPath)) File.Delete(MetadataPath);
            }
            else
            {
                var metaJson = JsonConvert.SerializeObject(new WallpaperMetadata { source_photo_id = sourcePhotoId.Trim() });
                File.WriteAllText(MetadataPath, metaJson, new UTF8Encoding(false));
            }
        }

        public bool DeleteIfSourcePhoto(string photoId)
        {
            if (string.IsNullOrWhiteSpace(photoId) || !HasWallpaper)
                return false;
            var currentSource = ReadSourcePhotoId();
            if (!string.Equals(currentSource, photoId.Trim(), StringComparison.Ordinal))
                return false;
            Delete();
            return true;
        }

        public bool DeleteIfSourcePhotoMissing(Func<string, bool> photoExists)
        {
            if (photoExists == null || !HasWallpaper)
                return false;
            var currentSource = ReadSourcePhotoId();
            if (string.IsNullOrWhiteSpace(currentSource) || photoExists(currentSource))
                return false;
            Delete();
            return true;
        }

        public void Delete()
        {
            if (HasWallpaper) File.Delete(Path);
            if (File.Exists(MetadataPath)) File.Delete(MetadataPath);
        }
    }
}
