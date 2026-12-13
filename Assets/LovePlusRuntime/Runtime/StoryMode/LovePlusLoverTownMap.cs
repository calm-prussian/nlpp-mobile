using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>Local TownMapHome (44→47), mode -1. Destination selection flags
    /// are not browsing locks. Service descriptions and downloaded arrangements
    /// have separate owners and are not synthesized by this catalogue.</summary>
    public sealed partial class LovePlusLoverTownMap
    {
        public enum PlaceLabelKind { Normal, Eat, Date }

        public sealed class Neighbour
        {
            public int Area { get; }
            public int Destination { get; }
            // Original texture order: up, down, left, right.
            public int Direction { get; }
            public float X { get; }
            public float Y { get; }
            public float Z { get; }
            internal Neighbour(int area, int destination, int direction, float x, float y, float z)
            {
                Area = area; Destination = destination; Direction = direction; X = x; Y = y; Z = z;
            }
        }

        public static IReadOnlyList<Neighbour> NeighbouringAreas(int selectedArea)
        {
            if (selectedArea < 0 || selectedArea >= 7) throw new ArgumentOutOfRangeException(nameof(selectedArea));
            return Array.AsReadOnly(NativeNeighbours.Where(row => row.Area == selectedArea).ToArray());
        }

        public sealed class Entry
        {
            public int Area { get; }
            public int NativeIndex { get; }
            public int Spot { get; }
            public int NameIndex { get; }
            public int Level { get; }
            public bool IsKnown { get; }
            public bool HasHistory { get; }
            public bool IsNew { get; }
            public PlaceLabelKind LabelKind { get; }
            internal Entry(int area, int index, int spot, int nameIndex, ScenarioGameState state)
            {
                Area = area; NativeIndex = index; Spot = spot; NameIndex = nameIndex;
                // Native row category determines the label independently of history.
                var kind = NativeLabelKinds[area][index];
                LabelKind = kind == 1 ? PlaceLabelKind.Eat : kind == 2 ? PlaceLabelKind.Date : PlaceLabelKind.Normal;
                var recordIndex = LovePlusFriendSpotHistoryTable.SpotIndices[spot];
                HasHistory = LovePlusFriendSpotHistory.TryReadRecord(state, recordIndex, out var record);
                var level = HasHistory && (record & 1u) != 0
                    ? LovePlusFriendSpotExperienceTable.Levels[(record >> 8) & 255u] : -1;
                IsKnown = level >= 0; Level = Math.Max(0, level);
                IsNew = HasHistory && (record & 8u) != 0;
            }
        }
        private readonly ScenarioGameState state;
        private Entry[] entries = Array.Empty<Entry>();
        private int area = -1;
        public LovePlusLoverTownMap(ScenarioGameState state)
        {
            this.state = state ?? throw new ArgumentNullException(nameof(state));
        }
        public bool HasCompleteHistory => Enumerable.Range(0, LovePlusFriendSpotHistoryTable.InitialRecords.Length)
            .All(index => LovePlusFriendSpotHistory.TryReadRecord(state, index, out _));

        internal static IEnumerable<Entry> QuestDestinations(ScenarioGameState state, uint mode)
        {
            // 4d5b6c's mode8 uses the native row kind. Mode9 uses 7d34f6.
            return LocalRows.Where(row => mode == 8
                    ? NativeLabelKinds[row[0]][row[1]] is 0 or 2
                    : row[2] is 302 or 602)
                .Select(row => new Entry(row[0], row[1], row[2], row[3], state))
                .Where(row => row.IsKnown);
        }

        public IReadOnlyList<Entry> OpenArea(int selectedArea)
        {
            if (selectedArea < 0 || selectedArea >= 7) throw new ArgumentOutOfRangeException(nameof(selectedArea));
            if (area != selectedArea)
            {
                var next = LocalRows.Where(row => row[0] == selectedArea).Select(row =>
                    new Entry(row[0], row[1], row[2], row[3], state)).ToArray();
                // Publish the cache identity only after every row validates.
                // A failed build must remain retryable after data is restored.
                entries = next;
                area = selectedArea;
            }
            return Array.AsReadOnly(entries);
        }
        //58f62c's cache-hit branch invokes3648f8(spot,3,0). Call only for
        //a row requested by the presentation; preserve cached IsNew until the
        //area is rebuilt, as the original cached descriptor does.
        public bool ReadPresentedRow(Entry entry)
        {
            if (entry == null || !entries.Contains(entry)) throw new InvalidOperationException("Stale town-map row.");
            if (!entry.HasHistory) return false; // Browsing must not manufacture an old NEW bit.
            return LovePlusFriendSpotHistory.ClearNewMarker(state, entry.Spot);
        }
        public bool AreaHasNewPlaces(int selectedArea)
        {
            if (selectedArea < 0 || selectedArea >= 7) throw new ArgumentOutOfRangeException(nameof(selectedArea));
            var maximum = new[] {21,17,18,18,16,7,15}[selectedArea];
            for (var value = 1; value <= maximum; value++)
            {
                var spot = selectedArea * 100 + value;
                var indices = LovePlusFriendSpotHistoryTable.SpotIndices;
                if (spot < indices.Length && indices[spot] >= 0 &&
                    LovePlusFriendSpotHistory.TryReadRecord(state, indices[spot], out var record) && (record & 8u) != 0) return true;
            }
            return false;
        }
    }
}
