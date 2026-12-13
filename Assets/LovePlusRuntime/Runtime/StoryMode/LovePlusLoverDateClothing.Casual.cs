using System;
using System.Linq;

namespace LovePlus.Scenario
{
    public static partial class LovePlusLoverDateClothing
    {
        /// <summary>Fresh41c9c8 private-clothing branch for419320 contexts2/23.
        /// The enclosing Fashion owner must handle reuse of its existing+44
        /// descriptor before invoking this fresh selection. Updates only+84
        /// history, preserving the separate date+124 history.</summary>
        public static Result ResolveCasual(int girl, int month, int personality,
            LovePlusLoverAppearanceState appearance, Func<int, bool> ownsInventoryItem,
            Func<uint, uint> random, Func<Result> schoolFallback)
        {
            if (girl < 0 || girl >= 3 || month < 1 || month > 12 || personality < 0 || personality >= 4)
                throw new ArgumentOutOfRangeException();
            if (appearance == null || ownsInventoryItem == null || random == null) throw new ArgumentNullException();
            if (!appearance.style_263.HasValue || !appearance.nightwear_palette_268.HasValue ||
                appearance.clothing_history_84?.Length != 40 || appearance.clothing_unlock_2bc?.Length != 2 ||
                appearance.clothing_seen_298?.Length != 4)
                throw new NotSupportedException("The original casual clothing owner is incomplete.");
            //41c79c uses the same+268 preference as nightwear; zero means the
            //original424784 personality palette, not an absent owner.
            var palette = appearance.nightwear_palette_268.Value != 0
                ? unchecked((sbyte)appearance.nightwear_palette_268.Value) : personality == 0 || personality == 2 ? 1 : 2;
            var style = (int)appearance.style_263.Value;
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
                    if (slot < 2) pool = pool.Where(row => Accept(row, slot, 3, 5, appearance)).ToArray();
                    selected = Select(pool, palette, random, true);
                    pool = pool.Where(row => Accept(row, slot, 0, style & 255, appearance)).ToArray();
                    if ((pool.Length & 255) != 0) selected = Select(pool, palette, random, true);
                    if (selected == null)
                    {
                        pool = all.Where(row => Accept(row, slot, 1, 3, appearance) && Accept(row, slot, 1, 4, appearance)).ToArray();
                        selected = Select(pool, palette, random, true);
                    }
                    if (selected == null)
                    {
                        if (schoolFallback == null) throw new NotSupportedException("Original casual selection requires the school coordinate owner.");
                        result = schoolFallback(); result.UsedSchoolFallback = true; return result;
                    }
                }
                result.Selectors[slot] = selected.Selector; result.Variants[slot] = (byte)selected.Variant;
                RecordSeen(girl, appearance, selected.Selector, selected.Variant);
                appearance.RecordClothingHistory(false, slot, (short)selected.Selector, (byte)selected.Variant);
                if (slot == 0) { bodyType = selected.BodyType; result.BodyStyle = selected.BodyStyle; }
                style = result.BodyStyle;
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
    }
}
