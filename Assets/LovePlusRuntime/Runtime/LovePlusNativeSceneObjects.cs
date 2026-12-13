using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Rendering;

namespace LovePlus.Models
{
    public static partial class LovePlusNativeSceneObjects
    {
        private static readonly Regex MaterialSlot = new Regex(@"(?:^|::)material_(\d+)");

        public const float DefaultFrontCoverageDepthMeters = 0.709f;

        // Conservative front-edge Z depth (meters from rear edge Z=0.20m) across portrait viewport width
        // (|x| <= 0.22m), accounting for curved front contours (table_000/001/042/043) so bottom corners stay covered.
        private static readonly Dictionary<string, float> FrontCoverageDepths = new Dictionary<string, float>
        {
            { "Package_02514/table_000__table_000_00", 0.709f },
            { "Package_02514/table_001__table_001_00", 0.914f },
            { "Package_02514/table_002__table_002_00", 0.949f },
            { "Package_02514/table_003__table_003_00", 0.795f },
            { "Package_02514/table_004__table_004_00", 0.842f },
            { "Package_02514/table_005__table_005_00", 0.931f },
            { "Package_02514/table_006__table_006_00", 0.880f },
            { "Package_02514/table_007__table_007_00", 1.045f },
            { "Package_02514/table_008__table_008_00", 0.714f },
            { "Package_02514/table_009__table_009_00", 1.154f },
            { "Package_02514/table_010__table_010_00", 1.154f },
            { "Package_02514/table_011__table_011_00", 1.154f },
            { "Package_02514/table_012__table_012_00", 1.045f },
            { "Package_02514/table_014__table_014_00", 1.045f },
            { "Package_02514/table_015__table_015_00", 1.045f },
            { "Package_02514/table_016__table_016_00", 1.045f },
            { "Package_02514/table_028_00__table_028_00", 1.045f },
            { "Package_02514/table_029_00__table_029_00", 1.082f },
            { "Package_02514/table_030_00__table_030_00", 1.045f },
            { "Package_02514/table_031_00__table_031_00", 0.953f },
            { "Package_02514/table_032_00__table_032_00", 1.051f },
            { "Package_02514/table_033_00__table_033_00", 1.044f },
            { "Package_02514/table_034_00__table_034_00", 1.048f },
            { "Package_02514/table_035_00__table_035_00", 1.200f },
            { "Package_02514/table_036_00__table_036_00", 1.048f },
            { "Package_02514/table_037_00__table_037_00", 1.052f },
            { "Package_02514/table_038_00__table_038_00", 1.145f },
            { "Package_02514/table_039_00__table_039_00", 1.044f },
            { "Package_02514/table_040_00__table_040_00", 1.041f },
            { "Package_02514/table_041_00__table_041_00", 1.043f },
            { "Package_02514/table_042_00__table_042_00", 0.984f },
            { "Package_02514/table_043_00__table_043_00", 0.994f },
            { "Package_02514/table_044_00__table_044_00", 1.056f },
            { "Package_02514/table_045_00__table_045_00", 1.049f },
            { "Package_02514/table_046_00__table_046_00", 1.048f },
        };

        public static string BackgroundModel(uint backgroundId) =>
            BackgroundModels.TryGetValue(backgroundId, out var model) ? model : null;

        public static float FrontCoverageDepthMeters(string model) =>
            model != null && FrontCoverageDepths.TryGetValue(model, out var depth)
                ? depth
                : DefaultFrontCoverageDepthMeters;

        public static float ShadowOffsetCentimeters(int girl) => ShadowOffsets[girl];

        // Native 0x5bd7e8 / 0x5ba024 / 0x5b8708: DAT_0079d690[girl] - 80.911 cm.
        // Shared body MOTs animate bone 12 (hip) in Manaka's 80.911 cm frame; Rinko (-5.246 cm)
        // and Nene (+2.046 cm) shift the model root Y so feet contact y = 0 and camera framing matches 3DS.
        public static float CharacterHeightOffsetMeters(int storyGirl) => storyGirl switch
        {
            1 => (75.665f - 80.911f) * 0.01f,
            2 => (82.957f - 80.911f) * 0.01f,
            _ => 0f
        };

        public static bool AllowsShadow(uint motion) => Array.BinarySearch(ShadowHiddenMotions, motion) < 0;

        // 237eb4 selects effect slots, then 5b0de8 -> 235274 applies weather.
        public static bool HasCherryBlossoms(uint backgroundId, int weather) =>
            weather < 2 && Array.BinarySearch(CherryBlossomBackgrounds, backgroundId) >= 0;

        public static bool HasRedLeaves(uint backgroundId, int weather) =>
            weather < 2 && Array.BinarySearch(RedLeafBackgrounds, backgroundId) >= 0;

        public static bool HasGinkgoLeaves(uint backgroundId, int weather) =>
            weather < 2 && Array.BinarySearch(GinkgoBackgrounds, backgroundId) >= 0;

        public static bool HasFireflies(uint backgroundId) =>
            Array.BinarySearch(FireflyBackgrounds, backgroundId) >= 0;

        public static bool HasSunbeams(uint backgroundId, int weather) =>
            weather == 0 && Array.BinarySearch(SunbeamBackgrounds, backgroundId) >= 0;

        public static void ConfigureMaterials(LovePlusLoadedDebugModel model)
        {
            var slots = MaterialStates[model.Asset.Entry.id];
            var configured = new HashSet<Material>();
            foreach (var renderer in model.Renderers)
            foreach (var material in renderer.sharedMaterials)
            {
                if (material == null || !configured.Add(material)) continue;
                var match = MaterialSlot.Match(material.name);
                if (!match.Success) throw new InvalidOperationException("Missing native scene object material slot.");
                var slot = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
                var values = RegisterValues[slots[slot]];
                var registers = new Dictionary<int, uint>(RegisterAddresses.Length);
                for (var index = 0; index < RegisterAddresses.Length; index++)
                    registers.Add(RegisterAddresses[index], values[index]);
                LovePlusNativeMaterialState.ApplyRenderRegisters(material, registers);
                // Static props and actor shadows belong to scene9. Submit them
                // after the character pass clears scene8 depth, preserving STAT.
                material.renderQueue = (int)RenderQueue.Transparent;
            }
        }
    }
}
