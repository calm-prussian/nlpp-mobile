using System;
using System.IO;
using System.Linq;
using LovePlus.Demo;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class FriendEndingQuerySmokeTest
    {
        public static void RunFromCommandLine() => Debug.Log("FRIEND_ENDING_QUERY_OK: " + Verify());
        public static int Verify()
        {
            var document = JObject.Parse(File.ReadAllText("tools/data/friend_ending_query_native.json"));
            var checks = 0;
            foreach (var row in document["rows"].Concat(document["variations"]))
            {
                var progression = new LovePlusProgressionState();
                var girl = (uint?)row["girl"] ?? 0u;
                var mode = (int?)row["mode"] ?? 2;
                if (mode == 2 && girl < 3)
                {
                    progression.LoverMode.CompleteConfession((int)girl, progression.Relationship(girl), progression.Calendar.OriginalDate);
                    progression.LoverMode.ApplyClockFeeling(128);
                }
                var state = new ScenarioGameState();
                var save = LovePlusSaveCodec.Capture(progression, state, 1, DateTimeOffset.UnixEpoch);
                var scores = row["scores"]?.Values<int>().ToArray() ?? new[] {11,22,33};
                for (var i = 0; i < 3; i++)
                {
                    save.progression.relationships[i].tokimeki = scores[i];
                    save.progression.relationships[i].feeling = new[] {12,123,255}[i];
                }
                var restored = LovePlusSaveCodec.Restore(save); progression = restored.Progression; state = restored.ScenarioState;
                foreach (var flag in row["flags"]?.Values<uint>() ?? Enumerable.Empty<uint>()) state.WriteBitFlag(flag, 1);
                var native = (int)row["native"]; var args = row["arguments"].Values<uint>().ToArray();
                state.WriteNativeValue(LovePlusNativeStateKeys.NativeCommandValue((uint)native, args.LastOrDefault()), 99);
                var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
                var commands = LovePlusNativeCommands.CreateDefault(null);
                new LovePlusFriendEndingContext((bool?)row["relationship"] == false ? null : progression,
                    (bool?)row["process"] ?? true, (bool?)row["has_flags"] ?? true).Configure(commands);
                var runtime = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
                Need(Execute(runtime, Call(native, args)) == (uint)row["result"], "Native relationship query differed: " + row);
                Need(commands.GetImplementationStatus((uint)native) == NativeCommandImplementationStatus.Verified &&
                    before == JsonConvert.SerializeObject(state.CaptureSnapshot()), "Getter used compatibility state or mutated an owner.");
                checks++;
            }
            var now = new DateTime(2026, 10, 25, 12, 0, 0);
            var path = Path.Combine(Path.GetTempPath(), "loveplus-ending-query-" + Guid.NewGuid().ToString("N"));
            try
            {
                var persistent = new LovePlusPersistentSession(new LovePlusJsonSaveStore(path), localNowProvider: () => now);
                persistent.StoryMode.BeginOpening(); persistent.StoryMode.CompleteOpening();
                persistent.Progression.FriendMode.Complete(0);
                persistent.Progression.LoverMode.CompleteConfession(0, persistent.Progression.Relationship(0), persistent.Progression.Calendar.OriginalDate);
                persistent.StoryMode.CompleteFriendMode();
                var database = LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes("unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes"));
                new LovePlusStoryModeSession(persistent.Progression, persistent.ScenarioState, persistent.StoryMode,
                    LovePlusStoryModeDemoContent.Create(), new LovePlusFriendScheduleEventResolver(database)).InitializeLoverHome(observedTime: now);
                persistent.BeginRetrospect(now);
                var baseline = persistent.Save();
                foreach (var row in document["ending"])
                {
                    var restored = LovePlusSaveCodec.Restore(baseline);
                    var commands = LovePlusNativeCommands.CreateDefault(null);
                    var present = (bool)row["process"];
                    new LovePlusFriendEndingContext(restored.Progression, present).Configure(commands, bindRetrospectEnding: true);
                    var args = row["arguments"].Values<uint>().ToArray();
                    var runtime = new ScenarioRuntime(restored.ScenarioState, commands) { RejectGenericPortableCommands = true };
                    Need(Execute(runtime, Call(301, args)) == (uint)row["result"], "301 arity return differs.");
                    Need(restored.Progression.FriendMode.IsEnding == present && !restored.Progression.FriendMode.IsCompleted,
                        "301 completed the Friend owner before the ending host's END boundary.");
                    if (present) Need(restored.Progression.FriendMode.RawGameOverValue == (args.Length == 0 ? uint.MaxValue : args.Last()),
                        "301 did not retain its original argument.");
                    checks++;
                }
            }
            finally { if (Directory.Exists(path)) Directory.Delete(path, true); }
            return checks;
        }
        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
