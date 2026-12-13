using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>RTM4dfff8 uses the same mode1 map as Skip4e1af4, but enables
    /// the cost owner (+c3=1). Costs are signed MapParam+5; effects use RTM virtuals.</summary>
    public static class LovePlusLoverOutingMap
    {
        public sealed class Choice
        {
            public int Spot { get; }
            public ushort Variant { get; }
            public ushort Extra { get; }
            public int Cost { get; }
            private readonly int[] source;
            internal Choice(int row)
            {
                Spot = LovePlusLoverOutingRows.Values[row, 0];
                Variant = (ushort)LovePlusLoverOutingRows.Values[row, 1];
                Extra = (ushort)LovePlusLoverOutingRows.Values[row, 2];
                Cost = LovePlusLoverOutingRows.Values[row, 3];
                source = Enumerable.Range(4, 4).Select(axis => LovePlusLoverOutingRows.Values[row, axis]).ToArray();
            }
            internal int[] Sources() => (int[])source.Clone();
        }
        public static IReadOnlyList<Choice> Catalogue { get; } = Array.AsReadOnly(
            Enumerable.Range(0, LovePlusLoverOutingRows.Values.GetLength(0)).Select(row => new Choice(row)).ToArray());
        public static Choice Find(LovePlusScheduleAction action) => action?.Category == 2
            ? Catalogue.FirstOrDefault(row => row.Variant == action.Variant && row.Extra == action.Extra) : null;
        public static int? Cost(LovePlusScheduleAction action) => action?.Category == 2 ? Find(action)?.Cost : null;
        public static bool NeedsDestination(LovePlusScheduleAction action) =>
            action?.Category == 2 && action.Variant == 0 && action.Extra == 0;
        public static int[] SourceEffects(LovePlusScheduleAction action) => (Find(action) ??
            throw new InvalidOperationException("RTM outing requires its selected destination tuple.")).Sources();
        public static IReadOnlyList<Choice> Candidates(ScenarioGameState state, DateTime date, int slot,
            LovePlusLoverCalendar calendar) => Array.AsReadOnly(Catalogue.Where(row =>
                // Both original hosts select mode1, so reuse its unchanged map predicate,
                // never Skip plan, clock, effects, weather or appointment state.
                LovePlusSkipOutingMap.IsSelectable(state, row.Spot, date, slot, calendar)).ToArray());
    }
}
