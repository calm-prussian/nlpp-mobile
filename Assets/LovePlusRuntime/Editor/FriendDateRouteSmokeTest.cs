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
    // Explicit component fixtures, never natural-play or presentation evidence.
    public static class FriendDateRouteSmokeTest
    {
        public static void RunFromCommandLine()
        {
            try
            {
                var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                var proof = JObject.Parse(File.ReadAllText(Path.Combine(root,
                    "docs/learning/friend-date-route-evidence-v1.json")));
                var output = Path.Combine(root, "build/friend-date-routes");
                Directory.CreateDirectory(output);
                var sourceHashes = SourceHashes(root);
                var database = LovePlusFriendConditionDatabase.LoadFromResources();
                var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root, "build/LovePlusContent/v1"), false);
                var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
                var observations = new List<object>();
                var branchOutcomes = new List<object>();
                var scripts = 0;
                var branchExecutions = 0;
                foreach (var row in proof["cases"])
                {
                    var girl = (uint)row["girl"];
                    var token = Convert.ToUInt64(((string)row["token"]).Substring(2), 16);
                    var guards = row["paths"][0]["predicates"].Values<int>()
                        .Select(index => database.Predicates[index]).ToArray();
                    var months = row["months"].Values<int>().ToArray();
                    for (var month = 1; month <= 12; month++)
                    {
                        var progression = new LovePlusProgressionState(originalDate:
                            new LovePlusOriginalCalendarDate(2012, month, 1, LovePlusOriginalCalendarDateSeed.Id));
                        progression.Relationship(girl).SetNativeCandidateScores(250, 0);
                        var state = new ScenarioGameState();
                        FriendOriginalComponentFixture.Introduce(state, (int)girl);
                        foreach (var guard in guards.Where(p => p.Selector == 18 || p.Selector == 22 || p.Selector == 26))
                            state.WriteBitFlag(guard.Argument, guard.AuxiliaryArgument == 1 ? 1u : 0u);
                        state.WriteBitFlag((uint)row["pending_flag"], 1);
                        var saved = Save(progression, state);
                        foreach (var variant in new[] { "eligible", "wrong-slot", "wrong-action", "already-seen", "no-prerequisite" })
                        {
                            var copy = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(saved));
                            var slot = variant == "wrong-slot" ? 1 : 0;
                            var category = variant == "wrong-action" ? (byte)0 : (byte)proof["category"];
                            if (variant == "already-seen")
                                copy.ScenarioState.WriteBitFlag((uint)row["repeat_writer"]["flag"], 1);
                            if (variant == "no-prerequisite")
                                foreach (var predicate in row["paths"].SelectMany(path => path["predicates"].Values<int>())
                                    .Distinct().Select(index => database.Predicates[index])
                                    .Where(p => (p.Selector == 18 || p.Selector == 22 || p.Selector == 26) && p.AuxiliaryArgument == 1))
                                    copy.ScenarioState.WriteBitFlag(predicate.Argument, 0);
                            var context = new LovePlusFriendConditionContext(copy.Progression, copy.ScenarioState,
                                new LovePlusPlayerAbilityState(copy.ScenarioState), 0, slot, category, -1);
                            var values = row["paths"].SelectMany(path => path["predicates"].Values<int>()).Distinct()
                                .ToDictionary(index => index.ToString(), index => context.Evaluate(database.Predicates[index]));
                            var eligible = database.Evaluate((string)row["condition_query"], context.Evaluate)
                                .Any(result => result.Token == token);
                            Require(eligible == (variant == "eligible" && months.Contains(month)),
                                "Forced-date qualification differs " + token.ToString("x16") + " month=" + month + " " + variant +
                                " false=" + string.Join(",", values.Where(p => !p.Value).Select(p => p.Key)));
                            var name = "girl-" + girl + "-object-" + row["object"] + "-month-" + month + "-" + variant + ".json";
                            File.WriteAllText(Path.Combine(output, name), Save(copy.Progression, copy.ScenarioState));
                            observations.Add(new { girl, month, variant, token = (string)row["token"], snapshot = name,
                                slot, category, day_kind = 0, eligible, predicate_values = values });
                        }
                        if (month != months[0]) continue;
                        var pending = new Queue<int[]>();
                        pending.Enqueue(Array.Empty<int>());
                        var attempts = 0;
                        while (pending.Count != 0)
                        {
                            Require(++attempts <= 256, "Dialogue tree exceeds explicit component budget");
                            var prefix = pending.Dequeue();
                            var selected = new List<int>();
                            var missingCount = 0;
                            var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(saved));
                            FriendModeHeadlessReplaySmokeTest.RunRoute(token, restored.ScenarioState, restored.Progression,
                                scan, catalog, 0, 0, (_, count) =>
                                {
                                    var index = selected.Count;
                                    if (index == prefix.Length) missingCount = count;
                                    var choice = index < prefix.Length ? prefix[index] : 0;
                                    Require(choice >= 0 && choice < count, "Recorded dialogue option no longer offered");
                                    selected.Add(choice);
                                    return choice;
                                });
                            branchExecutions++;
                            Require(selected.Count >= prefix.Length, "Dialogue branch prefix was not consumed");
                            Require(restored.ScenarioState.ReadBitFlag((uint)row["pending_flag"]) == 0,
                                "Original script did not consume pending date");
                            Require(restored.ScenarioState.ReadBitFlag((uint)row["repeat_writer"]["flag"]) == 1,
                                "Original script did not write repeat guard");
                            var after = Save(restored.Progression, restored.ScenarioState);
                            var final = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(after));
                            Require(after == Save(final.Progression, final.ScenarioState), "Full save roundtrip differs");
                            var finalContext = new LovePlusFriendConditionContext(final.Progression, final.ScenarioState,
                                new LovePlusPlayerAbilityState(final.ScenarioState), 0, 0, (byte)proof["category"], -1);
                            Require(!database.Evaluate((string)row["condition_query"], finalContext.Evaluate).Any(r => r.Token == token),
                                "Completed date eligible after restore");
                            if (missingCount != 0)
                            {
                                for (var choice = 0; choice < missingCount; choice++)
                                    pending.Enqueue(prefix.Concat(new[] { choice }).ToArray());
                            }
                            else
                            {
                                var name = "outcome-girl-" + girl + "-object-" + row["object"] +
                                    "-choices-" + string.Join("-", selected) + ".json";
                                File.WriteAllText(Path.Combine(output, name), after);
                                branchOutcomes.Add(new { token = (string)row["token"], choices = selected,
                                    snapshot = name, save_restore = true, repeat_blocked = true, pending_cleared = true });
                            }
                        }
                        scripts++;
                    }
                }
                Require(scripts == 15 && observations.Count == 900, "Incomplete original date matrix");
                File.WriteAllText(Path.Combine(output, "report.json"), JsonConvert.SerializeObject(new {
                    scope = "Controlled component inputs; all original predicates and scripts; not natural reachability",
                    scripts, save_restores = scripts, branch_executions = branchExecutions,
                    branch_outcomes = branchOutcomes, source_sha256 = sourceHashes, observations
                }, Formatting.Indented));
                Debug.Log("LOVEPLUS_FRIEND_DATE_ROUTES_OK scripts=15 contexts=900 restores=" + branchExecutions +
                    " dialogue_outcomes=" + branchOutcomes.Count);
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        private static string Save(LovePlusProgressionState progression, ScenarioGameState state) =>
            LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(progression, state, 1, DateTimeOffset.UnixEpoch));

        private static Dictionary<string, string> SourceHashes(string root)
        {
            using var sha = SHA256.Create();
            return new[] { "Assets/LovePlusRuntime", "Assets/LovePlusDemo" }
                .SelectMany(folder => Directory.GetFiles(Path.Combine(root, folder), "*.cs", SearchOption.AllDirectories))
                .OrderBy(path => path, StringComparer.Ordinal)
                .ToDictionary(path => path.Substring(root.Length + 1).Replace('\\', '/'),
                    path => BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant());
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
