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
    // Observes unmodified natural players. It does not steer them toward a
    // predicate, force a TYPE, or turn a negative sample into unreachability.
    public static class FriendRivalryBlockerSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var trace = Application.GetStackTraceLogType(LogType.Log);
            Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
            try
            {
                var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                var output = Path.Combine(root, "build/friend-rivalry-blockers");
                var input = Path.Combine(output, "paths.json");
                var proof = JObject.Parse(File.ReadAllText(input));
                var paths = proof["paths"].ToArray();
                var database = LovePlusFriendConditionDatabase.LoadFromResources();
                var predicates = database.Predicates.ToDictionary(row => (int)row.Index);
                var indices = proof["predicates"].Select(row => (int)row["index"]).ToArray();
                var tokens = paths.Select(row => Convert.ToUInt64(((string)row["token"]).Substring(2), 16)).ToHashSet();
                var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root, "build/LovePlusContent/v1"), false);
                var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
                var sources = new[] { "LovePlusRuntime", "LovePlusDemo" }.SelectMany(module =>
                    Directory.GetFiles(Path.Combine(root, "Assets", module), "*.cs", SearchOption.AllDirectories))
                    .OrderBy(path => path).ToDictionary(path => path.Substring(root.Length + 1), Hash);
                var players = new List<object>();
                for (var girl = 0; girl < 3; girl++)
                for (var rival = 0; rival < 3; rival++)
                {
                    if (girl == rival) continue;
                    var choice = new FriendRivalryChoicePlayer(scan, catalog, girl, rival);
                    var best = Enumerable.Repeat(int.MaxValue, paths.Length).ToArray();
                    var nearest = new object[paths.Length];
                    var snapshots = new string[paths.Length];
                    var produced = new List<object>();
                    var samples = 0;
                    FriendModeHeadlessReplaySmokeTest.Replay(girl, scan, catalog, false, rival,
                        new DateTime(2026, 1, 6), (progression, state, story, boundary, ev) =>
                        {
                            choice.Verify(ev, progression, state, story, boundary);
                            if (ev != null && boundary.EndsWith("-script", StringComparison.Ordinal) && tokens.Contains(ev.Token))
                                produced.Add(new { day = progression.Calendar.Day, slot = progression.Calendar.DayPart,
                                    token = "0x" + ev.Token.ToString("x16") });
                            if (boundary != "pre-execute") return;
                            var before = Save(progression, state, story);
                            var slot = story.CurrentDaySchedule.NextExecutableSlot();
                            var category = slot.CommittedCandidate.Action.Category;
                            var context = new LovePlusFriendConditionContext(progression, state,
                                new LovePlusPlayerAbilityState(state), story.CurrentDaySchedule.DayKind,
                                slot.Slot, category, -1);
                            var values = indices.ToDictionary(index => index, index => context.Evaluate(predicates[index]));
                            for (var character = 0; character < 3; character++)
                            {
                                var originalPaths = paths.Where(path => (int)path["girl"] == character).ToArray();
                                var expected = originalPaths.Where(path => path["predicates"].Values<int>().All(index => values[index]))
                                    .Select(path => Convert.ToUInt64(((string)path["token"]).Substring(2), 16)).ToHashSet();
                                var actual = database.Evaluate((string)originalPaths[0]["query"], context.Evaluate)
                                    .Select(row => row.Token).ToHashSet();
                                if (!actual.SetEquals(expected)) throw new InvalidOperationException("Original path extraction differs from database");
                            }
                            samples++;
                            for (var index = 0; index < paths.Length; index++)
                            {
                                var used = paths[index]["predicates"].Values<int>().ToArray();
                                var failed = used.Where(key => !values[key]).ToArray();
                                // Keep the earliest sample on equal failure counts.
                                if (failed.Length >= best[index]) continue;
                                best[index] = failed.Length;
                                snapshots[index] = before;
                                nearest[index] = new { path_index = index, day = progression.Calendar.Day,
                                    slot = slot.Slot, category, failed, values = used.Distinct().ToDictionary(key => key, key => values[key]),
                                    snapshot = "pair-" + girl + "-" + rival + "-path-" + index + ".json" };
                            }
                            if (Save(progression, state, story) != before)
                                throw new InvalidOperationException("Blocker observation changed live state/RNG");
                        }, "rivalry-blocker-" + girl + "-" + rival, 0, true, questChoicePlanner: choice.Plan);
                    choice.RequireAllVerified();
                    for (var index = 0; index < paths.Length; index++)
                    {
                        if (snapshots[index] == null) throw new InvalidOperationException("Missing natural sample");
                        File.WriteAllText(Path.Combine(output, "pair-" + girl + "-" + rival + "-path-" + index + ".json"), snapshots[index]);
                    }
                    players.Add(new { opening_girl = girl, rival_girl = rival, samples, produced, nearest,
                        verified_dialogues = choice.VerifiedPlans });
                    File.WriteAllText(Path.Combine(output, "report.json"), JsonConvert.SerializeObject(new
                    {
                        scope = "Nearest sampled pre-execution committed-action states, not exhaustive reachability",
                        runtime_input = false, proof_sha256 = Hash(input), source_sha256 = sources, players
                    }, Formatting.Indented));
                    Debug.Log("LOVEPLUS_RIVALRY_BLOCKER_PAIR_OK girl=" + girl + " rival=" + rival + " samples=" + samples);
                }
                foreach (var source in sources)
                    if (Hash(Path.Combine(root, source.Key)) != source.Value)
                        throw new InvalidOperationException("Sources changed during replay: " + source.Key);
                Debug.Log("LOVEPLUS_RIVALRY_BLOCKERS_OK players=" + players.Count);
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
