using System;
using System.Collections.Generic;
using System.IO;
using LovePlus.Content;

namespace LovePlus.Scenario
{
    public readonly struct LovePlusMeishiMountInfo
    {
        public readonly int GirlId;         // 0 = Manaka, 1 = Rinko, 2 = Nene
        public readonly int MountNumber;    // 1..161 (Manaka), 1..156 (Rinko), 1..158 (Nene)
        public readonly bool IsKiraFoil;    // K001..K010 holographic foil cards
        public readonly string Code;        // N001..N151 or K001..K010
        public readonly string ImageSubpath;
        public readonly string ThumbnailSubpath;

        public LovePlusMeishiMountInfo(
            int girlId,
            int mountNumber,
            bool isKiraFoil,
            string code,
            string imageSubpath,
            string thumbnailSubpath)
        {
            GirlId = girlId;
            MountNumber = mountNumber;
            IsKiraFoil = isKiraFoil;
            Code = code;
            ImageSubpath = imageSubpath;
            ThumbnailSubpath = thumbnailSubpath;
        }
    }

    public readonly struct LovePlusMeishiStickerSize
    {
        public readonly int SealKey;
        public readonly int Width;
        public readonly int Height;
        public readonly bool IsDynamicProfilePlate; // keys 0..4 (Pos_Seal_P01..P05, 156x38)
        public readonly string ImageSubpath;

        public LovePlusMeishiStickerSize(
            int sealKey,
            int width,
            int height,
            bool isDynamicProfilePlate,
            string imageSubpath)
        {
            SealKey = sealKey;
            Width = width;
            Height = height;
            IsDynamicProfilePlate = isDynamicProfilePlate;
            ImageSubpath = imageSubpath;
        }
    }

    public readonly struct LovePlusMeishiPaletteEntry
    {
        public readonly int CategoryTab; // 0=T, 1=P, 2=C, 3=H, 4=A
        public readonly int Page;
        public readonly int SealKey;
        public readonly int ScalePercent; // 50, 75, or 100
        public readonly int PaletteX;
        public readonly int PaletteY;

        public LovePlusMeishiPaletteEntry(
            int categoryTab,
            int page,
            int sealKey,
            int scalePercent,
            int paletteX,
            int paletteY)
        {
            CategoryTab = categoryTab;
            Page = page;
            SealKey = sealKey;
            ScalePercent = scalePercent;
            PaletteX = paletteX;
            PaletteY = paletteY;
        }
    }

    /// <summary>
    /// Authentic Meishi asset & .sealdat catalog (code.bin FUN_00298c3c, FUN_002a3930, FUN_002a465c):
    /// - 161 Manaka / 156 Rinko / 158 Nene base mounts (Normal N + 10 Kira/Foil K holographic mounts)
    /// - Binary parser for Package_05347/*.sealdat (SealSizeTable.sealdat + SealTable_T/P/C/H/A.sealdat)
    /// - 47 Prefectures (0..46) mapped to SpecialItem 82..128 + SpecialItem 129 ("I Love 日本！").
    /// </summary>
    public static class LovePlusMeishiCatalog
    {
        public const int NormalMountCountManaka = 151;
        public const int NormalMountCountRinko = 146;
        public const int NormalMountCountNene = 148;
        public const int KiraMountCountPerGirl = 10;

        public const uint FirstPrefectureSpecialItem = 82u; // 82..128 (47 prefectures)
        public const uint AllPrefecturesSpecialItem = 129u; // "I Love 日本！"
        public const uint StreetPass100SpecialItem = 130u;
        public const uint StreetPass200SpecialItem = 131u;
        public const uint StreetPass300SpecialItem = 132u;

        private static readonly string[] HeroineFolderNames = { "Manaka", "Rinko", "Nene" };
        private static readonly string[] HeroineSealSuffixes = { "M", "R", "N" };
        private static readonly string[] CategoryPrefixes = { "T", "P", "C", "H", "A" };

        public static readonly string[] PrefectureNamesJa =
        {
            "北海道", "青森県", "岩手県", "宮城県", "秋田県", "山形県", "福島県",
            "茨城県", "栃木県", "群馬県", "埼玉県", "千葉県", "東京都", "神奈川県",
            "新潟県", "富山県", "石川県", "福井県", "山梨県", "長野県", "岐阜県",
            "静岡県", "愛知県", "三重県", "滋賀県", "京都府", "大阪府", "兵庫県",
            "奈良県", "和歌山県", "鳥取県", "島根県", "岡山県", "広島県", "山口県",
            "徳島県", "香川県", "愛媛県", "高知県", "福岡県", "佐賀県", "長崎県",
            "熊本県", "大分県", "宮崎県", "鹿児島県", "沖縄県"
        };

        public static readonly string[] PrefectureNamesZh =
        {
            "北海道", "青森县", "岩手县", "宫城县", "秋田县", "山形县", "福岛县",
            "茨城县", "栃木县", "群马县", "埼玉县", "千叶县", "东京都", "神奈川县",
            "新潟县", "富山县", "石川县", "福井县", "山梨县", "长野县", "岐阜县",
            "静冈县", "爱知县", "三重县", "滋贺县", "京都府", "大阪府", "兵库县",
            "奈良县", "和歌山县", "鸟取县", "岛根县", "冈山县", "广岛县", "山口县",
            "德岛县", "香川县", "爱媛县", "高知县", "福冈县", "佐贺县", "长崎县",
            "熊本县", "大分县", "宫崎县", "鹿儿岛县", "冲绳县"
        };

        private static Dictionary<int, LovePlusMeishiStickerSize> cachedSizes;
        private static readonly Dictionary<int, IReadOnlyList<LovePlusMeishiPaletteEntry>> CachedPalettes =
            new Dictionary<int, IReadOnlyList<LovePlusMeishiPaletteEntry>>();

        public static int GetNormalMountCount(int girlId) => girlId switch
        {
            1 => NormalMountCountRinko,
            2 => NormalMountCountNene,
            _ => NormalMountCountManaka,
        };

        public static int GetTotalMountCount(int girlId) =>
            GetNormalMountCount(girlId) + KiraMountCountPerGirl;

        public static IReadOnlyList<LovePlusMeishiMountInfo> GetMountsForGirl(int girlId)
        {
            var clampedGirl = Math.Clamp(girlId, 0, 2);
            var normalCount = GetNormalMountCount(clampedGirl);
            var total = normalCount + KiraMountCountPerGirl;
            var list = new LovePlusMeishiMountInfo[total];
            for (var i = 1; i <= total; i++)
                list[i - 1] = GetMount(clampedGirl, i);
            return list;
        }

        public static LovePlusMeishiMountInfo GetMount(int girlId, int mountNumber)
        {
            var g = Math.Clamp(girlId, 0, 2);
            var heroine = HeroineFolderNames[g];
            var normalCount = GetNormalMountCount(g);
            var total = normalCount + KiraMountCountPerGirl;
            var num = Math.Clamp(mountNumber, 1, total);
            var isKira = num > normalCount;
            var code = isKira
                ? $"K{(num - normalCount):000}"
                : $"N{num:000}";
            var imgSubpath = $"ExCard{heroine}{code}/timg/LP2_Bg_ExCard_{code}.png";
            var tmSubpath = $"Tm_ExCard{heroine}/timg/LP2_Tm_ExCard_{code}.png";
            return new LovePlusMeishiMountInfo(g, num, isKira, code, imgSubpath, tmSubpath);
        }

        public static string GetCardBackSubpath(int girlId) =>
            $"ExCard{HeroineFolderNames[Math.Clamp(girlId, 0, 2)]}/timg/LP2_BG_ExCard_Back.png";

        public static string GetPhotoFrameSubpath(int girlId) =>
            $"ExCard{HeroineFolderNames[Math.Clamp(girlId, 0, 2)]}/timg/PhotoFrame.png";

        public static string GetKiraSparkleFrameSubpath(int frame1To30) =>
            $"ExCardCommon/timg/LP2_BG_excard_sp_p{Math.Clamp(frame1To30, 1, 30):00}.png";

        public static string ResolveStickerImageSubpath(int sealKey)
        {
            if (sealKey >= 0 && sealKey <= 4)
                return string.Empty; // Dynamic profile text plates Pos_Seal_P01..P05

            var baseId = sealKey % 10000;
            var girlOffset = Math.Clamp(sealKey / 10000, 0, 2);
            var category = baseId / 1000;
            var num = baseId % 1000;
            if (category < 0 || category >= CategoryPrefixes.Length)
                return string.Empty;

            var prefix = CategoryPrefixes[category];
            if (category == 0) // T: ExCardCommonT000..T092 (keys 5..97 or 0..92 shifted)
            {
                var tNum = sealKey >= 5 && sealKey < 100 && !HasExplicitCommonT093Plus(num)
                    ? Math.Max(0, num >= 5 ? num - 5 : num)
                    : num;
                // Note: SealSizeTable stores T000..T092 at keys 5..97 (after 5 profile plates 0..4)!
                if (sealKey >= 5 && sealKey <= 97)
                    tNum = sealKey - 5;
                return $"ExCardCommonT{tNum:000}/timg/Seal_T{tNum:000}.png";
            }
            if (category == 1) // P: ExCardCommonP000..P111
            {
                return $"ExCardCommonP{num:000}/timg/Seal_P{num:000}.png";
            }
            var heroine = HeroineFolderNames[girlOffset];
            return $"ExCard{heroine}{prefix}{num:000}/timg/Seal_{prefix}{num:000}.png";
        }

        private static bool HasExplicitCommonT093Plus(int num) => num > 97;

        public static IReadOnlyDictionary<int, LovePlusMeishiStickerSize> GetStickerSizes()
        {
            if (cachedSizes != null)
                return cachedSizes;

            if (LovePlusResources.TryReadRawRomBytes("img/Package_05347/SealSizeTable.sealdat", out var raw) &&
                raw != null && raw.Length >= 16)
            {
                cachedSizes = ParseSealSizeTable(raw);
                return cachedSizes;
            }

            cachedSizes = BuildFallbackStickerSizeTable();
            return cachedSizes;
        }

        public static Dictionary<int, LovePlusMeishiStickerSize> ParseSealSizeTable(byte[] bytes)
        {
            if (bytes == null || bytes.Length < 4)
                throw new ArgumentException("SealSizeTable bytes are empty.", nameof(bytes));
            var count = BitConverter.ToInt32(bytes, 0);
            if (count < 0 || 4 + count * 12 > bytes.Length)
                throw new InvalidDataException($"Invalid SealSizeTable record count: {count} (len={bytes.Length}).");

            var map = new Dictionary<int, LovePlusMeishiStickerSize>(count);
            for (var i = 0; i < count; i++)
            {
                var off = 4 + i * 12;
                var key = BitConverter.ToInt32(bytes, off);
                var width = Math.Clamp(BitConverter.ToInt32(bytes, off + 4), 16, 400);
                var height = Math.Clamp(BitConverter.ToInt32(bytes, off + 8), 16, 400);
                var isProfile = key >= 0 && key <= 4;
                map[key] = new LovePlusMeishiStickerSize(
                    key,
                    width,
                    height,
                    isProfile,
                    ResolveStickerImageSubpath(key));
            }
            return map;
        }

        public static IReadOnlyList<LovePlusMeishiPaletteEntry> GetPaletteForGirl(int girlId)
        {
            var g = Math.Clamp(girlId, 0, 2);
            if (CachedPalettes.TryGetValue(g, out var hit))
                return hit;

            var suffix = HeroineSealSuffixes[g];
            var tableFiles = new[]
            {
                "img/Package_05347/SealTable_T.sealdat",
                "img/Package_05347/SealTable_P.sealdat",
                $"img/Package_05347/SealTable_C_{suffix}.sealdat",
                $"img/Package_05347/SealTable_H_{suffix}.sealdat",
                $"img/Package_05347/SealTable_A_{suffix}.sealdat",
            };

            var entries = new List<LovePlusMeishiPaletteEntry>();
            var allLoaded = true;
            for (var tab = 0; tab < tableFiles.Length; tab++)
            {
                if (!LovePlusResources.TryReadRawRomBytes(tableFiles[tab], out var raw) || raw == null || raw.Length < 4)
                {
                    allLoaded = false;
                    break;
                }
                entries.AddRange(ParseSealPaletteTable(raw, tab, g));
            }

            if (!allLoaded || entries.Count == 0)
                entries = BuildFallbackPalette(g);

            CachedPalettes[g] = entries;
            return entries;
        }

        public static List<LovePlusMeishiPaletteEntry> ParseSealPaletteTable(byte[] bytes, int categoryTab, int girlId)
        {
            if (bytes == null || bytes.Length < 4)
                throw new ArgumentException("SealTable bytes are empty.", nameof(bytes));
            var count = BitConverter.ToInt32(bytes, 0);
            if (count < 0 || 4 + count * 20 > bytes.Length)
                throw new InvalidDataException($"Invalid SealTable record count: {count} (len={bytes.Length}).");

            var girlBase = Math.Clamp(girlId, 0, 2) * 10000;
            var list = new List<LovePlusMeishiPaletteEntry>(count);
            for (var i = 0; i < count; i++)
            {
                var off = 4 + i * 20;
                var page = BitConverter.ToInt32(bytes, off);
                var localIdx = BitConverter.ToInt32(bytes, off + 4);
                var scale = Math.Clamp(BitConverter.ToInt32(bytes, off + 8), 25, 100);
                var px = BitConverter.ToInt32(bytes, off + 12);
                var py = BitConverter.ToInt32(bytes, off + 16);

                var sealKey = ResolvePaletteLocalIndexToSealKey(categoryTab, girlBase, localIdx);
                list.Add(new LovePlusMeishiPaletteEntry(categoryTab, page, sealKey, scale, px, py));
            }
            return list;
        }

        private static int ResolvePaletteLocalIndexToSealKey(int categoryTab, int girlBase, int localIndex)
        {
            return categoryTab switch
            {
                0 => Math.Max(0, localIndex),             // T: 0..4 profile plates, 5..97 Seal_T000..T092
                1 => 1000 + Math.Max(0, localIndex),      // P: 1000..1111
                2 => girlBase + 2000 + Math.Max(0, localIndex), // C: 2000..2035 (+girlBase)
                3 => girlBase + 3000 + Math.Max(0, localIndex), // H: 3000..3115 (+girlBase)
                4 => girlBase + 4000 + Math.Max(0, localIndex), // A: 4000..4007 (+girlBase)
                _ => localIndex,
            };
        }

        private static Dictionary<int, LovePlusMeishiStickerSize> BuildFallbackStickerSizeTable()
        {
            var map = new Dictionary<int, LovePlusMeishiStickerSize>(560);
            for (var k = 0; k <= 4; k++)
                map[k] = new LovePlusMeishiStickerSize(k, 156, 38, true, string.Empty);
            for (var t = 0; t <= 92; t++)
            {
                var key = 5 + t;
                map[key] = new LovePlusMeishiStickerSize(key, 160, 64, false, ResolveStickerImageSubpath(key));
            }
            for (var p = 0; p <= 111; p++)
            {
                var key = 1000 + p;
                map[key] = new LovePlusMeishiStickerSize(key, 128, 128, false, ResolveStickerImageSubpath(key));
            }
            for (var g = 0; g < 3; g++)
            {
                var gBase = g * 10000;
                for (var c = 0; c <= 35; c++)
                {
                    var key = gBase + 2000 + c;
                    map[key] = new LovePlusMeishiStickerSize(key, 128, 128, false, ResolveStickerImageSubpath(key));
                }
                for (var h = 0; h <= 53; h++)
                {
                    var key = gBase + 3000 + h;
                    map[key] = new LovePlusMeishiStickerSize(key, 128, 160, false, ResolveStickerImageSubpath(key));
                }
                for (var h = 100; h <= 115; h++)
                {
                    var key = gBase + 3000 + h;
                    map[key] = new LovePlusMeishiStickerSize(key, 128, 160, false, ResolveStickerImageSubpath(key));
                }
                for (var a = 0; a <= 7; a++)
                {
                    var key = gBase + 4000 + a;
                    map[key] = new LovePlusMeishiStickerSize(key, 128, 128, false, ResolveStickerImageSubpath(key));
                }
            }
            return map;
        }

        private static List<LovePlusMeishiPaletteEntry> BuildFallbackPalette(int girlId)
        {
            var gBase = Math.Clamp(girlId, 0, 2) * 10000;
            var list = new List<LovePlusMeishiPaletteEntry>();
            for (var k = 0; k <= 4; k++)
                list.Add(new LovePlusMeishiPaletteEntry(0, 0, k, 100, 0, 0));
            for (var t = 0; t <= 92; t++)
            {
                list.Add(new LovePlusMeishiPaletteEntry(0, 1 + t / 4, 5 + t, 75, 0, 48));
                list.Add(new LovePlusMeishiPaletteEntry(0, 1 + t / 4, 5 + t, 50, 0, -56));
            }
            for (var p = 0; p <= 111; p++)
            {
                list.Add(new LovePlusMeishiPaletteEntry(1, p / 4, 1000 + p, 75, 0, 48));
                list.Add(new LovePlusMeishiPaletteEntry(1, p / 4, 1000 + p, 50, 0, -56));
            }
            for (var c = 0; c <= 35; c++)
            {
                list.Add(new LovePlusMeishiPaletteEntry(2, c / 4, gBase + 2000 + c, 75, 0, 48));
                list.Add(new LovePlusMeishiPaletteEntry(2, c / 4, gBase + 2000 + c, 50, 0, -56));
            }
            for (var h = 0; h <= 53; h++)
            {
                list.Add(new LovePlusMeishiPaletteEntry(3, h / 4, gBase + 3000 + h, 75, 0, 48));
                list.Add(new LovePlusMeishiPaletteEntry(3, h / 4, gBase + 3000 + h, 50, 0, -56));
            }
            for (var a = 0; a <= 7; a++)
            {
                list.Add(new LovePlusMeishiPaletteEntry(4, a / 4, gBase + 4000 + a, 75, 0, 48));
                list.Add(new LovePlusMeishiPaletteEntry(4, a / 4, gBase + 4000 + a, 50, 0, -56));
            }
            return list;
        }
    }
}
