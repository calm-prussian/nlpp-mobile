using System;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDeferredArchiveSmokeTest
    {
        private static int checks;
        private static readonly DateTime Date = new DateTime(2026, 11, 1, 8, 0, 0);
        public static void RunFromCommandLine()
        {
            var goldenPath = Environment.GetEnvironmentVariable("LOVEPLUS_DEFERRED_CAPTURE_GOLDEN") ??
                "tools/data/lover_deferred_archive_native.json";
            var golden = JObject.Parse(File.ReadAllText(goldenPath));
            CheckSelection(golden);
            foreach (var kind in new[] { "normal", "day17", "locked", "ordinal-reject-free" })
            foreach (var historical in new[] { false, true })
                CheckCompleted(golden["capacity"]["cases"].Single(row => (string)row["kind"] == kind), kind, historical);
            foreach (var action in new[] { "abort", "fault", "unrestored" }) CheckUnpublished(action);
            foreach (var kind in new[] { "day-full18", "none-index", "missing-index-owner", "badroot-fullpool" })
                CheckRejected(golden["capacity"]["cases"].Single(row => (string)row["kind"] == kind), kind);
            Debug.Log("LOVEPLUS_DEFERRED_ARCHIVE_OK checks=" + checks +
                " native-existing-index/live-and-month/locked/rejected-delete/END/abort/fault/capacity/source-isolation");
        }

        private static LovePlusLoverDiaryArchive Source(int count, string boundary = "normal", bool historical = false)
        {
            var diary = new LovePlusLoverDiaryArchive(); diary.BeginCurrentDay(Date);
            for (var i = 0; i < count; i++) diary.Current.RecordEvent(Date.AddHours(i % 12), 10,
                0x1403a80044000001ul, new LovePlusLoverDiaryContextSnapshot {
                    girl = 0, abilities = new[] { 1, 2, 3, 4 }, summary_record_30 = 2 },
                LovePlusLoverSchedulePlanState.CreateFresh().CaptureSnapshot());
            var saved = diary.CaptureCurrentSnapshot();
            saved.native_flags = 0xa5;
            saved.native_observed_clock = LovePlusLoverArchiveSummaryState.EncodeClock(Date.AddHours(-2));
            saved.archive_summaries.entries[0].record_2c = 0x12345678;
            if (boundary == "locked") saved.archive_summaries.entries[0].locked = 1;
            if (boundary == "ordinal-reject-free")
                saved.typed_archive.events[saved.archive_summaries.entries[0].root.Value].ordinal = 1;
            if (boundary == "missing-index-owner") saved.archive_summary_indices = null;
            if (boundary == "badroot-fullpool")
            {
                saved.archive_summaries.entries[0].root = ushort.MaxValue;
                foreach (var item in saved.typed_archive.events) item.used = 1;
            }
            diary = LovePlusLoverDiaryArchive.Restore(Array.Empty<LovePlusLoverDiaryDaySnapshot>(), saved);
            if (historical) { diary.ArchiveCurrentDay(); diary.BeginCurrentDay(Date.AddDays(1)); }
            return diary;
        }

        private static void CheckCompleted(JToken golden, string kind, bool historical)
        {
            var source = Source(kind == "day17" ? 17 : 2, kind, historical);
            var before = Json(source);
            var saved = source.FindDay(Date);
            var old = JsonConvert.SerializeObject(saved.archive_summaries);
            var selected = LovePlusLoverDiaryDayCopy(saved.archive_summaries.entries[0]);
            //The separately selected manager is not the pending manager.
            selected.clock = LovePlusLoverArchiveSummaryState.EncodeClock(Date.AddHours(2));
            selected.record_2c = 0x87654321;
            selected.context.abilities[0] = 99;
            var commands = new NativeCommandRegistry();
            commands.Register(6000, _ => ScenarioCommandResult.Suspended(new ScenarioAsyncTicket(
                ScenarioTicketKind.Choice, 5, "explicit-deferred-component-choice")));
            commands.Register(909, _ => ScenarioCommandResult.Completed(0x12345678));
            var vm = new ScenarioRuntime(new ScenarioGameState(), commands) { ScriptWeather = 3 };
            using (var capture = LovePlusLoverEventArchiveCapture.BeginSelectedDeferredEvent(vm, commands, source,
                selected, 0, 0x1403a8004400002bul, _ => new LovePlusCoordinateAppearance(), () => 2))
            {
                Need(Json(source) == before && JsonConvert.SerializeObject(source.FindDay(Date).archive_summaries) == old,
                    "Preparing a deferred capture changed the source summary.");
                Need(vm.Start(Script(6000, 909)) == ScenarioRuntimeStatus.Suspended, "Component did not actually wait for input.");
                Reject(() => capture.Complete(vm), "A suspended historical root published.");
                Need(vm.Resume(vm.PendingTicket, 2) == ScenarioRuntimeStatus.Completed, "Actual root END was not reached.");
                var completed = capture.Complete(vm);
                var result = completed.FindDay(Date);
                var actual = result.archive_summaries.entries[0];
                Need(actual.root == (ushort)golden["summary_after"]["root"] &&
                    actual.flags == (uint)golden["summary_after"]["flags"], "Same-index replacement differs from original3aa520/3aa6b0.");
                Need(result.archive_summary_indices.SequenceEqual(saved.archive_summary_indices) &&
                    JsonConvert.SerializeObject(result.slots) == JsonConvert.SerializeObject(saved.slots) &&
                    JsonConvert.SerializeObject(result.events) == JsonConvert.SerializeObject(saved.events),
                    "Replacement appended or relinked a Day entry.");
                Need(result.archive_summaries.count == saved.archive_summaries.count &&
                    result.archive_summaries.head == saved.archive_summaries.head, "Replacement sorted or changed manager count.");
                Need(result.native_flags == saved.native_flags && result.native_observed_clock == saved.native_observed_clock,
                    "Type7 replacement reset the Day flags or resampled its independent observation clock.");
                var preserved = LovePlusLoverDiaryDayCopy(actual);
                preserved.root = saved.archive_summaries.entries[0].root;
                preserved.flags = saved.archive_summaries.entries[0].flags;
                Need(JsonConvert.SerializeObject(preserved) == JsonConvert.SerializeObject(saved.archive_summaries.entries[0]),
                    "Replacement lost original clocks, links, context or unknown records.");
                for (var i = 1; i < 20; i++) Need(JsonConvert.SerializeObject(result.archive_summaries.entries[i]) ==
                    JsonConvert.SerializeObject(saved.archive_summaries.entries[i]), "Replacement touched another manager index.");
                var pools = LovePlusLoverDateArchive.FromSnapshot(result.typed_archive);
                Need(pools.CaptureSnapshot().events[actual.root.Value].token == 0x1403a8004400002bul &&
                    pools.ReadWords(actual.root.Value).SequenceEqual(new ushort[] { 2, 0x5678, 0x1234 }),
                    "Actual VM choice/query writers did not populate the new root.");
                var oldRoot = saved.archive_summaries.entries[0].root.Value;
                Need(result.typed_archive.events[oldRoot].used == (byte)(kind == "ordinal-reject-free" ? 1 : 0),
                    "Rejected deletion was reported as reclaimed, or a valid old root was retained.");
                if (historical) Need(JsonConvert.SerializeObject(completed.CaptureCurrentSnapshot()) ==
                    JsonConvert.SerializeObject(source.CaptureCurrentSnapshot()), "Historical publication changed the independent live day.");
                var restored = LovePlusLoverDiaryArchive.Restore(completed.CaptureArchivedSnapshot(), completed.CaptureCurrentSnapshot());
                Need(Json(restored) == Json(completed), "Deferred pools did not survive their normal disk shape.");
                Reject(() => capture.Complete(vm), "Deferred capture published twice.");
                Need(Json(source) == before, "Deferred completion mutated the source transaction.");
            }
        }

        private static LovePlusLoverArchiveSummaryState.Entry LovePlusLoverDiaryDayCopy(LovePlusLoverArchiveSummaryState.Entry entry) =>
            JsonConvert.DeserializeObject<LovePlusLoverArchiveSummaryState.Entry>(JsonConvert.SerializeObject(entry));

        private static void CheckSelection(JObject golden)
        {
            foreach (var row in golden["chains"]["rows"])
            {
                var selected = new LovePlusLoverArchiveSummaryState.Entry {
                    used = 1, clock = LovePlusLoverArchiveSummaryState.EncodeClock((DateTime)row["selected"]) };
                var current = new LovePlusLoverArchiveSummaryState.Snapshot {
                    entries = new LovePlusLoverArchiveSummaryState.Entry[20] };
                current.entries[0] = new LovePlusLoverArchiveSummaryState.Entry {
                    used = (byte)row["current_original"]["used"], clock = (ulong)row["current_original"]["clock"] };
                var selection = LovePlusLoverDeferredDiarySelection.Resolve(selected, current, 0);
                Need(selection.Historical == (bool)row["prepared"]["historical"] &&
                    selection.SceneClock == (DateTime)row["selected"], "Type7 owner selection differs from actual dual3a97c8.");
                current.entries[0].used = 0; current.entries[0].clock = null;
                Need(LovePlusLoverDeferredDiarySelection.Resolve(selected, current, 0).CurrentSummaryClock == new DateTime(2000, 1, 1),
                    "Known unused row was confused with unknown or a Day header clock.");
                current.entries[0].used = 1;
                Reject(() => LovePlusLoverDeferredDiarySelection.Resolve(selected, current, 0), "Used row with unknown clock defaulted to zero.");
                current.entries[0].used = null;
                Reject(() => LovePlusLoverDeferredDiarySelection.Resolve(selected, current, 0), "Unknown used flag became an empty row.");
                current.entries[0] = null;
                Reject(() => LovePlusLoverDeferredDiarySelection.Resolve(selected, current, 0), "Missing row became a native constructed temporary.");
            }
        }

        private static void CheckUnpublished(string action)
        {
            var source = Source(2); var before = Json(source);
            var commands = new NativeCommandRegistry();
            commands.Register(6000, _ => ScenarioCommandResult.Suspended(new ScenarioAsyncTicket(ScenarioTicketKind.Choice, 5, "component-wait")));
            commands.Register(203, _ => ScenarioCommandResult.Completed());
            var vm = new ScenarioRuntime(new ScenarioGameState(), commands) { ScriptWeather = 3 };
            using (var capture = LovePlusLoverEventArchiveCapture.BeginDeferredEvent(vm, commands, source, false, Date, 0, 0x1403a8004400002bul,
                _ => new LovePlusCoordinateAppearance(), () => 2))
            {
                vm.Start(Script(6000, 203));
                if (action == "abort") capture.Dispose();
                else if (action == "fault") vm.ReportExternalFailure(new InvalidOperationException("Explicit deferred component failure."));
                else
                {
                    vm.Resume(vm.PendingTicket, 2);
                    Need(capture.Complete(vm) == null && capture.UnavailableReason != null,
                        "Unrestored selected-token owner published a supposedly complete archive.");
                }
                if (action != "unrestored") Reject(() => capture.Complete(vm), "Cancelled or failed deferred capture published.");
                Need(Json(source) == before, "Failed deferred capture changed the source day.");
            }
        }

        private static void CheckRejected(JToken row, string kind)
        {
            Need(row["begin"]["thrown"].Type != JTokenType.Null, "Native boundary did not actually throw.");
            var source = Source(kind == "day-full18" ? 18 : 2, kind); var before = Json(source);
            var commands = new NativeCommandRegistry(); var vm = new ScenarioRuntime(new ScenarioGameState(), commands);
            Reject(() => LovePlusLoverEventArchiveCapture.BeginDeferredEvent(vm, commands, source, false, Date,
                kind == "none-index" ? ushort.MaxValue : (ushort)0, 0x1403a8004400002bul, _ => new LovePlusCoordinateAppearance(), () => 2),
                "Unusable deferred source was accepted.");
            Need(Json(source) == before, "Rejected preparation partially published pools.");
        }
        private static ScenarioObjectIr Script(params uint[] native) => new ScenarioObjectIr {
            entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
            blocks = new[] { new ScenarioBasicBlock { label = "main", operations = native.Select((id, n) =>
                new ScenarioOperation { op = "call_native", function_id = id, argument_count = id == 203 ? 1 : 0,
                    source_offsets = new[] { n }, arguments = id == 203 ? new[] { new ScenarioArgument { push_index = 0,
                        value = new ScenarioExpression { kind = "constant", value = 0 } } } : Array.Empty<ScenarioArgument>() }).ToArray(),
                state_out = new ScenarioBlockState { accumulator = new ScenarioExpression { kind = "constant", value = 0 },
                    condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                terminator = new ScenarioTerminator { op = "return", value = new ScenarioExpression { kind = "constant", value = 0 } } } } };
        private static string Json(LovePlusLoverDiaryArchive diary) => JsonConvert.SerializeObject(new {
            current = diary.CaptureCurrentSnapshot(), archived = diary.CaptureArchivedSnapshot() });
        private static void Need(bool value, string message) { checks++; if (!value) throw new InvalidOperationException(message); }
        private static void Reject(Action action, string message)
        {
            try { action(); } catch (Exception error) when (error is InvalidOperationException || error is ArgumentException || error is NotSupportedException)
            { checks++; return; }
            throw new InvalidOperationException(message);
        }
    }
}
