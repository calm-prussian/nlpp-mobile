using System;

namespace LovePlus.Scenario
{
    /// <summary>1f3664 manual props and final visible descriptor overlays.</summary>
    public sealed class LovePlusLplusActivityProps
    {
        public int CoordinateContext { get; private set; }
        public int CoordinateBackground { get; private set; }
        public int ManualItem { get; private set; } = -1;
        public int VisibleSlot { get; private set; } = -1;
        public int VisibleItem { get; private set; } = -1;
        public bool RemoveCategoryOne { get; private set; }

        public static LovePlusLplusActivityProps Resolve(int girl, sbyte activity, byte mode,
            int nativeWeekday, int dayOfMonth, bool alternateOutfit = false)
        {
            if (girl < 0 || girl > 2 || nativeWeekday < 0 || nativeWeekday > 6 || dayOfMonth < 1 || dayOfMonth > 31)
                throw new ArgumentOutOfRangeException();
            var result = new LovePlusLplusActivityProps
            {
                CoordinateContext = LovePlusLplusPresentation.AppearanceCategory(activity, nativeWeekday, alternateOutfit),
                RemoveCategoryOne = activity == 1 || activity == 2 || activity == 26
            };
            result.CoordinateBackground = result.CoordinateContext == 0 ? 175 : -1;
            if (mode != 0) return result;
            var row = activity == 6 || activity == 16 ? 16 : activity == 12 ? 6 : activity == 13 ? 7 : activity == 25 ? 15 : -1;
            if (row >= 0) result.ManualItem = LovePlusLplusActivityPropsRows.Tables[row * 4 + girl + 1];
            row = activity == 4 ? 2 : activity == 5 || activity == 15 || activity == 22 || activity == 24 ? 3 :
                activity == 14 ? 8 : activity == 23 ? 9 + dayOfMonth % 6 : -1;
            if (row >= 0)
            {
                result.VisibleSlot = LovePlusLplusActivityPropsRows.Tables[row * 4] & 255;
                result.VisibleItem = LovePlusLplusActivityPropsRows.Tables[row * 4 + girl + 1];
            }
            return result;
        }

        public LovePlusCoordinateAppearance ApplyVisible(LovePlusCoordinateAppearance source)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            var result = source.Copy();
            if (VisibleSlot >= 0 && VisibleSlot < 7) result.Items[VisibleSlot] = VisibleItem;
            if (RemoveCategoryOne)
            {
                for (var i = 0; i < result.Items.Length; i++)
                    if (LovePlusLoverDateAccessories.GetItem(result.Items[i])?.category == 1) result.Items[i] = -1;
                for (var i = 0; i < result.GeneratedItems.Length; i++)
                    if (LovePlusLoverDateAccessories.GetItem(result.GeneratedItems[i])?.category == 1) result.GeneratedItems[i] = -1;
            }
            return result;
        }
    }
}
