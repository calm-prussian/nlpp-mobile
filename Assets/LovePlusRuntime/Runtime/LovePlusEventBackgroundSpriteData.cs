using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>
    /// Receives the original EventBgSpriteProcess lifecycle selected by native
    /// commands 71–74 and 969.
    /// </summary>
    public interface IScenarioEventBackgroundSpriteSink
    {
        void StartEventBackgroundSprite(uint selector);
        void EndEventBackgroundSprite();
    }

    /// <summary>
    /// One entry from the 58-element EventBgSpriteProcess resource table at
    /// code.bin 0x007a3b00. Resource IDs belong to group 0x14f7.
    /// </summary>
    public sealed class LovePlusEventBackgroundSpriteEntry
    {
        public uint Selector { get; }
        public uint ResourceId { get; }
        public int DescriptorIndex { get; }
        public string Asset { get; }

        internal LovePlusEventBackgroundSpriteEntry(
            uint selector,
            int descriptorIndex,
            string asset)
        {
            Selector = selector;
            DescriptorIndex = descriptorIndex;
            ResourceId = 0x14f70000u | checked((uint)descriptorIndex);
            Asset = asset;
        }
    }

    /// <summary>
    /// Recovered selector-to-TEXI projection used by startEventBgSprite.
    /// The table order is deliberately not the package's descriptor order.
    /// </summary>
    public static class LovePlusEventBackgroundSpriteData
    {
        private static readonly int[] DescriptorBySelector =
        {
            1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12,
            49, 50,
            13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26,
            51, 52, 53, 54,
            27, 28, 29, 30, 31, 32, 33, 34, 35, 36, 37, 38,
            55, 56, 57, 58,
            39, 40, 41, 42, 43, 44, 45, 46, 47, 48,
        };

        private static readonly string[] AssetByDescriptor =
        {
            null,
            "rgba8_evg_001", "rgba8_evg_002", "rgba8_evg_003",
            "rgba8_evg_004", "rgba8_evg_005", "rgba8_evg_006",
            "rgba8_evg_011", "rgba8_evg_012", "rgba8_evg_013",
            "rgba8_evg_014", "rgba8_evg_015", "rgba8_evg_016",
            "rgba8_evg_101", "rgba8_evg_102", "rgba8_evg_103",
            "rgba8_evg_104", "rgba8_evg_105", "rgba8_evg_106",
            "rgba8_evg_107", "rgba8_evg_111", "rgba8_evg_112",
            "rgba8_evg_113", "rgba8_evg_114", "rgba8_evg_115",
            "rgba8_evg_116", "rgba8_evg_117",
            "rgba8_evg_201", "rgba8_evg_202", "rgba8_evg_203",
            "rgba8_evg_204", "rgba8_evg_205", "rgba8_evg_206",
            "rgba8_evg_211", "rgba8_evg_212", "rgba8_evg_213",
            "rgba8_evg_214", "rgba8_evg_215", "rgba8_evg_216",
            "rgba8_evg_300", "rgba8_evg_301", "rgba8_evg_302",
            "rgba8_evg_303", "rgba8_evg_304", "rgba8_evg_305",
            "rgba8_evg_306", "rgba8_evg_307", "rgba8_evg_308",
            "rgba8_evg_309", "rgba8_evg_310", "rgba8_evg_311",
            "rgba8_evg_312", "rgba8_evg_313", "rgba8_evg_314",
            "rgba8_evg_315", "rgba8_evg_316", "rgba8_evg_317",
            "rgba8_evg_318", "rgba8_evg_319",
        };

        private static readonly LovePlusEventBackgroundSpriteEntry[] entries =
            BuildEntries();

        public static IReadOnlyList<LovePlusEventBackgroundSpriteEntry> Entries =>
            entries;

        public static bool TryResolve(
            uint selector,
            out LovePlusEventBackgroundSpriteEntry entry)
        {
            if (selector >= entries.Length)
            {
                entry = null;
                return false;
            }
            entry = entries[selector];
            return true;
        }

        private static LovePlusEventBackgroundSpriteEntry[] BuildEntries()
        {
            var result = new LovePlusEventBackgroundSpriteEntry[
                DescriptorBySelector.Length];
            for (var selector = 0; selector < result.Length; selector++)
            {
                var descriptor = DescriptorBySelector[selector];
                result[selector] = new LovePlusEventBackgroundSpriteEntry(
                    checked((uint)selector),
                    descriptor,
                    AssetByDescriptor[descriptor]);
            }
            return result;
        }
    }
}
