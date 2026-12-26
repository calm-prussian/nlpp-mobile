using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace LovePlus.Scenario
{
    /// <summary>Read-only input for importing the decrypted New Love Plus+ archive.</summary>
    internal sealed partial class LovePlusOriginal3dsArchive
    {
        private const string HeaderName = "savedata0";
        private const string SdHeaderName = "NLPP00000";
        private const string TitlePath = "/title/00040000/000f4e00/data/00000001";
        private const string SdPath = "/extdata/00000000/00000F4E/user";
        private const int SectionCount = 25;
        internal const int SlotCount = 3;
        private static readonly int[] CommonSizes = { 0x100, 0x51, 0x1c, 0x5e00, 0x1c, 0x200 };
        private static readonly int[] SectionSizes =
        {
            0x73, 0xaa, 0xc6, 0x3c0, 0x1fc, 0x1fc, 0x14d, 0x1400, 0x1e4c, 0x2864,
            0x304, 0x2000, 0x5e4, 0x43, 0xd2d, 0x3f07, 0x41, 0x400, 0xa00, 0x800,
            0x70, 0x548, 0x29b, 0x152, 0x6b
        };

        private readonly IReadOnlyDictionary<string, SourceFile> sdFiles;
        private readonly byte[][] common;
        private readonly byte[][] sections;
        private readonly bool[] commonPresent;
        private readonly bool[] sectionPresent;
        private readonly string[] warnings;

        internal enum SdStatus { Missing, MatchingIdentifier, MismatchedIdentifier }

        internal enum SdBank { Diary, Photos, PhotoMail }

        internal readonly struct SdDiaryDay
        {
            internal SdDiaryDay(DateTime clock, ushort summaryCount, bool current)
            {
                Clock = clock;
                SummaryCount = summaryCount;
                IsCurrent = current;
            }

            internal DateTime Clock { get; }
            internal ushort SummaryCount { get; }
            internal bool IsCurrent { get; }
        }

        private LovePlusOriginal3dsArchive(byte[][] common, bool[] commonPresent,
            byte[][] sections, bool[] sectionPresent,
            IReadOnlyDictionary<string, SourceFile> sdFiles, SdStatus sdStatus, string[] warnings,
            bool isPredecessorArchive = false)
        {
            this.common = common;
            this.commonPresent = commonPresent;
            this.sections = sections;
            this.sectionPresent = sectionPresent;
            this.sdFiles = sdFiles;
            ExtensionStatus = sdStatus;
            Warnings = warnings ?? Array.Empty<string>();
            IsPredecessorArchive = isPredecessorArchive;
        }

        internal bool IsPredecessorArchive { get; }
        internal SdStatus ExtensionStatus { get; }
        internal IReadOnlyList<string> Warnings { get; }

        internal bool HasSlotTransferHistory(int slot)
        {
            if (!IsOccupied(slot)) return false;
            if (IsPredecessorArchive) return true;
            if (!HasSection(slot, 1)) return false;
            var sec01 = Section(slot, 1).Span;
            if (sec01.Length < 0x7d) return false;
            var subVer = BinaryPrimitives.ReadUInt32LittleEndian(sec01.Slice(0x34, 4));
            if (subVer == 0u || subVer > 4u) return false;
            return (BinaryPrimitives.ReadUInt32LittleEndian(sec01.Slice(0x38, 4)) & 0x0fu) != 0u;
        }
        internal ReadOnlyMemory<byte> Common(int index) => common[index];
        internal bool HasCommon(int index) => index >= 0 && index < commonPresent.Length && commonPresent[index];

        internal ReadOnlyMemory<byte> Section(int slot, int section)
        {
            ValidateSlot(slot);
            if (section < 0 || section >= SectionCount) throw new ArgumentOutOfRangeException(nameof(section));
            return sections[slot * SectionCount + section];
        }

        internal bool HasSection(int slot, int section)
        {
            ValidateSlot(slot);
            if (section < 0 || section >= SectionCount) throw new ArgumentOutOfRangeException(nameof(section));
            return sectionPresent[slot * SectionCount + section];
        }

        internal bool IsOccupied(int slot)
        {
            if (!HasSection(slot, 0)) return false;
            var header = Section(slot, 0).Span;
            return BinaryPrimitives.ReadUInt32LittleEndian(header) == 4 && header[4] == 1;
        }

        internal int RelationshipMode(int slot) =>
            HasSection(slot, 12) && BinaryPrimitives.ReadUInt32LittleEndian(Section(slot, 12).Span) == 2
                ? Section(slot, 12).Span[4]
                : 0;

        internal uint ProgressDay(int slot) =>
            HasSection(slot, 6) && BinaryPrimitives.ReadUInt32LittleEndian(Section(slot, 6).Span) == 2
                ? BinaryPrimitives.ReadUInt32LittleEndian(Section(slot, 6).Span.Slice(8))
                : 0u;

        internal bool HasActiveTrip(int slot) =>
            HasSection(slot, 9) && Section(slot, 9).Span[4 + 0x83b] != 0;

        internal bool HasSdBank(int slot, SdBank bank) =>
            ExtensionStatus == SdStatus.MatchingIdentifier &&
            sdFiles.TryGetValue(SdBankPath(slot, bank), out var file) && file.IsCached(SdBankSize(bank));

        internal bool HasSharedSdCommonFile() =>
            ExtensionStatus == SdStatus.MatchingIdentifier &&
            sdFiles.TryGetValue("NLPP/NLPPARC_01_00_00", out var file) && file.IsCached(0xd000);

        internal byte[] ReadSdBank(int slot, SdBank bank)
        {
            if (ExtensionStatus != SdStatus.MatchingIdentifier)
                throw new InvalidDataException("主存档和 SD 扩展数据缺少可核对的配对标识。");
            return ReadRequired(sdFiles, SdBankPath(slot, bank), SdBankSize(bank));
        }

        // 3A30FC reads twelve month containers and 3A9D9C reads the
        // 31 diary headers in each. The independent current day is outside them.
        internal IReadOnlyList<SdDiaryDay> ReadSdDiaryCalendar(int slot)
        {
            var bytes = ReadSdBank(slot, SdBank.Diary);
            var days = new List<SdDiaryDay>();
            for (var monthSlot = 0; monthSlot < 12; monthSlot++)
            {
                var month = 0x258000 + monthSlot * 0x90800;
                if (BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(month)) != 1) continue;
                var year = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(month + 4));
                var monthNumber = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(month + 8));
                if (year == 0 && monthNumber == 0) continue;
                if (year == 0 || year > 9999 || monthNumber < 1 || monthNumber > 12) continue;
                for (var day = 0; day < 31; day++)
                {
                    var record = TryReadDiaryDay(bytes, month + 12 + 0x4a13 * day, current: false);
                    if (!record.HasValue) continue;
                    var clock = record.Value.Clock;
                    if (clock.Year != year || clock.Month != monthNumber || clock.Day != day + 1) continue;
                    days.Add(record.Value);
                }
            }
            if (BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(0x91e000)) == 1)
            {
                var current = TryReadDiaryDay(bytes, 0x91e004, current: true);
                if (current.HasValue) days.Add(current.Value);
            }
            return days.AsReadOnly();
        }

        private static SdDiaryDay? TryReadDiaryDay(byte[] bytes, int offset, bool current)
        {
            if (offset < 0 || offset + 0x14 > bytes.Length) return null;
            if (BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset)) != 2) return null;
            if (bytes[offset + 4] == 0) return null;
            var year = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(offset + 6));
            var millisecond = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(offset + 0x10));
            var count = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(offset + 0x12));
            if (count > 18 || year < 2000 || year > 9999 || millisecond > 999) return null;
            try
            {
                var clock = new DateTime(year, bytes[offset + 0x0a], bytes[offset + 0x0b],
                    bytes[offset + 0x0d], bytes[offset + 0x0e], bytes[offset + 0x0f], millisecond);
                return new SdDiaryDay(clock, count, current);
            }
            catch (ArgumentOutOfRangeException)
            {
                return null;
            }
        }

        internal static LovePlusOriginal3dsArchive Read(string path, string externalSdPath = null)
        {
            path = Path.GetFullPath(path);
            using var archive = Directory.Exists(path) ? null : ZipFile.OpenRead(path);
            var files = Index(path, archive);
            var mainDirectory = FindDirectory(files, HeaderName, required: true);
            var main = Under(files, mainDirectory);
            var warnings = new List<string>();

            var common = new byte[CommonSizes.Length][];
            var commonPresent = new bool[CommonSizes.Length];
            common[0] = ReadRequired(main, HeaderName, CommonSizes[0], archive);
            commonPresent[0] = true;
            RequireMagic(common[0], "LP2H", HeaderName);
            var isPredecessor = !HasMagic(common[0], "LP2H69") ||
                (mainDirectory != null && mainDirectory.IndexOf("0004d100", StringComparison.OrdinalIgnoreCase) >= 0);

            for (var index = 1; index < CommonSizes.Length; index++)
            {
                if (TryReadOptional(main, "savedata" + index, CommonSizes[index], archive, out var bytes))
                {
                    common[index] = bytes;
                    commonPresent[index] = true;
                }
                else
                {
                    common[index] = new byte[CommonSizes[index]];
                    commonPresent[index] = false;
                }
            }

            if (!commonPresent[3] || BinaryPrimitives.ReadUInt32LittleEndian(common[3]) != 1)
            {
                common[3] = new byte[CommonSizes[3]];
                commonPresent[3] = false;
                warnings.Add("全局图集文件 savedata3 缺失或异常，已跳过旅行与扭蛋历史");
            }

            // 0x3d1440 / 0x3d12cc: savedata4 is solely the 64-bit SD ExtData pairing record
            // and is not registered by ordinary Friend/Lover/Skip/Retrospect Home saves.
            // Some decrypted exports omit savedata4 or carry a 0x100 savedata0 placeholder.
            var hasValidPairingRecord = false;
            if (commonPresent[4])
            {
                var pairingVersion = BinaryPrimitives.ReadUInt32LittleEndian(common[4]);
                hasValidPairingRecord = pairingVersion == 1 || pairingVersion == 2;
                if (!hasValidPairingRecord)
                {
                    common[4] = new byte[CommonSizes[4]];
                    commonPresent[4] = false;
                }
            }

            var sections = new byte[SlotCount * SectionCount][];
            var sectionPresent = new bool[SlotCount * SectionCount];
            for (var index = 0; index < sections.Length; index++)
            {
                var expectedSize = SectionSizes[index % SectionCount];
                if (TryReadOptional(main, "savedata" + (index + CommonSizes.Length), expectedSize, archive, out var bytes) ||
                    (isPredecessor && TryReadPaddedPredecessorSection(main, "savedata" + (index + CommonSizes.Length), expectedSize, archive, out bytes)))
                {
                    sections[index] = bytes;
                    sectionPresent[index] = true;
                }
                else
                {
                    sections[index] = new byte[expectedSize];
                    sectionPresent[index] = false;
                }
            }

            if (!Enumerable.Range(0, SlotCount).Any(slot => sectionPresent[slot * SectionCount]))
                throw new InvalidDataException("找不到已解密的原版存档槽文件。");

            if (externalSdPath != null) externalSdPath = Path.GetFullPath(externalSdPath);
            using var externalSdArchive = externalSdPath == null || Directory.Exists(externalSdPath)
                ? null : ZipFile.OpenRead(externalSdPath);
            var sdInput = externalSdPath == null ? files : Index(externalSdPath, externalSdArchive);
            var sdZip = externalSdPath == null ? archive : externalSdArchive;
            // A full SD card may contain more than one account. Select only
            // the extdata sibling under the account that owns the main archive.
            var knownSdDirectory = externalSdPath == null && mainDirectory.EndsWith(TitlePath, StringComparison.OrdinalIgnoreCase)
                ? mainDirectory.Substring(0, mainDirectory.Length - TitlePath.Length) + SdPath
                : null;
            var sdDirectory = knownSdDirectory ?? FindDirectory(sdInput, SdHeaderName, required: false);
            var sdFiles = sdDirectory == null ? new Dictionary<string, SourceFile>() : Under(sdInput, sdDirectory);
            var sdStatus = SdStatus.Missing;
            if (sdFiles.ContainsKey(SdHeaderName))
            {
                if (!TryReadOptional(sdFiles, SdHeaderName, 0x100, sdZip, out var header) ||
                    !HasMagic(header, "NLPP"))
                {
                    sdStatus = SdStatus.MismatchedIdentifier;
                    warnings.Add("SD 扩展头 NLPP00000 损坏，已跳过 SD 扩展资料");
                }
                else
                {
                    var mainId = hasValidPairingRecord
                        ? BinaryPrimitives.ReadUInt64LittleEndian(common[4].AsSpan(4))
                        : 0ul;
                    var sdId = BinaryPrimitives.ReadUInt64LittleEndian(header.AsSpan(4));
                    sdStatus = hasValidPairingRecord && mainId != 0 && mainId != ulong.MaxValue && mainId == sdId
                        ? SdStatus.MatchingIdentifier
                        : SdStatus.MismatchedIdentifier;
                    if (sdStatus == SdStatus.MatchingIdentifier)
                    {
                        // The mobile picker copy is retired after Read returns. Freeze only
                        // the occupied slots' requested personal banks while its ZIP is still open.
                        sdFiles[SdHeaderName].TryCache(SdHeaderName, 0x100, sdZip);
                        for (var slot = 0; slot < SlotCount; slot++)
                        {
                            var start = slot * SectionCount;
                            if (!sectionPresent[start] ||
                                BinaryPrimitives.ReadUInt32LittleEndian(sections[start]) != 4 ||
                                sections[start][4] != 1) continue;
                            foreach (SdBank bank in Enum.GetValues(typeof(SdBank)))
                            {
                                var name = SdBankPath(slot, bank);
                                if (sdFiles.TryGetValue(name, out var file))
                                    file.TryCache(name, SdBankSize(bank), sdZip);
                            }
                        }
                        const string shared = "NLPP/NLPPARC_01_00_00";
                        if (sdFiles.TryGetValue(shared, out var commonSd))
                            commonSd.TryCache(shared, 0xd000, sdZip);
                    }
                }
            }
            return new LovePlusOriginal3dsArchive(
                common, commonPresent, sections, sectionPresent, sdFiles, sdStatus, warnings.ToArray(),
                isPredecessorArchive: isPredecessor);
        }

        private static bool HasMagic(byte[] bytes, string magic) =>
            bytes != null && bytes.Length >= magic.Length &&
            bytes.AsSpan(0, magic.Length).SequenceEqual(Encoding.ASCII.GetBytes(magic));

        private static void RequireMagic(byte[] bytes, string magic, string name)
        {
            if (!HasMagic(bytes, magic))
                throw new InvalidDataException(name + " 的签名不属于已解密的《New Love Plus+》存档。");
        }

        private static void ValidateSlot(int slot)
        {
            if (slot < 0 || slot >= SlotCount) throw new ArgumentOutOfRangeException(nameof(slot));
        }

        private static string SdBankPath(int slot, SdBank bank)
        {
            ValidateSlot(slot);
            switch (bank)
            {
                case SdBank.Diary: return "NLPP/NLPPARC_02_00_0" + slot;
                case SdBank.Photos: return "LP_PHOTO/NLPPARC_02_02_0" + slot;
                case SdBank.PhotoMail: return "LP_PHOTO_MAIL/NLPPARC_02_13_0" + slot;
                default: throw new ArgumentOutOfRangeException(nameof(bank));
            }
        }

        private static int SdBankSize(SdBank bank)
        {
            switch (bank)
            {
                case SdBank.Diary: return 0xba9000;
                case SdBank.Photos: return 0x4b1000;
                case SdBank.PhotoMail: return 0x2d0000;
                default: throw new ArgumentOutOfRangeException(nameof(bank));
            }
        }

        private static byte[] ReadRequired(IReadOnlyDictionary<string, SourceFile> files, string name, int size,
            ZipArchive archive = null)
        {
            if (!files.TryGetValue(name, out var file))
                throw new InvalidDataException("找不到原版存档文件 " + name + "。");
            return file.Read(name, size, archive);
        }

        private static bool TryReadOptional(IReadOnlyDictionary<string, SourceFile> files, string name, int size,
            ZipArchive archive, out byte[] bytes)
        {
            bytes = null;
            if (!files.TryGetValue(name, out var file) || file.Length != size) return false;
            try
            {
                bytes = file.Read(name, size, archive);
                return true;
            }
            catch (InvalidDataException)
            {
                return false;
            }
        }

        private static bool TryReadPaddedPredecessorSection(IReadOnlyDictionary<string, SourceFile> files, string name,
            int targetSize, ZipArchive archive, out byte[] bytes)
        {
            bytes = null;
            if (!files.TryGetValue(name, out var file) || file.Length <= 0 || file.Length > targetSize)
                return false;
            try
            {
                var raw = file.Read(name, checked((int)file.Length), archive);
                if (raw.Length == targetSize)
                {
                    bytes = raw;
                    return true;
                }
                bytes = new byte[targetSize];
                Buffer.BlockCopy(raw, 0, bytes, 0, raw.Length);
                return true;
            }
            catch (InvalidDataException)
            {
                return false;
            }
        }

        private static Dictionary<string, SourceFile> Under(Dictionary<string, SourceFile> files, string directory)
        {
            var prefix = directory.Length == 0 ? "" : directory + "/";
            return files.Where(file => file.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                .ToDictionary(file => file.Key.Substring(prefix.Length), file => file.Value, StringComparer.OrdinalIgnoreCase);
        }

        private static string FindDirectory(Dictionary<string, SourceFile> files, string name, bool required)
        {
            var roots = files.Keys.Where(file => file.Equals(name, StringComparison.OrdinalIgnoreCase) ||
                file.EndsWith("/" + name, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (roots.Length > 1)
                throw new InvalidDataException("找到多份 " + name + "，请一次选择一套存档。");
            if (roots.Length == 1) return roots[0].Length == name.Length ? "" : roots[0].Substring(0, roots[0].Length - name.Length - 1);
            if (required) throw new InvalidDataException("找不到已解密的原版主存档 " + name + "。");
            return null;
        }

        private static Dictionary<string, SourceFile> Index(string path, ZipArchive archive)
        {
            var files = new Dictionary<string, SourceFile>(StringComparer.OrdinalIgnoreCase);
            if (archive == null)
            {
                if (!File.Exists(Path.Combine(path, HeaderName)) && !File.Exists(Path.Combine(path, SdHeaderName)))
                {
                    var sdmc = Path.Combine(path, "sdmc", "Nintendo 3DS");
                    var sdRoot = Path.Combine(path, "Nintendo 3DS");
                    if (Directory.Exists(sdmc)) path = sdmc;
                    else if (Directory.Exists(sdRoot)) path = sdRoot;
                }
                IndexDirectory(path, path, files, 0);
            }
            else
            {
                foreach (var entry in archive.Entries)
                {
                    var rawName = entry.FullName;
                    if (string.IsNullOrEmpty(rawName)) continue;
                    var normalized = rawName.Replace('\\', '/');
                    if (normalized.EndsWith("/", StringComparison.Ordinal)) continue;
                    var rawParts = normalized.Split('/');
                    if (rawParts.Any(part => part == ".."))
                        throw new InvalidDataException("ZIP 中的存档文件路径无效。");
                    var parts = rawParts.Where(part => part.Length > 0 && part != ".").ToArray();
                    if (parts.Length == 0) continue;
                    if (parts.Any(part => part.Equals("__MACOSX", StringComparison.OrdinalIgnoreCase))) continue;
                    var fileName = parts[parts.Length - 1];
                    if (fileName.StartsWith("._", StringComparison.Ordinal) || !IsArchiveFile(fileName)) continue;
                    var key = string.Join("/", parts);
                    AddFile(files, key, new SourceFile(path, rawName, entry.Length));
                }
            }
            return files;
        }

        private static void IndexDirectory(string root, string directory, Dictionary<string, SourceFile> files, int depth)
        {
            if (depth > 12) return;
            foreach (var path in Directory.EnumerateFiles(directory))
            {
                var fileName = Path.GetFileName(path);
                if (!fileName.StartsWith("._", StringComparison.Ordinal) &&
                    IsArchiveFile(fileName) &&
                    (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0)
                {
                    AddFile(files, Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/'),
                        new SourceFile(path, null, new FileInfo(path).Length));
                }
            }
            foreach (var child in Directory.EnumerateDirectories(directory))
            {
                var dirName = Path.GetFileName(child);
                if (!dirName.Equals("__MACOSX", StringComparison.OrdinalIgnoreCase) &&
                    (File.GetAttributes(child) & FileAttributes.ReparsePoint) == 0)
                {
                    IndexDirectory(root, child, files, depth + 1);
                }
            }
        }

        private static bool IsArchiveFile(string name) =>
            name.StartsWith("savedata", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("NLPP", StringComparison.OrdinalIgnoreCase);

        private static void AddFile(Dictionary<string, SourceFile> files, string key, SourceFile file)
        {
            if (files.ContainsKey(key)) throw new InvalidDataException("原版存档中有重复的文件路径。");
            files.Add(key, file);
        }

        private sealed class SourceFile
        {
            private readonly string path;
            private readonly string entry;
            private byte[] cached;
            internal long Length { get; }

            internal SourceFile(string path, string entry, long length)
            {
                this.path = path;
                this.entry = entry;
                Length = length;
            }

            internal bool IsCached(int size) => cached != null && cached.Length == size;

            internal byte[] Read(string name, int size, ZipArchive openArchive)
            {
                if (Length != size) throw new InvalidDataException(name + " 的长度与原版格式不符。");
                if (cached != null) return (byte[])cached.Clone();
                if (entry == null)
                {
                    using var file = File.OpenRead(path);
                    return ReadExact(file, name, size);
                }
                using var ownedArchive = openArchive == null ? ZipFile.OpenRead(path) : null;
                var archived = (openArchive ?? ownedArchive).GetEntry(entry)
                    ?? throw new InvalidDataException("ZIP 已发生变化。");
                using var input = archived.Open();
                return ReadExact(input, name, size);
            }

            internal bool TryCache(string name, int size, ZipArchive openArchive)
            {
                if (Length != size) return false;
                try
                {
                    cached = Read(name, size, openArchive);
                    return true;
                }
                catch (InvalidDataException)
                {
                    cached = null;
                    return false;
                }
                catch (IOException)
                {
                    cached = null;
                    return false;
                }
            }

            private static byte[] ReadExact(Stream source, string name, int size)
            {
                using var reader = new BinaryReader(source);
                var bytes = reader.ReadBytes(size);
                if (bytes.Length != size || source.ReadByte() != -1)
                    throw new InvalidDataException(name + " 读取长度不符。");
                return bytes;
            }
        }
    }
}
