using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>4e1af4's TownMapSpot mode1. This menu uses Skip's slot and
    /// hardware date; rain and zero experience do not make an unlocked spot unavailable.</summary>
    public static class LovePlusSkipOutingMap
    {
        public sealed class Choice
        {
            public int Area { get; }
            public int Spot { get; }
            public ushort Variant { get; }
            public ushort Extra { get; }
            internal readonly int[] source;
            internal Choice(int area, int spot, int variant, int extra, int a, int b, int c, int d)
            { Area = area; Spot = spot; Variant = (ushort)variant; Extra = (ushort)extra; source = new[] {a,b,c,d}; }
        }
        public static IReadOnlyList<Choice> Catalogue { get; } = Array.AsReadOnly(
            Enumerable.Range(0, LovePlusSkipOutingMapRows.Values.GetLength(0)).Select(i =>
                new Choice(LovePlusSkipOutingMapRows.Values[i,0], LovePlusSkipOutingMapRows.Values[i,1],
                    LovePlusSkipOutingMapRows.Values[i,2], LovePlusSkipOutingMapRows.Values[i,3],
                    LovePlusSkipOutingMapRows.Values[i,4], LovePlusSkipOutingMapRows.Values[i,5],
                    LovePlusSkipOutingMapRows.Values[i,6], LovePlusSkipOutingMapRows.Values[i,7])).ToArray());
        public static IReadOnlyList<Choice> Candidates(ScenarioGameState state, DateTime date, int slot,
            LovePlusLoverCalendar calendar) => Array.AsReadOnly(Catalogue.Where(row =>
                IsSelectable(state, row.Spot, date, slot, calendar)).ToArray());
        public static bool IsSelectable(ScenarioGameState state, int spot, DateTime date, int slot,
            LovePlusLoverCalendar calendar)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (slot < 0 || slot > 3) throw new ArgumentOutOfRangeException(nameof(slot));
            if (!Catalogue.Any(row => row.Spot == spot) || LovePlusFriendSpotHistory.ReadLevel(state, spot) == -1) return false;
            if (slot != 3) return true;
            switch (spot)
            {
                case 2: case 7: case 8: case 204: case 208: case 209: case 210:
                case 213: case 403: case 404: case 416: return false;
                case 201:
                    if (calendar == null) return false;
                    foreach (var query in new[] {115,117,121})
                    {
                        if (!calendar.TryIsDay(date, query, out var open))
                            throw new InvalidOperationException("Skip map calendar is unavailable.");
                        if (open) return true;
                    }
                    return false;
                //4d5f74:405 is open at night specifically in mode1.
                default: return true;
            }
        }
        public static int Spot(LovePlusScheduleAction action) => action?.Category == 2
            ? Catalogue.FirstOrDefault(row => row.Variant == action.Variant && row.Extra == action.Extra)?.Spot ?? -1 : -1;
        public static int[] Source(LovePlusScheduleAction action)
        {
            var row = Catalogue.FirstOrDefault(value => action.Category == 2 &&
                value.Variant == action.Variant && value.Extra == action.Extra);
            if (row == null) throw new InvalidOperationException("Skip outing has no original selected map tuple.");
            return (int[])row.source.Clone();
        }
        public static void Select(LovePlusSkipPlanState plan, ScenarioGameState state, DateTime date, int slot,
            int spot, LovePlusLoverCalendar calendar)
        {
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            if (!IsSelectable(state, spot, date, slot, calendar))
                throw new InvalidOperationException("This Skip outing destination is unavailable.");
            var row = Catalogue.Single(value => value.Spot == spot);
            plan.Select(slot, 2, row.Variant, row.Extra);
        }
    }
}
