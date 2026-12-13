using System;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static partial class LoverEventArchiveSmokeTest
    {
        private static void RunHomeCapacityChecks()
        {
            var clock = new DateTime(2026, 10, 30, 18, 37, 0);
            var context = new LovePlusLoverDiaryContextSnapshot { girl = 0, abilities = new[] { 1, 2, 3, 4 } };
            var cases = 0;
            foreach (var capacity in new[] { "day18", "events192", "locked20", "day18-active", "events192-active" })
            foreach (var publish in new[] { false, true })
            {
                var diary = new LovePlusLoverDiaryArchive(); diary.BeginCurrentDay(clock);
                var day = diary.CaptureCurrentSnapshot();
                var summaries = LovePlusLoverArchiveSummaryState.CreateNew();
                var archive = LovePlusLoverDateArchive.CreateNew();
                var kind = capacity.Split('-')[0];
                var count = kind == "events192" ? 192 : kind == "day18" ? 18 : 20;
                for (var i = 0; i < count; i++)
                {
                    var root = archive.BeginRecord(); archive.WriteCurrentToken(0x1400000000010000ul + (ulong)i);
                    var pools = archive.CaptureSnapshot(); pools.event_cursor.enabled = 0;
                    archive = LovePlusLoverDateArchive.FromSnapshot(pools);
                    if (kind != "events192")
                    {
                        var summary = LovePlusLoverArchiveSummaryState.CreateCaptured((ulong)i, (ulong)i, 8, root, 0x02000000, context);
                        Need(summaries.TryCommitCaptured(summary, archive, out var result), "Capacity fixture could not build actual summary owners.");
                        summaries = result.Summaries; archive = result.Archive;
                    }
                }
                day.archive_summaries = summaries.CaptureSnapshot(); day.typed_archive = archive.CaptureSnapshot();
                if (capacity.EndsWith("-active")) day.typed_archive.event_cursor.enabled = 1;
                if (capacity == "locked20") foreach (var entry in day.archive_summaries.entries) entry.locked = 1;
                day.archive_summary_indices = kind == "day18" ? Enumerable.Range(0, 18).Select(i => (ushort)i).ToArray() : Array.Empty<ushort>();
                diary = LovePlusLoverDiaryArchive.Restore(diary.CaptureArchivedSnapshot(), day);
                var before = JsonConvert.SerializeObject(diary.CaptureCurrentSnapshot());
                var commands = new NativeCommandRegistry(); commands.Register(909, _ => ScenarioCommandResult.Completed(0x12345678));
                var vm = new ScenarioRuntime(new ScenarioGameState(), commands) { ScriptWeather = 1 };
                var selected = new LovePlusEventState(5, 8, 0x14007601f6030000ul);
                using (var capture = LovePlusLoverEventArchiveCapture.BeginHomeEvent(vm, commands, diary, clock, clock, selected,
                    context, _ => new LovePlusCoordinateAppearance(), () => 0))
                {
                    Need(vm.Start(CaptureOperations(new[] { (1165u, new uint[] { 1 }), (909u, Array.Empty<uint>()) })) == ScenarioRuntimeStatus.Completed,
                        "Full Home archive interrupted the real script command dispatch.");
                    if (publish)
                    {
                        var after = capture.Complete(vm).CaptureCurrentSnapshot();
                        Need(after.native_flags == 1 && after.native_observed_clock == LovePlusLoverArchiveSummaryState.EncodeClock(
                                LovePlusLoverArchiveSummaryState.NormalizeObservedHour(clock)) &&
                            JsonConvert.SerializeObject(after.slots) == JsonConvert.SerializeObject(day.slots) &&
                            JsonConvert.SerializeObject(after.events) == JsonConvert.SerializeObject(day.events) &&
                            JsonConvert.SerializeObject(after.archive_summaries) == JsonConvert.SerializeObject(day.archive_summaries) &&
                            after.archive_summary_indices.SequenceEqual(day.archive_summary_indices),
                            "Capacity fallback fabricated a summary/slot or omitted the observed day flag.");
                        if (capacity == "locked20")
                            Need(after.typed_archive.events.Count(e => e.used != 0) == 21 &&
                                after.typed_archive.words.Count(w => w.sequence != ushort.MaxValue) == 2,
                                "Failed summary publication incorrectly freed actual typed-pool writes.");
                        else if (capacity.EndsWith("-active"))
                            Need(after.typed_archive.events[count - 1].token == selected.Token &&
                                after.typed_archive.words.Count(w => w.sequence != ushort.MaxValue) == 2,
                                "Declined BeginRecord discarded the actual existing writer/cursor effects.");
                        else Need(JsonConvert.SerializeObject(after.typed_archive) == JsonConvert.SerializeObject(day.typed_archive),
                            "Declined Home BeginRecord changed the complete existing typed archive.");
                    }
                    else
                    {
                        capture.Dispose(); Reject(() => capture.Complete(vm), "Cancelled full-pool capture published late.");
                    }
                }
                Need(before == JsonConvert.SerializeObject(diary.CaptureCurrentSnapshot()), "Capacity handling modified the source before commit.");
                cases++;
            }
            Debug.Log("LOVEPLUS_HOME_EVENT_CAPACITY_OK cases=" + cases + " day18/events192/locked20/end/cancel/source/typed-retention");
        }
    }
}
