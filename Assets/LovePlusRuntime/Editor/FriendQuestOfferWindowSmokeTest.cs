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
    // Observes original no-icon offer paths during unmodified new-game runs.
    // Quest IDs select audit targets only, never eligibility or runtime rules.
    public static class FriendQuestOfferWindowSmokeTest
    {
        public static void RunFromCommandLine() => Run(false);

        public static void RunSelectiveOffersFromCommandLine() => Run(true);

        public static void RunFinishQuestFromCommandLine() => Run(true, true);

        public static void RunManakaQuestFromCommandLine() => Run(true, true, true);

        public static void RunManakaSpringQuestFromCommandLine() => Run(true, true, true, true);

        public static void RunRemainingAcceptedFromCommandLine()
        {
            var previous = Application.GetStackTraceLogType(LogType.Log);
            Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
            try
            {
                var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root, "build/LovePlusContent/v1"), false);
                var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
                // These are observed baseline player/calendar inputs, not
                // task eligibility rules. Only defer optional visible stories
                // while an actually accepted target task is still active.
                foreach (var input in new[] {
                    (girl: 1, month: 1, rival: -1, quest: 152),
                    (girl: 1, month: 4, rival: -1, quest: 154),
                    (girl: 2, month: 1, rival: -1, quest: 173),
                    (girl: 1, month: 4, rival: 2, quest: 170) })
                    FriendModeHeadlessReplaySmokeTest.Replay(input.girl, scan, catalog,
                        input.rival < 0, input.rival, new DateTime(2026, input.month, 6),
                        outputSuffix: "finish-existing-quest-" + input.quest,
                        prioritizeActiveQuest: input.quest);
                Debug.Log("LOVEPLUS_FRIEND_REMAINING_ACCEPTED_QUEST_PLAYERS_OK routes=4");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
            finally { Application.SetStackTraceLogType(LogType.Log, previous); }
        }

        public static void RunRinkoQuest150FromCommandLine()
        {
            var previous = Application.GetStackTraceLogType(LogType.Log);
            Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
            try
            {
                var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                var contract = JObject.Parse(File.ReadAllText(Path.Combine(root,
                    "docs/learning/friend-quest-table-v1.json")));
                const int targetQuest = 150; // Audit target, not a gameplay condition.
                var target = contract["quest_condition_routes"].Single(row => (int)row["quest_id"] == targetQuest)
                    ["routes"].Single(row => ((string)row["query"]).EndsWith("_noicon", StringComparison.Ordinal));
                var group = contract["record_state"]["arrangement_groups"]
                    .Single(row => row["ids"].Values<int>().Contains(targetQuest))["ids"].Values<int>().ToHashSet();
                var declines = contract["quest_condition_routes"]
                    .Where(row => group.Contains((int)row["quest_id"]) && (int)row["quest_id"] != targetQuest)
                    .SelectMany(row => row["routes"])
                    .Where(row => ((string)row["query"]).EndsWith("_noicon", StringComparison.Ordinal))
                    .Select(row => Convert.ToUInt64(((string)row["token"]).Substring(2), 16)).ToHashSet();
                var predicates = LovePlusFriendConditionDatabase.LoadFromResources().Predicates
                    .ToDictionary(row => (int)row.Index);
                var gate = target["predicate_paths"].SelectMany(path => path.Values<int>()).Distinct()
                    .Select(index => predicates[index]).Single(row => row.Selector == 108 && row.Operand == 2);
                var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root, "build/LovePlusContent/v1"), false);
                var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
                var choicePlans = new List<JObject>();
                var counterProof = JObject.Parse(File.ReadAllText(Path.Combine(root,
                    "docs/learning/friend-quest-choice-evidence-v1.json")));
                var counterFlag = (uint)counterProof["counter_flag"];
                var targetRoutes = contract["quest_condition_routes"].Single(row => (int)row["quest_id"] == targetQuest)["routes"];
                var successPath = targetRoutes.Single(row => (int)row["entry_selector"] == 3)["predicate_paths"]
                    .SelectMany(path => path.Values<int>()).ToHashSet();
                var failurePath = targetRoutes.Single(row => (int)row["entry_selector"] == 4)["predicate_paths"]
                    .SelectMany(path => path.Values<int>()).ToHashSet();
                // Native COND predicates that distinguish the original result
                // routes are the search objective. No guessed answer or flag
                // write is supplied to either the live save or branch saves.
                var goals = successPath.Except(failurePath).Select(index => predicates[index]).ToArray();
                if (goals.Length == 0 || goals.Any(row => row.Selector != 23))
                    throw new InvalidOperationException("Quest result branch objective needs a fresh native audit");
                var actionToken = Convert.ToUInt64(((string)targetRoutes.Single(row => (int)row["entry_selector"] == 5)["token"]).Substring(2), 16);
                if ((ulong)counterProof["success_flag"] != goals.Single().Argument ||
                    (string)counterProof["token"] != "0x" + actionToken.ToString("x16"))
                    throw new InvalidOperationException("Original counter evidence and live COND disagree");
                FriendModeHeadlessReplaySmokeTest.Replay(1, scan, catalog, false, 2,
                    new DateTime(2026, 4, 6), outputSuffix: "choice-progress-existing-quest-150",
                    observeState: (progression, state, story, boundary, ev) =>
                    {
                        if (boundary != "schedule-script" || ev?.Token != actionToken) return;
                        var plan = choicePlans.Last();
                        var expected = plan["branches"].Single(branch => JToken.DeepEquals(branch["choices"], plan["selected"]));
                        var actual = state.ReadU8Flag(counterFlag);
                        var context = new LovePlusFriendConditionContext(progression, state, new LovePlusPlayerAbilityState(state),
                            LovePlusFriendModeDayKindResolver.Resolve(progression.Calendar),
                            progression.Calendar.DayPart, 2, -1);
                        var actualGoal = goals.All(context.Evaluate);
                        if (actual != (uint)expected["counter_after"] || actualGoal != (bool)expected["goal"])
                            throw new InvalidOperationException("Live original script differs from isolated answer branch");
                        plan["actual_counter_after"] = actual;
                        plan["actual_goal"] = actualGoal;
                    },
                    declinedOfferTokens: declines, prioritizeActiveQuest: targetQuest,
                    declineOffersAtScore: checked((int)gate.Argument),
                    preferredOfferTokens: new HashSet<ulong> { Convert.ToUInt64(((string)target["token"]).Substring(2), 16) },
                    questChoicePlanner: (ev, progression, state, story) =>
                    {
                        if (ev.Token != actionToken) return null;
                        var before = Save(progression, state, story);
                        var loaded = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, ev.Token);
                        using (var player = new LovePlusScenarioPlayerSession(loaded))
                        {
                            var branches = FriendQuestOriginalScriptSmokeTest.RunChoiceBranchesWithPaths(
                                LovePlusSaveCodec.Deserialize(before), player, loaded, checked((int)(ev.Token & 0xffff))).ToArray();
                            var outcomes = branches.Select(branch => {
                                var context = new LovePlusFriendConditionContext(branch.Save.Progression,
                                    branch.Save.ScenarioState, new LovePlusPlayerAbilityState(branch.Save.ScenarioState),
                                    LovePlusFriendModeDayKindResolver.Resolve(branch.Save.Progression.Calendar),
                                    progression.Calendar.DayPart, 2, -1);
                                return goals.All(context.Evaluate);
                            }).ToArray();
                            if (before != Save(progression, state, story))
                                throw new InvalidOperationException("Branch exploration mutated the live save/RNG");
                            var selected = Array.FindIndex(outcomes, passed => passed);
                            // This original script accumulates correct answers
                            // across days before setting the result flag. Read
                            // the extracted original accumulator, not attendance.
                            if (selected < 0) selected = Enumerable.Range(0, branches.Length)
                                .OrderByDescending(index => branches[index].Save.ScenarioState.ReadU8Flag(counterFlag)).First();
                            var prefix = branches[selected].Choices;
                            choicePlans.Add(JObject.FromObject(new { day = progression.Calendar.Day, slot = progression.Calendar.DayPart,
                                token = "0x" + ev.Token.ToString("x16"), goal_predicates = goals.Select(row => row.Index).ToArray(),
                                counter_flag = counterFlag, counter_before = state.ReadU8Flag(counterFlag),
                                branches = branches.Select((branch, index) => new { choices = branch.Choices, goal = outcomes[index],
                                    counter_after = branch.Save.ScenarioState.ReadU8Flag(counterFlag) }).ToArray(),
                                selected = prefix, live_save_unchanged = true }));
                            return (choice, count) => choice < prefix.Length ? prefix[choice] :
                                throw new InvalidOperationException("Live script choices diverged from isolated branch");
                        }
                    });
                File.WriteAllText(Path.Combine(root, "build/friend-natural-quest-coverage/quest-150-choice-progress-plans.json"),
                    JsonConvert.SerializeObject(choicePlans, Formatting.Indented));
                var completed = JObject.Parse(File.ReadAllText(Path.Combine(root,
                    "build/friend-natural-quest-coverage/balanced-with-2-calendar-20260406-choice-progress-existing-quest-150-girl-1.json")));
                if (!completed["completed"].Values<int>().Contains(targetQuest) ||
                    !completed["target_quest_save_restores"].Values<int>().SequenceEqual(new[] { 1, 2 }) ||
                    choicePlans.Any(plan => plan["actual_counter_after"] == null))
                    throw new InvalidOperationException("Target quest did not naturally complete and survive both restores");
                Debug.Log("LOVEPLUS_FRIEND_RINKO_QUEST_150_PLAYER_OK routes=1");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
            finally { Application.SetStackTraceLogType(LogType.Log, previous); }
        }

        private static void Run(bool selectiveOffers, bool finishQuest = false, bool focusedHeroine = false, bool spring = false)
        {
            var previous = Application.GetStackTraceLogType(LogType.Log);
            Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
            try
            {
                var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                var output = Path.Combine(root, spring ? "build/friend-quest-manaka-spring-offers" : focusedHeroine ? "build/friend-quest-manaka-offers" : finishQuest ? "build/friend-quest-finish-offers" : selectiveOffers
                    ? "build/friend-quest-selective-offers" : "build/friend-quest-offer-windows");
                Directory.CreateDirectory(output);
                var contract = JObject.Parse(File.ReadAllText(Path.Combine(root,
                    "docs/learning/friend-quest-table-v1.json")));
                var targets = contract["quest_condition_routes"]
                    .Where(row => new[] { 132, 172 }.Contains((int)row["quest_id"]))
                    .SelectMany(row => row["routes"]
                        .Where(route => ((string)route["query"]).EndsWith("_noicon", StringComparison.Ordinal))
                        .Select(route => new { quest = (int)row["quest_id"], route })).ToArray();
                var database = LovePlusFriendConditionDatabase.LoadFromResources();
                var predicates = database.Predicates.ToDictionary(value => (int)value.Index);
                var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root, "build/LovePlusContent/v1"), false);
                var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
                var runs = new List<object>();
                foreach (var girl in new[] { 0, 2 })
                foreach (var rival in new[] { -1, 1 })
                {
                    if (finishQuest && (girl != (focusedHeroine ? 0 : 2) || rival != -1)) continue;
                    // A bounded alternate player: decline other offers in the
                    // original target girl's arrangement group. No state write
                    // or scheduler filter; these exact script choices are logged.
                    var targetQuest = girl == 0 ? 132 : 172;
                    var scoreGate = targets.Single(target => target.quest == targetQuest).route["predicate_paths"]
                        .SelectMany(path => path.Values<int>()).Distinct().Select(index => predicates[index])
                        .Single(predicate => predicate.Selector == 107 + girl && predicate.Operand == 2);
                    var group = contract["record_state"]["arrangement_groups"]
                        .Single(row => row["ids"].Values<int>().Contains(targetQuest))["ids"].Values<int>().ToHashSet();
                    var declined = selectiveOffers ? contract["quest_condition_routes"]
                        .Where(row => group.Contains((int)row["quest_id"]) && (int)row["quest_id"] != targetQuest)
                        .SelectMany(row => row["routes"])
                        .Where(row => ((string)row["query"]).EndsWith("_noicon", StringComparison.Ordinal))
                        .Select(row => Convert.ToUInt64(((string)row["token"]).Substring(2), 16)).ToHashSet() : null;
                    var observations = new List<object>();
                    var routes = new List<object>();
                    var seen = new HashSet<string>();
                    var nearest = new Dictionary<int, int>();
                    var run = "girl-" + girl + "-rival-" + rival;
                    FriendModeHeadlessReplaySmokeTest.Replay(girl, scan, catalog, !focusedHeroine && rival < 0, rival,
                        spring ? new DateTime(2026, 4, 6) : new DateTime(2026, 1, 10),
                        (progression, state, story, boundary, ev) =>
                        {
                            if (ev != null && boundary.EndsWith("-script", StringComparison.Ordinal))
                                routes.Add(new { day = progression.Calendar.Day, slot = progression.Calendar.DayPart, boundary,
                                    token = "0x" + ev.Token.ToString("x16"), source = ev.StableEventId });
                            if (boundary != "morning-mail" && boundary != "pre-execute") return;
                            var before = Save(progression, state, story);
                            var copy = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(before));
                            foreach (var slot in story.CurrentDaySchedule.Slots)
                            {
                                if (slot.Slot < progression.Calendar.DayPart) continue;
                                // ResolveNoIcon receives category 2, independent
                                // of the ordinary action selected in the carousel.
                                var context = new LovePlusFriendConditionContext(copy.Progression,
                                    copy.ScenarioState, new LovePlusPlayerAbilityState(copy.ScenarioState),
                                    LovePlusFriendModeDayKindResolver.Resolve(copy.Progression.Calendar),
                                    slot.Slot, 2, -1);
                                foreach (var target in targets)
                                {
                                    var token = Convert.ToUInt64(((string)target.route["token"]).Substring(2), 16);
                                    var paths = target.route["predicate_paths"].Select(path => path.Values<int>().ToArray()).ToArray();
                                    var values = paths.SelectMany(path => path).Distinct()
                                        .ToDictionary(index => index, index => context.Evaluate(predicates[index]));
                                    var failed = paths.Select(path => path.Where(index => !values[index]).ToArray()).ToArray();
                                    var eligible = database.Evaluate((string)target.route["query"], context.Evaluate)
                                        .Any(result => result.Token == token);
                                    if (eligible != failed.Any(path => path.Length == 0))
                                        throw new InvalidOperationException("Original extracted offer path disagrees with STAT");
                                    var distance = failed.Min(path => path.Length);
                                    var key = target.quest + ":" + string.Join("/", failed.Select(path => string.Join(",", path)));
                                    string snapshot = null;
                                    if (!nearest.TryGetValue(target.quest, out var best) || distance < best)
                                    {
                                        nearest[target.quest] = distance;
                                        snapshot = run + "-quest-" + target.quest + "-missing-" + distance + ".json";
                                        File.WriteAllText(Path.Combine(output, snapshot), before);
                                    }
                                    if (seen.Add(key) || eligible)
                                        observations.Add(new { quest = target.quest, day = progression.Calendar.Day,
                                            owner_slot = progression.Calendar.DayPart, slot = slot.Slot, boundary,
                                            eligible, failed, snapshot, predicate_values = values,
                                            query = (string)target.route["query"], token = (string)target.route["token"],
                                            offered = slot.Candidates.Select(candidate => new {
                                                source = candidate.Source.ToString(), category = candidate.Action.Category,
                                                token = "0x" + candidate.EventState.Token.ToString("x16") }).ToArray() });
                                }
                            }
                            if (Save(progression, state, story) != before)
                                throw new InvalidOperationException("Offer audit mutated the live save/RNG");
                        }, spring ? "manaka-spring-offer-audit" : focusedHeroine ? "manaka-offer-audit" : finishQuest ? "finish-offer-audit" : selectiveOffers ? "selective-offer-audit" : "offer-window-audit",
                        declinedOfferTokens: declined, prioritizeActiveQuest: finishQuest ? targetQuest : -1,
                        declineOffersAtScore: spring ? checked((int)scoreGate.Argument) : 0,
                        preferredOfferTokens: spring ? new HashSet<ulong>(new[] { Convert.ToUInt64(
                            ((string)targets.Single(target => target.quest == targetQuest).route["token"]).Substring(2), 16) }) : null);
                    runs.Add(new { opening_girl = girl, rival_girl = rival, nearest, observations, routes });
                }
                File.WriteAllText(Path.Combine(output, "report.json"), JsonConvert.SerializeObject(new {
                    scope = "Natural new-game runs; original no-icon conditions; observational only; not exhaustive reachability",
                    runs }, Formatting.Indented));
                Debug.Log("LOVEPLUS_FRIEND_QUEST_OFFER_WINDOWS_OK runs=" + runs.Count);
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
            finally { Application.SetStackTraceLogType(LogType.Log, previous); }
        }

        private static string Save(LovePlusProgressionState progression, ScenarioGameState state,
            LovePlusStoryModeState story) => LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(
                progression, state, 1, DateTimeOffset.UnixEpoch, storyMode: story));
    }
}
