using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;

namespace LovePlus.Scenario
{
    internal static partial class LovePlusOriginal3dsSaveImporter
    {
        internal sealed class ImportResult
        {
            internal bool Published;
            internal bool HasSd;
            internal int DiaryDays, Photos, PhotoMail;
            internal readonly List<string> Warnings = new List<string>();
        }

        private sealed class ImportedPhoto
        {
            internal byte[] Jpeg;
            internal LovePlusPhotoRecord Record;
            internal int PhysicalAlbumSlot = -1;
        }

        internal static ImportResult Import(LovePlusOriginal3dsArchive archive, int sourceSlot,
            LovePlusJsonSaveStore store, string destinationSlot)
        {
            // Refuse occupied destinations before opening or converting media.
            if (store.SlotHasFiles(destinationSlot)) return new ImportResult();
            var warnings = new List<string>();
            if (archive?.Warnings != null)
            {
                foreach (var warning in archive.Warnings)
                    AddWarning(warnings, warning);
            }

            var hasDiaryBank = false;
            var hasPhotosBank = false;
            var hasPhotoMailBank = false;
            if (archive.ExtensionStatus == LovePlusOriginal3dsArchive.SdStatus.MismatchedIdentifier)
            {
                AddWarning(warnings, "SD 扩展资料与主存档不配对，已跳过日记与相册");
            }
            else if (archive.ExtensionStatus == LovePlusOriginal3dsArchive.SdStatus.MatchingIdentifier)
            {
                hasDiaryBank = archive.HasSdBank(sourceSlot, LovePlusOriginal3dsArchive.SdBank.Diary);
                hasPhotosBank = archive.HasSdBank(sourceSlot, LovePlusOriginal3dsArchive.SdBank.Photos);
                hasPhotoMailBank = archive.HasSdBank(sourceSlot, LovePlusOriginal3dsArchive.SdBank.PhotoMail);
                if (!hasDiaryBank) AddWarning(warnings, "缺少 SD 日记文件 NLPP，已跳过日记");
                if (!hasPhotosBank) AddWarning(warnings, "缺少 SD 相册文件 LP_PHOTO，已跳过相册");
                if (!hasPhotoMailBank) AddWarning(warnings, "缺少 SD 照片邮件文件 LP_PHOTO_MAIL，已跳过照片邮件");
            }

            var hasAnySd = hasDiaryBank || hasPhotosBank || hasPhotoMailBank;
            var document = ConvertCore(archive, sourceSlot, store, warnings);
            var wallpaperSelection = ResolveSection13WallpaperSelection(archive, sourceSlot);
            var result = new ImportResult { HasSd = hasAnySd };
            if (!hasAnySd)
            {
                result.Published = store.TryImportEmptySlot(destinationSlot, document);
                if (result.Published)
                {
                    TryPublishImportedWallpaper(store, destinationSlot, wallpaperSelection, null, null, warnings);
                    TryPublishImportedCommonData(archive, store, warnings);
                }
                result.Warnings.AddRange(warnings);
                return result;
            }

            var slotGirl = document.progression?.lover_mode?.girl_id ?? -1;
            var albumBytes = hasPhotosBank
                ? TryReadSdBankSafe(archive, sourceSlot, LovePlusOriginal3dsArchive.SdBank.Photos, "SD 相册", warnings)
                : null;
            var photoMailBytes = hasPhotoMailBank
                ? TryReadSdBankSafe(archive, sourceSlot, LovePlusOriginal3dsArchive.SdBank.PhotoMail, "SD 照片邮件", warnings)
                : null;
            var mailSpan = archive.HasSection(sourceSlot, 15) ? archive.Section(sourceSlot, 15).Span : ReadOnlySpan<byte>.Empty;
            var photos = ReadSdPhotosTolerant(albumBytes, photoMailBytes, mailSpan, slotGirl, warnings);
            ImportedPhoto selectedAlbumWallpaper = null;
            string selectedAlbumWallpaperRecordId = null;
            if (wallpaperSelection >= 3u && wallpaperSelection <= 0xcau)
            {
                var targetPhysicalSlot = (int)(wallpaperSelection - 3u);
                selectedAlbumWallpaper = photos.FirstOrDefault(p => p.PhysicalAlbumSlot == targetPhysicalSlot);
            }
            result.DiaryDays = (document.story_mode.lover_diary ?? Array.Empty<LovePlusLoverDiaryDaySnapshot>())
                .Select(day => day.date).Concat(document.story_mode.lover_current_diary == null
                    ? Array.Empty<string>() : new[] { document.story_mode.lover_current_diary.date })
                .Distinct(StringComparer.Ordinal).Count();
            result.Photos = photos.Count(photo => photo.Record.source == "3ds-album");
            result.PhotoMail = photos.Count - result.Photos;
            result.Published = store.TryImportEmptySlot(destinationSlot, document, staging =>
            {
                archive.WritePersonalSdCopies(sourceSlot, Path.Combine(staging, "original"));
                var album = new LovePlusPhotoAlbum(Path.Combine(staging, "photographs"));
                foreach (var photo in photos)
                {
                    album.SaveImported(photo.Jpeg, photo.Record);
                    if (ReferenceEquals(photo, selectedAlbumWallpaper))
                        selectedAlbumWallpaperRecordId = photo.Record?.id;
                }
                File.WriteAllText(Path.Combine(staging, "import.json"), JsonConvert.SerializeObject(new
                {
                    schema = "loveplus-original-3ds-personal-data-v1", original_slot = sourceSlot + 1,
                    diary_days = result.DiaryDays, photos = result.Photos, photo_mail = result.PhotoMail
                }), new UTF8Encoding(false));
            });
            if (result.Published)
            {
                TryPublishImportedWallpaper(store, destinationSlot, wallpaperSelection,
                    selectedAlbumWallpaper?.Jpeg, selectedAlbumWallpaperRecordId, warnings);
                TryPublishImportedCommonData(archive, store, warnings);
            }
            result.Warnings.AddRange(warnings);
            return result;
        }

        private static byte[] TryReadSdBankSafe(LovePlusOriginal3dsArchive archive, int slot,
            LovePlusOriginal3dsArchive.SdBank bank, string label, List<string> warnings)
        {
            try
            {
                return archive.ReadSdBank(slot, bank);
            }
            catch (Exception ex) when (IsRecoverableImportError(ex) || ex is IOException)
            {
                AddWarning(warnings, label + "读取异常，已跳过");
                return null;
            }
        }

        private static void TryPublishImportedWallpaper(LovePlusJsonSaveStore store, string destinationSlot,
            uint wallpaperSelection, byte[] albumWallpaperJpeg, string sourcePhotoId, List<string> warnings)
        {
            if (store == null || string.IsNullOrWhiteSpace(destinationSlot) || wallpaperSelection > 0xcau)
                return;
            try
            {
                var wallpaperStore = LovePlusRoomWallpaperStore.ForSlot(store.RootDirectory, destinationSlot);
                if (wallpaperSelection < 3u)
                {
                    var resourcePath = LovePlusPhotoAlbumEntry.Wallpaper((int)wallpaperSelection).ResourcePath;
                    var bytes = LovePlus.Content.LovePlusResources.LoadBytes(resourcePath);
                    if (bytes != null && bytes.Length > 0)
                        wallpaperStore.SaveImportedImage(bytes);
                }
                else if (albumWallpaperJpeg != null && albumWallpaperJpeg.Length > 0)
                {
                    wallpaperStore.SaveImportedImage(albumWallpaperJpeg, sourcePhotoId);
                }
            }
            catch (Exception ex) when (IsRecoverableImportError(ex) || ex is IOException || ex is ArgumentException)
            {
                AddWarning(warnings, "房间自定义壁纸恢复异常，已重置为默认房间背景");
            }
        }

        private static void TryPublishImportedCommonData(LovePlusOriginal3dsArchive archive,
            LovePlusJsonSaveStore store, List<string> warnings)
        {
            try
            {
                PublishImportedCommonData(archive, store);
            }
            catch (Exception ex) when (IsRecoverableImportError(ex))
            {
                AddWarning(warnings, "全局扭蛋图集合并异常，已跳过");
            }
        }

        private static List<ImportedPhoto> ReadSdPhotos(byte[] album, byte[] mail) =>
            ReadSdPhotosCore(album, mail, default, -1);

        private static List<ImportedPhoto> ReadSdPhotosCore(byte[] album, byte[] mail, ReadOnlySpan<byte> mailSection, int slotGirl) =>
            ReadSdPhotosTolerant(album, mail, mailSection, slotGirl, null);

        private static List<ImportedPhoto> ReadSdPhotosTolerant(byte[] album, byte[] mail, ReadOnlySpan<byte> mailSection,
            int slotGirl, List<string> warnings)
        {
            var result = new List<ImportedPhoto>();
            if (album != null)
            {
                if (album.Length != 0x4b1000 || U32(album, 0) != 2u)
                {
                    AddWarning(warnings, "SD 相册格式异常，已跳过相册");
                }
                else
                {
                    var skippedAlbum = 0;
                    var count = 0;
                    for (var index = 0; index < 200; index++)
                    {
                        var p = 6 + index * 20;
                        if (I32(album, p) == -1) continue;
                        count++;
                        try
                        {
                            var row = album.AsSpan(0x1000 + index * 0x6000, 0x50ac);
                            SdVersion(row, 0, 1); //493634, fixed 0x5000 image, two 60-byte strings.
                            var photo = ReadSdJpeg(row.Slice(4, 0x5000));
                            var date = Clock(album, p + 8);
                            if (!date.HasValue)
                            {
                                photo.Record.date_unknown = true;
                            }
                            else
                            {
                                photo.Record.taken_at = ClockText(date.Value);
                            }
                            // 00365a90 / 003683ac / 0016ef84: index+5 is favorite, index+6 is NEW,
                            // index+7 is the 3DS DCIM export flag (0xff/1), not a heroine ID.
                            photo.Record.girl = slotGirl is >= 0 and < 3 ? slotGirl : -1;
                            photo.Record.favorite = album[p + 5] != 0;
                            photo.Record.is_new = album[p + 6] != 0;
                            var bgId = U32(row, 0x50a0);
                            if (bgId > 0 && bgId <= int.MaxValue) photo.Record.background = (int)bgId;
                            photo.PhysicalAlbumSlot = index;
                            photo.Record.source = "3ds-album";
                            photo.Record.title = SdPhotoText(row.Slice(0x5004, 60));
                            photo.Record.original_3ds_metadata = album.AsSpan(p, 20).ToArray()
                                .Concat(row.Slice(0x5004).ToArray()).ToArray();
                            result.Add(photo);
                        }
                        catch (Exception ex) when (IsRecoverableImportError(ex))
                        {
                            skippedAlbum++;
                        }
                    }
                    if (skippedAlbum > 0)
                        AddWarning(warnings, $"跳过 {skippedAlbum} 张损坏的 SD 相册照片");
                    else if (count != U16(album, 4))
                        AddWarning(warnings, "SD 相册索引数量存在偏差，已按有效照片导入");
                }
            }

            //28aebc has no leading version: fixed image, length, four bytes,
            //and 128 metadata bytes. Physical slot index matches Section 15 inbox
            //entries with flags & 0x20; expose observed girl and month/day/time without guessing a year.
            if (mail != null)
            {
                if (mail.Length != 0x2d0000)
                {
                    AddWarning(warnings, "SD 照片邮件长度异常，已跳过照片邮件");
                }
                else
                {
                    var hasMailBank = mailSection.Length == 0x3f07;
                    var skippedPhotoMail = 0;
                    for (var index = 0; index < 120; index++)
                    {
                        var row = mail.AsSpan(index * 0x6000, 0x5088);
                        var length = I32(row, 0x5000);
                        if (length == 0) continue;
                        try
                        {
                            if (length < 0 || length > 0x5000)
                                throw new InvalidDataException("SD 照片邮件图片长度无效。");
                            var photo = ReadSdJpeg(row.Slice(0, length));
                            photo.Record.source = "3ds-photo-mail";
                            photo.Record.mail_slot_index = index;
                            photo.Record.girl = -1;
                            photo.Record.date_unknown = true;
                            photo.Record.title = "照片邮件 " + (index + 1).ToString("D3");
                            if (hasMailBank)
                            {
                                var inboxRow = mailSection.Slice(0x0c + index * 0x47, 0x47);
                                if ((inboxRow[0x15] & 8) != 0 && (inboxRow[0x15] & 0x20) != 0)
                                {
                                    photo.Record.girl = inboxRow[0x14] < 3
                                        ? inboxRow[0x14]
                                        : (slotGirl is >= 0 and < 3 ? slotGirl : -1);
                                    if (inboxRow[0] >= 1 && inboxRow[0] <= 12 && inboxRow[1] >= 1 && inboxRow[1] <= 31 &&
                                        inboxRow[2] <= 23 && inboxRow[3] <= 59)
                                        photo.Record.title = $"照片邮件 {inboxRow[0]:D2}/{inboxRow[1]:D2} {inboxRow[2]:D2}:{inboxRow[3]:D2}";
                                }
                            }
                            photo.Record.original_3ds_metadata = row.Slice(0x5000).ToArray();
                            result.Add(photo);
                        }
                        catch (Exception ex) when (IsRecoverableImportError(ex))
                        {
                            skippedPhotoMail++;
                        }
                    }
                    if (skippedPhotoMail > 0)
                        AddWarning(warnings, $"跳过 {skippedPhotoMail} 张损坏的 SD 照片邮件");
                }
            }
            return result;
        }

        private static string SdPhotoText(ReadOnlySpan<byte> data)
        {
            try { return Utf8(data); }
            catch (DecoderFallbackException) { return null; } // Raw original bytes remain in metadata and the source bank.
        }

        private static ImportedPhoto ReadSdJpeg(ReadOnlySpan<byte> data)
        {
            if (data.Length < 4 || data[0] != 255 || data[1] != 216)
                throw new InvalidDataException("SD 照片不是可识别的 JPEG 图片。");
            var width = 0; var height = 0; var p = 2;
            while (p < data.Length)
            {
                if (data[p++] != 255) throw new InvalidDataException("SD JPEG 标记无效。");
                while (p < data.Length && data[p] == 255) p++;
                if (p >= data.Length) break;
                var marker = data[p++];
                if (marker == 217) break;
                if (p + 2 > data.Length) break;
                var size = (data[p] << 8) | data[p + 1];
                if (size < 2 || p + size > data.Length) break;
                if (marker >= 192 && marker <= 207 && marker != 196 && marker != 200 && marker != 204)
                {
                    if (size < 8) break;
                    height = (data[p + 3] << 8) | data[p + 4];
                    width = (data[p + 5] << 8) | data[p + 6];
                }
                p += size;
                if (marker != 218) continue;
                // Stuffed FF00 and restart markers cannot terminate the image.
                for (; p + 1 < data.Length; p++)
                    if (data[p] == 255 && data[p + 1] == 217 && width > 0 && height > 0 && width <= 4096 && height <= 4096)
                        return new ImportedPhoto
                        {
                            Jpeg = data.Slice(0, p + 2).ToArray(),
                            Record = new LovePlusPhotoRecord
                            {
                                id = Guid.NewGuid().ToString("N"), width = width, height = height,
                                image_extension = ".jpg", is_new = null
                            }
                        };
                break;
            }
            throw new InvalidDataException("SD JPEG 图片不完整或尺寸无效。");
        }
    }

    internal sealed partial class LovePlusOriginal3dsArchive
    {
        internal void WritePersonalSdCopies(int slot, string directory)
        {
            if (ExtensionStatus != SdStatus.MatchingIdentifier) throw new InvalidDataException("SD 扩展数据不配对。");
            Directory.CreateDirectory(directory);
            if (sdFiles.ContainsKey(SdHeaderName) && TryReadOptional(sdFiles, SdHeaderName, 0x100, null, out var sdHeader))
                Write(SdHeaderName, sdHeader);
            foreach (SdBank bank in Enum.GetValues(typeof(SdBank)))
            {
                if (HasSdBank(slot, bank))
                    Write(SdBankPath(slot, bank), ReadSdBank(slot, bank));
            }
            const string shared = "NLPP/NLPPARC_01_00_00";
            if (HasSharedSdCommonFile())
                Write(shared, ReadRequired(sdFiles, shared, 0xd000));
            void Write(string name, byte[] bytes)
            {
                var path = Path.Combine(directory, name.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                output.Write(bytes, 0, bytes.Length); output.Flush(true);
            }
        }
    }
}
