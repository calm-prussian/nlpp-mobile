using System;

namespace LovePlus.Scenario
{
    /// <summary>
    /// Resolves the LovePlus Mode info-plate status text used by
    /// FUN_001f41c0/FUN_001f4494. Text remains owned by the localized
    /// TextResource workbook; this class only preserves the recovered command
    /// selector table and repairs known private-use placeholders emitted when
    /// the Chinese patch's extended font lookup is unavailable to Unity.
    /// </summary>
    public sealed class LovePlusLpmStatusTextCatalog
    {
        public const ushort TextResourceCategory = 0x4000;
        public const int TextItemCount = 51;
        public const int DefaultItem = 0;
        public const int SchoolStudyItem = 42;
        public const int ClubActivityItem = 38;
        public const int PartTimeWorkItem = 40;
        public const int GoingOutItem = 49;

        private readonly LovePlusFriendMailTextCatalog textResource;

        private LovePlusLpmStatusTextCatalog(
            LovePlusFriendMailTextCatalog textResource)
        {
            this.textResource = textResource ??
                throw new ArgumentNullException(nameof(textResource));
        }

        public static LovePlusLpmStatusTextCatalog LoadFromResources() =>
            new LovePlusLpmStatusTextCatalog(
                LovePlusFriendMailTextCatalog.LoadFromResources());

        public string ResolveItem(int textItem)
        {
            if (textItem < 0 || textItem >= TextItemCount)
            {
                throw new ArgumentOutOfRangeException(nameof(textItem));
            }
            return RepairLocalizedPrivateUseText(
                textItem,
                textResource.Resolve(TextResourceCategory, textItem));
        }

        public bool TryResolveCommandSelector(uint selector, out string text)
        {
            if (!TryMapCommandSelector(selector, out var textItem))
            {
                text = null;
                return false;
            }
            text = ResolveItem(textItem);
            return true;
        }

        /// <summary>
        /// Exact 35-row table at code.bin runtime address 0x007d640a
        /// (file offset 0x006d640a). Unknown selectors leave the current text
        /// unchanged in the original handler.
        /// </summary>
        public static bool TryMapCommandSelector(uint selector, out int textItem)
        {
            switch (selector)
            {
                case 2:
                case 3:
                    textItem = 1;
                    return true;
                case 5:
                    textItem = 2;
                    return true;
                case 6:
                case 11:
                case 12:
                    textItem = 3;
                    return true;
                case 19:
                case 20:
                    textItem = 4;
                    return true;
                case 32:
                    textItem = 5;
                    return true;
                case 35:
                    textItem = 6;
                    return true;
                case 36:
                    textItem = 7;
                    return true;
                case 38:
                    textItem = 8;
                    return true;
                case 39:
                    textItem = 9;
                    return true;
                case 46:
                    textItem = 10;
                    return true;
                case 47:
                    textItem = 11;
                    return true;
                case 48:
                case 49:
                case 50:
                case 51:
                    textItem = 12;
                    return true;
                case 52:
                case 53:
                    textItem = 13;
                    return true;
                case 54:
                    textItem = 14;
                    return true;
                case 55:
                    textItem = 15;
                    return true;
                case 56:
                    textItem = 16;
                    return true;
                case 57:
                case 60:
                    textItem = 17;
                    return true;
                case 58:
                case 59:
                    textItem = 18;
                    return true;
                case 61:
                    textItem = 19;
                    return true;
                case 62:
                    textItem = 20;
                    return true;
                case 66:
                    textItem = 21;
                    return true;
                case 67:
                case 68:
                    textItem = 22;
                    return true;
                case 69:
                    textItem = 23;
                    return true;
                case 71:
                    textItem = 24;
                    return true;
                default:
                    textItem = -1;
                    return false;
            }
        }

        private static string RepairLocalizedPrivateUseText(
            int textItem,
            string localized)
        {
            if (!ContainsPrivateUseCharacter(localized))
            {
                return localized;
            }

            // These values are the Chinese patch's own translations. The patch
            // replaces the corresponding font slots, but its distributed XLSX
            // has no Unicode mapping for those extended glyphs and therefore
            // exports them as U+E000..U+E6B6 placeholders.
            switch (textItem)
            {
                case 7:
                    return "用餐中";
                case 12:
                    return "工作中";
                case 19:
                    return "看电视";
                case 20:
                    return "听音乐";
                case 23:
                    return "美容拉伸";
                case 24:
                    return "弹琴练习";
                case 30:
                    return "第1节课";
                case 32:
                    return "第2节课";
                case 33:
                    return "第3节课";
                case 34:
                    return "第4节课";
                case 36:
                    return "第5节课";
                case 37:
                    return "第6节课";
                case 38:
                    return "社团活动中";
                case 39:
                    return "委员会中";
                case SchoolStudyItem:
                    return "学习中";
                default:
                    throw new FormatException(
                        $"Localized LPM status item {textItem} contains an unknown " +
                        "private-use character.");
            }
        }

        private static bool ContainsPrivateUseCharacter(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return false;
            }
            foreach (var character in value)
            {
                if (character >= '\ue000' && character <= '\uf8ff')
                {
                    return true;
                }
            }
            return false;
        }
    }
}
