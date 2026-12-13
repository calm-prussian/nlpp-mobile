using System;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverTravelPublicationSmokeTest
    {
        public static int Verify(string root)
        {
            LoverTravelSessionSmokeTest.Verify(root); //Loads and verifies actual wardrobe/condition metadata.
            var now = new DateTime(2012, 4, 15, 8, 0, 0);
            var store = new LovePlusJsonSaveStore(Path.Combine(root, "build/travel-publication", Guid.NewGuid().ToString("N")));
            var persistent = new LovePlusPersistentSession(store, localNowProvider: () => now);
            persistent.Progression.LoverMode.CompleteConfession(0, persistent.Progression.Relationship(0), persistent.Progression.Calendar.OriginalDate);
            var appointment = persistent.Progression.LoverMode.Appointments;
            appointment.BeginDraft(3); appointment.SelectDate(now); appointment.CommitDraft(false);
            persistent.ScenarioState.WriteU8Flag(0x04000885, 1);
            persistent.ScenarioState.WriteBitFlag(0x04000398, 0);
            var doc = LovePlusSaveCodec.Capture(persistent.Progression, persistent.ScenarioState, 1, DateTimeOffset.UnixEpoch, persistent.StoryMode);
            doc.progression.profile_confession_date = now.AddDays(-7).ToString("O");
            doc.story_mode.opening_completed = true; doc.story_mode.phase = (int)LovePlusStoryModePhase.LoverHome;
            doc.story_mode.lover_current_day = LovePlusLoverDayState.CreateFreshClock(now).CaptureSnapshot();
            doc.story_mode.lover_current_diary = LovePlusLoverDiaryDay.Create(now).CaptureSnapshot();
            doc.story_mode.lover_diary = Array.Empty<LovePlusLoverDiaryDaySnapshot>(); doc.story_mode.lover_diary_separated = true;
            store.Save(persistent.SlotName, doc); Need(persistent.TryLoad(), "Fixture load failed.");
            var baseline = LovePlusSaveCodec.Capture(persistent.Progression, persistent.ScenarioState, persistent.Revision, storyMode: persistent.StoryMode);
            var database = LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes(Path.Combine(root, "unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes")));
            var session = new LovePlusLoverTravelSession(persistent.ScenarioState, persistent.Progression, persistent.StoryMode, now, database);
            Reject(() => persistent.PublishLoverTravelBoundary(session, baseline));
            Need(persistent.Progression.LoverMode.Appointments.Record(3).IsActive, "Preparation consumed a live appointment.");
            persistent.BeginEvent("lover-travel");
            persistent.ScenarioState.WriteBitFlag(0x04000398, 1);
            Reject(() => persistent.PublishLoverTravelBoundary(session, baseline));
            Need(persistent.Progression.ActiveEventId == "lover-travel", "Rejected stale publish lost event ownership.");
            persistent.ScenarioState.WriteBitFlag(0x04000398, 0);
            persistent.PublishLoverTravelBoundary(session, baseline); persistent.Save();
            Need(persistent.CanSave && persistent.ScenarioState.ReadU8Flag(0x0400083b) == 1 && !persistent.Progression.LoverMode.Appointments.Record(3).IsActive,
                "Original departure save failed to consume slot3 and activate travel.");
            var saved = JsonConvert.SerializeObject(persistent.StoryMode.LoverTravel.CaptureSnapshot());
            Need(persistent.TryLoad() && saved == JsonConvert.SerializeObject(persistent.StoryMode.LoverTravel.CaptureSnapshot()), "Departure archive did not round trip.");
            baseline = LovePlusSaveCodec.Capture(persistent.Progression, persistent.ScenarioState, persistent.Revision, storyMode: persistent.StoryMode);
            var resumed = LovePlusLoverTravelSession.Resume(persistent.ScenarioState, persistent.Progression, persistent.StoryMode, now, database);
            resumed.OpenHome(now);
            var token = resumed.Queue.FirstToken;
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var vm = new ScenarioRuntime(resumed.State, commands);
            resumed.BindScript(vm, token, now);
            var liveFood = persistent.ScenarioState.ReadU8Flag(0x04000137);
            var privateFood = resumed.State.ReadU8Flag(0x04000137);
            Need(LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(901, 3, 0)) == 2 &&
                resumed.State.ReadU8Flag(0x04000137) == Math.Min(128u, privateFood + 3) &&
                persistent.ScenarioState.ReadU8Flag(0x04000137) == liveFood,
                "Standalone Travel cooking did not bind the actual private U8 owner.");
            Need(LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(920, 19)) == 0,
                "Standalone Travel invented a pair dish.");
            for (var dish = 418; dish <= 429; dish++) resumed.Progression.LoverMode.Inventory.status[dish] = 6;
            Need(LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(920, 19)) == 1,
                "Standalone Travel cooking ignored its actual Master.");
            var control = ScenarioGameState.FromSnapshot(resumed.State.CaptureSnapshot());
            var breakfast = LovePlusLoverFoodRecord.SelectBreakfast(control, uint.MaxValue, now.Month);
            Need(LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(930)) == breakfast &&
                System.Linq.Enumerable.SequenceEqual(control.CaptureRandomState(), resumed.State.CaptureRandomState()),
                "Standalone Travel breakfast lost captured month/shared RNG.");
            persistent.BeginEvent("lover-travel");
            Reject(() => persistent.PublishLoverTravelBoundary(resumed, baseline));
            resumed.Dispose();
            Reject(() => LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(901, 3, 0)));
            Reject(() => persistent.PublishLoverTravelBoundary(resumed, baseline));
            persistent.AbortEvent();
            Need(persistent.TryLoad() && saved == JsonConvert.SerializeObject(persistent.StoryMode.LoverTravel.CaptureSnapshot()), "Cancelled script changed the previous boundary.");
            return 13;
        }
        private static void Reject(Action action) { try { action(); } catch (InvalidOperationException) { return; } throw new InvalidOperationException("Unsafe Travel publish was accepted."); }
        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
        public static void RunFromCommandLine() => Debug.Log("TRAVEL_PUBLICATION_PASS checks=" + Verify(Directory.GetCurrentDirectory()));
    }
}
