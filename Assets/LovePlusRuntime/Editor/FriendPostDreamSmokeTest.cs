using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Content;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    // Advanced component inputs. Only actual script execution writes dream
    // and completion flags; this does not claim natural new-game eligibility.
    public static class FriendPostDreamSmokeTest
    {
        public static void RunFromCommandLine()
        {
            try
            {
                var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                var proof = JObject.Parse(File.ReadAllText(Path.Combine(root,
                    "docs/learning/friend-post-dream-evidence-v1.json")));
                var output = Path.Combine(root, "build/friend-post-dream");
                Directory.CreateDirectory(output);
                var database = LovePlusFriendConditionDatabase.LoadFromResources();
                var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root, "build/LovePlusContent/v1"), false);
                var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
                var observations = new List<object>();
                var scripts = 0;
                foreach (var row in proof["cases"])
                {
                    var girl = (uint)row["girl"];
                    var type = (int)row["character_type"];
                    var token = Convert.ToUInt64(((string)row["token"]).Substring(2), 16);
                    var dreamToken = Convert.ToUInt64(((string)row["dream_token"]).Substring(2), 16);
                    var guards = row["predicate_path"].Values<int>().Select(index => database.Predicates[index]).ToArray();
                    var requiredTime = guards.Single(p => (p.Selector == 21 || p.Selector == 25 || p.Selector == 29) && p.AuxiliaryArgument == 1).Argument;
                    var blockedTime = guards.Single(p => (p.Selector == 21 || p.Selector == 25 || p.Selector == 29) && p.AuxiliaryArgument == 0).Argument;
                    var progression = new LovePlusProgressionState(originalDate:
                        new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                    var state = new ScenarioGameState();
                    progression.Relationship(girl).SetCharacterType(type);
                    progression.Relationship(girl).SetNativeCandidateScores(250, 0);
                    FriendOriginalComponentFixture.Introduce(state, (int)girl);
                    LovePlusFriendTimeFlags.SetClock(state, 0, LovePlusFriendTimeFlags.HourForOwnerSlot(3));
                    FriendModeHeadlessReplaySmokeTest.RunRoute(dreamToken, state, progression, scan, catalog, 0, 3);
                    Require(state.ReadBitFlag((uint)row["dream_writer"]["flag"]) == 1, "Dream script writer missing");
                    LovePlusFriendTimeFlags.SetClock(state, 0, LovePlusFriendTimeFlags.HourForOwnerSlot(2));
                    Require(LovePlusFriendTimeFlags.IsEnabled(state, requiredTime), "Dream script window writer missing");
                    var deadline = (uint)row["window_writer"]["delta"];
                    Require(LovePlusFriendTimeFlags.IsEnabled(state, requiredTime, deadline, 23) &&
                        !LovePlusFriendTimeFlags.IsEnabled(state, requiredTime, deadline + 1, 0),
                        "Original dream window inclusive deadline mismatch");
                    var saved = Save(progression, state);
                    foreach (var variant in new[] { "eligible", "no-dream", "low-stage", "low-feeling",
                        "wrong-time", "wrong-action", "missing-window", "blocked-window", "already-seen", "wrong-type",
                        "window-last-day", "window-expired" })
                    {
                        var copy = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(saved));
                        var slot = variant == "wrong-time" ? 1 : 2;
                        byte category = variant == "wrong-action" ? (byte)7 : (byte)2;
                        switch (variant)
                        {
                            case "no-dream": copy.ScenarioState.WriteBitFlag((uint)row["dream_writer"]["flag"], 0); break;
                            case "low-stage": copy.Progression.Relationship(girl).SetNativeCandidateScores(0, 0); break;
                            // Raw owner boundary input: AddFeeling clamps to 81,
                            // already level 2 for one TYPE. This is not a claim
                            // that every negative fixture is naturally reachable.
                            case "low-feeling": typeof(LovePlusRelationshipState).GetProperty("Feeling")
                                .SetValue(copy.Progression.Relationship(girl), 0); break;
                            case "missing-window": LovePlusFriendTimeFlags.Clear(copy.ScenarioState, requiredTime); break;
                            case "blocked-window": LovePlusFriendTimeFlags.Add(copy.ScenarioState, blockedTime, 0); break;
                            case "already-seen": copy.ScenarioState.WriteBitFlag((uint)row["completion_writer"]["flag"], 1); break;
                            case "wrong-type":
                                var other = proof["cases"].First(p => (uint)p["girl"] == girl &&
                                    (int)p["condition_type"] != (int)row["condition_type"]);
                                copy.Progression.Relationship(girl).SetCharacterType((int)other["character_type"]);
                                break;
                            case "window-last-day":
                            case "window-expired":
                                var days = deadline + (variant == "window-expired" ? 1u : 0u);
                                for (var day = 0; day < days; day++) copy.Progression.Calendar.AdvanceDay();
                                break;
                        }
                        var context = new LovePlusFriendConditionContext(copy.Progression, copy.ScenarioState,
                            new LovePlusPlayerAbilityState(copy.ScenarioState), 1, slot, category, -1);
                        var values = guards.ToDictionary(p => p.Index.ToString(), p => context.Evaluate(p));
                        var eligible = database.Evaluate((string)row["condition_query"], context.Evaluate).Any(r => r.Token == token);
                        Require(eligible == (variant == "eligible" || variant == "window-last-day"),
                            "Post-dream guard mismatch " + token.ToString("x16") + " " + variant);
                        var name = "girl-" + girl + "-type-" + type + "-" + variant + ".json";
                        File.WriteAllText(Path.Combine(output, name), Save(copy.Progression, copy.ScenarioState));
                        observations.Add(new { girl, type, variant, token = (string)row["token"], snapshot = name,
                            slot, category, eligible, predicate_values = values });
                    }
                    var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(saved));
                    FriendModeHeadlessReplaySmokeTest.RunRoute(token, restored.ScenarioState, restored.Progression,
                        scan, catalog, 0, 2);
                    Require(restored.ScenarioState.ReadBitFlag((uint)row["completion_writer"]["flag"]) == 1,
                        "Post-dream original completion writer missing");
                    var after = Save(restored.Progression, restored.ScenarioState);
                    var final = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(after));
                    Require(after == Save(final.Progression, final.ScenarioState), "Full save roundtrip differs");
                    var finalContext = new LovePlusFriendConditionContext(final.Progression, final.ScenarioState,
                        new LovePlusPlayerAbilityState(final.ScenarioState), 1, 2, 2, -1);
                    Require(!database.Evaluate((string)row["condition_query"], finalContext.Evaluate).Any(r => r.Token == token),
                        "Completed scene became eligible again after restore");
                    scripts++;
                }
                Require(scripts == 9 && observations.Count == 108, "Post-dream matrix incomplete");
                File.WriteAllText(Path.Combine(output, "report.json"), JsonConvert.SerializeObject(new {
                    scope = "Explicit component inputs; original scripts and complete predicates; not natural reachability",
                    scripts, save_restores = scripts, observations
                }, Formatting.Indented));
                Debug.Log("LOVEPLUS_FRIEND_POST_DREAM_OK scripts=9 contexts=108 restores=9");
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

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
