// Original4238a8 tables7abaf4/7abb30, recovered by LovePlusLoverClothingNative.
namespace LovePlus.Scenario
{
    internal static class LovePlusLoverClothingSelection
    {
        private static readonly byte[] Shared = { 0, 0, 0, 56, 51, 51, 160, 137, 81, 188, 150, 58, 170, 137, 119, 122, 94, 73, 104, 104, 104, 53, 53, 53, 76, 51, 43, 53, 15, 15, 99, 12, 5, 56, 0, 0, 81, 71, 51, 30, 20, 7, 216, 51, 91, 28, 94, 173, 28, 153, 86, 153, 63, 216, 216, 114, 51, 22, 79, 79 };
        private static readonly byte[] Girls = { 38, 38, 41, 38, 38, 51, 76, 51, 43 };
        private static readonly sbyte[] Hair = { 2, 0, 1 };
        private static readonly sbyte[] Styles = { 1, 2, 0, 1, 1, 2, 2, 2, 0, 2, 0, 2 };
        public static sbyte DefaultHair(uint girl) => Hair[girl];
        public static sbyte InitialStyle(uint girl, uint personality) => Styles[girl * 4 + personality];
        public static byte[] Decode(uint kind, uint girl)
        {
            if (kind >= 20 || kind == 0 && girl >= 3) return new byte[3];
            var table = kind == 0 ? Girls : Shared;
            var offset = (int)(kind == 0 ? girl : kind) * 3;
            return new[] { table[offset], table[offset + 1], table[offset + 2] };
        }
    }
}
