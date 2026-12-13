using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using LovePlus.Content;
using LovePlus.Demo;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    // Acceptance harness only: restore whole natural saves, then supply player
    // inputs to the real scheduler. Never write affection, flags or phase.
    public static class FriendGalleryConfessionContinuationSmokeTest
    {
        public static void RunFromCommandLine()
        {
            try
            {
                var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                var output = Path.Combine(root, "build/friend-gallery-confession-continuation-20260928");
                Require(!Directory.Exists(output), "Refusing to overwrite continuation evidence");
                Directory.CreateDirectory(output);
                var sources = Sources(root);
                var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root, "build/LovePlusContent/v1"), false);
                var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
                var database = LovePlusFriendConditionDatabase.LoadFromResources();
                var runs = new JArray();
                foreach (var batch in new[] { "friend-gallery-personality-b-20260928", "friend-gallery-personality-20260928-r2" })
                {
                    var reportPath = Path.Combine(root, "build", batch, "report.json");
                    var report = JObject.Parse(File.ReadAllText(reportPath));
                    Require((bool)report["accepted"] && JToken.DeepEquals(report["source_sha256"], report["final_source_sha256"]), "Unstable parent run");
                    // The only source addition permitted relative to these completed
                    // natural players is this new Editor acceptance harness.
                    foreach (var entry in ((JObject)report["source_sha256"]).Properties())
                        Require(sources.TryGetValue(entry.Name, out var sha) && sha == (string)entry.Value, "Parent source changed: " + entry.Name);
                    Require(sources.Keys.Except(((JObject)report["source_sha256"]).Properties().Select(p => p.Name))
                        .SequenceEqual(new[] { "Assets/LovePlusRuntime/Editor/FriendGalleryConfessionContinuationSmokeTest.cs" }), "Unexpected source additions");
                    foreach (var player in report["players"])
                    {
                        var girl = (int)player["girl"];
                        var query = "condition_002" + new[] { "tkn", "kby", "ang" }[girl] + "_declaration_00";
                        var declarations = database.AllPossibleResults(query).Select(r => r.Token).ToHashSet();
                        JToken checkpoint = null;
                        var targetSlot = -1;
                        var targetIndex = -1;
                        ulong target = 0;
                        foreach (var planning in player["planning"])
                        {
                            var path = Path.Combine(root, "build", batch, (string)planning["snapshot"]);
                            Require(Hash(path) == (string)planning["snapshot_sha256"], "Parent planning save changed");
                            var saved = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(File.ReadAllText(path)));
                            foreach (var slot in saved.StoryMode.CurrentDaySchedule.Slots)
                            for (var index = 0; index < slot.Candidates.Count; index++)
                            {
                                if (!declarations.Contains(slot.Candidates[index].EventState.Token)) continue;
                                checkpoint = planning;
                                targetSlot = slot.Slot;
                                targetIndex = index;
                                target = slot.Candidates[index].EventState.Token;
                                break;
                            }
                            if (checkpoint != null) break;
                        }
                        Require(checkpoint != null, "No naturally offered declaration");
                        var replayPath = Path.Combine(root, (string)player["replay"]);
                        Require(Hash(replayPath) == (string)player["replay_sha256"], "Parent player actions changed");
                        var replay = JObject.Parse(File.ReadAllText(replayPath));
                        foreach (var reject in new[] { false, true })
                        {
                            var identity = batch + "-girl-" + girl + (reject ? "-reject" : "-accept");
                            var sourcePath = Path.Combine(root, "build", batch, (string)checkpoint["snapshot"]);
                            var saved = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(File.ReadAllText(sourcePath)));
                            var progression = saved.Progression;
                            var state = saved.ScenarioState;
                            var story = saved.StoryMode;
                            var day = progression.Calendar.Day;
                            var session = new LovePlusStoryModeSession(progression, state, story,
                                LovePlusStoryModeDemoContent.Create(), new LovePlusFriendScheduleEventResolver(database));
                            // Diagnostic control: committing an outing consumes RNG
                            // immediately (original 4df22c), so changed afternoon input
                            // need not preserve morning post-action event selection.
                            var control = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(File.ReadAllText(sourcePath)));
                            var controlSession = new LovePlusStoryModeSession(control.Progression, control.ScenarioState,
                                control.StoryMode, LovePlusStoryModeDemoContent.Create(), new LovePlusFriendScheduleEventResolver(database));
                            foreach (var slot in control.StoryMode.CurrentDaySchedule.Slots)
                            {
                                var old = replay["player_actions"].Single(a => (int)a["day"] == day && (int)a["slot"] == slot.Slot);
                                controlSession.CommitCandidate(slot.Slot, (int)old["selected_index"]);
                            }
                            var controlRandom = JObject.Parse(LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(
                                control.Progression, control.ScenarioState, 1, DateTimeOffset.UnixEpoch, storyMode: control.StoryMode)))["scenario_state"]["random_state_words"];
                            var actions = new JArray();
                            foreach (var slot in story.CurrentDaySchedule.Slots)
                            {
                                var old = replay["player_actions"].Single(a => (int)a["day"] == day && (int)a["slot"] == slot.Slot);
                                var index = slot.Slot == targetSlot ? targetIndex : (int)old["selected_index"];
                                var candidate = slot.Candidates[index];
                                if (slot.Slot != targetSlot)
                                    Require((string)old["token"] == Hex(candidate.EventState.Token) && (int)old["category"] == candidate.Action.Category, "Parent action differs");
                                session.CommitCandidate(slot.Slot, index);
                                actions.Add(JObject.FromObject(new { slot = slot.Slot, selected_index = index,
                                    category = candidate.Action.Category, token = Hex(candidate.EventState.Token) }));
                            }
                            session.ConfirmSchedule();
                            var commitRandom = JObject.Parse(LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(
                                progression, state, 1, DateTimeOffset.UnixEpoch, storyMode: story)))["scenario_state"]["random_state_words"];
                            var events = new JArray();
                            var targetCount = 0;
                            string Save(string suffix)
                            {
                                var name = identity + "-" + suffix + ".json";
                                File.WriteAllText(Path.Combine(output, name), LovePlusSaveCodec.Serialize(
                                    LovePlusSaveCodec.Capture(progression, state, 1, DateTimeOffset.UnixEpoch, storyMode: story)));
                                return name;
                            }
                            void Run(LovePlusEventState ev, string boundary)
                            {
                                var slot = progression.Calendar.DayPart;
                                var isTarget = ev.Token == target;
                                if (isTarget) targetCount++;
                                var snapshot = Save("event-" + events.Count);
                                var calls = new JArray();
                                var choices = new JArray();
                                var plan = targetCount == 0 ? player["choice_plans"].SingleOrDefault(p =>
                                    (int)p["day"] == day && (int)p["slot"] == slot && (string)p["token"] == Hex(ev.Token)) : null;
                                // A changed action can alter commit-time RNG, so a
                                // newly selected prefix event has no historical plan.
                                // Supply legal first-option player input; never restore RNG.
                                FriendModeHeadlessReplaySmokeTest.RunRoute(ev.Token, state, progression, scan, catalog,
                                    progression.Calendar.Day, slot, choiceSelector: (choice, count) =>
                                    {
                                        var selected = isTarget ? (reject ? count - 1 : 0) :
                                            plan != null ? (int)plan["selected"][choice] : 0;
                                        choices.Add(JObject.FromObject(new { choice, count, selected }));
                                        return selected;
                                    }, commandTalkSearch: session.CreateCommandTalkSearch(), observeRuntime: runtime =>
                                        runtime.OperationExecuting += operation =>
                                        {
                                            if (operation.op == "dispatch_token64") calls.Add(JObject.FromObject(new {
                                                caller = Hex(runtime.CurrentScenarioObject.route.Key),
                                                offset = operation.source_offsets[0], target = operation.token_hex }));
                                        });
                                if (plan != null) Require(choices.Count == plan["selected"].Count(), "Unused prefix choices");
                                session.CompleteScheduledEvent();
                                var after = Save("after-" + events.Count);
                                events.Add(JObject.FromObject(new { day = progression.Calendar.Day, slot, boundary,
                                    token = Hex(ev.Token), source = ev.StableEventId, snapshot,
                                    snapshot_sha256 = Hash(Path.Combine(output, snapshot)), after,
                                    after_sha256 = Hash(Path.Combine(output, after)), calls, choices, is_target = isTarget,
                                    input_policy = isTarget ? (reject ? "last-option" : "first-option") :
                                        plan != null ? "recorded-prefix-plan" : "first-option" }));
                            }
                            var slots = 0;
                            while (story.Phase == LovePlusStoryModePhase.ReadyToExecute)
                            {
                                Require(++slots <= 4, "Repeated day slot");
                                var execution = session.ExecuteNextSlot();
                                if (execution.IsStoryEvent) Run(execution.EventState, "schedule-before-execute");
                                if (story.Phase == LovePlusStoryModePhase.PresentingNormalResult)
                                {
                                    session.SettleNormalResult();
                                    var followup = session.AcknowledgeNormalResult();
                                    if (followup != null) Run(followup, "followup-before-execute");
                                }
                            }
                            Require(targetCount == 1, "Declaration did not execute exactly once through schedule");
                            if (reject)
                            {
                                Require(!progression.FriendMode.IsCompleted && story.Phase == LovePlusStoryModePhase.DayComplete && story.CurrentDaySchedule.IsComplete, "Rejection did not finish day");
                                LovePlusFriendModeDayEndMailResolver.Consume(state, progression);
                                session.SleepAndBuildNextDay();
                                var boundaries = 0;
                                while (story.Phase == LovePlusStoryModePhase.ExecutingScenario && story.CurrentDaySchedule == null)
                                {
                                    Require(++boundaries <= 16, "Repeated next-day boundary");
                                    Run(session.CurrentExecutingEvent, "next-day-boundary");
                                }
                                Require(story.Phase == LovePlusStoryModePhase.Planning && progression.Calendar.Day == day + 1, "Rejection did not resume planning");
                            }
                            else Require(progression.FriendMode.IsCompleted && progression.FriendMode.LoverGirlId == girl && story.Phase == LovePlusStoryModePhase.FriendModeCompleted, "Acceptance did not finish with correct partner");
                            var final = Save("final");
                            var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(File.ReadAllText(Path.Combine(output, final))));
                            var roundtrip = LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(restored.Progression, restored.ScenarioState, 1, DateTimeOffset.UnixEpoch, storyMode: restored.StoryMode));
                            Require(roundtrip == File.ReadAllText(Path.Combine(output, final)), "Continuation final save roundtrip differs");
                            runs.Add(JObject.FromObject(new { identity, girl, reject, day, target_slot = targetSlot,
                                target_index = targetIndex, token = Hex(target), query, source_report = "build/" + batch + "/report.json",
                                source_report_sha256 = Hash(reportPath), source_player = (string)player["identity"],
                                source_snapshot = "build/" + batch + "/" + (string)checkpoint["snapshot"],
                                source_snapshot_sha256 = Hash(sourcePath), actions, events, final,
                                control_commit_random = controlRandom, continuation_commit_random = commitRandom,
                                final_sha256 = Hash(Path.Combine(output, final)), final_day = progression.Calendar.Day,
                                final_phase = story.Phase.ToString(), partner = progression.FriendMode.LoverGirlId, save_roundtrip = true }));
                            Debug.Log("LOVEPLUS_CONFESSION_CONTINUATION_CASE_OK " + identity);
                        }
                    }
                }
                var finalSources = Sources(root);
                Require(JToken.DeepEquals(JObject.FromObject(sources), JObject.FromObject(finalSources)), "Sources changed during continuation");
                File.WriteAllText(Path.Combine(output, "report.json"), JObject.FromObject(new {
                    accepted = true, source_sha256 = sources, final_source_sha256 = finalSources, runs }).ToString());
                Debug.Log("LOVEPLUS_CONFESSION_CONTINUATION_OK forks=12");
                EditorApplication.Exit(0);
            }
            catch (Exception exception) { Debug.LogException(exception); EditorApplication.Exit(1); }
        }

        private static string Hex(ulong value) => "0x" + value.ToString("x16");
        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
        private static Dictionary<string, string> Sources(string root) => new[] { "LovePlusRuntime", "LovePlusDemo" }
            .SelectMany(module => Directory.GetFiles(Path.Combine(root, "Assets", module), "*.cs", SearchOption.AllDirectories))
            .OrderBy(path => path).ToDictionary(path => path.Substring(root.Length + 1), Hash);
        private static string Hash(string path)
        {
            using var hash = SHA256.Create();
            return BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant();
        }
    }
}
