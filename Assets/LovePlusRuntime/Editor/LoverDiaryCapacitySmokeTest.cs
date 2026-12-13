using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Demo;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDiaryCapacitySmokeTest
    {
        internal static readonly DateTime Day = new DateTime(2026, 10, 31);
        internal static readonly LovePlusLoverDiaryContextSnapshot Context = new LovePlusLoverDiaryContextSnapshot
            { girl = 0, abilities = new[] { 1, 2, 3, 4 } };
        internal const ulong Token = 0x1003a8003a0003e8ul;
        private static int checks;
        public static void RunFromCommandLine()
        {
            checks = 0;
            var native = JObject.Parse(File.ReadAllText("tools/data/lover_type3_diary_capacity_native.json"));
            foreach (JObject row in native["rows"].Where(r => (string)r["plan_presence"] == "present")) Live(row, native);
            foreach (JObject row in native["insert_only"]) Insert(row);
            ProjectionLimit();
            CursorBoundaries();
            PastActionCapacity();
            LoverDateReturnTransactionSmokeTest.RunCapacityFromCommandLine();
            LoverDateReturnTransactionSmokeTest.RunFromCommandLine();
            LoverDateFoodProcessSmokeTest.RunFromCommandLine();
            LoverDiarySmokeTest.RunFromCommandLine();
            LoverScheduleExecutionSmokeTest.RunFromCommandLine();
            LoverOfflineScheduleSmokeTest.RunFromCommandLine();
            LoverEventArchiveSmokeTest.RunHomeRegressionsFromCommandLine(); //Existing aggregate exits last.
        }

        private static void PastActionCapacity()
        {
            var folder = Path.Combine(Path.GetTempPath(), "lover-past-capacity-" + Guid.NewGuid().ToString("N"));
            try
            {
                foreach (var kind in new[] { "day18", "events192", "summaries20-locked" })
                foreach (var subtype in new byte[] { 10, 0 })
                {
                    var path = Path.Combine(folder, kind + "-" + subtype);
                    var persistent = new LovePlusPersistentSession(new LovePlusJsonSaveStore(path));
                    persistent.StartNewGame(); persistent.StoryMode.BeginOpening(); persistent.StoryMode.CompleteOpening();
                    persistent.Progression.FriendMode.Complete(0);
                    persistent.Progression.LoverMode.CompleteConfession(0, persistent.Progression.Relationship(0),
                        persistent.Progression.Calendar.OriginalDate);
                    persistent.StoryMode.CompleteFriendMode();
                    var scheduler = new LovePlusStoryModeSession(persistent.Progression, persistent.ScenarioState,
                        persistent.StoryMode, LovePlusStoryModeDemoContent.Create());
                    scheduler.InitializeLoverHome(observedTime: Day.AddHours(9));
                    var planner = new LovePlusLoverSchedulePlanningSession(persistent.Progression, persistent.ScenarioState,
                        scheduler.LoverCurrentDay, (state, plan) =>
                        {
                            var rows = new IReadOnlyList<LovePlusLoverScheduleCandidate>[4];
                            for (var i = 0; i < 4; i++) rows[i] = new[] { new LovePlusLoverScheduleCandidate((byte)(3 + i)) };
                            return rows;
                        });
                    Need(planner.TryCommit(null, null, out _), "Past capacity plan failed.");
                    var diary = CreateDiary(kind, 0, Day);
                    typeof(LovePlusStoryModeState).GetMethod("CommitLoverDiary",
                        System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                        .Invoke(persistent.StoryMode, new object[] { diary });
                    var before = JsonConvert.SerializeObject(diary.CaptureCurrentSnapshot());
                    persistent.ScenarioState.WriteBitFlag(0x04000695, 0);
                    Need(scheduler.TryBeginDueLoverAction(Day.AddHours(18), (state, day, slot, time) =>
                        new LovePlusLoverScheduleEvent(3, subtype, Token, time), out var selected, out var result) &&
                        selected == null && !scheduler.IsExecutingLoverAction && result != null &&
                        persistent.ScenarioState.ReadBitFlag(0x04000695) == (subtype == 10 ? 1u : 0u),
                        "Declined past recording blocked the action, lost its marker or bypassed the original group gate.");
                    var completed = persistent.StoryMode.LoverDiary.CaptureCurrentSnapshot();
                    Need(completed.slots[0].grade == result.Grade && completed.slots[0].category == 3 &&
                        completed.archive_summary_indices.SequenceEqual(diary.CaptureCurrentSnapshot().archive_summary_indices) &&
                        before == JsonConvert.SerializeObject(diary.CaptureCurrentSnapshot()),
                        "Past capacity changed its source or lost the actual outcome.");
                    persistent.Save();
                    var loaded = new LovePlusPersistentSession(new LovePlusJsonSaveStore(path));
                    Need(loaded.TryLoad() && loaded.ScenarioState.ReadBitFlag(0x04000695) == (subtype == 10 ? 1u : 0u) &&
                        JsonConvert.SerializeObject(loaded.StoryMode.LoverDiary.CaptureCurrentSnapshot()) == JsonConvert.SerializeObject(completed),
                        "Past capacity result/seen marker failed formal disk reload.");
                }
            }
            finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
            Debug.Log("LOVEPLUS_PAST_ACTION_CAPACITY_OK actual due/FFFF/seen/group0-gate/outcome/source/disk-reload cases=6");
        }

        internal static LovePlusLoverDiaryArchive CreateDiary(string kind, byte writer, DateTime day, byte? flags = 0)
        {
            var diary = new LovePlusLoverDiaryArchive(); diary.BeginCurrentDay(day);
            var snapshot = diary.CaptureCurrentSnapshot();
            var summaries = LovePlusLoverArchiveSummaryState.CreateNew();
            var archive = LovePlusLoverDateArchive.CreateNew();
            var count = kind == "day18" ? 18 : kind.StartsWith("summaries20") ? 20 : 1;
            for (var i = 0; i < count; i++)
            {
                var root = archive.BeginRecord();
                var entry = LovePlusLoverArchiveSummaryState.CreateCaptured((ulong)(i + 1), (ulong)(i + 1), 10, root, 0x01020304, Context);
                Need(summaries.TryCommitCaptured(entry, archive, out var commit), "Could not prepare actual complete capacity owners.");
                summaries = commit.Summaries; archive = commit.Archive;
            }
            snapshot.archive_summaries = summaries.CaptureSnapshot();
            if (kind == "summaries20-locked") foreach (var entry in snapshot.archive_summaries.entries) entry.locked = 1;
            snapshot.typed_archive = archive.CaptureSnapshot();
            if (kind == "events192") foreach (var entry in snapshot.typed_archive.events) entry.used = 1;
            snapshot.typed_archive.event_cursor.enabled = writer;
            snapshot.archive_summary_indices = kind.StartsWith("summaries20") ? Array.Empty<ushort>() :
                Enumerable.Range(0, count).Select(i => (ushort)i).ToArray();
            var plan = LovePlusLoverSchedulePlanState.CreateFresh().CaptureSnapshot();
            snapshot.events = new[] { new LovePlusLoverDiaryEventSnapshot { date = day.AddHours(9).ToString("O"), subtype = 10,
                token = Token, flags = 1, context = Context, plan = plan } };
            for (var slot = 0; slot < 4; slot++) snapshot.slots[slot] = new LovePlusLoverDiarySlotSnapshot
                { category = (byte)(40 - slot), grade = (byte)(5 - slot), event_index = 0, archive_summary_index = 0, present = 1 };
            snapshot.native_flags = flags; snapshot.native_observed_clock = 1111;
            return LovePlusLoverDiaryArchive.Restore(diary.CaptureArchivedSnapshot(), snapshot);
        }

        private static void Live(JObject row, JObject native)
        {
            var kind = (string)row["kind"]; var writer = (byte)row["initial_writer"];
            var clock = Day.AddHours((int)row["hour"]).AddMinutes(47).AddSeconds(45).AddMilliseconds(678);
            var observation = Day.AddHours(18).AddMinutes(29).AddSeconds(16).AddMilliseconds(123);
            var diary = CreateDiary(kind, writer, Day); var source = JsonConvert.SerializeObject(diary.CaptureCurrentSnapshot());
            var plan = LovePlusLoverSchedulePlanState.CreateFresh().CaptureSnapshot(); plan.active_slot = 2;
            for (var i = 0; i < 4; i++) { plan.slots[i].category = (byte)native["categories"][i]; plan.slots[i].grade = (byte)native["grades"][i]; }
            plan.slots[2].event_state = new LovePlusLoverSchedulePlanEventSnapshot { type = 3, subtype = 10, token = Token, date = clock.ToString("O") };
            var planBefore = JsonConvert.SerializeObject(plan);
            var commands = new NativeCommandRegistry(); commands.Register(909, _ => ScenarioCommandResult.Completed(0x12345678));
            var vm = new ScenarioRuntime(new ScenarioGameState(), commands) { ScriptWeather = 1 };
            using (var capture = new LovePlusLoverEventArchiveCapture(vm, commands, diary, clock, Token, 10,
                Context, plan, 2, _ => new LovePlusCoordinateAppearance(), () => 0, observation))
            {
                Need(vm.Start(Program(909)) == ScenarioRuntimeStatus.Completed, "Capacity interrupted the real ordinary VM.");
                var result = capture.Complete(vm); var after = result.CaptureCurrentSnapshot();
                for (var slot = 0; slot < 4; slot++)
                {
                    var expected = row["after"]["slots"][slot]; var actual = after.slots[slot];
                    Need(actual.category == (byte)expected["category"] && actual.grade == (byte)expected["grade"] &&
                        actual.archive_summary_index == (ushort)expected["event_index"] && actual.present == (byte)expected["present"],
                        "Original Type3 clock-slot/category/grade/FFFF/present differs: " + kind + "/" + row["hour"]);
                }
                Need(after.archive_summary_indices.Length == (int)row["after"]["day_count"] && after.native_flags == 1 &&
                    after.native_observed_clock == (ulong)row["after"]["observed_clock"], "Type3 count/observation differs: " + kind + "/" + row["hour"]);
                Need(after.typed_archive.events.Count(e => e.used != 0) == (int)row["after"]["pool"]["event_count"] &&
                    after.typed_archive.words.Count(w => w.sequence != ushort.MaxValue) == (int)row["after"]["pool"]["words"],
                    "Type3 discarded real typed writer state.");
                Need(source == JsonConvert.SerializeObject(diary.CaptureCurrentSnapshot()) && planBefore == JsonConvert.SerializeObject(plan),
                    "Private ordinary capture changed its source/plan.");
                Reject(() => capture.Complete(vm));
                Need(JsonConvert.SerializeObject(LovePlusLoverDiaryArchive.Restore(result.CaptureArchivedSnapshot(), after).CaptureCurrentSnapshot()) ==
                    JsonConvert.SerializeObject(after), "Type3 links failed serialization.");
            }
        }

        private static void Insert(JObject row)
        {
            var kind = (string)row["kind"]; var diary = CreateDiary(kind, (byte)row["initial_writer"], Day);
            var before = diary.CaptureCurrentSnapshot(); var day = diary.Current;
            var clock = Day.AddHours((int)row["hour"]).AddMinutes(47).AddSeconds(45).AddMilliseconds(678);
            var index = day.RecordEvent(clock, 10, Token, Context, LovePlusLoverSchedulePlanState.CreateFresh().CaptureSnapshot(), (bool)row["link"]);
            var after = day.CaptureSnapshot();
            Need(index == (ushort)row["result"] && after.native_flags == 0 && after.native_observed_clock == 1111,
                "Insertion-only return/day flags/clock differ.");
            for (var slot = 0; slot < 4; slot++)
            {
                var e = row["after"]["slots"][slot]; var a = after.slots[slot];
                Need(a.archive_summary_index == (ushort)e["event_index"] && a.present == (byte)e["present"] &&
                    a.category == (byte)e["category"] && a.grade == (byte)e["grade"], "3aa24c begin/publication failure link differs.");
            }
            Need(after.archive_summary_indices.Length == (int)row["after"]["count"] &&
                after.typed_archive.events.Count(e => e.used != 0) == (int)row["after"]["pool"]["event_count"], "Insertion-only typed root was lost.");
            if (kind == "day18" || kind == "events192") Need(JsonConvert.SerializeObject(before) == JsonConvert.SerializeObject(after),
                "Declined insertion changed old records.");
        }

        private static void ProjectionLimit()
        {
            var diary = CreateDiary("normal", 1, Day); var snapshot = diary.CaptureCurrentSnapshot();
            snapshot.events = Enumerable.Range(0, 18).Select(_ => JsonConvert.DeserializeObject<LovePlusLoverDiaryEventSnapshot>(JsonConvert.SerializeObject(snapshot.events[0]))).ToArray();
            var day = LovePlusLoverDiaryDay.Restore(snapshot);
            Need(day.RecordEvent(Day.AddHours(12), 10, Token, Context, LovePlusLoverSchedulePlanState.CreateFresh().CaptureSnapshot()) == 1,
                "Legacy UI capacity replaced the actual native manager ID.");
            var after = day.CaptureSnapshot(); Need(after.events.Length == 18 && after.slots[1].event_index == ushort.MaxValue &&
                after.slots[1].archive_summary_index == 1 && after.slots[1].present == 1,
                "A native-only link fabricated or overflowed the legacy UI projection.");
            LovePlusLoverDiaryDay.Restore(after);
            Debug.Log("LOVEPLUS_TYPE3_CAPACITY_OK checks=" + checks + " original64-live/80-insert/EventClock-slot/real-ID/source/legacy-projection");
        }

        private static void CursorBoundaries()
        {
            var archive = LovePlusLoverDateArchive.CreateNew();
            Need(archive.CaptureSnapshot().word_cursor.search == ushort.MaxValue && archive.CaptureSnapshot().event_cursor.search == 0,
                "Actual Word/Event constructor search values were normalized together.");
            archive.BeginRecord(); var snapshot = archive.CaptureSnapshot();
            snapshot.event_cursor.search = ushort.MaxValue;
            snapshot.events[0].word = 0;
            for (var i = 0; i < 1024; i++) snapshot.words[i] = new LovePlusLoverDateArchive.Word
                { sequence = (ushort)i, value = (ushort)(4096 + i), next = i == 1023 ? ushort.MaxValue : (ushort)(i + 1) };
            archive = LovePlusLoverDateArchive.FromSnapshot(snapshot);
            var before = JsonConvert.SerializeObject(archive.CaptureSnapshot());
            using (var reader = new LovePlusLoverDateArchiveReader(archive))
            {
                Need(reader.Select(0, 0), "Valid full-bank sentinel snapshot was rejected for reading.");
                for (var i = 0; i < 1024; i++)
                {
                    ushort value = 0; var more = reader.ReadWord(ref value);
                    Need(value == 4096 + i && more == (i < 1023), "Full-bank original terminal word was lost.");
                }
            }
            Need(before == JsonConvert.SerializeObject(archive.CaptureSnapshot()), "Read-only sentinel snapshot changed its source.");
            snapshot = archive.CaptureSnapshot(); snapshot.events[0].word = ushort.MaxValue;
            archive = LovePlusLoverDateArchive.FromSnapshot(snapshot);
            before = JsonConvert.SerializeObject(archive.CaptureSnapshot());
            Reject(() => archive.AppendWord(123));
            Need(before == JsonConvert.SerializeObject(archive.CaptureSnapshot()), "Unsupported out-of-pool writer partially changed records.");
            Debug.Log("LOVEPLUS_ARCHIVE_SEARCH_SENTINEL_OK constructors/full1024-read/terminal-word/source/unsupported-write");
        }

        internal static ScenarioObjectIr Program(uint native) => new ScenarioObjectIr
        {
            entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
            blocks = new[] { new ScenarioBasicBlock { label = "main", operations = new[] { new ScenarioOperation
                { op = "call_native", function_id = native, argument_count = 0, source_offsets = new[] { 1 }, arguments = Array.Empty<ScenarioArgument>() } },
                state_out = new ScenarioBlockState { accumulator = new ScenarioExpression { kind = "constant", value = 0 }, condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                terminator = new ScenarioTerminator { op = "return", value = new ScenarioExpression { kind = "constant", value = 0 } } } }
        };
        internal static void Need(bool valid, string message) { checks++; if (!valid) throw new InvalidOperationException(message); }
        private static void Reject(Action action) { try { action(); } catch (InvalidOperationException) { return; } throw new InvalidOperationException("Duplicate capture published."); }
    }
}
