using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverDateScriptState
    {
        public short SelectedSpot => state.remembered_map; //817 ->3ae314, shared with143
        public byte SpecialSpotRandomCache => state.random_cache[5]; //Date+4e7, also139 cache index5

        private static LovePlusLoverDateSpotSelection.Snapshot CopySpotSelection(LovePlusLoverDateSpotSelection.Snapshot source)
        {
            if (source == null) return null;
            var owner = new LovePlusLoverDateSpotSelection();
            owner.RestoreSnapshot(source);
            return owner.CaptureSnapshot();
        }

        private LovePlusLoverDateSpotSelection ReadSpotSelection()
        {
            if (state.spot_selection == null)
                throw new InvalidOperationException("The original date subspot menu is unavailable in this snapshot.");
            var owner = new LovePlusLoverDateSpotSelection();
            owner.RestoreSnapshot(state.spot_selection);
            return owner;
        }

        public LovePlusLoverDateSpotSelection.Preparation PrepareSpotSelection(int map,
            LovePlusLoverDateSpotSelection.Input input, Func<uint, uint> random)
        {
            var owner = ReadSpotSelection();
            var prepared = owner.Prepare(map, input, random);
            state.spot_selection = owner.CaptureSnapshot();
            if (prepared.SpecialRandomCacheWrite.HasValue)
                state.random_cache[5] = prepared.SpecialRandomCacheWrite.Value;
            return prepared;
        }

        public void SelectSpot(uint oneBased, byte scriptReplay = 0)
        {
            if (scriptReplay != 0) return;
            var owner = ReadSpotSelection();
            var selected = owner.Select(oneBased);
            state.spot_selection = owner.CaptureSnapshot();
            state.remembered_map = selected.Map;
            if (selected.CinemaFlag.HasValue) state.cinema_selection_447 = (byte)(selected.CinemaFlag.Value ? 1 : 0);
        }

        //597/3ae444 returns the original signed byte, not a normalized bool.
        public uint CinemaSelection => unchecked((uint)(sbyte)state.cinema_selection_447);

        //148/3ad314 followed by3ae464 always publishes the returned map.
        //The fallback10201 also applies when zero or two programmes remain.
        public void SelectOtherMovie(DateTime executionDate)
        {
            var owner = ReadSpotSelection();
            owner.RebuildRemainingCinema(executionDate);
            short selected = 10201;
            if (owner.Count == 1)
            {
                state.cinema_selection_447 = (byte)(state.cinema_selection_447 == 0 ? 1 : 0);
                selected = owner.Select(1).Map;
            }
            state.spot_selection = owner.CaptureSnapshot();
            state.remembered_map = selected;
        }

        //179/3afb6c rebuilds the same list even for an invalid girl. This is
        //a query with a real temporary-list side effect, not a cached boolean.
        public uint CheckOtherMovie(DateTime executionDate, uint girl, Func<uint, uint?> personality)
        {
            var owner = ReadSpotSelection();
            owner.RebuildRemainingCinema(executionDate);
            state.spot_selection = owner.CaptureSnapshot();
            if (owner.Count != 1 || girl >= 3) return 0;
            if (personality == null)
                throw new NotSupportedException("The actual cinema relationship owner is unavailable.");
            var character = personality(girl) ?? 0u;
            if (character >= 4) return 0;
            return LovePlusLoverDateDestinationRules.NextSpotTaste(
                unchecked((uint)owner.SoleRemainingCinema), girl, character) == 0 ? 0u : 1u;
        }
    }
}
