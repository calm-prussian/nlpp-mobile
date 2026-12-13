using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using LovePlus.Content;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    // New-revision player experiments selected from actual baseline acceptances.
    // No Runtime eligibility, scores, flags or task state are overridden.
    public static class FriendPostFeelingQuestSmokeTest
    {
        public static void RunFromCommandLine() => Run(false);

        public static void RunRefinementsFromCommandLine() => Run(true);

        public static void RunCounterRefinementsFromCommandLine() => Run(true, "counter");

        public static void RunCalendarRefinementsFromCommandLine() => Run(true, "calendar");

        public static void RunDayKindFromCommandLine() => Run(false, "day-kind");

        public static void RunByteNativeFromCommandLine() => Run(false, "byte-native");

        private static void Run(bool refinements, string batch = null)
        {
            var previous = Application.GetStackTraceLogType(LogType.Log);
            Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
            try
            {
                var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                var prefix = "build/friend-post-feeling-quest" + (batch != null ? "-" + batch : refinements ? "-refined" : "");
                var inputs = JObject.Parse(File.ReadAllText(Path.Combine(root, prefix + "-inputs.json")));
                var contract = JObject.Parse(File.ReadAllText(Path.Combine(root,
                    "docs/learning/friend-quest-table-v1.json")));
                var predicates = LovePlusFriendConditionDatabase.LoadFromResources().Predicates;
                var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root, "build/LovePlusContent/v1"), false);
                var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
                var rows = new List<object>();
                foreach (var input in inputs["inputs"])
                {
                    var counter = JObject.Parse(File.ReadAllText(Path.Combine(root,
                        (string)input["counter_evidence"] ?? "docs/learning/friend-quest-choice-evidence-v1.json")));
                    var target = (int)input["quest"];
                    var girl = (int)input["girl"];
                    var rival = (int)input["rival"];
                    var date = DateTime.ParseExact((string)input["date"], "yyyy-MM-dd", CultureInfo.InvariantCulture);
                    var suffix = (string)input["suffix"] ?? "post-feeling-quest-" + target;
                    HashSet<ulong> declined = null;
                    HashSet<ulong> preferred = null;
                    var scoreGate = 0;
                    if ((bool?)input["selective_offer"] == true)
                    {
                        var group = contract["record_state"]["arrangement_groups"].Single(row =>
                            row["ids"].Values<int>().Contains(target))["ids"].Values<int>().ToHashSet();
                        var offer = contract["quest_condition_routes"].Single(row => (int)row["quest_id"] == target)
                            ["routes"].Single(row => ((string)row["query"]).EndsWith("_noicon", StringComparison.Ordinal));
                        var gate = offer["predicate_paths"].SelectMany(path => path.Values<int>()).Distinct()
                            .Select(index => predicates[index]).Single(p => p.Selector >= 107 && p.Selector <= 109 && p.Operand == 2);
                        scoreGate = checked((int)gate.Argument);
                        preferred = new HashSet<ulong> { Convert.ToUInt64(((string)offer["token"]).Substring(2), 16) };
                        declined = contract["quest_condition_routes"].Where(row => group.Contains((int)row["quest_id"]) &&
                                (int)row["quest_id"] != target).SelectMany(row => row["routes"])
                            .Where(row => ((string)row["query"]).EndsWith("_noicon", StringComparison.Ordinal))
                            .Select(row => Convert.ToUInt64(((string)row["token"]).Substring(2), 16)).ToHashSet();
                    }
                    var counterToken = Convert.ToUInt64(((string)counter["token"]).Substring(2), 16);
                    var plans = new List<JObject>();
                    FriendModeHeadlessReplaySmokeTest.Replay(girl, scan, catalog, (bool)input["quest_priority"], rival, date,
                        outputSuffix: suffix, prioritizeActiveQuest: target,
                        allowAlternateQuestStories: (bool?)input["allow_alternate_story"] ?? false,
                        declinedOfferTokens: declined, preferredOfferTokens: preferred, declineOffersAtScore: scoreGate,
                        questChoicePlanner: (ev, progression, state, story) =>
                        {
                            if (target != (int)counter["quest_id"] || ev.Token != counterToken) return null;
                            var before = Save(progression, state, story);
                            var loaded = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, ev.Token);
                            using (var player = new LovePlusScenarioPlayerSession(loaded))
                            {
                                var branches = FriendQuestOriginalScriptSmokeTest.RunChoiceBranchesWithPaths(
                                    LovePlusSaveCodec.Deserialize(before), player, loaded,
                                    checked((int)(ev.Token & 0xffff))).ToArray();
                                if (before != Save(progression, state, story))
                                    throw new InvalidOperationException("Quest choice search mutated live state/RNG");
                                var selected = branches.OrderByDescending(branch =>
                                        branch.Save.ScenarioState.ReadBitFlag((uint)counter["success_flag"]))
                                    .ThenByDescending(branch => branch.Save.ScenarioState.ReadU8Flag((uint)counter["counter_flag"]))
                                    .First();
                                var prefix = selected.Choices;
                                plans.Add(JObject.FromObject(new { day = progression.Calendar.Day, slot = progression.Calendar.DayPart,
                                    choices = prefix, counter_after = selected.Save.ScenarioState.ReadU8Flag((uint)counter["counter_flag"]),
                                    goal = selected.Save.ScenarioState.ReadBitFlag((uint)counter["success_flag"]), live_save_unchanged = true }));
                                return (choice, count) => choice < prefix.Length ? prefix[choice] :
                                    throw new InvalidOperationException("Quest choices differ from isolated branch");
                            }
                        },
                        observeState: (progression, state, story, boundary, ev) =>
                        {
                            if (target != (int)counter["quest_id"] || boundary != "schedule-script" || ev?.Token != counterToken) return;
                            var plan = plans.Last();
                            if ((uint)plan["counter_after"] != state.ReadU8Flag((uint)counter["counter_flag"]) ||
                                (uint)plan["goal"] != state.ReadBitFlag((uint)counter["success_flag"]))
                                throw new InvalidOperationException("Actual quest result differs from branch prediction");
                            plan["live_result_verified"] = true;
                        });
                    var policy = (rival >= 0 ? "balanced-with-" + rival :
                        (bool)input["quest_priority"] ? "quest-priority" : "heroine-priority") +
                        "-calendar-" + date.ToString("yyyyMMdd") + "-" + suffix;
                    var file = policy + "-girl-" + girl + ".json";
                    var result = JObject.Parse(File.ReadAllText(Path.Combine(root, "build/friend-natural-quest-coverage", file)));
                    var completed = result["completed"].Values<int>().Contains(target);
                    rows.Add(new { quest = target, baseline = (string)input["baseline"], file, completed,
                        restores = result["target_quest_save_restores"], plans });
                }
                File.WriteAllText(Path.Combine(root, prefix + "-report.json"),
                    JsonConvert.SerializeObject(new { runtime_input = false, rows }, Formatting.Indented));
                Debug.Log("LOVEPLUS_FRIEND_POST_FEELING_QUEST_PLAYERS_OK routes=" + rows.Count);
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
            finally { Application.SetStackTraceLogType(LogType.Log, previous); }
        }

        private static string Save(LovePlusProgressionState progression, ScenarioGameState state, LovePlusStoryModeState story) =>
            LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(progression, state, 1,
                DateTimeOffset.UnixEpoch, storyMode: story));
    }
}
