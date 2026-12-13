using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Component fixtures, not claims of natural Lover activity or an imported original save.</summary>
    public static class LoverModeStateSmokeTest
    {
        public static void RunFromCommandLine()
        {
            RunAll();
            Debug.Log("LOVEPLUS_LOVER_MODE_STATE_OK: 27 original ARM transitions, native day counter, migration and save roundtrip");
        }

        public static void RunAll()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var native = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_transition_native.json")));
            Require((string)native["schema"] == "loveplus-lover-transition-native-v1", "Original ARM fixture is missing.");
            LovePlusLoverModeState lover = null;
            var date = new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id);
            foreach (var row in native["cases"])
            {
                var girl = (int)row["girl"];
                var source = row["source"].ToObject<LovePlusLoverTransitionSource>();
                if ((string)row["kind"] == "first")
                {
                    var progression = new LovePlusProgressionState(originalDate: date);
                    var friend = progression.Relationship((uint)girl);
                    friend.SetTokimeki((int)row["source"]["affection"]);
                    friend.AddFeeling((int)row["source"]["feeling"] - friend.Feeling);
                    lover = progression.LoverMode;
                    Require(lover.CompleteConfession(girl, friend, date, source), "Initial confession must produce Lover record.");
                }
                else
                {
                    lover.SuspendForFriendReplay();
                    var changed = lover.ResumeFromFriend(source, (int)row["copy"] != 0);
                    Require(changed == ((int)row["returned"] != 0), "Original resume result differs.");
                }
                AssertNative(lover, (JObject)row["expected"]);
                var captured = lover.CaptureSnapshot();
                var restored = LovePlusLoverModeState.FromSnapshot(captured);
                Require(JsonConvert.SerializeObject(captured) == JsonConvert.SerializeObject(restored.CaptureSnapshot()),
                    "Lover component save roundtrip differs.");
                captured.counters[0] = 249;
                Require(restored.TryReadCounter(0, out var untouched) && untouched == 0,
                    "Snapshots must not share native counter arrays.");
            }
            VerifyPortableSourceAndOldSaves(date);
            VerifyDayUpdates(date);
            VerifyMalformedSnapshots(date);
        }

        private static void VerifyPortableSourceAndOldSaves(LovePlusOriginalCalendarDate date)
        {
            var progression = new LovePlusProgressionState(originalDate: date);
            var state = new ScenarioGameState();
            var before = JsonConvert.SerializeObject(progression.LoverMode.CaptureSnapshot());
            Require(!progression.LoverMode.CompleteConfession(-1, null, null), "Rejected confession is a no-op.");
            Require(before == JsonConvert.SerializeObject(progression.LoverMode.CaptureSnapshot()), "Rejection changed state.");
            var friend = progression.Relationship(1);
            friend.SetCharacterType(0);
            friend.SetTokimeki(999);
            progression.FriendMode.Complete(1);
            var old = LovePlusSaveCodec.Capture(progression, state, 1, DateTimeOffset.UnixEpoch);
            old.progression.schema = 2;
            old.progression.lover_mode = null;
            var legacy = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(old)));
            Require(legacy.Progression.LoverMode.Availability == LovePlusLoverStateAvailability.LegacyUnavailable &&
                legacy.Progression.LoverMode.GirlId == 1 && !legacy.Progression.LoverMode.HasNativeRecord &&
                legacy.Progression.LoverMode.RelationshipStartedDate == null && legacy.Progression.LoverMode.LastUpdateDate == null &&
                !legacy.Progression.LoverMode.TryReadCounter(0, out _), "Old confession saves must not fabricate a Lover history.");
            Throws<InvalidOperationException>(() => legacy.Progression.LoverMode.CompleteConfession(1,
                legacy.Progression.Relationship(1), date), "Legacy unknown history must not silently reinitialize.");
            old.progression.friend_mode.lover_girl_id = -1;
            var refused = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(old)));
            Require(refused.Progression.LoverMode.Availability == LovePlusLoverStateAvailability.NotStarted,
                "Old rejected ending has no Lover record.");
            progression.LoverMode.CompleteConfession(1, friend, date);
            Require(progression.LoverMode.CharacterType == 0 && progression.LoverMode.Feeling == 128 &&
                progression.LoverMode.Friendship == 0 && progression.LoverMode.SharedAxis1C == friend.NativePersonality.first &&
                progression.LoverMode.SharedAxis28 == friend.NativePersonality.second && progression.LoverMode.RecordByte50 == null,
                "Fresh Friend personality axes must reach Lover; unknown calling-name byte remains unavailable.");
            var save = LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(progression, state, 1, DateTimeOffset.UnixEpoch));
            var loaded = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(save));
            Require(save == LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(loaded.Progression, loaded.ScenarioState,
                1, DateTimeOffset.UnixEpoch, loaded.StoryMode)), "Complete save roundtrip must include Lover state.");
            Throws<InvalidOperationException>(() => progression.LoverMode.CompleteConfession(1, friend, date),
                "Duplicate confession cannot erase existing history.");
        }

        private static void VerifyDayUpdates(LovePlusOriginalCalendarDate date)
        {
            var progression = new LovePlusProgressionState(originalDate: date);
            var lover = progression.LoverMode;
            lover.CompleteConfession(0, progression.Relationship(0), date);
            lover.AddInteractionCounter(2, 2);
            Require(lover.ApplyKnownDateAdvance(date) == 0 && lover.DaysSinceCounterReset == 0, "Same-day update must not age twice.");
            Require(lover.ApplyKnownDateAdvance(date.AddDays(2)) == 2 && lover.DaysSinceCounterReset == 2 &&
                lover.RelationshipStartedDate == new DateTime(2012, 4, 9) && lover.SharedByte40 == 0,
                "Known native date subset must retain relationship start.");
            Require(lover.TryReadCounter(2, out var count) && count == 2, "Day update does not invent interaction counter aging.");
            lover.AddInteractionCounter(2, -3);
            Require(lover.TryReadCounter(2, out count) && count == 250, "Native negative ushort underflow caps at 250.");
            Throws<InvalidOperationException>(() => lover.ApplyKnownDateAdvance(date), "Backwards native branch remains unavailable.");
            var snapshot = lover.CaptureSnapshot();
            snapshot.elapsed_counter = 65530;
            lover = LovePlusLoverModeState.FromSnapshot(snapshot);
            lover.ApplyKnownDateAdvance(date.AddDays(12));
            Require(lover.DaysSinceCounterReset == 4, "Native ushort addition wraps before cap, it is not ordinary saturation.");
            lover.ResetElapsedCounter();
            Require(lover.DaysSinceCounterReset == 0, "269c9c resets only elapsed counter.");
            lover.SuspendForFriendReplay();
            var retained = lover.CaptureSnapshot();
            lover.ResumeFromFriend(null, false);
            Require(lover.RelationshipStartedDate == DateTime.Parse(retained.relationship_started_date) &&
                lover.LastUpdateDate == DateTime.Parse(retained.last_update_date) && lover.TryReadCounter(2, out count) && count == 250,
                "Mode3 resume preserves dates and interactions.");
        }

        private static void VerifyMalformedSnapshots(LovePlusOriginalCalendarDate date)
        {
            var progression = new LovePlusProgressionState(originalDate: date);
            progression.LoverMode.CompleteConfession(2, progression.Relationship(2), date);
            var snapshot = progression.LoverMode.CaptureSnapshot();
            snapshot.counters = new byte[1];
            Throws<FormatException>(() => LovePlusLoverModeState.FromSnapshot(snapshot), "Counter shape must be validated.");
            snapshot = progression.LoverMode.CaptureSnapshot();
            snapshot.last_update_date = "2012-02-30";
            Throws<FormatException>(() => LovePlusLoverModeState.FromSnapshot(snapshot), "Invalid date must be rejected.");
            snapshot = progression.LoverMode.CaptureSnapshot();
            snapshot.availability = (int)LovePlusLoverStateAvailability.LegacyUnavailable;
            Throws<FormatException>(() => LovePlusLoverModeState.FromSnapshot(snapshot), "Unavailable record cannot smuggle native values.");
        }

        private static void AssertNative(LovePlusLoverModeState lover, JObject expected)
        {
            Require(lover.NativeMode == (int)expected["mode"] && lover.GirlId == (int)expected["girl"] &&
                lover.SharedAxis1C == (int)expected["axis_1c"] && lover.SharedAxis28 == (int)expected["axis_28"] &&
                lover.CharacterType == (int)expected["character_type"] && lover.CharacterTypeChangeByte == (int)expected["change_byte"] &&
                lover.PendingCharacterType == (int)expected["pending_type"] && lover.SharedByte40 == (int)expected["byte_40"] &&
                lover.RecordByte50 == (int)expected["byte_50"] && lover.Feeling == (int)expected["feeling"] &&
                lover.Friendship == (int)expected["friendship"] && lover.DaysSinceCounterReset == (int)expected["elapsed"],
                "Portable Lover fields differ from unmodified original ARM migration.");
            Require(Enumerable.Range(0, LovePlusLoverModeState.CounterCount).All(index =>
                lover.TryReadCounter((uint)index, out var value) && value == (int)expected["counters"][index]),
                "Original nested counters differ.");
        }

        private static void Throws<T>(Action action, string message) where T : Exception
        {
            try { action(); }
            catch (T) { return; }
            throw new InvalidOperationException(message);
        }

        private static void Require(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }
    }
}
