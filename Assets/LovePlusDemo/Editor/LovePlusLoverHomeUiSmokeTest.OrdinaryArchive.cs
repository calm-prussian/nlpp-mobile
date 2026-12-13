using System;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static void VerifyOrdinaryActionArchive(LovePlusPersistentSession stored, int slot)
        {
            var selected = stored.StoryMode.LoverCurrentDay.Plan.Record(slot).Event;
            if (selected == null || selected.Subtype == 1 || LovePlusLoverDiaryDay.DiaryGroup(selected.Subtype) == 0) return;
            if (TryVerifyRtmDiaryCapacityArchive(stored, slot)) return;
            var baseline = OrdinaryArchiveFingerprint(stored);
            var day = stored.StoryMode.LoverDiary.Current;
            Require(day.TryGetArchiveOwners(out var summaries, out var archive, out var indices),
                "The completed original ordinary action lost its daily archive owners.");
            var index = day.Slot(slot).archive_summary_index;
            Require(index.HasValue && indices.Contains(index.Value), "The completed action did not link its actual summary ID.");
            var entry = summaries.Get(index.Value);
            Require(entry != null && entry.flags == 0x02000000 && entry.prefetch == 0 && entry.subtype == selected.Subtype &&
                entry.clock == LovePlusLoverArchiveSummaryState.EncodeClock(selected.Date) &&
                entry.observed_clock == LovePlusLoverArchiveSummaryState.EncodeClock(
                    LovePlusLoverArchiveSummaryState.NormalizeObservedHour(selected.Date)),
                "The ordinary action did not publish its actual completed summary and two original clocks.");
            Require(archive.ReadWords(entry.root.Value).Count >= 2,
                "The completed original Outing root lost its two-word native query results.");
            using (var reader = new LovePlusLoverDateArchiveReader(archive))
            {
                Require(reader.Select(entry.root.Value, entry.prefetch.Value), "The recorded ordinary root is not selectable.");
                Require(reader.ReadEvent().token == selected.Token && reader.ReadEvent().background == ushort.MaxValue,
                    "The ordinary root borrowed a token, Date header or background from another owner.");
            }
            Require(baseline == OrdinaryArchiveFingerprint(stored), "Reading an ordinary archive changed its saved owner.");
            rtmOutingArchivedRoots++;
        }

        private static string OrdinaryArchiveFingerprint(LovePlusPersistentSession stored) => JsonConvert.SerializeObject(
            LovePlusSaveCodec.Capture(stored.Progression, stored.ScenarioState, stored.Revision,
                DateTimeOffset.UnixEpoch, stored.StoryMode));
    }
}
