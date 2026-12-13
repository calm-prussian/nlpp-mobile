using System;
using System.IO;
using System.Linq;
using LovePlus.Demo;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverClockCrossDaySmokeTest
    {
        private static JArray calendarCompletionRows;
        public static void RunFromCommandLine()
        {
            RunAll(Path.GetFullPath(Path.Combine(Application.dataPath, "..")));
            Debug.Log("LOVEPLUS_CLOCK_CROSSDAY_OK: original dual-plan/Diary resets, retained same-date history, legacy migration, rollback transaction/save and native accumulated-day deadline invariance.");
        }
        public static void RunAll(string root)
        {
            var database = LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes(Path.Combine(root,
                "unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes")));
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_clock_crossday_native.json")));
            calendarCompletionRows = (JArray)JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_clock_calendar_completion_native.json")))["rows"];
            VerifyFlags(root);
            var directory = Path.Combine(Path.GetTempPath(), "lover-crossday-" + Guid.NewGuid().ToString("N"));
            try
            {
                var index = 0;
                foreach (var row in proof["rows"])
                    VerifyNative(Path.Combine(directory, (index++).ToString()), database, row);
                VerifyMigrationAndDeadlines(Path.Combine(directory, "migration"), database);
                VerifyRoomLighting(Path.Combine(directory, "room-lighting"), database);
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        }
        private static void VerifyRoomLighting(string directory, LovePlusFriendConditionDatabase database)
        {
            var bedtime = new DateTime(2026, 12, 1, 23, 0, 0);
            var session = Create(directory, bedtime, database);
            var host = Host(session, database);
            bool LightsOff(DateTime time) => new LovePlusLoverClockRecoveryState(session.ScenarioState).RoomLightsOff(time);
            Need(!LightsOff(bedtime), "The late hour alone switched the lights off.");
            Need(host.BeginLoverSleep(bedtime, _ => null) == null && LightsOff(bedtime),
                "The sleep process did not turn off the lights before returning Home.");
            session.Save();
            Need(session.TryLoad(), "The room lighting fixture did not reload.");
            host = Host(session, database);
            var overnight = bedtime.Date.AddDays(1).AddHours(4).AddMinutes(59);
            host.ObserveLoverClock(overnight);
            Need(LightsOff(overnight), "The lights switched on at midnight or lost their saved state.");
            Need(host.BeginOrContinueLoverSleep(overnight, _ =>
                throw new InvalidOperationException("Midnight reopened the same night's sleep.")) == null,
                "A second sleep started before the 05:00 reset.");
            var dark = LovePlusFriendModeHomeRoomResolver.ResolveRealtime(1, overnight, LightsOff(overnight));
            Need(dark.BackgroundId == 11047 && dark.ResourcePath.EndsWith("/bg_0001_33", StringComparison.Ordinal),
                "Room style 1 did not resolve the original winter lights-off variant.");
            var legacy = Capture(session);
            legacy.progression.lover_mode.sleep.room_lighting_initialized = false;
            new LovePlusLoverClockRecoveryState(session.ScenarioState).ClearPlayerClockMarker();
            legacy.scenario_state = Capture(session).scenario_state;
            var store = new LovePlusJsonSaveStore(directory);
            store.Save(session.SlotName, legacy);
            Need(session.TryLoad(), "The legacy room lighting fixture did not reload.");
            host = Host(session, database);
            host.ObserveLoverClock(overnight);
            Need(LightsOff(overnight), "An old sleep session did not recover its overnight lighting.");
            var wake = overnight.AddMinutes(1);
            host.ObserveLoverClock(wake);
            var recovery = new LovePlusLoverClockRecoveryState(session.ScenarioState);
            Need(!LightsOff(wake) && recovery.TryReadPlayerClockMarker(out var marker) && marker == 0,
                "The 05:00 boundary did not clear the saved lighting marker.");
            var lit = LovePlusFriendModeHomeRoomResolver.ResolveRealtime(1, wake, LightsOff(wake));
            Need(lit.BackgroundId == 11046 && lit.ResourcePath.EndsWith("/bg_0001_32", StringComparison.Ordinal),
                "05:00 must restore the winter night image before sunrise.");
            host.ObserveLoverClock(wake.Date.AddHours(21));
            Need(!LightsOff(wake.Date.AddHours(21)), "A new night reused the previous sleep marker.");
            // Sleep after midnight, pass through daytime, then revisit 23:08 on the same date.
            var early = wake.Date.AddDays(1).AddHours(2);
            host.ObserveLoverClock(early);
            host.BeginOrContinueLoverSleep(early, _ => null);
            Need(LightsOff(early), "The early-morning fixture did not enter sleep.");
            var evening = early.Date.AddHours(23).AddMinutes(8);
            host.ObserveLoverClock(evening);
            Need(!recovery.PlayerHasSlept, "The 05:00 crossing retained last night's sleep.");
            host.BeginOrContinueLoverSleep(evening, _ => null);
            Need(session.Progression.LoverMode.CurrentSleep.Date == evening && LightsOff(evening),
                "A completed sleep on this calendar date blocked the following night.");
            Debug.Log("LOVEPLUS_LOVER_ROOM_LIGHTING_OK: sleep, save reload, midnight, legacy state and 05:00");
        }

        private static void VerifyFlags(string root)
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_clock_rollback_native.json")));
            var bits = proof["bit_ids"].Values<uint>().ToArray(); var bytes = proof["time_ids"].Values<uint>().ToArray();
            var date = new DateTime(2000, 1, 1).AddDays(100);
            foreach (var row in proof["cross_day_flags"])
            {
                var state = new ScenarioGameState(); var recovery = new LovePlusLoverClockRecoveryState(state);
                recovery.ObserveQuestTimeBits((byte)row["quest"]);
                foreach (var flag in bits) state.WriteBitFlag(flag, 1);
                foreach (var flag in bytes) state.WriteU8Flag(flag, 5);
                for (uint i = 0; i < 3; i++) state.WriteBitFlag(0x0400063f + i, ((uint)row["shared"] >> (int)i) & 1);
                recovery.ApplyRollback(date.AddHours((int)row["old_hour"]), date.AddHours((int)row["new_hour"]));
                Need(recovery.TryReadQuestTimeBits(out var quest) && quest == (byte)row["quest_after"], "Cross-day common Quest reset differs.");
                for (var i = 0; i < bits.Length; i++) Need(state.ReadBitFlag(bits[i]) == (uint)row["bits"][i], "Cross-day common bit differs.");
                for (var i = 0; i < bytes.Length; i++) Need(state.ReadU8Flag(bytes[i]) == (uint)row["time"][i], "Cross-day common byte differs.");
                for (uint i = 0; i < 3; i++) Need(state.ReadBitFlag(0x0400063f + i) == (uint)row["shared_after"][(int)i], "Cross-day shared flags differ.");
            }
        }
        private static LovePlusPersistentSession Create(string directory, DateTime now, LovePlusFriendConditionDatabase database)
        {
            var session = new LovePlusPersistentSession(new LovePlusJsonSaveStore(directory), localNowProvider: () => now);
            session.StartNewGame(); session.StoryMode.BeginOpening(); session.StoryMode.CompleteOpening();
            session.Progression.FriendMode.Complete(0);
            session.Progression.LoverMode.CompleteConfession(0, session.Progression.Relationship(0),
                new LovePlusOriginalCalendarDate(2000, 1, 1, LovePlusOriginalCalendarDateSeed.Id));
            session.StoryMode.CompleteFriendMode(); Host(session, database).InitializeLoverHome(observedTime: now);
            return session;
        }
        private static void VerifyNative(string directory, LovePlusFriendConditionDatabase database, JToken row)
        {
            var date = new DateTime(2000, 1, 1).AddDays(100);
            var old = date.AddHours((int)row["old_hour"]);
            var target = date.AddDays((int)row["days"]).AddHours((int)row["hour"]);
            var session = Create(directory, old, database);
            var document = Capture(session);
            for (var i = 0; i < 4; i++)
            {
                var day = document.story_mode.lover_current_day;
                day.categories[i] = day.plan.slots[i].category = (byte)(3 + i);
                day.grades[i] = day.plan.slots[i].grade = (byte)i;
                day.plan.slots[i].action_lock = day.plan.slots[i].external_lock = day.plan.slots[i].event_processed = 1;
                day.previous_categories[i] = (byte)(3 + i); day.previous_grades[i] = (byte)i;
                document.story_mode.lover_current_diary.slots[i].category = (byte)(3 + i);
                document.story_mode.lover_current_diary.slots[i].grade = (byte)i;
            }
            new LovePlusJsonSaveStore(directory).Save(session.SlotName, document); Need(session.TryLoad(), "Seeded native owner save did not load.");
            session.StoryMode.LoverDiary.ArchiveCurrentDay();
            var archivedOld = JsonConvert.SerializeObject(session.StoryMode.LoverDiary.FindArchivedDay(old));
            session.StoryMode.LoverDiary.GetOrCreate(target).RecordOutcome(0, 27, 2);
            var archivedTarget = JsonConvert.SerializeObject(session.StoryMode.LoverDiary.FindArchivedDay(target));
            session.StoryMode.LoverDiary.Current.RecordOutcome(0, 31, 4);
            new LovePlusLoverClockRecoveryState(session.ScenarioState).ObserveQuestTimeBits(255);
            new LovePlusLoverIncomingTelephoneState(session.ScenarioState).ObservePreviousMorningProcessed(1);
            var active = session.Progression.PlayerActive.Current;
            var feeling = session.Progression.LoverMode.Feeling;
            var appointments = JsonConvert.SerializeObject(session.Progression.LoverMode.Appointments.CaptureSnapshot());
            var host = Host(session, database); host.ObserveLoverClock(target, (_, __, ___, ____, _____, ______) =>
                throw new Exception("Backward recovery settled a pending action."));
            for (var i = 0; i < 4; i++)
            {
                var expected = row["current"][i]; var actual = host.LoverCurrentDay.Plan.Record(i);
                Need(actual.Category == (byte)expected["category"] && actual.Grade == (byte)expected["grade"] &&
                    actual.ActionLocked == (byte)expected["locked"] && actual.EventProcessed == (byte)expected["processed"] &&
                    actual.ExternalLocked == (byte)expected["external"], "Original current Action reset differs.");
                var previous = host.LoverCurrentDay.CaptureSnapshot();
                Need(previous.previous_categories[i] == (byte)row["previous"][i]["category"] &&
                    previous.previous_grades[i] == (byte)row["previous"][i]["grade"], "Original previous Action reset differs.");
                var diary = session.StoryMode.LoverDiary.Current.Slot(i); expected = row["diary"][i];
                Need(diary.category == (byte)expected["category"] && diary.grade == (byte)expected["grade"] &&
                    diary.event_index == (ushort)expected["index"] && diary.present == (byte)expected["present"], "Original live Diary reset differs.");
            }
            Need(new LovePlusLoverClockRecoveryState(session.ScenarioState).TryReadQuestTimeBits(out var quest) && quest == (target.Hour >= 5 ? 0 : (byte)row["quest"]),
                "Original full calendar-completion Quest reset differs.");
            Need(new LovePlusLoverIncomingTelephoneState(session.ScenarioState).TryReadPreviousMorningProcessed(out var processed) && processed == 0,
                "Previous morning Action reset did not reach incoming telephone owner.");
            var expectedFeeling = (int)calendarCompletionRows.Single(value => (int)value["feeling_before"] == feeling &&
                (int)value["effective"] == -1 && !(bool)value["calendar_matches"] && ((DateTime)value["target"]).Hour == target.Hour)["feeling_after"];
            Need(session.Progression.PlayerActive.Current == active && session.Progression.LoverMode.Feeling == expectedFeeling &&
                JsonConvert.SerializeObject(session.Progression.LoverMode.Appointments.CaptureSnapshot()) == appointments,
                "Ordinary rollback differs from original4cf2e0 feeling, Active or appointments.");
            Need(JsonConvert.SerializeObject(session.StoryMode.LoverDiary.FindArchivedDay(old)) == archivedOld &&
                JsonConvert.SerializeObject(session.StoryMode.LoverDiary.FindArchivedDay(target)) == archivedTarget &&
                session.StoryMode.LoverDiary.FindDay(target).slots[0].category == 0, "Rollback deleted or exposed archived same-date content as current.");
            session.Save(); Need(session.TryLoad(), "Cross-day save did not reload."); host = Host(session, database);
            Need(JsonConvert.SerializeObject(session.StoryMode.LoverDiary.FindArchivedDay(target)) == archivedTarget &&
                session.StoryMode.LoverDiary.Current.Date == target.Date, "Save merged current and archived same-date owners.");
            var before = JsonConvert.SerializeObject(Capture(session)); host.ObserveLoverClock(target);
            Need(JsonConvert.SerializeObject(Capture(session)) == before, "Same restored clock executed recovery twice.");
        }
        private static void VerifyMigrationAndDeadlines(string directory, LovePlusFriendConditionDatabase database)
        {
            var now = new DateTime(2026, 10, 25, 18, 0, 0); var session = Create(directory, now, database);
            session.StoryMode.LoverDiary.Current.RecordOutcome(0, 34, 2);
            session.StoryMode.LoverDiary.GetOrCreate(now.AddDays(-1)).RecordOutcome(0, 27, 3);
            var document = Capture(session); var current = JsonConvert.SerializeObject(document.story_mode.lover_current_diary);
            document.story_mode.lover_diary = session.StoryMode.LoverDiary.CaptureSnapshot();
            document.story_mode.lover_current_diary = null; document.story_mode.lover_diary_separated = false;
            var store = new LovePlusJsonSaveStore(directory); store.Save(session.SlotName, document); Need(session.TryLoad(), "Legacy Diary save did not load.");
            Need(JsonConvert.SerializeObject(session.StoryMode.LoverDiary.CaptureCurrentSnapshot()) == current &&
                session.StoryMode.LoverDiary.FindArchivedDay(now) == null && session.StoryMode.LoverDiary.FindArchivedDay(now.AddDays(-1)).slots[0].category == 27,
                "Known current-day legacy entry was not separated exactly.");
            const uint rtc = 0x04000013, friend = 0x01000001;
            LovePlusFriendTimeFlags.SetDeadline(session.ScenarioState, rtc, 100, 23, 0);
            LovePlusFriendTimeFlags.SetDeadline(session.ScenarioState, friend, 7, 23, 1);
            var host = Host(session, database);
            foreach (var target in new[] { now.AddDays(-2), now.AddDays(-1), now.AddDays(-4), now.AddDays(1) })
            {
                host.ObserveLoverClock(target); session.Save(); Need(session.TryLoad(), "Deadline save failed."); host = Host(session, database);
                const uint coordinate = 100;
                Need(LovePlusFriendTimeFlags.IsEnabled(session.ScenarioState, rtc, coordinate, 23, 0) &&
                    !LovePlusFriendTimeFlags.IsEnabled(session.ScenarioState, rtc, coordinate + 1, 0, 0), "Original accumulated-day deadline changed during positive/negative days.");
                Need(LovePlusFriendTimeFlags.IsEnabled(session.ScenarioState, friend, 7, 23, 1) &&
                    !LovePlusFriendTimeFlags.IsEnabled(session.ScenarioState, friend, 8, 0, 1), "RTC observation changed the Friend clock bank.");
            }
            //New daily counters must not turn a valid1.05 relationship into
            //an unusable Home. Advance known fields and preserve missing owners.
            document = Capture(session);
            document.progression.lover_mode.daily_relationship = null;
            document.progression.lover_mode.fashion_relationship.growth_value_7c = null;
            document.progression.lover_mode.fashion_relationship.growth_previous_7e = null;
            document.progression.lover_mode.fashion_relationship.growth_lower_80 = null;
            document.progression.lover_mode.fashion_relationship.growth_upper_82 = null;
            store.Save(session.SlotName, document); Need(session.TryLoad(), "Legacy daily owner fixture did not load.");
            host = Host(session, database); var nextDay = host.LoverCurrentDay.ObservedAt.Value.AddDays(1);
            host.ObserveLoverClock(nextDay); session.Save(); Need(session.TryLoad(), "Legacy daily progression did not save.");
            host = Host(session, database);
            Need(host.LoverCurrentDay.ObservedAt == nextDay && session.Progression.LoverMode.DailyRelationship == null &&
                !session.Progression.LoverMode.FashionRelationship.growth_value_7c.HasValue,
                "Legacy daily compatibility fabricated unavailable counters or blocked Home.");
            var unchanged = JsonConvert.SerializeObject(Capture(session)); host.ObserveLoverClock(nextDay);
            Need(JsonConvert.SerializeObject(Capture(session)) == unchanged, "Legacy same-time reload advanced twice.");
            //An old save without its matching current record cannot establish
            //a blank current owner. Rejection remains atomic, including phone.
            document = Capture(session); document.story_mode.lover_diary_separated = false;
            document.story_mode.lover_current_diary = null;
            document.story_mode.lover_diary = document.story_mode.lover_diary.Where(d => d.date != host.LoverCurrentDay.Date.ToString("yyyy-MM-dd")).ToArray();
            store.Save(session.SlotName, document); Need(session.TryLoad(), "Unknown legacy Diary save did not load."); host = Host(session, database);
            var before = JsonConvert.SerializeObject(Capture(session)); var phone = LovePlusLoverTelephoneManagerSession.For(session.ScenarioState); var revision = phone.Revision;
            try { host.ObserveLoverClock(host.LoverCurrentDay.ObservedAt.Value.AddDays(-1)); throw new Exception("Unknown current Diary was fabricated."); }
            catch (NotSupportedException) { }
            Need(phone.Revision == revision && JsonConvert.SerializeObject(Capture(session)) == before, "Rejected missing current owner leaked staged changes.");
        }
        private static LovePlusSaveDocument Capture(LovePlusPersistentSession session) => LovePlusSaveCodec.Capture(
            session.Progression, session.ScenarioState, 1, DateTimeOffset.UnixEpoch, session.StoryMode);
        private static LovePlusStoryModeSession Host(LovePlusPersistentSession session, LovePlusFriendConditionDatabase database) =>
            new LovePlusStoryModeSession(session.Progression, session.ScenarioState, session.StoryMode,
                LovePlusStoryModeDemoContent.Create(), new LovePlusFriendScheduleEventResolver(database));
        private static void Need(bool success, string label) { if (!success) throw new InvalidOperationException(label); }
    }
}
