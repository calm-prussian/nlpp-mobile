using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static partial class LoverDateReturnTransactionSmokeTest
    {
        public static void RunCapacityFromCommandLine()
        {
            VerifyOriginalCapacityWriters();
            var database = LovePlusFriendConditionDatabase.LoadFromResources();
            var count = 0;
            foreach (var kind in new[] { "normal", "day18", "events192", "summaries20-locked", "summaries20-recyclable" })
            foreach (var writer in new byte[] { 0, 1 })
            foreach (var flags in new byte?[] { null, 0, 7 })
            {
                var source = NewSave(); var sourceText = LovePlusSaveCodec.Serialize(source);
                var live = LovePlusSaveCodec.Restore(source);
                var diary = LoverDiaryCapacitySmokeTest.CreateDiary(kind, writer, Scheduled.Date, flags);
                var before = JsonConvert.SerializeObject(diary.CaptureCurrentSnapshot());
                var old = diary.CaptureCurrentSnapshot();
                using (var session = NewSession(LovePlusSaveCodec.Restore(source), database))
                using (var free = new LovePlusLoverFreeTimeSession((_, __) => { }, _ => { }))
                {
                    var descriptor = LovePlusVisibleFashion.PrepareLover(0, session.Outfit.Prepared.Coordinate.Appearance,
                        0, 0, 0, 1, null, session.Progression.LoverMode.Appearance, filterBackground: false);
                    var observation = LovePlusLoverArchiveSummaryState.EncodeClock(
                        LovePlusLoverArchiveSummaryState.NormalizeObservedHour(Scheduled.AddMinutes(29)));
                    session.BeginArchive(descriptor.ToNativeDescriptor(), diary, LoverDiaryCapacitySmokeTest.Context,
                        LovePlusLoverArchiveSummaryState.ReadRealtimeMainAppointmentClock(session.Progression.LoverMode.Appointments), observation);
                    var phone = LovePlusLoverTelephoneManagerSession.For(live.ScenarioState).Capture(Scheduled);
                    Reject(() => session.CompleteReturn(session.Archive, phone, 0));
                    var commands = LovePlusNativeCommands.CreateDefault(null);
                    var preparation = new ScenarioRuntime(session.State, commands);
                    var ability = new ScenarioAsyncTicket(ScenarioTicketKind.Platform, 135, "capacity ability");
                    session.BindStage(commands, preparation, _ => ScenarioCommandResult.Suspended(ability), _ => { }, _ => { }, free);
                    Need(StartMini(preparation, LoverDateScriptSmokeTest.Call(135), LoverDateScriptSmokeTest.Call(133, 2)) == ScenarioRuntimeStatus.Suspended,
                        "Capacity date did not use the actual preparation wait.");
                    session.Preparation.SelectAbility(session.Preparation.AvailableGrades().Select(g => Math.Min(1, g)).ToArray());
                    Need(preparation.Resume(ability, 0) == ScenarioRuntimeStatus.Completed, "Capacity preparation did not END.");
                    session.CompleteStage(preparation);
                    commands = LovePlusNativeCommands.CreateDefault(null);
                    var finish = new ScenarioRuntime(session.State, commands);
                    var ticket = new ScenarioAsyncTicket(ScenarioTicketKind.Platform, 9000, "capacity terminal");
                    commands.Register(9000, _ => ScenarioCommandResult.Suspended(ticket));
                    session.BindStage(commands, finish, _ => ScenarioCommandResult.Completed(), _ => { }, _ => { }, free);
                    Need(StartMini(finish, LoverDateScriptSmokeTest.Call(133, 39), LoverDateScriptSmokeTest.Call(9000)) == ScenarioRuntimeStatus.Suspended,
                        "Capacity date did not suspend before actual root END.");
                    Reject(() => session.CompleteReturn(session.Archive, phone, 0));
                    Need(finish.Resume(ticket, 0) == ScenarioRuntimeStatus.Completed, "Capacity final VM did not END.");
                    session.CompleteStage(finish);
                    session.Evaluation.Add(90, 100);
                    var result = session.CompleteReturn(session.Archive, phone, 0);
                    Need(session.ReturnCompleted && session.AtReturnBoundary && session.Progression.LoverMode.Appointments.Record(0).Status == 6 &&
                        new LovePlusLoverStatisticsState(session.State).TryReadLatestDateResult(out var grade) && grade == 4,
                        "Diary capacity rolled back actual Date statistics or return.");
                    var after = session.Archive.CompletedDiary.CaptureCurrentSnapshot();
                    var published = kind == "normal" || kind == "summaries20-recyclable";
                    Need(result.HasReplayDiary == published && session.Archive.HasPublishedDailySummary == published &&
                        after.archive_summary_indices.Length == old.archive_summary_indices.Length + (published ? 1 : 0),
                        "Declined Date publication fabricated an available replay.");
                    Need(after.native_flags == flags && after.native_observed_clock == observation &&
                        JsonConvert.SerializeObject(after.slots) == JsonConvert.SerializeObject(old.slots) &&
                        JsonConvert.SerializeObject(after.events) == JsonConvert.SerializeObject(old.events),
                        "Date entry changed Day flags/slots or omitted its actual observation.");
                    var writes = published || kind == "summaries20-locked" || writer == 1;
                    Need(after.typed_archive.words.Any(w => w.sequence != ushort.MaxValue) == writes,
                        "Date Begin failure lost the existing writer/mode or forced a new one.");
                    if (!published) Need(JsonConvert.SerializeObject(after.archive_summaries) == JsonConvert.SerializeObject(old.archive_summaries),
                        "Failed Date publication modified existing summaries.");
                    var completed = Capture(session); Reject(() => session.CompleteReturn(session.Archive, phone, 0));
                    Need(completed == Capture(session) && before == JsonConvert.SerializeObject(diary.CaptureCurrentSnapshot()) &&
                        sourceText == LovePlusSaveCodec.Serialize(source), "Capacity return duplicated or modified its source.");
                    var restored = LovePlusLoverDiaryArchive.Restore(session.Archive.CompletedDiary.CaptureArchivedSnapshot(),
                        JsonConvert.DeserializeObject<LovePlusLoverDiaryDaySnapshot>(JsonConvert.SerializeObject(after)));
                    Need(JsonConvert.SerializeObject(restored.CaptureCurrentSnapshot()) == JsonConvert.SerializeObject(after),
                        "Capacity Date result did not survive Diary serialization.");
                }
                count++;
            }
            Debug.Log("LOVEPLUS_DATE_DIARY_CAPACITY_OK cases=" + count + " two-real-component-VMs/pending/return/stats/old-owner/unknown-flags/published-ID/serialization");
        }

        private static void VerifyOriginalCapacityWriters()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/lover_date_diary_capacity_native.json"));
            foreach (JObject row in proof["cases"])
            {
                var typed = row["entry"]["pools"]["typed"];
                var snapshot = LovePlusLoverDateArchive.CreateNew().CaptureSnapshot();
                snapshot.event_cursor = typed["event_cursor"].ToObject<LovePlusLoverDateArchive.Cursor>();
                snapshot.word_cursor = typed["word_cursor"].ToObject<LovePlusLoverDateArchive.Cursor>();
                foreach (var item in typed["events"]) snapshot.events[(int)item["index"]] = item.ToObject<LovePlusLoverDateArchive.Event>();
                foreach (var item in typed["words"]) snapshot.words[(int)item["index"]] = item.ToObject<LovePlusLoverDateArchive.Word>();
                foreach (var item in typed["descriptors"]) snapshot.descriptors[(int)item["index"]] = item.ToObject<LovePlusLoverDateArchive.Descriptor>();
                var archive = LovePlusLoverDateArchive.FromSnapshot(snapshot);
                if ((uint)row["entry"]["context_archive"] != 0)
                    archive.WriteDate(Convert.FromBase64String((string)row["source"]["date"]), Convert.FromBase64String((string)row["source"]["context"]));
                var after = archive.CaptureSnapshot(); var expected = row["returned"]["pools"]["typed"];
                Need(after.events.Count(e => e.used != 0) == expected["events"].Count() &&
                    after.words.Count(w => w.sequence != ushort.MaxValue) == expected["words"].Count() &&
                    after.descriptors.Count(d => d.references != 0) == expected["descriptors"].Count(),
                    "Original Date capacity typed counts differ: " + row["kind"]);
                Need(JsonConvert.SerializeObject(after.event_cursor) == JsonConvert.SerializeObject(expected["event_cursor"].ToObject<LovePlusLoverDateArchive.Cursor>()) &&
                    JsonConvert.SerializeObject(after.word_cursor) == JsonConvert.SerializeObject(expected["word_cursor"].ToObject<LovePlusLoverDateArchive.Cursor>()),
                    "Original Date retained cursor differs.");
                foreach (var item in expected["events"]) Need(JsonConvert.SerializeObject(after.events[(int)item["index"]]) ==
                    JsonConvert.SerializeObject(item.ToObject<LovePlusLoverDateArchive.Event>()), "Original Date event payload differs.");
                foreach (var item in expected["words"]) Need(JsonConvert.SerializeObject(after.words[(int)item["index"]]) ==
                    JsonConvert.SerializeObject(item.ToObject<LovePlusLoverDateArchive.Word>()), "Original Date word payload differs.");
                foreach (var item in expected["descriptors"]) Need(JsonConvert.SerializeObject(after.descriptors[(int)item["index"]]) ==
                    JsonConvert.SerializeObject(item.ToObject<LovePlusLoverDateArchive.Descriptor>()), "Original Date descriptor payload differs.");
            }
            Debug.Log("LOVEPLUS_DATE_CAPACITY_CODEC_NATIVE_OK cases=40 original-entry/whole-native-return-golden/active-typed-payload/cursor/mode");
        }
    }
}
