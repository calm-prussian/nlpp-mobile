using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverActivityStatisticsSmokeTest
    {
        public static void RunFromCommandLine()
        {
            RunAll();
            Debug.Log("LOVEPLUS_LOVER_ACTIVITY_STATISTICS_OK");
        }

        public static void RunAll()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "build/lover-activity-native.json")));
            Require((string)proof["schema"] == "loveplus-lover-activity-native-v1", "Missing original ARM audit.");
            var state = new ScenarioGameState();
            LovePlusSharedMapState.InitializeNewPlayer(state);
            var date = new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id);
            var step = 0;
            var runtime = new ScenarioRuntime(state, LovePlusNativeCommands.CreateDefault(null));
            var fresh = new LovePlusProgressionState(originalDate: date);
            fresh.LoverMode.CompleteConfession(0, fresh.Relationship(0), date);
            foreach (var row in proof["cases"])
            {
                var nativeOwner = fresh.LoverMode.CaptureSnapshot();
                nativeOwner.girl_id = (int)row["girl"];
                nativeOwner.shared.character_type = (int)row["kind"];
                nativeOwner.feeling = (int)row["feeling"];
                var context = new LovePlusFriendSpotVisitContext(date, 2, (byte)row["mode"], (int)row["extra"] != 0,
                    LovePlusLoverModeState.FromSnapshot(nativeOwner), (bool)row["date_owner"])
                { CurrentBackground = (int)row["background"] };
                runtime.SpotVisitContext = context;
                StoryModeSpotVisitSmokeTest.Execute(runtime, 75, (JArray)row["arguments"]);
                for (var group = 0; group < 7; group++)
                {
                    var payload = new byte[LovePlusFriendSpotCountTable.NativeSaveStride];
                    LovePlusFriendSpotCounts.WriteNativePayload(state, (uint)group, payload);
                    Require(payload.Take(LovePlusFriendSpotCountTable.PayloadSize).SequenceEqual(
                        row["counts"][group].Select(value => (byte)value)), "Native75 group mismatch at " + step + "/" + group);
                }
                var bits = row["bits"].Select(value => (byte)value).ToArray();
                for (var index = 0; index < bits.Length / 3; index++)
                    Require(LovePlusFriendSpotHistory.ReadRecord(state, index) ==
                        (uint)(bits[index * 3] | bits[index * 3 + 1] << 8 | bits[index * 3 + 2] << 16),
                        "Native75 experience mismatch at " + step + "/" + index);
                step++;
            }
            foreach (var row in proof["preferences"])
                for (var girl = 0; girl < 3; girl++)
                    for (var kind = 0; kind < 4; kind++)
                        Require(LovePlusLoverActivityStatistics.SpotPreference((int)row[0], girl, kind) ==
                            (int)row[1 + girl * 4 + kind], "Native map preference mismatch.");
            var progression = new LovePlusProgressionState(originalDate: date);
            progression.FriendMode.Complete(1);
            progression.LoverMode.CompleteConfession(1, progression.Relationship(1), date);
            var lover = progression.LoverMode;
            Require(!LovePlusLoverActivityStatistics.TryReadSkinshipStarts(state, out _),
                "Missing old skinship history cannot become zero.");
            LovePlusLoverActivityStatistics.InitializeNewRelationship(state);
            foreach (var row in proof["interactions"])
            {
                LovePlusLoverActivityStatistics.RecordSkinshipStart(state, lover, (int)row["background"]);
                Require(lover.DaysSinceCounterReset == (ushort)row["elapsed"] &&
                    LovePlusLoverActivityStatistics.TryReadSkinshipStarts(state, out var total) && total == (ushort)row["total"],
                    "Skinship entry reset/total mismatch.");
                for (var index = 0; index < 87; index++)
                    Require(lover.TryReadCounter((uint)index, out var value) && value == (byte)row["counters"][index],
                        "Skinship location counter mismatch.");
            }
            var story = new LovePlusStoryModeState();
            story.BeginOpening(); story.CompleteOpening(); story.CompleteFriendMode();
            var serialized = LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(progression, state, 1,
                DateTimeOffset.UnixEpoch, story));
            var loaded = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(serialized));
            Require(LovePlusLoverActivityStatistics.TryReadSkinshipStarts(loaded.ScenarioState, out var saved) &&
                saved == proof["interactions"].Count(), "Skinship count failed complete save restoration.");
            Require(serialized == LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(loaded.Progression,
                loaded.ScenarioState, 1, DateTimeOffset.UnixEpoch, loaded.StoryMode)), "Activity save changed on reload.");
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Lover activity: " + message);
        }
    }
}
