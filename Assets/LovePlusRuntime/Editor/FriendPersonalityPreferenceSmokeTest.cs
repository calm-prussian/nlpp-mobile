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
    // One bounded paired experiment. The intervention chooses an existing
    // visible action during planning, never edits confirmed schedules or gates.
    public static class FriendPersonalityPreferenceSmokeTest
    {
        public static void RunFromCommandLine()
        {
            Run(false);
        }

        public static void RunCrossOverPreferenceFromCommandLine()
        {
            Run(true);
        }

        private static void Run(bool crossOverExperiment)
        {
            var trace = Application.GetStackTraceLogType(LogType.Log);
            Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
            try
            {
                var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                var experiment = crossOverExperiment ? "personality-cross-over-preference" : "personality-preference";
                var output = Path.Combine(root, "build/friend-" + experiment);
                Directory.CreateDirectory(output);
                var database = LovePlusFriendConditionDatabase.LoadFromResources();
                var reactionProofPath = Path.Combine(root, "docs/learning/friend-rivalry-reaction-paths-v1.json");
                var reactionProof = JObject.Parse(File.ReadAllText(reactionProofPath));
                var reactionIndices = reactionProof["predicates"].Select(row => (int)row["index"]).ToArray();
                var predicates = database.Predicates.ToDictionary(row => (int)row.Index);
                var reactionTokens = reactionProof["paths"].Select(row =>
                    Convert.ToUInt64(((string)row["token"]).Substring(2), 16)).ToHashSet();
                var queries = new[] { "tkn", "kby", "ang" }.SelectMany(code => new[]
                {
                    "condition_050" + code + "_chara_type_event",
                    "condition_050" + code + "_adv_append_cross_over",
                    "condition_142" + code + "_friend_part"
                }).ToArray();
                var routes = queries.SelectMany(query => database.AllPossibleResults(query)
                    .Where(row => !query.EndsWith("friend_part", StringComparison.Ordinal) ||
                        ((row.Token >> 24) & 0xffffu) >= 0x130 && ((row.Token >> 24) & 0xffffu) <= 0x132)
                    .Select(row => new { row.Token, Query = query })).GroupBy(row => row.Token)
                    .ToDictionary(group => group.Key, group => group.Select(row => row.Query).Distinct().ToArray());
                var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root, "build/LovePlusContent/v1"), false);
                var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
                var sources = new[] { "LovePlusRuntime", "LovePlusDemo" }.SelectMany(module =>
                    Directory.GetFiles(Path.Combine(root, "Assets", module), "*.cs", SearchOption.AllDirectories))
                    .OrderBy(path => path).ToDictionary(path => path.Substring(root.Length + 1), Hash);
                var players = new List<object>();
                foreach (var prefer in new[] { false, true })
                {
                    var name = crossOverExperiment ? (prefer ? "cross-over-first" : "visible") : (prefer ? "visible" : "control");
                    var choice = new FriendRivalryChoicePlayer(scan, catalog, 0, 2);
                    var observations = new List<object>();
                    var postTypeWindows = new List<object>();
                    var typeExecuted = false;
                    var beforeSlot = "";
                    var previousSave = "";
                    var index = 0;
                    FriendModeHeadlessReplaySmokeTest.Replay(0, scan, catalog, false, 2,
                        new DateTime(2026, 1, 6), (progression, state, story, boundary, ev) =>
                        {
                            choice.Verify(ev, progression, state, story, boundary);
                            var saved = Save(progression, state, story);
                            if (boundary == "pre-execute") beforeSlot = saved;
                            if (crossOverExperiment && typeExecuted && boundary == "pre-execute")
                            {
                                var prefix = name + "-window-" + postTypeWindows.Count;
                                File.WriteAllText(Path.Combine(output, prefix + ".json"), saved);
                                var next = story.CurrentDaySchedule.NextExecutableSlot();
                                var contexts = next.Candidates.Select((candidate, candidateIndex) =>
                                {
                                    var copy = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(saved));
                                    var context = new LovePlusFriendConditionContext(copy.Progression, copy.ScenarioState,
                                        new LovePlusPlayerAbilityState(copy.ScenarioState), copy.StoryMode.CurrentDaySchedule.DayKind,
                                        next.Slot, candidate.Action.Category, -1);
                                    return new { candidate_index = candidateIndex, category = candidate.Action.Category,
                                        values = reactionIndices.ToDictionary(key => key, key => context.Evaluate(predicates[key])),
                                        eligible = new[] { "tkn", "kby", "ang" }.SelectMany(code => database.Evaluate(
                                            "condition_142" + code + "_friend_part", context.Evaluate))
                                            .Where(row => reactionTokens.Contains(row.Token)).Select(row => "0x" + row.Token.ToString("x16"))
                                            .Distinct().OrderBy(token => token).ToArray() };
                                }).ToArray();
                                postTypeWindows.Add(new { day = progression.Calendar.Day,
                                    slot = next.Slot, snapshot = prefix + ".json", contexts });
                            }
                            if (ev != null && boundary.EndsWith("-script", StringComparison.Ordinal) && routes.ContainsKey(ev.Token))
                            {
                                var prefix = name + "-" + index++;
                                File.WriteAllText(Path.Combine(output, prefix + "-before-slot.json"), beforeSlot);
                                File.WriteAllText(Path.Combine(output, prefix + "-before-script.json"), previousSave);
                                File.WriteAllText(Path.Combine(output, prefix + "-after-script.json"), saved);
                                observations.Add(new { day = progression.Calendar.Day, slot = progression.Calendar.DayPart,
                                    boundary, token = "0x" + ev.Token.ToString("x16"), queries = routes[ev.Token], prefix });
                                // Original 050 TYPE producer identities, as already
                                // distinguished in the rivalry diagnostic recorder.
                                if (routes[ev.Token].Any(query => query.EndsWith("adv_append_cross_over", StringComparison.Ordinal)) &&
                                    ((ev.Token >> 16) & 0xffu) >= 5 && ((ev.Token >> 16) & 0xffu) <= 7)
                                    typeExecuted = true;
                            }
                            previousSave = saved;
                            if (saved != Save(progression, state, story))
                                throw new InvalidOperationException("Personality observation changed live state");
                        }, experiment + "-" + name, 0, true,
                        questChoicePlanner: choice.Plan, preferPersonalityCandidates: crossOverExperiment || prefer,
                        preferCrossOverToPersonality: crossOverExperiment && prefer);
                    choice.RequireAllVerified();
                    var replay = "build/friend-natural-quest-coverage/balanced-with-2-calendar-20260106-" + experiment + "-" + name + "-girl-0.json";
                    if (!prefer)
                    {
                        var actual = JObject.Parse(File.ReadAllText(Path.Combine(root, replay)));
                        var expected = JObject.Parse(File.ReadAllText(Path.Combine(root,
                            "build/friend-natural-quest-coverage/balanced-with-2-calendar-20260106-" +
                            (crossOverExperiment ? "personality-preference-visible" : "rivalry-blocker-0-2") + "-girl-0.json")));
                        actual.Remove("player_policy");
                        expected.Remove("player_policy");
                        if (!JToken.DeepEquals(actual, expected))
                            throw new InvalidOperationException("Control player differs from retained natural baseline");
                    }
                    players.Add(new { name, prefer_visible_personality = crossOverExperiment || prefer,
                        prefer_cross_over_to_personality = crossOverExperiment && prefer, opening_girl = 0, rival_girl = 2,
                        replay, replay_sha256 = Hash(Path.Combine(root, replay)), observations,
                        post_type_windows = postTypeWindows,
                        verified_dialogues = choice.VerifiedPlans });
                    File.WriteAllText(Path.Combine(output, "report.json"), JsonConvert.SerializeObject(new
                    {
                        runtime_input = false, source_sha256 = sources, players,
                        reaction_proof_sha256 = Hash(reactionProofPath),
                        scope = crossOverExperiment ? "Two natural players; only priority between same-girl visible cross-over and personality candidates differs" :
                            "Two p000-to-terminal natural players; only existing visible personality preference differs"
                    }, Formatting.Indented));
                    Debug.Log("LOVEPLUS_PERSONALITY_PREFERENCE_PLAYER_OK name=" + name + " observed=" + observations.Count);
                }
                foreach (var source in sources)
                    if (Hash(Path.Combine(root, source.Key)) != source.Value)
                        throw new InvalidOperationException("Source changed during experiment: " + source.Key);
                Debug.Log("LOVEPLUS_PERSONALITY_PREFERENCE_OK players=" + players.Count);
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
