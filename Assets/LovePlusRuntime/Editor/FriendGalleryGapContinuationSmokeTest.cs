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
    // Bounded legal-input continuations of the offline original-predicate leads.
    // A diagnostic match never supplies an event: only ExecuteNextSlot or the
    // ordinary result acknowledgement can select the executed route.
    public static class FriendGalleryGapContinuationSmokeTest
    {
        public static void RunFromCommandLine()
        {
            Run(false);
        }

        public static void RunTypeAFromCommandLine()
        {
            Run(true);
        }

        private static void Run(bool typeA)
        {
            try
            {
                var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                var output = Path.Combine(root, typeA ? "build/friend-gallery-appeal-a-continuation-20260928" :
                    "build/friend-gallery-gap-continuation-20260928");
                Require(!Directory.Exists(output), "Refusing to overwrite gap evidence");
                Directory.CreateDirectory(output);
                var sources = Sources(root);
                var origin = JObject.Parse(File.ReadAllText(Path.Combine(root,
                    "build/friend-gallery-confession-continuation-20260928/report.json")));
                foreach (var entry in ((JObject)origin["source_sha256"]).Properties())
                    Require(sources.TryGetValue(entry.Name, out var sha) && sha == (string)entry.Value, "Source changed: " + entry.Name);
                Require(sources.Keys.Except(((JObject)origin["source_sha256"]).Properties().Select(p => p.Name))
                    .SequenceEqual(new[] { "Assets/LovePlusRuntime/Editor/FriendGalleryGapContinuationSmokeTest.cs" }), "Unexpected new sources");
                var diagnosticPath = Path.Combine(root, typeA ? "docs/learning/friend-gallery-appeal-a-leads-v1.json" :
                    "docs/learning/friend-gallery-bounded-gap-v1.json");
                var diagnostic = JObject.Parse(File.ReadAllText(diagnosticPath));
                var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root, "build/LovePlusContent/v1"), false);
                var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
                var database = LovePlusFriendConditionDatabase.LoadFromResources();
                var runs = new JArray();
                var targets = diagnostic["targets"].Where(t => (int)t["fully_true_contexts"] > 0).ToArray();
                Require(targets.Length <= 3, "Diagnostic scope exceeded; review budget first");
                foreach (var target in targets)
                {
                    var attempt = 0;
                    foreach (var lead in target["closest"].Where(c => (bool)c["fully_true"]).Take(3))
                    {
                        var identity = (string)target["case_id"] + "-attempt-" + attempt++;
                        var checkpoint = diagnostic["snapshots"][(int)lead["snapshot_index"]];
                        var sourcePath = Path.Combine(root, (string)checkpoint["path"]);
                        Require(Hash(sourcePath) == (string)checkpoint["sha256"], "Source snapshot changed");
                        var parentPath = Path.Combine(Path.GetDirectoryName(sourcePath), "report.json");
                        var parentName = parentPath.Substring(root.Length + 1);
                        Require(Hash(parentPath) == (string)diagnostic["source_reports"][parentName], "Source report changed");
                        var parent = JObject.Parse(File.ReadAllText(parentPath));
                        var player = parent["players"].Single(p => (string)p["identity"] == (string)checkpoint["player"]);
                        var replayPath = Path.Combine(root, (string)player["replay"]);
                        Require(Hash(replayPath) == (string)player["replay_sha256"], "Source action log changed");
                        var replay = JObject.Parse(File.ReadAllText(replayPath));
                        var saved = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(File.ReadAllText(sourcePath)));
                        var progression = saved.Progression;
                        var state = saved.ScenarioState;
                        var story = saved.StoryMode;
                        var day = progression.Calendar.Day;
                        Require(story.Phase == LovePlusStoryModePhase.Planning, "Not a legal input boundary");
                        var session = new LovePlusStoryModeSession(progression, state, story,
                            LovePlusStoryModeDemoContent.Create(), new LovePlusFriendScheduleEventResolver(database));
                        var actions = new JArray();
                        foreach (var slot in story.CurrentDaySchedule.Slots)
                        {
                            var old = replay["player_actions"].Single(a => (int)a["day"] == day && (int)a["slot"] == slot.Slot);
                            var index = (int)old["selected_index"];
                            if (slot.Slot == (int)lead["slot"])
                                index = slot.Candidates.ToList().FindIndex(c => c.Action.Category == (int)lead["category"]);
                            Require(index >= 0, "Hypothetical category was not offered");
                            var candidate = slot.Candidates[index];
                            if (slot.Slot != (int)lead["slot"])
                                Require((string)old["token"] == Hex(candidate.EventState.Token) && (int)old["category"] == candidate.Action.Category, "Source action differs");
                            session.CommitCandidate(slot.Slot, index);
                            actions.Add(JObject.FromObject(new { slot = slot.Slot, selected_index = index,
                                category = candidate.Action.Category, token = Hex(candidate.EventState.Token) }));
                        }
                        session.ConfirmSchedule();
                        var events = new JArray();
                        var hit = false;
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
                            var snapshot = Save("event-" + events.Count);
                            var calls = new JArray();
                            var choices = new JArray();
                            // Explicit fixed player input, not a gameplay rule.
                            // No need to reproduce the old path after changing inputs.
                            FriendModeHeadlessReplaySmokeTest.RunRoute(ev.Token, state, progression, scan, catalog, day, slot,
                                choiceSelector: (choice, count) =>
                                {
                                    choices.Add(JObject.FromObject(new { choice, count, selected = 0 }));
                                    return 0;
                                }, commandTalkSearch: session.CreateCommandTalkSearch(), observeRuntime: runtime =>
                                    runtime.OperationExecuting += operation =>
                                    {
                                        if (operation.op == "dispatch_token64") calls.Add(JObject.FromObject(new {
                                            caller = Hex(runtime.CurrentScenarioObject.route.Key),
                                            offset = operation.source_offsets[0], target = operation.token_hex }));
                                    });
                            session.CompleteScheduledEvent();
                            var after = Save("after-" + events.Count);
                            var isTarget = Hex(ev.Token) == (string)target["token"];
                            hit |= isTarget;
                            events.Add(JObject.FromObject(new { day, slot, token = Hex(ev.Token), source = ev.StableEventId,
                                boundary, snapshot, snapshot_sha256 = Hash(Path.Combine(output, snapshot)),
                                after, after_sha256 = Hash(Path.Combine(output, after)), calls, choices, is_target = isTarget }));
                        }
                        var executed = 0;
                        while (story.Phase == LovePlusStoryModePhase.ReadyToExecute)
                        {
                            Require(++executed <= 4, "Repeated schedule slot");
                            var execution = session.ExecuteNextSlot();
                            if (execution.IsStoryEvent) Run(execution.EventState, "schedule-before-execute");
                            if (story.Phase == LovePlusStoryModePhase.PresentingNormalResult)
                            {
                                session.SettleNormalResult();
                                var followup = session.AcknowledgeNormalResult();
                                if (followup != null) Run(followup, "followup-before-execute");
                            }
                        }
                        Require(story.Phase == LovePlusStoryModePhase.DayComplete || story.Phase == LovePlusStoryModePhase.FriendModeCompleted, "Day did not settle");
                        var final = Save("final");
                        var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(File.ReadAllText(Path.Combine(output, final))));
                        Require(LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(restored.Progression, restored.ScenarioState, 1,
                            DateTimeOffset.UnixEpoch, storyMode: restored.StoryMode)) == File.ReadAllText(Path.Combine(output, final)), "Final save roundtrip differs");
                        runs.Add(JObject.FromObject(new { identity, case_id = (string)target["case_id"], target = (string)target["token"],
                            lead, source_snapshot = (string)checkpoint["path"], source_snapshot_sha256 = Hash(sourcePath),
                            source_report = parentName, source_report_sha256 = Hash(parentPath), source_player = (string)player["identity"],
                            day, actions, events, hit, final, final_sha256 = Hash(Path.Combine(output, final)),
                            final_phase = story.Phase.ToString(), save_roundtrip = true }));
                        Debug.Log("LOVEPLUS_GALLERY_GAP_ATTEMPT " + identity + " hit=" + hit);
                        if (hit) break;
                    }
                }
                var finalSources = Sources(root);
                Require(JToken.DeepEquals(JObject.FromObject(sources), JObject.FromObject(finalSources)), "Sources changed during bounded run");
                File.WriteAllText(Path.Combine(output, "report.json"), JObject.FromObject(new {
                    completed = true, profile = typeA ? "appeal-a" : "bounded-gap",
                    diagnostic_sha256 = Hash(diagnosticPath), source_sha256 = sources,
                    final_source_sha256 = finalSources, runs }).ToString());
                Debug.Log(typeA ? "LOVEPLUS_GALLERY_APPEAL_A_CONTINUATION_OK" : "LOVEPLUS_GALLERY_GAP_CONTINUATION_OK");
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
