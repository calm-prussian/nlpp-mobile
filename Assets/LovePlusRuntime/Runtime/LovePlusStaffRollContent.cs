using System;
using System.Text;

namespace LovePlus.Scenario
{
    public static partial class LovePlusStaffRollContent
    {
        public const int CaptionCount = 28;
        public const int TravelCaptionCount = 30;
        public const int ScrollPageCount = 38;
        public const int ScrollRowsPerPage = 16;

        public static string Caption(int girl, int page, Func<ushort, int, string> resolve)
        {
            if ((uint)girl >= 3) throw new ArgumentOutOfRangeException(nameof(girl));
            if ((uint)page >= CaptionCount) throw new ArgumentOutOfRangeException(nameof(page));

            var pair = (girl * CaptionCount + page) * 2;
            var first = CaptionPairs[pair];
            var last = CaptionPairs[pair + 1];
            return Lines(0x2301, first, Math.Max(first, last) + 1, resolve);
        }

        public static string TravelCaption(int girl, int page, Func<ushort, int, string> resolve)
        {
            if ((uint)girl >= 3) throw new ArgumentOutOfRangeException(nameof(girl));
            if ((uint)page >= TravelCaptionCount) throw new ArgumentOutOfRangeException(nameof(page));
            var pair = (girl * TravelCaptionCount + page) * 2;
            var first = TravelCaptionPairs[pair];
            var last = TravelCaptionPairs[pair + 1];
            var caption = Lines(0x2400, first, Math.Max(first, last) + 1, resolve);
            // 3b672c returns no replacement when the 450-byte copy cannot fit.
            return Encoding.UTF8.GetByteCount(caption) < 450 ? caption : null;
        }

        public static (string center, string left, string right) ScrollPage(
            int page, Func<ushort, int, string> resolve)
        {
            var rows = ScrollRows(page, resolve);
            var pairedPage = page >= 16 && page < 30;
            var center = !pairedPage || Array.Exists(rows, row => row.center != null)
                ? string.Join("\n", Array.ConvertAll(rows, row => row.center)) : "";
            var hasColumns = Array.Exists(rows, row => row.left != null);
            return (center,
                hasColumns ? string.Join("\n", Array.ConvertAll(rows, row => row.left)) : "",
                hasColumns ? string.Join("\n", Array.ConvertAll(rows, row => row.right)) : "");
        }

        // Localized names may contain line breaks. Return authored rows before
        // joining them so the portrait renderer can keep columns aligned.
        public static (string center, string left, string right)[] ScrollRows(
            int page, Func<ushort, int, string> resolve)
        {
            if ((uint)page >= ScrollPageCount) throw new ArgumentOutOfRangeException(nameof(page));
            var (start, end) = page switch
            {
                < 16 => (page * ScrollRowsPerPage, (page + 1) * ScrollRowsPerPage),
                < 30 => ((page - 16) * ScrollRowsPerPage, Math.Min(220, (page - 15) * ScrollRowsPerPage)),
                30 => (577, 593),
                31 => (593, 609),
                32 => (609, 612),
                33 => (612, 615),
                _ => (0, 0)
            };
            var rows = new (string center, string left, string right)[end - start];
            var pairedPage = page >= 16 && page < 30;
            for (var row = start; row < end; row++)
            {
                if (!pairedPage)
                {
                    rows[row - start].center = resolve(0x2300, row);
                    continue;
                }
                var primary = resolve(0x2300, ScrollPairs[row * 2]);
                if (primary.Length == 0) continue;
                var secondary = ScrollPairs[row * 2 + 1];
                rows[row - start] = secondary < 0 ? (primary, null, null)
                    : (null, primary, resolve(0x2300, secondary));
            }
            return rows;
        }

        private static string Lines(ushort category, int start, int end, Func<ushort, int, string> resolve)
        {
            var text = new StringBuilder();
            for (var index = start; index < end; index++)
            {
                if (index != start) text.Append('\n');
                text.Append(resolve(category, index));
            }
            return text.ToString();
        }
    }
}
