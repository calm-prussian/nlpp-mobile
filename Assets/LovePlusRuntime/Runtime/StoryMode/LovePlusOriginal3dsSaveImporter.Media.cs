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
        }

        private sealed class ImportedPhoto
        {
            internal byte[] Jpeg;
            internal LovePlusPhotoRecord Record;
        }

        internal static ImportResult Import(LovePlusOriginal3dsArchive archive, int sourceSlot,
            LovePlusJsonSaveStore store, string destinationSlot)
        {
            // Refuse occupied destinations before opening or converting media.
            if (store.SlotHasFiles(destinationSlot)) return new ImportResult();
            var hasSd = archive.ExtensionStatus == LovePlusOriginal3dsArchive.SdStatus.MatchingIdentifier;
            if (hasSd)
                foreach (LovePlusOriginal3dsArchive.SdBank bank in Enum.GetValues(typeof(LovePlusOriginal3dsArchive.SdBank)))
                    if (!archive.HasSdBank(sourceSlot, bank))
                        throw new InvalidDataException("SD 扩展数据不完整，需要同一存档位的 NLPP、LP_PHOTO、LP_PHOTO_MAIL 和 NLPP00000。");
            var document = Convert(archive, sourceSlot, store);
            var result = new ImportResult { HasSd = hasSd };
            if (!hasSd)
            {
                result.Published = store.TryImportEmptySlot(destinationSlot, document);
                if (result.Published) PublishImportedCommonData(archive, store);
                return result;
            }
            var slotGirl = document.progression?.lover_mode?.girl_id ?? -1;
            var photos = ReadSdPhotosCore(archive.ReadSdBank(sourceSlot, LovePlusOriginal3dsArchive.SdBank.Photos),
                archive.ReadSdBank(sourceSlot, LovePlusOriginal3dsArchive.SdBank.PhotoMail),
                archive.Section(sourceSlot, 15).Span, slotGirl);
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
                foreach (var photo in photos) album.SaveImported(photo.Jpeg, photo.Record);
                File.WriteAllText(Path.Combine(staging, "import.json"), JsonConvert.SerializeObject(new
                {
                    schema = "loveplus-original-3ds-personal-data-v1", original_slot = sourceSlot + 1,
                    diary_days = result.DiaryDays, photos = result.Photos, photo_mail = result.PhotoMail
                }), new UTF8Encoding(false));
            });
            if (result.Published) PublishImportedCommonData(archive, store);
            return result;
        }

        private static List<ImportedPhoto> ReadSdPhotos(byte[] album, byte[] mail) =>
            ReadSdPhotosCore(album, mail, default, -1);

        private static List<ImportedPhoto> ReadSdPhotosCore(byte[] album, byte[] mail, ReadOnlySpan<byte> mailSection, int slotGirl)
        {
            if (album.Length != 0x4b1000 || mail.Length != 0x2d0000)
                throw new InvalidDataException("SD 相册或照片邮件的长度无效。");
            SdVersion(album, 0, 2); //49411c: count, then 200 twenty-byte index rows.
            var result = new List<ImportedPhoto>();
            var count = 0;
            for (var index = 0; index < 200; index++)
            {
                var p = 6 + index * 20;
                if (I32(album, p) == -1) continue;
                count++;
                var row = album.AsSpan(0x1000 + index * 0x6000, 0x50ac);
                SdVersion(row, 0, 1); //493634, fixed 0x5000 image, two 60-byte strings.
                var photo = ReadSdJpeg(row.Slice(4, 0x5000));
                var date = Clock(album, p + 8);
                if (!date.HasValue) throw new InvalidDataException("SD 相册照片日期无效。");
                photo.Record.taken_at = ClockText(date.Value);
                // 00365a90 / 003683ac / 0016ef84: index+5 is favorite, index+6 is NEW,
                // index+7 is the 3DS DCIM export flag (0xff/1), not a heroine ID.
                photo.Record.girl = slotGirl is >= 0 and < 3 ? slotGirl : -1;
                photo.Record.favorite = album[p + 5] != 0;
                photo.Record.is_new = album[p + 6] != 0;
                var bgId = U32(row, 0x50a0);
                if (bgId > 0 && bgId <= int.MaxValue) photo.Record.background = (int)bgId;
                photo.Record.source = "3ds-album";
                photo.Record.title = SdPhotoText(row.Slice(0x5004, 60));
                photo.Record.original_3ds_metadata = album.AsSpan(p, 20).ToArray()
                    .Concat(row.Slice(0x5004).ToArray()).ToArray();
                result.Add(photo);
            }
            if (count != U16(album, 4)) throw new InvalidDataException("SD 相册索引数量与照片不符。");
            //28aebc has no leading version: fixed image, length, four bytes,
            //and 128 metadata bytes. Physical slot index matches Section 15 inbox
            //entries with flags & 0x20; expose observed girl and month/day/time without guessing a year.
            var hasMailBank = mailSection.Length == 0x3f07;
            for (var index = 0; index < 120; index++)
            {
                var row = mail.AsSpan(index * 0x6000, 0x5088);
                var length = I32(row, 0x5000);
                if (length == 0) continue;
                if (length < 0 || length > 0x5000) throw new InvalidDataException("SD 照片邮件图片长度无效。");
                var photo = ReadSdJpeg(row.Slice(0, length));
                photo.Record.source = "3ds-photo-mail";
                photo.Record.mail_slot_index = index;
                photo.Record.girl = -1;
                photo.Record.date_unknown = true;
                photo.Record.title = "照片邮件 " + (index + 1).ToString("D3");
                if (hasMailBank)
                {
                    var inboxRow = mailSection.Slice(0x0c + index * 0x47, 0x47);
                    if ((inboxRow[0x15] & 8) != 0 && (inboxRow[0x15] & 0x20) != 0 && inboxRow[0x14] < 3)
                    {
                        photo.Record.girl = inboxRow[0x14];
                        if (inboxRow[0] >= 1 && inboxRow[0] <= 12 && inboxRow[1] >= 1 && inboxRow[1] <= 31 &&
                            inboxRow[2] <= 23 && inboxRow[3] <= 59)
                            photo.Record.title = $"照片邮件 {inboxRow[0]:D2}/{inboxRow[1]:D2} {inboxRow[2]:D2}:{inboxRow[3]:D2}";
                    }
                }
                photo.Record.original_3ds_metadata = row.Slice(0x5000).ToArray();
                result.Add(photo);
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
            Write(SdHeaderName, ReadRequired(sdFiles, SdHeaderName, 0x100));
            foreach (SdBank bank in Enum.GetValues(typeof(SdBank))) Write(SdBankPath(slot, bank), ReadSdBank(slot, bank));
            const string shared = "NLPP/NLPPARC_01_00_00";
            if (sdFiles.ContainsKey(shared)) Write(shared, ReadRequired(sdFiles, shared, 0xd000));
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
