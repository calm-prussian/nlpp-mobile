using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using LovePlus.Demo;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>
    /// Replays the actual saved caller, then compares with freshly executed
    /// original ARM results. Inputs remain external, including personal saves.
    /// Generate with tools.LovePlusFriendObservedSelectionAudit first.
    /// </summary>
    public static class FriendObservedSelectionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            Verify(LovePlusFriendConditionDatabase.LoadFromResources(),
                Path.GetFullPath(Path.Combine(Application.dataPath, "../build/friend-observed-selection/cases.json")));
            Debug.Log("LOVEPLUS_FRIEND_OBSERVED_SELECTION_OK cases=4");
        }

        public static void Verify(LovePlusFriendConditionDatabase database, string fixturePath)
        {
            var fixture = JObject.Parse(File.ReadAllText(fixturePath));
            Require((string)fixture["schema"] == "loveplus-friend-observed-selection-v1", "fixture schema");
            Require((string)fixture["code_sha256"] ==
                "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c", "original code identity");
            Require((string)fixture["stat_sha256"] ==
                "9f1c35f96bedc875e5d99709912dcb3ad31131ed27878d03e5a28ddb04cf5996", "original STAT identity");
            Require(((JArray)fixture["cases"]).Count == 4, "all observed and counterfactual cases required");
            foreach (var row in (JArray)fixture["cases"])
            {
                var name = (string)row["name"];
                var bytes = File.ReadAllBytes((string)row["input"]);
                using (var sha = SHA256.Create())
                    Require(string.Concat(sha.ComputeHash(bytes).Select(value => value.ToString("x2"))) ==
                        (string)row["input_sha256"], name + " captured input changed");
                var source = JObject.Parse(System.Text.Encoding.UTF8.GetString(bytes));
                if ((bool?)row["change_names"] == true)
                {
                    // Names are not read by this caller. This does not assert
                    // identical upstream RNG seeds/history for different profiles.
                    var profile = source["story_mode"]["profile"];
                    profile["family_name"] = "another";
                    profile["given_name"] = "player";
                    profile["family_name_reading"] = "あ";
                    profile["given_name_reading"] = "い";
                    profile["handle_name"] = "other";
                }
                var expected = row["expected"];
                source["scenario_state"]["random_state_words"] = expected["rngBefore"].DeepClone();
                var document = LovePlusSaveCodec.Deserialize(source.ToString());
                var loaded = LovePlusSaveCodec.Restore(document);
                var rngBefore = expected["rngBefore"].ToObject<uint[]>();
                Require(loaded.ScenarioState.CaptureRandomState().SequenceEqual(rngBefore), name + " load RNG");
                var context = expected["context"];
                var slot = (int)context["slot"];
                var schedule = loaded.StoryMode.CurrentDaySchedule;
                Require(loaded.StoryMode.Phase == LovePlusStoryModePhase.ReadyToExecute &&
                    schedule.NextExecutableSlot().Slot == slot, name + " pre-dispatch restore boundary");
                var action = schedule.Slots[slot].CommittedCandidate.Action;
                Require(!schedule.Slots[slot].CommittedCandidate.EventState.IsEvent,
                    name + " must exercise grade then post query");
                Require(loaded.Progression.FriendScheduleHistory.ReadPreviousGrades(loaded.Progression.Calendar.Day)
                    .SequenceEqual(context["previousGrades"].ToObject<int[]>()), name + " persisted history");
                // A second serialization boundary must not grade or draw RNG.
                loaded = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(
                    LovePlusSaveCodec.Capture(loaded.Progression, loaded.ScenarioState, document.revision,
                        storyMode: loaded.StoryMode))));
                Require(loaded.ScenarioState.CaptureRandomState().SequenceEqual(rngBefore), name + " codec RNG");
                var session = CreateSession(loaded, database);
                var execution = session.ExecuteNextSlot();
                var token = Convert.ToUInt64((string)expected["selected"], 16);
                var rngAfter = expected["rngAfter"].ToObject<uint[]>();
                Require(execution.EventState?.Token == token &&
                    loaded.StoryMode.LastNormalResult.Grade == (int)expected["grade"] &&
                    loaded.ScenarioState.CaptureRandomState().SequenceEqual(rngAfter),
                    name + " real ExecuteNextSlot differs from original ARM");

                // Independently split the real caller at the grade/query seam.
                // This catches a repeated grade or skipped probability draw.
                var query = LovePlusSaveCodec.Restore(document);
                var grade = new LovePlusNormalActionResolver(LovePlusStoryModeDemoContent.Create())
                    .Resolve(action, query.ScenarioState).Grade;
                Require(grade == (int)expected["grade"] && query.ScenarioState.CaptureRandomState()
                    .SequenceEqual(expected["queryRng"].ToObject<uint[]>()), name + " grade RNG boundary");
                var resolved = new LovePlusFriendScheduleEventResolver(database).ResolvePostActionEvent(
                    query.Progression, query.ScenarioState, new LovePlusPlayerAbilityState(query.ScenarioState),
                    (int)context["dayKind"], slot, action, context["grades"].ToObject<int[]>(),
                    (byte)context["previousCategory"]);
                Require(resolved?.Token == token && query.ScenarioState.CaptureRandomState().SequenceEqual(rngAfter),
                    name + " split caller differs from original ARM");

                var pending = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(
                    LovePlusSaveCodec.Capture(loaded.Progression, loaded.ScenarioState, document.revision + 1,
                        storyMode: loaded.StoryMode))));
                Require(CreateSession(pending, database).CurrentExecutingEvent?.Token == token &&
                    pending.StoryMode.LastNormalResult.Grade == grade &&
                    pending.ScenarioState.CaptureRandomState().SequenceEqual(rngAfter),
                    name + " pending event must restore without rerolling");

                if (name.EndsWith("-observed", StringComparison.Ordinal))
                {
                    // The real post-selection backup includes a nested restart
                    // checkpoint. Restore must use that boundary, not query again.
                    var postBytes = File.ReadAllBytes((string)row["observed_save"]);
                    using (var sha = SHA256.Create())
                        Require(string.Concat(sha.ComputeHash(postBytes).Select(value => value.ToString("x2"))) ==
                            (string)row["observed_sha256"], name + " observed save changed");
                    var postDocument = LovePlusSaveCodec.Deserialize(System.Text.Encoding.UTF8.GetString(postBytes));
                    Require(postDocument.scheduled_event_checkpoint != null, name + " actual restart checkpoint");
                    var post = LovePlusSaveCodec.Restore(postDocument);
                    Require(CreateSession(post, database).CurrentExecutingEvent?.Token == token &&
                        post.ScenarioState.CaptureRandomState().SequenceEqual(rngAfter),
                        name + " actual checkpoint restore changed event or RNG");
                }
            }
        }

        private static LovePlusStoryModeSession CreateSession(LovePlusLoadedSave save,
            LovePlusFriendConditionDatabase database) => new LovePlusStoryModeSession(
                save.Progression, save.ScenarioState, save.StoryMode, LovePlusStoryModeDemoContent.Create(),
                new LovePlusFriendScheduleEventResolver(database));

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Observed Friend selection: " + message);
        }
    }
}
