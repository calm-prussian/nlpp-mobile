using System;

namespace LovePlus.Scenario
{
    /// <summary>
    /// Resolves the location caption associated with an original background id.
    /// code.bin FUN_00364468 routes these ids through TextResource category
    /// 0x0303; the arithmetic below mirrors that routine and its range helpers.
    /// </summary>
    public sealed class LovePlusBackgroundSceneNameCatalog
    {
        public const ushort TextResourceCategory = 0x0303;
        public const int TextItemCount = 1305;

        private readonly LovePlusFriendMailTextCatalog textResource;

        private LovePlusBackgroundSceneNameCatalog(
            LovePlusFriendMailTextCatalog textResource)
        {
            this.textResource = textResource ??
                throw new ArgumentNullException(nameof(textResource));
        }

        public static LovePlusBackgroundSceneNameCatalog LoadFromResources() =>
            new LovePlusBackgroundSceneNameCatalog(
                LovePlusFriendMailTextCatalog.LoadFromResources());

        public bool TryResolve(uint backgroundId, out string sceneName)
        {
            if (!TryMapBackgroundId(backgroundId, out var textItem))
            {
                sceneName = null;
                return false;
            }

            sceneName = textResource.Resolve(TextResourceCategory, textItem);
            return !string.IsNullOrWhiteSpace(sceneName);
        }

        /// <summary>
        /// Main backgrounds 10001..11103 use id-10000. Special background
        /// families use the offsets recovered from FUN_00364468. The final
        /// item-count check matches FUN_006c0e7c's category bound.
        /// </summary>
        public static bool TryMapBackgroundId(uint backgroundId, out int textItem)
        {
            long candidate;
            if (backgroundId >= 10001u && backgroundId <= 11103u)
            {
                candidate = backgroundId - 10000u;
            }
            else if (backgroundId >= 20000u && backgroundId <= 20196u)
            {
                candidate = backgroundId - 18896u;
            }
            else if (backgroundId >= 25000u && backgroundId <= 25005u)
            {
                candidate = backgroundId - 23699u;
            }
            else if (backgroundId == 30000u)
            {
                candidate = backgroundId - 28699u;
            }
            else
            {
                textItem = -1;
                return false;
            }

            if (candidate < 0 || candidate >= TextItemCount)
            {
                textItem = -1;
                return false;
            }
            textItem = checked((int)candidate);
            return true;
        }
    }
}
