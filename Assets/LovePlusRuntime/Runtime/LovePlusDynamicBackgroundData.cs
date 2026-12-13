using System;
using System.Linq;
using LovePlus.Models;

namespace LovePlus.Scenario
{
    /// <summary>
    /// Portable composition data for the recovered three-part moving street
    /// used by the recovered generated backgrounds. The original scene keeps
    /// three consecutive road sections around the camera and recycles them
    /// while walking.
    /// </summary>
    public sealed class LovePlusDynamicBackgroundScene
    {
        internal LovePlusDynamicBackgroundScene(
            uint backgroundId,
            uint contextMask,
            int variantIndex,
            string package,
            string assetPrefix,
            LovePlusNativeNonHeadData.Background native)
        {
            BackgroundId = backgroundId;
            ContextMask = contextMask;
            VariantIndex = variantIndex;
            Package = package;
            AssetPrefix = assetPrefix;
            Native = native;
        }

        public uint BackgroundId { get; }
        public uint ContextMask { get; }
        public int VariantIndex { get; }
        public string Package { get; }
        public string AssetPrefix { get; }
        public LovePlusNativeNonHeadData.Background Native { get; }

        public string AssetId(string component) =>
            $"{Package}/{AssetPrefix}_{component}";

        public string ContentFileId(string component) =>
            $"dynamic-{Package}-{AssetPrefix}_{component}.glb";
    }

    public static class LovePlusDynamicBackgroundResolver
    {
        public const string ContentPackageId = "dynamic-backgrounds";
        public const uint MovingStreetBackgroundId = 11078u;
        public static uint LastRecoveredMovingStreetBackgroundId =>
            LovePlusNativeNonHeadData.Database.background_scenes
                .Where(scene => scene.background_id <= 11093u).Max(scene => scene.background_id);

        public static bool TryResolve(
            uint backgroundId,
            uint contextMask,
            out LovePlusDynamicBackgroundScene scene)
        {
            var native = LovePlusNativeNonHeadData.Database.background_scenes
                .FirstOrDefault(row => row.background_id == backgroundId) ??
                LovePlusStationaryBackgroundData.Rooms.FirstOrDefault(row => row.background_id == backgroundId) ??
                (LovePlusStationaryBackgroundData.School.background_id == backgroundId
                    ? LovePlusStationaryBackgroundData.School
                    : null);
            if (native == null)
            {
                scene = null;
                return false;
            }

            var path = native.models.First(model => !string.IsNullOrEmpty(model)).Split('/');
            var prefix = path[1].Substring(0, path[1].LastIndexOf('_'));
            scene = new LovePlusDynamicBackgroundScene(
                backgroundId,
                contextMask,
                native.scene_type >= 300 ? native.scene_type - 300 : native.scene_type,
                path[0],
                prefix,
                native);
            return true;
        }
    }
}
