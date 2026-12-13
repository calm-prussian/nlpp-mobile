using System;
using System.Collections.Generic;
using System.IO;

namespace LovePlus.Scenario
{
    /// <summary>Original556390 FEE candidates, including inclusive category end
    /// and predicate39's dependence on the number already accepted.</summary>
    public static class LovePlusLegacyJudgeSelection
    {
        private static readonly byte[] Categories = { 9, 2, 3, 4, 5, 1, 6, 7 };
        public static int Category(byte inputKind, byte action)
        {
            if (action >= 14 && action <= 26 || inputKind == 6) return 6;
            if (action >= 27 && action <= 32 || inputKind == 7) return 7;
            if (inputKind >= Categories.Length) throw new ArgumentOutOfRangeException(nameof(inputKind));
            return Categories[inputKind];
        }

        public static int[] Candidates(byte[] judge, ushort[] categories, byte inputKind,
            byte action, byte axis, byte rawRegion, byte conditionMode, LovePlusLegacyJudgeContext context)
        {
            if (judge == null || judge.Length % 48 != 0 || categories == null || categories.Length != 9)
                throw new InvalidDataException("Original normalized FEE rows and category counts are required.");
            if (context == null) throw new ArgumentNullException(nameof(context));
            var category = Category(inputKind, action);
            var start = 0;
            for (var index = 1; index < category; index++) start += categories[index - 1];
            var end = category == 9 ? judge.Length / 48 : start + categories[category - 1];
            if (start >= end) return Array.Empty<int>();
            // The ARM loop is inclusive between categories. For category9 it
            // also reads beyond the count*48 allocation (5574e8). Preserve the
            // valid boundary rows, but never manufacture a decision from that
            // unowned heap tail. This bounded port policy is intentional.
            end = Math.Min(end, judge.Length / 48 - 1);
            var accepted = new List<int>();
            var region = unchecked((sbyte)rawRegion);
            for (var index = start; index <= end; index++)
            {
                var offset = index * 48;
                if (judge[offset + 2] != conditionMode || action != 0 && judge[offset + 3] != 0 && judge[offset + 3] != action ||
                    axis != 0 && judge[offset + 4] != 0 && judge[offset + 4] != axis) continue;
                var wanted = unchecked((sbyte)judge[offset + 5]);
                var regionMatches = wanted == 14 || wanted == -1 && region != 5 || wanted == -2 && region != 10 ||
                    wanted != -1 && wanted != -2 && (region == 15 ? wanted == 4 : wanted < 1 || wanted > 12 || wanted == region);
                if (!regionMatches) continue;
                var matches = true;
                for (var slot = 0; slot < 6; slot++)
                {
                    var selector = unchecked((sbyte)judge[offset + 6 + slot]);
                    if (selector == 0) continue;
                    var operand = unchecked((short)(judge[offset + 12 + slot * 2] | judge[offset + 13 + slot * 2] << 8));
                    if (context.Evaluate(selector, operand, accepted.Count) == 0) { matches = false; break; }
                }
                if (!matches) continue;
                var suppressSpecial = inputKind == 0 || inputKind == 3 || inputKind == 4 || inputKind == 7;
                if (suppressSpecial && (judge[offset + 24] == 10 || judge[offset + 24] == 11 || judge[offset + 24] == 20 ||
                    judge[offset + 24] == 21 || judge[offset + 25] == 44)) continue;
                accepted.Add(index);
            }
            return accepted.ToArray();
        }

        public static int Select(byte[] judge, ushort[] categories, byte inputKind,
            byte action, byte axis, byte region, byte conditionMode, LovePlusLegacyJudgeContext context,
            Func<ushort, uint> randomBelow)
        {
            if (randomBelow == null) throw new ArgumentNullException(nameof(randomBelow));
            var candidates = Candidates(judge, categories, inputKind, action, axis, region, conditionMode, context);
            if (candidates.Length == 0) return -1;
            var selected = randomBelow(unchecked((ushort)candidates.Length));
            if (selected >= candidates.Length) throw new InvalidOperationException("Original random source exceeded its supplied bound.");
            return candidates[selected];
        }
    }
}
