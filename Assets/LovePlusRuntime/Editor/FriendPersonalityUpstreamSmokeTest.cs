using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using LovePlus.Content;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    // Observes an unchanged legal player; never supplies rules to the runtime.
    public static class FriendPersonalityUpstreamSmokeTest
    {
        public static void RunFromCommandLine()
        {
            Run(false);
        }

        public static void RunVisiblePreferenceFromCommandLine()
        {
            Run(true);
        }

        private static void Run(bool preferVisible)
        {
            var trace = Application.GetStackTraceLogType(LogType.Log);
            Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
            try
            {
                var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                var suffix = preferVisible ? "personality-upstream-visible" : "personality-upstream";
                var output = Path.Combine(root, "build/friend-" + suffix);
                Directory.CreateDirectory(output);
                var proofPath = Path.Combine(root, "docs/learning/friend-personality-start-prerequisites-v1.json");
                var proof = JObject.Parse(File.ReadAllText(proofPath));
                var target = proof["cases"].Single(row => (int)row["girl"] == 2);
                var tokens = target["objects"].SelectMany(row => row["tokens"])
                    .Select(value => (string)value).ToHashSet();
                var indices = target["objects"].SelectMany(row => row["paths"])
                    .SelectMany(row => row["predicates"]).Select(value => (int)value).Distinct().OrderBy(value => value).ToArray();
                var database = LovePlusFriendConditionDatabase.LoadFromResources();
                var predicates = database.Predicates.ToDictionary(row => (int)row.Index);
                var sources = new[] { "LovePlusRuntime", "LovePlusDemo" }.SelectMany(module =>
                    Directory.GetFiles(Path.Combine(root, "Assets", module), "*.cs", SearchOption.AllDirectories))
                    .OrderBy(path => path).ToDictionary(path => path.Substring(root.Length + 1), Hash);
                var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root, "build/LovePlusContent/v1"), false);
                var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
                var choice = new FriendRivalryChoicePlayer(scan, catalog, 0, 2);
                var windows = new List<object>();
                var executions = new List<object>();
                FriendModeHeadlessReplaySmokeTest.Replay(0, scan, catalog, false, 2,
                    new DateTime(2026, 1, 6), (progression, state, story, boundary, ev) =>
                    {
                        choice.Verify(ev, progression, state, story, boundary);
                        var saved = Save(progression, state, story);
                        if (boundary == "morning-mail" || boundary == "pre-execute")
                        {
                            var snapshot = "window-" + windows.Count + ".json";
                            File.WriteAllText(Path.Combine(output, snapshot), saved);
                            var slots = boundary == "morning-mail" ? story.CurrentDaySchedule.Slots.ToArray() :
                                new[] { story.CurrentDaySchedule.NextExecutableSlot() };
                            var contexts = slots.SelectMany(slot => slot.Candidates.Select((candidate, index) =>
                            {
                                var copy = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(saved));
                                var context = new LovePlusFriendConditionContext(copy.Progression, copy.ScenarioState,
                                    new LovePlusPlayerAbilityState(copy.ScenarioState), copy.StoryMode.CurrentDaySchedule.DayKind,
                                    slot.Slot, candidate.Action.Category, -1);
                                return new { slot = slot.Slot, candidate_index = index, category = candidate.Action.Category,
                                    displayed_token = "0x" + candidate.EventState.Token.ToString("x16"),
                                    values = indices.ToDictionary(key => key, key => context.Evaluate(predicates[key])) };
                            })).ToArray();
                            windows.Add(new { day = progression.Calendar.Day, boundary, snapshot,
                                snapshot_sha256 = Hash(Path.Combine(output, snapshot)), contexts });
                        }
                        if (ev != null && boundary.EndsWith("-script", StringComparison.Ordinal) &&
                            tokens.Contains("0x" + ev.Token.ToString("x16")))
                        {
                            executions.Add(new { day = progression.Calendar.Day, slot = progression.Calendar.DayPart,
                                boundary, token = "0x" + ev.Token.ToString("x16") });
                        }
                        if (saved != Save(progression, state, story))
                            throw new InvalidOperationException("Upstream observation changed live state");
                    }, suffix, 0, true, questChoicePlanner: choice.Plan,
                    preferPersonalityCandidates: true, preferCrossOverToPersonality: true,
                    preferredVisibleStoryTokens: preferVisible ? tokens.Select(token => Convert.ToUInt64(token.Substring(2), 16)).ToHashSet() : null);
                choice.RequireAllVerified();
                var replay = "build/friend-natural-quest-coverage/balanced-with-2-calendar-20260106-" + suffix + "-girl-0.json";
                var baseline = "build/friend-natural-quest-coverage/balanced-with-2-calendar-20260106-personality-cross-over-preference-cross-over-first-girl-0.json";
                var actual = JObject.Parse(File.ReadAllText(Path.Combine(root, replay)));
                var expected = JObject.Parse(File.ReadAllText(Path.Combine(root, baseline)));
                actual.Remove("player_policy");
                expected.Remove("player_policy");
                if (!preferVisible && !JToken.DeepEquals(actual, expected))
                    throw new InvalidOperationException("Upstream observer changed retained player results");
                foreach (var source in sources)
                    if (Hash(Path.Combine(root, source.Key)) != source.Value)
                        throw new InvalidOperationException("Source changed during experiment: " + source.Key);
                File.WriteAllText(Path.Combine(output, "report.json"), JsonConvert.SerializeObject(new
                {
                    runtime_input = false, prefer_visible = preferVisible, source_sha256 = sources, proof_sha256 = Hash(proofPath),
                    girl = 2, replay, replay_sha256 = Hash(Path.Combine(root, replay)),
                    baseline, baseline_sha256 = Hash(Path.Combine(root, baseline)),
                    verified_dialogues = choice.VerifiedPlans, windows, executions,
                    scope = "Morning post-mail queries and pre-execution candidate contexts, not candidate-generation traces"
                }, Formatting.Indented));
                Debug.Log("LOVEPLUS_PERSONALITY_UPSTREAM_OK windows=" + windows.Count);
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
            finally
            {
                Application.SetStackTraceLogType(LogType.Log, trace);
            }
        }

        private static string Save(LovePlusProgressionState progression, ScenarioGameState state,
            LovePlusStoryModeState story) => LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(
                progression, state, 1, DateTimeOffset.UnixEpoch, storyMode: story));

        private static string Hash(string path)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant();
        }
    }
}
