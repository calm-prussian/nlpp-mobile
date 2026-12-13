using System;
using System.IO;

namespace LovePlus.Scenario
{
    /// <summary>Portable room preference, separate from photo history and original native save banks.</summary>
    public sealed class LovePlusRoomWallpaperStore
    {
        public string Path { get; }
        public bool HasWallpaper => File.Exists(Path);
        public LovePlusRoomWallpaperStore(string galleryRoot)
        {
            if (string.IsNullOrWhiteSpace(galleryRoot)) throw new ArgumentException(nameof(galleryRoot));
            Path = System.IO.Path.Combine(galleryRoot, "room-wallpaper.png");
        }
        public byte[] Read() => HasWallpaper ? File.ReadAllBytes(Path) : null;
        public void Save(byte[] png)
        {
            if (png == null || png.Length < 24 || png[0] != 137 || png[1] != 80 || png[2] != 78 || png[3] != 71 ||
                png[4] != 13 || png[5] != 10 || png[6] != 26 || png[7] != 10) throw new ArgumentException("Invalid wallpaper PNG.");
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path));
            var pending = Path + ".pending-" + Guid.NewGuid().ToString("N");
            try
            {
                using (var file = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                { file.Write(png, 0, png.Length); file.Flush(true); }
                if (HasWallpaper) File.Replace(pending, Path, null); else File.Move(pending, Path);
            }
            finally { if (File.Exists(pending)) File.Delete(pending); }
        }
        public void Delete() { if (HasWallpaper) File.Delete(Path); }
    }
}
