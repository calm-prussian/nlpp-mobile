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
    // Continue already-confirmed historical inputs; never install expected
    // tokens, rewrite flags/RNG, or re-plan an elapsed schedule.
    public static class FriendGalleryReactionContinuationSmokeTest
    {
        public static void RunFromCommandLine()
        {
            try
            {
                var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                var output = Path.Combine(root, "build/friend-gallery-reaction-continuation-20260928");
                Require(!Directory.Exists(output), "Refusing to overwrite reaction evidence");
                Directory.CreateDirectory(output);
                var inputPath = Path.Combine(root, "docs/learning/friend-gallery-reaction-continuation-input-v1.json");
                var inputs = JObject.Parse(File.ReadAllText(inputPath));
                var sources = Sources(root);
                var prior = (JObject)inputs["source_sha256"];
                foreach (var entry in prior.Properties())
                    Require(sources.TryGetValue(entry.Name, out var sha) && sha == (string)entry.Value,
                        "Source changed: " + entry.Name);
                Require(sources.Keys.Except(prior.Properties().Select(p => p.Name)).SequenceEqual(new[] {
                    "Assets/LovePlusRuntime/Editor/FriendGalleryReactionContinuationSmokeTest.cs" }), "Unexpected sources");
                var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root, "build/LovePlusContent/v1"), false);
                var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
                var database = LovePlusFriendConditionDatabase.LoadFromResources();
                var runs = new JArray();
                Require(inputs["leads"].Count() > 0 && inputs["leads"].Count() <= 3, "Lead budget exceeded");
                foreach (var lead in inputs["leads"])
                {
                    var identity = (string)lead["identity"];
                    var source = Path.Combine(root, (string)lead["snapshot"]);
                    Require(Hash(source) == (string)lead["snapshot_sha256"], "Historical snapshot changed");
                    var saved = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(File.ReadAllText(source)));
                    var progression = saved.Progression;
                    var state = saved.ScenarioState;
                    var story = saved.StoryMode;
                    Require(story.Phase == LovePlusStoryModePhase.ReadyToExecute &&
                        progression.Calendar.Day == (int)lead["day"] && progression.Calendar.DayPart == (int)lead["slot"],
                        "Not the original next-action boundary");
                    string Save(string suffix)
                    {
                        var name = identity + "-" + suffix + ".json";
                        File.WriteAllText(Path.Combine(output, name), LovePlusSaveCodec.Serialize(
                            LovePlusSaveCodec.Capture(progression, state, 1, DateTimeOffset.UnixEpoch, storyMode: story)));
                        return name;
                    }
                    var restored = Save("restored");
                    var session = new LovePlusStoryModeSession(progression, state, story,
                        LovePlusStoryModeDemoContent.Create(), new LovePlusFriendScheduleEventResolver(database));
                    var events = new JArray();
                    var hit = false;
                    void Run(LovePlusEventState ev, string boundary)
                    {
                        var day = progression.Calendar.Day;
                        var slot = progression.Calendar.DayPart;
                        var snapshot = Save("event-" + events.Count);
                        var choices = new JArray();
                        FriendModeHeadlessReplaySmokeTest.RunRoute(ev.Token, state, progression, scan, catalog, day, slot,
                            choiceSelector: (choice, count) =>
                            {
                                choices.Add(JObject.FromObject(new { choice, count, selected = 0 }));
                                return 0;
                            }, commandTalkSearch: session.CreateCommandTalkSearch());
                        session.CompleteScheduledEvent();
                        var after = Save("after-" + events.Count);
                        hit |= Hex(ev.Token) == (string)lead["target"];
                        events.Add(JObject.FromObject(new { day, slot, token = Hex(ev.Token), source = ev.StableEventId,
                            boundary, snapshot, snapshot_sha256 = Hash(Path.Combine(output, snapshot)),
                            after, after_sha256 = Hash(Path.Combine(output, after)), choices }));
                    }
                    var executed = 0;
                    while (story.Phase == LovePlusStoryModePhase.ReadyToExecute)
                    {
                        Require(++executed <= 4 - (int)lead["slot"], "Repeated or elapsed schedule slot");
                        var execution = session.ExecuteNextSlot();
                        if (execution.IsStoryEvent) Run(execution.EventState, "schedule-before-execute");
                        if (story.Phase == LovePlusStoryModePhase.PresentingNormalResult)
                        {
                            session.SettleNormalResult();
                            var followup = session.AcknowledgeNormalResult();
                            if (followup != null) Run(followup, "followup-before-execute");
                        }
                    }
                    Require(story.Phase == LovePlusStoryModePhase.DayComplete || story.Phase == LovePlusStoryModePhase.FriendModeCompleted,
                        "Continuation did not settle");
                    var final = Save("final");
                    var roundtrip = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(File.ReadAllText(Path.Combine(output, final))));
                    Require(LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(roundtrip.Progression, roundtrip.ScenarioState,
                        1, DateTimeOffset.UnixEpoch, storyMode: roundtrip.StoryMode)) == File.ReadAllText(Path.Combine(output, final)),
                        "Final complete save roundtrip differs");
                    runs.Add(JObject.FromObject(new { identity, lead, restored, restored_sha256 = Hash(Path.Combine(output, restored)),
                        events, hit, final, final_sha256 = Hash(Path.Combine(output, final)), save_roundtrip = true }));
                    Debug.Log("LOVEPLUS_GALLERY_REACTION_ATTEMPT " + identity + " hit=" + hit);
                }
                var finalSources = Sources(root);
                Require(JToken.DeepEquals(JObject.FromObject(sources), JObject.FromObject(finalSources)), "Source changed during run");
                File.WriteAllText(Path.Combine(output, "report.json"), JObject.FromObject(new {
                    completed = true, input_sha256 = Hash(inputPath), source_sha256 = sources,
                    final_source_sha256 = finalSources, runs }).ToString());
                Debug.Log("LOVEPLUS_GALLERY_REACTION_CONTINUATION_OK");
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
