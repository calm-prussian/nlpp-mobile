using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using LovePlus.Demo;

namespace LovePlus.Scenario.Editor
{
    public static class LoverHomeFashionClockSmokeTest
    {
        public static void RunFromCommandLine()
        {
            RunAll(Path.GetFullPath(Path.Combine(Application.dataPath, "..")));
            Debug.Log("LOVEPLUS_HOME_FASHION_CLOCK_OK:12 original daily Fashion chains, atomic clock publication, save, no repeated RNG and finished appointments.");
        }
        public static void RunAll(string root)
        {
            LovePlusNativeFriendPrelude.PrepareResourceData(File.ReadAllText(Path.Combine(root, "unity-assets/bootstrap/LovePlusDemo/NativeFriendPrelude.json")));
            LovePlusLoverDateAccessories.PrepareResourceData(File.ReadAllText(Path.Combine(root, "unity-assets/bootstrap/LovePlusDemo/NativeCoordinateMetadata.json")));
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_home_fashion_native.json")));
            foreach (var row in proof["rows"])
            {
                var girl = (int)row["girl"]; var target = new DateTime(2026, (int)row["month"], 15, 12, 0, 0);
                var progression = new LovePlusProgressionState();
                progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl), new LovePlusOriginalCalendarDate(2026, 1, 1, LovePlusOriginalCalendarDateSeed.Id));
                var snap = progression.LoverMode.CaptureSnapshot();
                snap.shared.character_type = (int)row["personality"]; snap.feeling = 0;
                snap.appearance = row["before"].ToObject<LovePlusLoverAppearanceState>();
                snap.appearance.casual_descriptor_0c = LoverCasualClothingSmokeTest.Descriptor(row["saved"]);
                snap.fashion_relationship = row["relationship"].ToObject<LovePlusLoverFashionRelationship>();
                var lover = LovePlusLoverModeState.FromSnapshot(snap); var state = new ScenarioGameState();
                //The original Fashion fixture supplies statistics+24=100.
                state.WriteNativeValue(LovePlusProgressDayCounterState.CurrentKey, 100);
                foreach (var flag in ((JObject)row["flags"]).Properties()) state.WriteBitFlag(uint.Parse(flag.Name), (uint)flag.Value);
                var leg = (int)row["leg"];
                if (leg != 0) LovePlusFriendTimeFlags.SetDeadline(state, (uint)(0x04000011 - leg), 100, 23, 0);
                var home = new LovePlusLoverHomeFashionState((uint)girl); var draws = (JArray)row["draws"]; var index = 0;
                home.AdvanceTransaction(state, lover, target.AddDays(-(int)row["days"]), target, 100, bound =>
                {
                    Need(index < draws.Count && bound == (uint)draws[index][0], "Daily Fashion RNG order differs: " + row["girl"] + "/" + row["month"] + " index=" + index);
                    return (uint)draws[index++][1];
                });
                Need(index == draws.Count, "Daily Fashion skipped RNG.");
                var after = JObject.FromObject(lover.Appearance);
                foreach (var field in ((JObject)row["after"]).Properties())
                    Need(JToken.DeepEquals(after[field.Name], field.Value), "Daily Fashion chain differs field=" + field.Name + " actual=" + after[field.Name] + " expected=" + field.Value);
                Need(JToken.DeepEquals(JObject.FromObject(lover.FashionRelationship), JObject.FromObject(row["relationship_after"].ToObject<LovePlusLoverFashionRelationship>())), "Daily Fashion cleanup relationship differs.");
                LoverCasualClothingSmokeTest.Check(home.Current.Visible, row["expected"], "daily visible");
                LoverCasualClothingSmokeTest.Check(home.Current.Casual, row["casual"], "daily casual");
                Need(home.Revision == 1, "Daily Fashion did not complete exactly once.");
            }
            VerifyClockTransaction(root);
        }
        private static void VerifyClockTransaction(string root)
        {
            var now = new DateTime(2026, 10, 25, 18, 0, 0); var target = now.AddDays(1);
            var path = Path.Combine(Path.GetTempPath(), "lover-fashion-clock-" + Guid.NewGuid().ToString("N"));
            try
            {
                var persistent = new LovePlusPersistentSession(new LovePlusJsonSaveStore(path), localNowProvider: () => now);
                persistent.StartNewGame(); persistent.StoryMode.BeginOpening(); persistent.StoryMode.CompleteOpening();
                persistent.Progression.FriendMode.Complete(0);
                persistent.Progression.LoverMode.CompleteConfession(0, persistent.Progression.Relationship(0),
                    new LovePlusOriginalCalendarDate(2026, 1, 1, LovePlusOriginalCalendarDateSeed.Id));
                persistent.StoryMode.CompleteFriendMode();
                var database = LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes(Path.Combine(root, "unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes")));
                Func<LovePlusStoryModeSession> host = () => new LovePlusStoryModeSession(persistent.Progression, persistent.ScenarioState,
                    persistent.StoryMode, LovePlusStoryModeDemoContent.Create(), new LovePlusFriendScheduleEventResolver(database));
                var session = host(); session.InitializeLoverHome(observedTime: now);
                var appointment = persistent.Progression.LoverMode.Appointments.CaptureSnapshot();
                appointment.records[3].status = 6; appointment.records[3].flags = 0xa5;
                appointment.records[3].date = now.ToString("O"); appointment.records[3].native_empty_date_known=false; appointment.records[3].spot = 9;
                persistent.Progression.LoverMode.CommitAppointments(LovePlusLoverAppointmentState.Restore(appointment));
                var fashion = new LovePlusLoverHomeFashionState(0);
                session.ObserveLoverClock(target, homeFashion: fashion);
                Need(fashion.Current?.Casual != null && fashion.Revision == 1, "Natural RTC failed to publish Home Fashion.");
                var record = persistent.Progression.LoverMode.Appointments.Record(3);
                Need(record.Status == 0 && record.Date == null && record.Spot == -1 && record.Flags == 0xa5, "Daily finished appointment clear differs.");
                var appearance = JsonConvert.SerializeObject(persistent.Progression.LoverMode.Appearance);
                var rng = persistent.ScenarioState.CaptureRandomState();
                session.ObserveLoverClock(target, homeFashion: fashion);
                Need(fashion.Revision == 1 && rng.SequenceEqual(persistent.ScenarioState.CaptureRandomState()), "Same clock rerolled private clothing.");
                persistent.Save(); Need(persistent.TryLoad(), "Daily Fashion save failed."); session = host();
                Need(JsonConvert.SerializeObject(persistent.Progression.LoverMode.Appearance) == appearance, "Daily Fashion did not survive save restoration.");
                persistent.Progression.LoverMode.Inventory.secondaryOwned = null;
                var baseline = JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(persistent.Progression, persistent.ScenarioState, 1, DateTimeOffset.UnixEpoch, persistent.StoryMode));
                try { session.ObserveLoverClock(target.AddMonths(3), homeFashion: fashion); throw new Exception("Missing inventory accepted."); }
                catch (NotSupportedException) { }
                Need(fashion.Revision == 1 && baseline == JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(persistent.Progression, persistent.ScenarioState, 1, DateTimeOffset.UnixEpoch, persistent.StoryMode)), "Failed daily Fashion leaked staged state.");
            }
            finally { if (Directory.Exists(path)) Directory.Delete(path, true); }
        }
        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
