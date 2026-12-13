using System;
using System.IO;
using System.Linq;
using LovePlus.Demo;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverClockRollbackSmokeTest
    {
        public static void RunFromCommandLine()
        {
            RunAll(Path.GetFullPath(Path.Combine(Application.dataPath, "..")));
            Debug.Log("LOVEPLUS_LOVER_CLOCK_ROLLBACK_OK: 432 original ARM rows; same-day Home/save/repeat and ordinary cross-day recovery.");
        }
        public static void RunAll(string root)
        {
            var fixture = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_clock_rollback_native.json")));
            var bitIds = fixture["bit_ids"].Values<uint>().ToArray();
            var timeIds = fixture["time_ids"].Values<uint>().ToArray();
            var date = new DateTime(2000, 1, 1).AddDays(100);
            foreach (var row in fixture["rows"])
            {
                var state = new ScenarioGameState();
                var recovery = new LovePlusLoverClockRecoveryState(state);
                recovery.ObserveQuestTimeBits((byte)row["quest"]);
                foreach (var flag in bitIds) state.WriteBitFlag(flag, 1);
                foreach (var flag in timeIds) state.WriteU8Flag(flag, 5);
                for (uint i = 0; i < 3; i++) state.WriteBitFlag(0x0400063f + i, ((uint)row["shared"] >> (int)i) & 1);
                recovery.ApplySameDayRollback(date.AddHours((int)row["old_hour"]), date.AddHours((int)row["new_hour"]));
                Need(recovery.TryReadQuestTimeBits(out var quest) && quest == (byte)row["quest_after"], "Original Quest+53d differs: " + row);
                if ((int)row["player_after"] == 0)
                    Need(recovery.TryReadPlayerClockMarker(out var marker) && marker == 0, "Original Player+14 reset missing.");
                for (var i = 0; i < bitIds.Length; i++) Need(state.ReadBitFlag(bitIds[i]) == (uint)row["bits"][i], "Original daily bit differs.");
                for (var i = 0; i < timeIds.Length; i++)
                    Need(state.ReadU8Flag(timeIds[i]) == (uint)row["time"][i], "Original daily time byte differs.");
                for (uint i = 0; i < 3; i++) Need(state.ReadBitFlag(0x0400063f + i) == (uint)row["shared_after"][(int)i], "Original shared bit differs.");
                Need((int)row["host_state"] == 11, "Original ordinary recovery requested a different host state.");
            }
            var unknown = new LovePlusLoverClockRecoveryState(new ScenarioGameState());
            unknown.ApplySameDayRollback(date.AddHours(23), date.AddHours(16));
            Need(!unknown.TryReadQuestTimeBits(out _) && unknown.KnownQuestTimeBits == 2, "Partial original clear invented legacy bits.");
            var database = LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes(Path.Combine(root,
                "unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes")));
            var directory = Path.Combine(Path.GetTempPath(), "lover-rollback-" + Guid.NewGuid().ToString("N"));
            try
            {
                var now = new DateTime(2026, 10, 25, 23, 0, 0);
                var store = new LovePlusJsonSaveStore(directory);
                var session = new LovePlusPersistentSession(store, localNowProvider: () => now);
                session.StartNewGame();
                session.StoryMode.BeginOpening(); session.StoryMode.CompleteOpening();
                session.Progression.FriendMode.Complete(0);
                session.Progression.LoverMode.CompleteConfession(0, session.Progression.Relationship(0),
                    new LovePlusOriginalCalendarDate(2025, 1, 1, LovePlusOriginalCalendarDateSeed.Id));
                session.StoryMode.CompleteFriendMode();
                var host = Host(session, database); host.InitializeLoverHome(observedTime: now);
                var recovery = new LovePlusLoverClockRecoveryState(session.ScenarioState);
                recovery.ObserveQuestTimeBits(255);
                var plan = JsonConvert.SerializeObject(host.LoverCurrentDay.Plan.CaptureSnapshot());
                var ability = JsonConvert.SerializeObject(new LovePlusPlayerAbilityState(session.ScenarioState).Snapshot());
                var feeling = session.Progression.LoverMode.Feeling;
                var target = now.Date.AddHours(14);
                host.ObserveLoverClock(target, clockOffset: target - now);
                Need(host.LoverCurrentDay.ObservedAt == target && host.LoverCurrentDay.ElapsedDays == 0 &&
                    session.Progression.LoverMode.Feeling == feeling, "Same-day rollback advanced relationship age/feeling.");
                Need(JsonConvert.SerializeObject(host.LoverCurrentDay.Plan.CaptureSnapshot()) == plan &&
                    JsonConvert.SerializeObject(new LovePlusPlayerAbilityState(session.ScenarioState).Snapshot()) == ability,
                    "Same-day rollback changed plan/ability.");
                Need(recovery.TryReadQuestTimeBits(out var value) && value == 252, "Home did not apply original time windows.");
                session.Save();
                var restored = new LovePlusPersistentSession(store, localNowProvider: () => target);
                Need(restored.TryLoad(), "Rollback save did not load."); host = Host(restored, database);
                Need(host.LoverCurrentDay.ObservedAt == target && new LovePlusLoverClockRecoveryState(restored.ScenarioState)
                    .TryReadQuestTimeBits(out value) && value == 252, "Codec lost rollback boundary/Quest byte.");
                Need(now.AddMinutes(7) + LovePlusLoverClockSynchronizationState.ReadOffset(restored.ScenarioState) == target.AddMinutes(7),
                    "A negative debug offset must survive a save and advance with the device clock.");
                var before = JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(restored.Progression, restored.ScenarioState,
                    1, DateTimeOffset.UnixEpoch, restored.StoryMode));
                var phone = LovePlusLoverTelephoneManagerSession.For(restored.ScenarioState);
                var revision = phone.Revision;
                host.ObserveLoverClock(target);
                Need(phone.Revision == revision && JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(restored.Progression,
                    restored.ScenarioState, 1, DateTimeOffset.UnixEpoch, restored.StoryMode)) == before,
                    "Repeated observation changed save/RNG/telephone.");
                host.ObserveLoverClock(target.AddDays(-1));
                Need(host.LoverCurrentDay.ObservedAt == target.AddDays(-1) && host.LoverCurrentDay.IsEmpty &&
                    host.LoverCurrentDay.ElapsedDays == 0 && restored.StoryMode.LoverDiary.Current.Date == target.Date.AddDays(-1),
                    "Original cross-day recovery did not reset the live owners.");
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        }
        private static LovePlusStoryModeSession Host(LovePlusPersistentSession session, LovePlusFriendConditionDatabase database) =>
            new LovePlusStoryModeSession(session.Progression, session.ScenarioState, session.StoryMode,
                LovePlusStoryModeDemoContent.Create(), new LovePlusFriendScheduleEventResolver(database));
        private static void Need(bool success, string message)
        { if (!success) throw new InvalidOperationException(message); }
    }
}
