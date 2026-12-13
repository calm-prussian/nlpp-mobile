using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using LovePlus.Demo;

namespace LovePlus.Scenario.Editor
{
    public static class LoverClockSynchronizationTransactionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            RunAll(Path.GetFullPath(Path.Combine(Application.dataPath, "..")));
            Debug.Log("LOVEPLUS_CLOCK_SYNCHRONIZATION_TRANSACTION_OK: original forward flags/post-repair and atomic explicit clock lifecycle.");
        }
        public static void RunAll(string root)
        {
            LovePlusNativeFriendPrelude.PrepareResourceData(File.ReadAllText(Path.Combine(root, "unity-assets/bootstrap/LovePlusDemo/NativeFriendPrelude.json")));
            LovePlusLoverDateAccessories.PrepareResourceData(File.ReadAllText(Path.Combine(root, "unity-assets/bootstrap/LovePlusDemo/NativeCoordinateMetadata.json")));
            VerifyFlags(root); VerifyRepair(root); VerifyTransaction(root);
        }
        private static void VerifyFlags(string root)
        {
            var document = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_clock_forward_flags_native.json")));
            var source = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_clock_sync_flags_native.json")));
            var bits = document["rows"].SelectMany(row => ((JObject)row["bits"]).Properties().Select(p => uint.Parse(p.Name))).Distinct().ToArray();
            var bytes = document["rows"].SelectMany(row => ((JObject)row["bytes"]).Properties().Select(p => uint.Parse(p.Name))).Distinct().ToArray();
            foreach (var row in document["rows"])
            {
                var state = new ScenarioGameState();
                foreach (var flag in bits) state.WriteBitFlag(flag, 1);
                foreach (var flag in bytes) state.WriteU8Flag(flag, 5);
                var mask = (uint)row["mask"]; var index = 0;
                foreach (var flag in source["input_bits"]) state.WriteBitFlag((uint)flag, (mask >> index++) & 1);
                var before = ScenarioGameState.FromSnapshot(state.CaptureSnapshot());
                for (var i = 0; i < (int)row["draw_count"]; ++i) before.NextRandom(3);
                var randomResult = before.ReadU8Flag(0x040001f3);
                //Record the same actual draw using an identical state, rather
                //than assuming the oracle's declared draw2 is our RNG seed.
                var rngProbe = ScenarioGameState.FromSnapshot(state.CaptureSnapshot());
                if ((int)row["draw_count"] > 0) randomResult = (byte)rngProbe.NextRandom(3);
                LovePlusLoverClockForwardFlags.Apply(state, DateTime.Parse((string)row["old"]), DateTime.Parse((string)row["new"]),
                    (int)row["birth"], (int)row["anniversary"], (int)row["girl"]);
                foreach (var flag in bits)
                {
                    var expected = row["bits"][flag.ToString()] == null ? rngProbe.ReadBitFlag(flag) : (uint)row["bits"][flag.ToString()];
                    Need(state.ReadBitFlag(flag) == expected, "Forward flag differs " + row["old"] + " → " + row["new"] + " flag=" + flag.ToString("x") + " actual=" + state.ReadBitFlag(flag) + " expected=" + expected);
                }
                foreach (var flag in bytes)
                {
                    var expected = row["bytes"][flag.ToString()] == null ? 5u : flag == 0x040001f3 ? randomResult : (uint)row["bytes"][flag.ToString()];
                    Need(state.ReadU8Flag(flag) == expected, "Forward byte differs " + row["old"] + " flag=" + flag.ToString("x"));
                }
                Need(state.CaptureRandomState().SequenceEqual(before.CaptureRandomState()), "Forward flag RNG count differs.");
            }
        }
        private static void VerifyRepair(string root)
        {
            foreach (var row in JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_clock_post_repair_native.json")))["rows"])
            {
                var progression = new LovePlusProgressionState(); var girl = (int)row["girl"];
                progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl),
                    new LovePlusOriginalCalendarDate(2026, 1, 1, LovePlusOriginalCalendarDateSeed.Id));
                var snapshot = progression.LoverMode.CaptureSnapshot();
                snapshot.shared.character_type = (int)row["personality"]; snapshot.friendship = (int)row["friendship"];
                var lover = LovePlusLoverModeState.FromSnapshot(snapshot); var state = new ScenarioGameState();
                lover.Appearance.style_263 = (sbyte)row["style"]; lover.Appearance.nightwear_palette_268 = (byte)row["palette"];
                lover.Appearance.style_score_265 = 11; lover.Appearance.style_score_266 = 22; lover.Appearance.style_score_267 = 33;
                var inventory = lover.Inventory; inventory.owned[464] = (int)row["owned"] != 0; inventory.secondaryOwned[464] = (bool)row["secondary"];
                inventory.status[464] = (byte)row["status"]; inventory.selected2 = inventory.selected3 = inventory.selected5 = inventory.selected7 = 464;
                state.WriteU8Flag(0x0400081f, (byte)row["flag"]);
                var special = new LovePlusLoverSpecialItemState(state); special.InitializeNewSave();
                foreach (var item in row["special"]) special.Acquire((uint)item);
                LovePlusLoverClockPostRepair.Apply(state, lover); var after = row["after"];
                Need(lover.Friendship == (int)after["friendship"] && lover.Appearance.style_263 == (sbyte)after["style"] &&
                    lover.Appearance.nightwear_palette_268 == (byte)after["palette"], "Clock post-repair relationship differs.");
                Need(inventory.owned[464] == ((int)after["owned"] != 0) && inventory.status[464] == (byte)after["status"] &&
                    inventory.secondaryOwned[464] == ((int)after["secondary"] != 0), "Clock post-repair inventory differs.");
                Need(new[] { inventory.selected2, inventory.selected3, inventory.selected5, inventory.selected7 }.SequenceEqual(after["selected"].Select(x => (int)x)), "Clock post-repair selection differs.");
                Need(new[] { lover.Appearance.style_score_265.Value, lover.Appearance.style_score_266.Value, lover.Appearance.style_score_267.Value }.Select(x => (int)x).SequenceEqual(after["scores"].Select(x => (int)x)), "Clock post-repair style scores differ.");
                Need(state.ReadU8Flag(0x0400081f) == (uint)after["flag"], "Clock repair flag differs.");
            }
        }
        private static void VerifyTransaction(string root)
        {
            var start = new DateTime(2026, 10, 25, 18, 0, 0);
            var path = Path.Combine(Path.GetTempPath(), "lover-clock-sync-" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new LovePlusJsonSaveStore(path);
                var persistent = new LovePlusPersistentSession(store, localNowProvider: () => start);
                persistent.StartNewGame(); persistent.StoryMode.BeginOpening(); persistent.StoryMode.CompleteOpening();
                persistent.Progression.FriendMode.Complete(0);
                persistent.Progression.LoverMode.CompleteConfession(0, persistent.Progression.Relationship(0),
                    new LovePlusOriginalCalendarDate(2026, 1, 1, LovePlusOriginalCalendarDateSeed.Id));
                persistent.StoryMode.CompleteFriendMode();
                var document = persistent.Save(); document.progression.profile_confession_date = new DateTime(2026, 1, 1).ToString("O");
                store.Save(persistent.SlotName, document); Need(persistent.TryLoad(), "Clock fixture load failed.");
                var database = LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes(Path.Combine(root, "unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes")));
                Func<LovePlusStoryModeSession> host = () => new LovePlusStoryModeSession(persistent.Progression, persistent.ScenarioState,
                    persistent.StoryMode, LovePlusStoryModeDemoContent.Create(), new LovePlusFriendScheduleEventResolver(database));
                var session = host(); session.InitializeLoverHome(observedTime: start);
                var fashion = new LovePlusLoverHomeFashionState(0);
                var appointment = persistent.Progression.LoverMode.Appointments.CaptureSnapshot();
                for (var i = 0; i < 4; ++i) { appointment.records[i].status = 2; appointment.records[i].date = start.AddDays(i).ToString("O"); appointment.records[i].native_empty_date_known=false; appointment.records[i].flags = 0xa5; }
                persistent.Progression.LoverMode.CommitAppointments(LovePlusLoverAppointmentState.Restore(appointment));
                LovePlusFriendTimeFlags.SetDeadline(persistent.ScenarioState, 0x0400000e, 100, 23, 0);
                persistent.StoryMode.LoverDiary.GetOrCreate(start.AddMonths(-1)).RecordOutcome(0, 2, 1);
                persistent.StoryMode.LoverDiary.GetOrCreate(start.AddMonths(1));
                var first = start.AddDays(-40);
                Need(session.SynchronizeLoverClock(first, fashion), "Explicit negative-day transaction did not run.");
                Need(session.LoverCurrentDay.ObservedAt == first && session.LoverCurrentDay.ElapsedDays == 0 && fashion.Revision == 1, "Explicit negative-day clock/fashion differs.");
                Need(persistent.StoryMode.LoverDiary.FindArchivedDay(start.AddMonths(1)) != null, "Unvisited future month was deleted.");
                Need(persistent.StoryMode.LoverDiary.FindArchivedDay(start.AddMonths(-1))?.slots[0].category == 0, "Future day in target monthly archive was retained.");
                for (var i = 0; i < 4; ++i) Need(persistent.Progression.LoverMode.Appointments.Record(i).Status == 0 && persistent.Progression.LoverMode.Appointments.Record(i).Flags == 0xa5, "Explicit sync appointment semantics differ.");
                Need(persistent.ScenarioState.ReadNativeValue(LovePlusLoverStatisticsState.ClockChangeCooldownKey) == 30, "Explicit sync lost cooldown.");
                var state = JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(persistent.Progression, persistent.ScenarioState, 1, DateTimeOffset.UnixEpoch, persistent.StoryMode));
                Need(!session.SynchronizeLoverClock(first, fashion) && state == JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(persistent.Progression, persistent.ScenarioState, 1, DateTimeOffset.UnixEpoch, persistent.StoryMode)), "Identical explicit target repeated RNG/state changes.");
                persistent.Save(); Need(persistent.TryLoad(), "Explicit synchronization save failed."); session = host();
                Need(!session.SynchronizeLoverClock(first, fashion), "Reload repeated completed synchronization.");
                var elapsedLover = persistent.Progression.LoverMode.DaysSinceCounterReset;
                var feeling = persistent.Progression.LoverMode.Feeling;
                var forward = first.AddDays(50);
                Need(session.SynchronizeLoverClock(forward, fashion), "Explicit positive-day transaction did not run.");
                Need(session.LoverCurrentDay.ElapsedDays == 50 && persistent.Progression.LoverMode.DaysSinceCounterReset == elapsedLover &&
                    persistent.Progression.LoverMode.Feeling == feeling, "Explicit+210 aged excluded Lover/feeling owners.");
                Need(fashion.Revision == 2 && persistent.StoryMode.LoverDiary.FindArchivedDay(first) != null, "Explicit positive-day wardrobe/archive missing.");
                Need(session.SynchronizeLoverClock(forward.AddMinutes(-30), fashion) && fashion.Revision == 2 && session.LoverCurrentDay.ElapsedDays == 50,
                    "Same-day explicit sync rebuilt daily owners.");
                persistent.Progression.LoverMode.Inventory.secondaryOwned = null;
                var baseline = JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(persistent.Progression, persistent.ScenarioState, 1, DateTimeOffset.UnixEpoch, persistent.StoryMode));
                try { session.SynchronizeLoverClock(first, fashion); throw new Exception("Incomplete original inventory accepted."); }
                catch (NotSupportedException) { }
                Need(fashion.Revision == 2 && baseline == JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(persistent.Progression, persistent.ScenarioState, 1, DateTimeOffset.UnixEpoch, persistent.StoryMode)), "Failed synchronization leaked state.");
            }
            finally { if (Directory.Exists(path)) Directory.Delete(path, true); }
        }
        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
