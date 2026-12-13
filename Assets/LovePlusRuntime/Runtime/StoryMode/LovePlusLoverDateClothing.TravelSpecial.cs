using System;
using System.Linq;

namespace LovePlus.Scenario
{
    public static partial class LovePlusLoverDateClothing
    {
        /// <summary>41efcc fresh context26 clothes. The Fashion owner handles
        /// an existing temporary descriptor before this selector is called.</summary>
        public static Result ResolveTravelSpecial(int girl, int month, int personality,
            LovePlusLoverAppearanceState appearance, Func<int, bool> ownsInventoryItem,
            Func<uint, uint> random, Func<Result> schoolFallback)
        {
            if (girl < 0 || girl >= 3 || month < 1 || month > 12 || personality < 0 || personality >= 4)
                throw new ArgumentOutOfRangeException();
            if (appearance == null || ownsInventoryItem == null || random == null) throw new ArgumentNullException();
            RequireOwner(appearance);
            if (!appearance.nightwear_palette_268.HasValue)
                throw new NotSupportedException("The original context26 palette is unavailable.");
            var palette = appearance.nightwear_palette_268.Value != 0
                ? unchecked((sbyte)appearance.nightwear_palette_268.Value) : personality == 0 || personality == 2 ? 1 : 2;
            var season = month >= 3 && month <= 5 ? 0 : month >= 6 && month <= 8 ? 1 : month >= 9 && month <= 11 ? 2 : 3;
            var result = new Result(); var bodyType = -1; var legType = -1; Candidate linked = null;
            for (var slot = 0; slot < 4; ++slot)
            {
                if (slot == 1 && bodyType == 0 || slot == 3 && month > 2 && month != 12) continue;
                Candidate selected;
                if (slot == 2 && linked != null) selected = linked;
                else
                {
                    var index = ((girl * 4 + season) * 4 + slot) * 5 + legType + 1;
                    var all = Pools[Lookup[index]].Select(i => Candidates[i]).Where(row =>
                        (appearance.flags_20c & row.Flags) == row.Flags &&
                        row.Unlocks.All(bit => (appearance.clothing_unlock_2bc[bit / 32] & (1u << (bit % 32))) != 0) &&
                        row.RequiredItems.All(ownsInventoryItem)).ToArray();
                    var pool = all;
                    Func<int, int, bool> filter = (kind, value) =>
                    {
                        pool = pool.Where(row => kind == 12 ? AcceptTravelSpecial(row) : Accept(row, slot, kind, value, appearance)).ToArray();
                        return (pool.Length & 255) != 0;
                    };
                    selected = null;
                    filter(10, 5);
                    if (slot != 2) { filter(4, 5); filter(3, 5); }
                    if (filter(12, 0))
                    {
                        selected = Select(pool, palette, random, true);
                        if (filter(5, 0)) selected = Select(pool, palette, random, true);
                    }
                    if (selected == null)
                    {
                        pool = all;
                        if (slot != 2) { filter(4, 5); filter(3, 5); }
                        if (filter(12, 0))
                        {
                            selected = Select(pool, palette, random, true);
                            if (filter(6, appearance.leg_kind_26a.Value)) selected = Select(pool, palette, random, true);
                        }
                    }
                    if (selected == null)
                    {
                        pool = all;
                        if (filter(12, 0)) selected = Select(pool, palette, random, true);
                    }
                    if (selected == null)
                    {
                        if (schoolFallback == null) throw new NotSupportedException("Original context26 selection requires the school coordinate owner.");
                        result = schoolFallback(); result.UsedSchoolFallback = true; return result;
                    }
                }
                result.Selectors[slot] = selected.Selector; result.Variants[slot] = (byte)selected.Variant;
                RecordSeen(girl, appearance, selected.Selector, selected.Variant);
                appearance.RecordClothingHistory(false, slot, (short)selected.Selector, (byte)selected.Variant);
                appearance.RecordClothingHistory(true, slot, (short)selected.Selector, (byte)selected.Variant);
                if (slot == 0) { bodyType = selected.BodyType; result.BodyStyle = selected.BodyStyle; }
                if (slot >= 2) continue;
                linked = selected.LinkedSelector < 0 ? null : new Candidate(selected.LinkedSelector,
                    selected.LinkedVariant, 0, 0, 0, 0, -1, 0, -1, -1, -1, -1, -1, 0, Array.Empty<int>(), Array.Empty<int>());
                if (linked != null)
                {
                    RecordSeen(girl, appearance, linked.Selector, linked.Variant);
                    result.Selectors[2] = linked.Selector; result.Variants[2] = (byte)linked.Variant;
                }
                if (selected.BodyType != 1) legType = selected.LegType;
            }
            return result;
        }

        private static bool AcceptTravelSpecial(Candidate candidate)
        {
            return unchecked((byte)candidate.Style) <= 1 &&
                (candidate.Item <= 512 || Array.IndexOf(TravelSpecialExcluded, candidate.Selector) < 0);
        }

        //Original signed16 sentinel table7a6566; populated by the binary oracle.
        private static readonly int[] TravelSpecialExcluded = { 89,91,94,95,96,97,98,99,100,128,130,134,136,137,138,139,140,149,150,151,152,153,514,516,173,174,175,176,177,178,186,187,400,406,197,208,209,212,213,214,215,216,217,218,219,220,225,231,232,233,234,235,236,569,571,572,576,578,579,580,581,582,583,585,586,253,255,256,259,260,268,282,292,293,294,301,303,309,310,311,318,319,320,321,646,639,93,118,119,123,124,125,126,121,142,198,199,200,201,204,205,206,208,222,222,226,258,264,283,284,285,295,296,304,305 };
    }
}
