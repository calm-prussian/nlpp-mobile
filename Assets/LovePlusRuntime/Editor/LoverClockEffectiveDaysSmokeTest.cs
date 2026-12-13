using System;
using System.IO;
using System.Linq;
using LovePlus.Demo;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverClockEffectiveDaysSmokeTest
    {
        private static int checks;
        private static JArray calendarProof;
        public static void RunFromCommandLine()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_clock_effective_days_native.json")));
            calendarProof = (JArray)JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_clock_calendar_completion_native.json")))["rows"];
            var database = LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes(Path.Combine(root, "unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes")));
            var directory = Path.Combine(root, "build/lover-clock-effective-days-20261101/saves");
            Directory.CreateDirectory(directory);
            var index = 0;
            foreach (var group in new[] { "matrix", "ordering", "cutoff", "zero_effective_rewind", "nonzero_counters" })
                foreach (var row in proof[group])
                {
                    var previous = (DateTime)row["previous"]; var target = (DateTime)row["target"];
                    var diary = LovePlusLoverDiaryDay.Create(previous);
                    foreach (var input in row["input_history"]) Capture(diary, (DateTime)input["observation"], (DateTime)input["scheduled"]);
                    var before = JsonConvert.SerializeObject(diary.CaptureSnapshot());
                    Need(LovePlusLoverClockDayAdvance.Resolve(previous, target, diary) == (int)row["effective_days"], "Effective delta differs from complete4d10b8.");
                    Need(JsonConvert.SerializeObject(diary.CaptureSnapshot()) == before, "Clock query changed Diary.");
                    if ((int)row["profile_62"] == 0 && (int)row["special_210"] == 0)
                        VerifyHome(Path.Combine(directory, (index++).ToString()), previous, target, diary, (int)row["effective_days"], database);
                }
            VerifyCalendarCompletion(Path.Combine(directory, "calendar"), database);
            VerifyRawPrelude(Path.Combine(directory, "prelude"), database);
            VerifyPartial();
            VerifyUnknownHead(Path.Combine(directory, "partial"), database);
            VerifyExplicit(Path.Combine(directory, "explicit"), database);
            VerifyActiveRecovery(Path.Combine(directory, "active"), database);
            Debug.Log("LOVEPLUS_CLOCK_EFFECTIVE_DAYS_OK checks=" + checks + " native groups=5 formal Home save/reload, partial records, explicit synchronization");
        }

        private static void Capture(LovePlusLoverDiaryDay day, DateTime scriptClock, DateTime observation)
        {
            Need(day.TryGetArchiveOwners(out _, out var archive, out _), "Fresh daily archive unavailable.");
            var root = archive.BeginRecord();
            var capture = LovePlusLoverArchiveSummaryState.CreateCaptured(LovePlusLoverArchiveSummaryState.EncodeClock(scriptClock),
                LovePlusLoverArchiveSummaryState.EncodeClock(observation), 1, root, 0x02000000,
                new LovePlusLoverDiaryContextSnapshot { girl = 0, abilities = new[] { 1, 2, 3, 4 } });
            Need(day.TryCommitCapturedSummary(capture, archive, out _), "Actual summary capture failed.");
        }

        private static LovePlusPersistentSession Create(string directory, DateTime now, LovePlusFriendConditionDatabase database)
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
            var session = new LovePlusPersistentSession(new LovePlusJsonSaveStore(directory), localNowProvider: () => now);
            session.StartNewGame(); session.StoryMode.BeginOpening(); session.StoryMode.CompleteOpening();
            session.Progression.FriendMode.Complete(0);
            session.Progression.LoverMode.CompleteConfession(0, session.Progression.Relationship(0),
                new LovePlusOriginalCalendarDate(2000, 1, 1, LovePlusOriginalCalendarDateSeed.Id));
            session.StoryMode.CompleteFriendMode(); Host(session, database).InitializeLoverHome(observedTime: now);
            return session;
        }

        private static void Seed(LovePlusPersistentSession session, LovePlusLoverDiaryDay diary, string directory)
        {
            var document = Save(session);
            document.story_mode.lover_current_diary = diary.CaptureSnapshot();
            document.progression.profile_confession_date = new DateTime(2000, 1, 1).ToString("O");
            document.progression.lover_mode.feeling_previous = 153;
            document.story_mode.lover_current_day.elapsed_days = 17;
            for (var i = 0; i < 4; i++)
            { document.story_mode.lover_current_day.previous_grades[i] = 2; document.story_mode.lover_current_day.previous_categories[i] = 34; }
            new LovePlusJsonSaveStore(directory).Save(session.SlotName, document);
            Need(session.TryLoad(), "Native component owners did not reload.");
            session.ScenarioState.WriteNativeValue(LovePlusLoverStatisticsState.AttendanceKnownKey, 63);
            session.ScenarioState.WriteNativeValue(LovePlusLoverStatisticsState.ConsecutiveDaysKey, 7);
            session.ScenarioState.WriteNativeValue(LovePlusLoverStatisticsState.AbsentDaysKey, 5);
            session.ScenarioState.WriteNativeValue(LovePlusLoverStatisticsState.ApplicationAbsentDaysKey, 5);
            session.ScenarioState.WriteBitFlag(0x04000635, 1);
            session.ScenarioState.WriteU8Flag(0x0400088f, 5);
        }

        private static void VerifyHome(string directory, DateTime previous, DateTime target, LovePlusLoverDiaryDay diary,
            int effective, LovePlusFriendConditionDatabase database)
        {
            var session = Create(directory, previous, database); Seed(session, diary, directory);
            var diaryBefore = JsonConvert.SerializeObject(session.StoryMode.LoverDiary.CaptureCurrentSnapshot());
            Host(session, database).ObserveLoverClock(target);
            var day = session.StoryMode.LoverCurrentDay.CaptureSnapshot(); var raw = (target.Date - previous.Date).Days;
            Need(day.elapsed_days == 17 + Math.Max(0, effective), "Clock+24 used raw date difference.");
            Need(day.previous_grades.All(x => x == (effective < 0 ? 5 : effective > 0 && raw == 1 ? 5 : 2)), "Previous Action copied/reset at wrong boundary.");
            Need(session.ScenarioState.ReadBitFlag(0x04000635) == (effective > 0 ? 0u : 1u), "Daily flags used raw delta.");
            Need(session.ScenarioState.ReadU8Flag(0x0400088f) == (effective > 0 ? Math.Max(0, 5 - effective) : 5), "Pending day byte used raw delta.");
            var stats = new LovePlusLoverStatisticsState(session.ScenarioState);
            Need(stats.TryReadAttendance(8, out var attendance) && attendance == (effective > 0 ? raw < 0 || raw > 1 ? 0 : raw == 1 ? 8 : 7 : 7), "Attendance used effective delta.");
            Need(stats.TryReadAttendance(7, out var absent) && absent == (effective > 0 ? raw < 0 || raw == 1 ? 0 : raw > 1 ? raw : 5 : 5), "Absence used effective delta.");
            if (raw <= 0 && target.Hour < 5 && previous.Hour < 5)
                Need(session.Progression.LoverMode.PreviousFeeling == 153, "No-tick observation erased a known previous feeling.");
            if (effective == 0) Need(JsonConvert.SerializeObject(session.StoryMode.LoverDiary.CaptureCurrentSnapshot()) == diaryBefore, "Zero effective delta reset the live Diary.");
            if (effective > 0) Need(session.StoryMode.LoverDiary.Current.CaptureSnapshot().archive_summaries.head == ushort.MaxValue, "Completed positive branch retained old summary head.");
            session.Save(); Need(session.TryLoad(), "Independent clock/Action dates did not reload.");
            var saved = JsonConvert.SerializeObject(Save(session));
            Host(session, database).ObserveLoverClock(target);
            Need(JsonConvert.SerializeObject(Save(session)) == saved, "Restored clock consumed effective days twice.");
        }

        private static void VerifyPartial()
        {
            var previous = new DateTime(2026, 10, 15, 4, 59, 0); var target = previous.AddDays(1);
            var diary = LovePlusLoverDiaryDay.Create(previous); Capture(diary, previous.AddDays(-2), target.AddDays(5));
            var snapshot = diary.CaptureSnapshot();
            snapshot.typed_archive = null; snapshot.archive_summary_indices = null;
            snapshot.archive_summaries.count = null; snapshot.archive_summaries.record_18 = null;
            for (var i = 0; i < 20; i++) if (i != snapshot.archive_summaries.head) snapshot.archive_summaries.entries[i] = null;
            Need(LovePlusLoverClockDayAdvance.Resolve(previous, target, LovePlusLoverDiaryDay.Restore(snapshot)) == 3, "Unrelated partial pools blocked the original getter.");
            snapshot.archive_summaries.entries[snapshot.archive_summaries.head.Value].clock = null;
            var partial = LovePlusLoverDiaryDay.Restore(snapshot);
            try { LovePlusLoverClockDayAdvance.Resolve(previous, target, partial); throw new Exception("Unknown summary clock became zero."); }
            catch (NotSupportedException) { checks++; }
            Need(LovePlusLoverClockDayAdvance.Resolve(previous.AddMinutes(1), target, partial) == 1, "05:00 read an unneeded Diary owner.");
            snapshot.archive_summaries.head = ushort.MaxValue; snapshot.archive_summaries.entries = null;
            Need(LovePlusLoverClockDayAdvance.Resolve(previous, target, LovePlusLoverDiaryDay.Restore(snapshot)) == 1, "Known empty head needed unrelated records.");
        }

        private static void VerifyCalendarCompletion(string directory, LovePlusFriendConditionDatabase database)
        {
            foreach (var effective in new[] { -1, 0 })
            foreach (var hour in new[] { 4, 5, 12, 18 })
            foreach (var matches in new[] { false, true })
            {
                var previous = new DateTime(2026, 10, 15, 4, 59, 0); var target = previous.AddDays(-1).Date.AddHours(hour).AddMinutes(30);
                var path = Path.Combine(directory, effective + "-" + hour + "-" + matches);
                var diary = LovePlusLoverDiaryDay.Create(previous);
                Capture(diary, effective < 0 ? previous.Date : target.Date, previous.AddDays(7));
                var session = Create(path, previous, database); Seed(session, diary, path);
                var document = Save(session);
                document.story_mode.lover_current_day.calendar_observed_at = (matches ? target : previous).ToString("O");
                document.progression.lover_mode.feeling = 200; document.progression.lover_mode.friendship = 0;
                new LovePlusJsonSaveStore(path).Save(session.SlotName, document); Need(session.TryLoad(), "Independent calendar fixture did not load.");
                new LovePlusLoverClockRecoveryState(session.ScenarioState).ObserveQuestTimeBits(255);
                var state = session.ScenarioState; var expectedState = ScenarioGameState.FromSnapshot(state.CaptureSnapshot());
                var golden = calendarProof.Single(row => (int)row["feeling_before"] == 200 && (int)row["effective"] == effective &&
                    ((DateTime)row["target"]).Hour == hour && (bool)row["calendar_matches"] == matches);
                var expected = (int)golden["feeling_after"];
                expectedState.NextRandom(570); //One first telephone timer, not another for4cf2e0.
                Host(session, database).ObserveLoverClock(target);
                Need(session.Progression.LoverMode.Feeling == expected, "4cf2e0 completion differs effective=" + effective + " hour=" + hour + " calendar=" + matches + " expected=" + expected + " actual=" + session.Progression.LoverMode.Feeling);
                Need(new LovePlusLoverClockRecoveryState(state).TryReadQuestTimeBits(out var quest) && quest == (hour < 5 || !matches ? 0 : effective == 0 && hour < 15 ? 252 : 255),
                    "Midnight completion omitted its independent05:00 prelude.");
                if (hour < 5 || matches) Need(session.Progression.LoverMode.PreviousFeeling == 153, "No-tick calendar completion erased known previous feeling.");
                Need(state.CaptureRandomState().SequenceEqual(expectedState.CaptureRandomState()), "Second prelude discarded the prepared telephone timer/RNG.");
                Need(session.StoryMode.LoverCurrentDay.ElapsedDays == 17 && session.StoryMode.LoverCurrentDay.Date == (effective == 0 ? previous.Date : target.Date),
                    "Calendar completion changed accumulated days or retained Action date.");
                session.Save(); Need(session.TryLoad(), "Completed calendar feeling did not reload.");
                var saved = JsonConvert.SerializeObject(Save(session)); Host(session, database).ObserveLoverClock(target);
                Need(JsonConvert.SerializeObject(Save(session)) == saved, "Calendar completion replayed after reload.");
            }
        }

        private static void VerifyRawPrelude(string directory, LovePlusFriendConditionDatabase database)
        {
            var previous = new DateTime(2026, 10, 15, 4, 59, 0); var target = previous.AddMinutes(1);
            var session = Create(directory, previous, database);
            var recovery = new LovePlusLoverClockRecoveryState(session.ScenarioState);
            recovery.ObserveQuestTimeBits(255);
            var parent = new LovePlusLoverDateParentReturn(session.ScenarioState);
            parent.SetFlag(39, 1); parent.SetFlag(41, 1);
            session.ScenarioState.WriteBitFlag(0x0400000b, 1);
            var phone = LovePlusLoverTelephoneManagerSession.For(session.ScenarioState); var revision = phone.Revision;
            Host(session, database).ObserveLoverClock(target);
            Need(recovery.TryReadQuestTimeBits(out var bits) && bits == 0 && session.ScenarioState.ReadBitFlag(0x0400000b) == 0,
                "05:00 prelude was gated by effective positive days.");
            Need(phone.Revision == revision + 1 && parent.TryReadFlag(39, out var flag39) && !flag39 &&
                parent.TryReadFlag(41, out var flag41) && !flag41, "Clock prelude omitted its actual telephone reset.");
            Need(session.StoryMode.LoverCurrentDay.ElapsedDays == 0, "05:00 alone increased calendar days.");
        }

        private static void VerifyUnknownHead(string directory, LovePlusFriendConditionDatabase database)
        {
            var previous = new DateTime(2026, 10, 15, 4, 59, 0);
            var diary = LovePlusLoverDiaryDay.Create(previous); Capture(diary, previous.AddDays(-2), previous);
            var session = Create(directory, previous, database); Seed(session, diary, directory);
            var document = Save(session);
            document.story_mode.lover_current_diary.archive_summaries.entries[0].clock = null;
            new LovePlusJsonSaveStore(directory).Save(session.SlotName, document);
            Need(session.TryLoad(), "Partial head save did not load.");
            var saved = JsonConvert.SerializeObject(Save(session));
            var phone = LovePlusLoverTelephoneManagerSession.For(session.ScenarioState); var revision = phone.Revision;
            var fashion = new LovePlusLoverHomeFashionState(0);
            try { Host(session, database).ObserveLoverClock(previous.AddDays(1), homeFashion: fashion); throw new Exception("Unknown live head was fabricated."); }
            catch (NotSupportedException) { checks++; }
            Need(saved == JsonConvert.SerializeObject(Save(session)) && phone.Revision == revision && fashion.Revision == 0,
                "Unknown head rejection leaked clock, telephone, Fashion or RNG.");
        }

        private static void VerifyExplicit(string directory, LovePlusFriendConditionDatabase database)
        {
            foreach (var raw in new[] { -1, 0, 1 })
            {
                var path = Path.Combine(directory, raw.ToString()); var previous = new DateTime(2026, 10, 15, 4, 59, 0);
                var target = previous.AddDays(raw); var diary = LovePlusLoverDiaryDay.Create(previous);
                Capture(diary, previous.AddDays(-2), previous.AddDays(7));
                var session = Create(path, previous, database); Seed(session, diary, path);
                Host(session, database).SynchronizeLoverClock(target, new LovePlusLoverHomeFashionState(0));
                Need(session.StoryMode.LoverCurrentDay.ElapsedDays == 19 + raw, "Explicit clock ignored effective delta.");
                var stats = new LovePlusLoverStatisticsState(session.ScenarioState);
                Need(stats.TryReadAttendance(8, out var streak) && streak == (raw == 0 ? 7u : 0u), "Explicit synchronization guessed+210 from effective days.");
                session.Save(); Need(session.TryLoad(), "Explicit early clock did not reload.");
                var saved = JsonConvert.SerializeObject(Save(session));
                Need(!Host(session, database).SynchronizeLoverClock(target, new LovePlusLoverHomeFashionState(0)) &&
                    JsonConvert.SerializeObject(Save(session)) == saved, "Explicit clock applied twice.");
            }
        }

        private static LovePlusSaveDocument Save(LovePlusPersistentSession session) => LovePlusSaveCodec.Capture(
            session.Progression, session.ScenarioState, 1, DateTimeOffset.UnixEpoch, session.StoryMode);

        private static void VerifyActiveRecovery(string directory, LovePlusFriendConditionDatabase database)
        {
            foreach (var days in new[] { 0, 1, 2 })
            {
                var previous = new DateTime(2027, 6, 26, 9, 0, 0);
                var target = previous.AddDays(days).AddMinutes(1);
                var session = Create(Path.Combine(directory, days.ToString()), previous, database);
                session.Progression.PlayerActive.RecordDailyEvent(1);
                session.Progression.PlayerActive.Add(-99);
                session.ScenarioState.WriteNativeValue(LovePlusLoverStatisticsState.ConsecutiveDaysKey, 7);
                var host = Host(session, database);
                host.ObserveLoverClock(target);
                var active = session.Progression.PlayerActive;
                Need(active.Current == (days == 0 ? 0 : days == 1 ? 54 : 34) &&
                    active.DailyBonus == (days == 0 ? 3 : days == 1 ? 20 : 0) &&
                    active.DailyFlags == (days == 0 ? 2u : 0u),
                    "Natural RTC daily Active recovery/streak differs from4d1fa8->3df514.");
                session.Save(); Need(session.TryLoad(), "Daily Active result did not reload.");
                var saved = JsonConvert.SerializeObject(Save(session));
                Host(session, database).ObserveLoverClock(target);
                Need(JsonConvert.SerializeObject(Save(session)) == saved, "Repeated clock observation recovered Active twice.");
            }
            var unknown = Create(Path.Combine(directory, "unknown"), new DateTime(2027, 6, 26, 9, 0, 0), database);
            var document = Save(unknown);
            document.scenario_state.native_values = document.scenario_state.native_values
                .Where(value => value.id != LovePlusLoverStatisticsState.ConsecutiveDaysKey).ToArray();
            new LovePlusJsonSaveStore(Path.Combine(directory, "unknown")).Save(unknown.SlotName, document);
            Need(unknown.TryLoad(), "Partial attendance save did not load.");
            var before = JsonConvert.SerializeObject(Save(unknown));
            try { Host(unknown, database).ObserveLoverClock(new DateTime(2027, 6, 27, 9, 0, 0)); throw new Exception("Unknown streak was fabricated."); }
            catch (NotSupportedException) { checks++; }
            Need(JsonConvert.SerializeObject(Save(unknown)) == before, "Unknown streak leaked partial daily recovery.");
        }
        private static LovePlusStoryModeSession Host(LovePlusPersistentSession session, LovePlusFriendConditionDatabase database) =>
            new LovePlusStoryModeSession(session.Progression, session.ScenarioState, session.StoryMode,
                LovePlusStoryModeDemoContent.Create(), new LovePlusFriendScheduleEventResolver(database));
        private static void Need(bool success, string label) { checks++; if (!success) throw new InvalidOperationException(label); }
    }
}
