using System;

namespace LovePlus.Scenario
{
    /// <summary>
    /// Native 0x3f73a8 -> 0x3eb370 -> 0x23caec subcharacter 2D FaceWindow selector catalog.
    /// Maps raw script selectors 1..56 directly to archive 0x102d (Package_04131/sc_*.png),
    /// and resolves dynamic selectors 57..72 (0x39..0x48) via DAT_007e311c using season
    /// (0x424140), Rinko flag 0x02000019, and Nene flag 0x03000016.
    /// </summary>
    public static class LovePlusFaceWindowCatalog
    {
        public const int DirectCount = 56;
        public const int DynamicFirstSelector = 57;
        public const int DynamicLastSelector = 72;

        // 1-indexed (index 0 is empty / hidden): archive 0x102d0001..0x102d0038 -> Package_04131.
        private static readonly string[] DirectArtworks =
        {
            null,
            "Package_04131/sc_00_a.png",
            "Package_04131/sc_00_b.png",
            "Package_04131/sc_01_a.png",
            "Package_04131/sc_01_b.png",
            "Package_04131/sc_02_a.png",
            "Package_04131/sc_02_b.png",
            "Package_04131/sc_02_c.png",
            "Package_04131/sc_02_d.png",
            "Package_04131/sc_03_a.png",
            "Package_04131/sc_03_b.png",
            "Package_04131/sc_04_a.png",
            "Package_04131/sc_04_b.png",
            "Package_04131/sc_04_c.png",
            "Package_04131/sc_04_d.png",
            "Package_04131/sc_05_a.png",
            "Package_04131/sc_06_a.png",
            "Package_04131/sc_06_b.png",
            "Package_04131/sc_07_a.png",
            "Package_04131/sc_07_b.png",
            "Package_04131/sc_07_c.png",
            "Package_04131/sc_08_a.png",
            "Package_04131/sc_08_b.png",
            "Package_04131/sc_08_c.png",
            "Package_04131/sc_09_a.png",
            "Package_04131/sc_09_b.png",
            "Package_04131/sc_10_a.png",
            "Package_04131/sc_10_b.png",
            "Package_04131/sc_11_a.png",
            "Package_04131/sc_11_b.png",
            "Package_04131/sc_12_a.png",
            "Package_04131/sc_12_b.png",
            "Package_04131/sc_13_a.png",
            "Package_04131/sc_13_b.png",
            "Package_04131/sc_13_c.png",
            "Package_04131/sc_13_d.png",
            "Package_04131/sc_13_e.png",
            "Package_04131/sc_13_f.png",
            "Package_04131/sc_14_a.png",
            "Package_04131/sc_15_a.png",
            "Package_04131/sc_15_b.png",
            "Package_04131/sc_15_c.png",
            "Package_04131/sc_15_d.png",
            "Package_04131/sc_15_e.png",
            "Package_04131/sc_15_f.png",
            "Package_04131/sc_16_a.png",
            "Package_04131/sc_17_a.png",
            "Package_04131/sc_17_b.png",
            "Package_04131/sc_18_a.png",
            "Package_04131/sc_19_a.png",
            "Package_04131/sc_19_b.png",
            "Package_04131/sc_20_a.png",
            "Package_04131/sc_20_b.png",
            "Package_04131/sc_21_a.png",
            "Package_04131/sc_21_b.png",
            "Package_04131/sc_22_a.png",
            "Package_04131/sc_22_b.png",
        };

        // DAT_007e311c: 16 rows (selectors 57..72) x 4 variant columns.
        private static readonly uint[,] DynamicVariants =
        {
            { 2, 1, 0, 0 },     // 57 (0x39)
            { 6, 5, 0, 0 },     // 58 (0x3a)
            { 12, 11, 0, 0 },   // 59 (0x3b)
            { 20, 19, 0, 0 },   // 60 (0x3c)
            { 23, 22, 0, 0 },   // 61 (0x3d)
            { 25, 24, 0, 0 },   // 62 (0x3e)
            { 27, 26, 0, 0 },   // 63 (0x3f)
            { 29, 28, 0, 0 },   // 64 (0x40)
            { 31, 30, 0, 0 },   // 65 (0x41)
            { 33, 32, 0, 0 },   // 66 (0x42)
            { 34, 35, 36, 37 }, // 67 (0x43) -> Rinko flag 0x02000019 (0..3)
            { 40, 39, 0, 0 },   // 68 (0x44)
            { 41, 42, 43, 44 }, // 69 (0x45) -> Rinko flag 0x02000019 (0..3)
            { 49, 50, 0, 0 },   // 70 (0x46) -> Nene flag 0x03000016 (0..1)
            { 51, 52, 0, 0 },   // 71 (0x47) -> Nene flag 0x03000016 (0..1)
            { 54, 53, 0, 0 },   // 72 (0x48)
        };

        // Native 0x424140: June..September returns 0 (summer uniform); other months return nonzero (1 or 2).
        public static int ComputeSeason(int month, bool isReplay = false)
        {
            if (month >= 6 && month <= 9) return 0;
            if (!isReplay && (month < 4 || month > 10)) return 2;
            return 1;
        }

        public static uint ResolveDirectIndex(
            uint rawSelector,
            int season = 1,
            uint flag02000019 = 0,
            uint flag03000016 = 0)
        {
            if (rawSelector >= DynamicFirstSelector && rawSelector <= DynamicLastSelector)
            {
                var row = (int)(rawSelector - DynamicFirstSelector);
                int col;
                switch (row)
                {
                    case 10: // 67 (0x43)
                    case 12: // 69 (0x45)
                        col = flag02000019 >= 1 && flag02000019 <= 3 ? (int)flag02000019 : 0;
                        break;
                    case 13: // 70 (0x46)
                    case 14: // 71 (0x47)
                        col = flag03000016 == 1 ? 1 : 0;
                        break;
                    default:
                        col = season == 0 ? 0 : 1;
                        break;
                }
                rawSelector = DynamicVariants[row, col];
            }
            return rawSelector <= DirectCount ? rawSelector : 0u;
        }

        public static string ResolveArtworkPath(
            uint rawSelector,
            int season = 1,
            uint flag02000019 = 0,
            uint flag03000016 = 0)
        {
            var index = ResolveDirectIndex(rawSelector, season, flag02000019, flag03000016);
            return index >= 1 && index <= DirectCount ? DirectArtworks[index] : null;
        }
    }
}
