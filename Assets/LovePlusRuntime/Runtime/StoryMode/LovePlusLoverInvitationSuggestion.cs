using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>Original5d2bb4 preference/history/Mood candidate ordering.</summary>
    public static class LovePlusLoverInvitationSuggestion
    {
        public static int Select(ScenarioGameState state, LovePlusLoverModeState lover, DateTime now,
            DateTime scheduled, byte bands, int excludedSpot, int category, bool eveningOpen,
            Func<DateTime, int, bool> calendar, bool holiday, Func<uint, uint> nextRandom = null, bool skipMode = false,
            Func<DateTime> readRealtime = null, int draftKind = 0)
        {
            nextRandom = nextRandom ?? state.NextRandom;
            var all = new List<int>();
            var groups = new[] { new List<int>(), new List<int>(), new List<int>() };
            var rows = LovePlusLoverAppointmentCatalog.SuggestionEntries;
            for (var i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                if (row.Spot == excludedSpot || LovePlusFriendSpotHistory.ReadLevel(state, row.Spot) <= 0) continue;
                if (draftKind != 0)
                {
                    //5d43ec observes the clock before rejecting its actual
                    //nonordinary kind. Preserve that read for every candidate.
                    if (!skipMode) _ = (readRealtime ?? (() => now))();
                    continue;
                }
                if (LovePlusLoverAppointmentTime.FirstLegalBand(readRealtime ?? (() => now), scheduled, bands,
                    row.Spot, eveningOpen, skipMode) == 7) continue;
                all.Add(row.Spot);
                if (category == 0) groups[row.Preference(lover.GirlId, lover.CharacterType.Value)].Add(row.Spot);
                else if (LovePlusLoverAppointmentCatalog.SuggestionCategories[i] == category) groups[2].Add(row.Spot);
            }
            if (all.Count == 0) return -1;
            var preferred = groups[2];
            if (category == 0 && preferred.Count != 0)
            {
                var history = new LovePlusLoverStatisticsState(state);
                var previous = new HashSet<int>();
                for (var index = 0; index < 20; index++)
                {
                    if (!history.TryReadDateLocation(index, out var spot, out _))
                        throw new NotSupportedException("Original invitation suggestion requires twenty date-history slots.");
                    if (spot != -1) previous.Add(spot);
                }
                preferred.RemoveAll(previous.Contains);
            }
            if (preferred.Count == 1) return preferred[0]; //No RNG on original single preferred candidate.
            if (preferred.Count > 1)
            {
                if (LovePlusLoverTelephoneRules.FeelingCategory(lover.CharacterType.Value, lover.Feeling.Value) > 3)
                {
                    //5d2ebc captures this separate clock only forMood filtering.
                    var moodTime = readRealtime == null ? now : readRealtime();
                    var moodHoliday = readRealtime == null ? holiday : LovePlusOriginalSchoolHolidayResolver.IsSchoolHoliday(moodTime);
                    preferred.RemoveAll(spot =>
                    {
                        var row = LovePlusLoverAppointmentCatalog.Find(spot);
                        return !row.TryReadMood(moodTime, query => calendar(moodTime, query), moodHoliday, out var grade, out var special) ||
                            !special && grade > 1;
                    });
                }
                if (preferred.Count != 0) return preferred[(int)nextRandom((uint)preferred.Count)];
            }
            var candidates = groups[1].Count > 0 ? groups[1] : groups[0].Count > 0 ? groups[0] : all;
            return candidates[(int)nextRandom((uint)candidates.Count)];
        }
    }
}
