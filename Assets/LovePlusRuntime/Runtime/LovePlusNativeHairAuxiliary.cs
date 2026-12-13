using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>0x72c5b0 hair ribbon/scrunchie tex_change auxiliary packages
    /// keyed by tied hairstyle selector (431..465) and GeneratedItems[0..2].</summary>
    public static class LovePlusNativeHairAuxiliary
    {
        private static readonly HashSet<int> VariantOneItems = new HashSet<int>
        {
            298, 301, 304, 307, 310, 313, 316, 319, 322
        };

        private static readonly HashSet<int> VariantTwoItems = new HashSet<int>
        {
            299, 302, 305, 308, 311, 314, 317, 320, 323
        };

        // Verified against code.bin 0x72c5b0 via Unicorn and NativeMaterialState.json.
        private static readonly Dictionary<uint, (int Variant1Package, int Variant2Package)> PackagesByHair =
            new Dictionary<uint, (int, int)>
            {
                { 431u, (257, 259) },
                { 432u, (260, 262) },
                { 433u, (263, 265) },
                { 435u, (280, 282) },
                { 436u, (283, 285) },
                { 437u, (286, 288) },
                { 439u, (303, 305) },
                { 440u, (306, 308) },
                { 441u, (309, 311) },
                { 443u, (1532, 1533) },
                { 444u, (1535, 1536) },
                { 445u, (1538, 1539) },
                { 447u, (1555, 1556) },
                { 448u, (1558, 1559) },
                { 449u, (1561, 1562) },
                { 451u, (1576, 1577) },
                { 452u, (1579, 1580) },
                { 453u, (1582, 1583) },
                { 455u, (915, 917) },
                { 456u, (918, 920) },
                { 457u, (921, 923) },
                { 459u, (938, 940) },
                { 460u, (941, 943) },
                { 461u, (944, 946) },
                { 463u, (961, 963) },
                { 464u, (964, 966) },
                { 465u, (967, 969) }
            };

        public static int ResolveVariantIndex(IEnumerable<uint> generatedItems)
        {
            if (generatedItems == null) return 0;
            var checkedSlots = 0;
            foreach (var item in generatedItems)
            {
                if (checkedSlots >= 3) break;
                checkedSlots++;
                var signed = unchecked((int)item);
                if (VariantOneItems.Contains(signed)) return 1;
                if (VariantTwoItems.Contains(signed)) return 2;
            }
            return 0;
        }

        public static int ResolveVariantIndex(int[] generatedItems)
        {
            if (generatedItems == null) return 0;
            var limit = generatedItems.Length < 3 ? generatedItems.Length : 3;
            for (var index = 0; index < limit; index++)
            {
                var item = generatedItems[index];
                if (VariantOneItems.Contains(item)) return 1;
                if (VariantTwoItems.Contains(item)) return 2;
            }
            return 0;
        }

        public static bool TryResolvePackage(
            uint hairSelector,
            IEnumerable<uint> generatedItems,
            out int physicalPackage) =>
            TryResolvePackage(hairSelector, ResolveVariantIndex(generatedItems), out physicalPackage);

        public static bool TryResolvePackage(
            uint hairSelector,
            int[] generatedItems,
            out int physicalPackage) =>
            TryResolvePackage(hairSelector, ResolveVariantIndex(generatedItems), out physicalPackage);

        private static bool TryResolvePackage(
            uint hairSelector,
            int variantIndex,
            out int physicalPackage)
        {
            if (variantIndex != 0 && PackagesByHair.TryGetValue(hairSelector, out var pair))
            {
                physicalPackage = variantIndex == 1 ? pair.Variant1Package : pair.Variant2Package;
                return true;
            }
            physicalPackage = -1;
            return false;
        }
    }
}
