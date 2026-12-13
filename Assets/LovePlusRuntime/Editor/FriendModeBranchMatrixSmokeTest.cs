using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Content;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    // Test inputs only. Tokens/choice counts come from original STAT/scripts;
    // no guide event ID, answer or threshold is supplied to the game runtime.
    public static class FriendModeBranchMatrixSmokeTest
    {
        public static void RunFromCommandLine() => Run(false);
        public static void RunPersonalityFromCommandLine() => Run(true);
        public static void RunCrossOverRegressionFromCommandLine()
        {
            FriendFourSystemsSmokeTest.RunFromCommandLine();
            RunCrossOverFromCommandLine();
            FriendModeHeadlessReplaySmokeTest.RunFromCommandLine();
        }

        // A seeded component lifecycle, NOT a claim that a full 100-day play
        // naturally reaches every rivalry state. All decisions use real COND
        // predicates; scripts alone produce the cross-over/completion flags.
        public static void RunCrossOverFromCommandLine()
        {
            var repository = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var scan = LovePlusExternalContentScanner.Scan(Path.Combine(repository, "build", "LovePlusContent", "v1"), false);
            Require(scan.Status == LovePlusContentScanStatus.Available, "Original content unavailable");
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            var database = LovePlusFriendConditionDatabase.LoadFromResources();
            var contract = JObject.Parse(File.ReadAllText(Path.Combine(repository,
                "docs", "learning", "friend-mode-native-contract-v1.json")));
            var stages = contract["tables"]["affection_stage_flags"]["values"];
            var codes = new[] { "tkn", "kby", "ang" };
            var cases = 0;
            for (var girl = 0; girl < 3; girl++)
            {
                foreach (var type in Enumerable.Range(0, 4).Where(value =>
                    LovePlusFriendModeNativeRules.IsCharacterTypeAllowed((uint)girl, value)))
                {
                    var progression = new LovePlusProgressionState(day: 40);
                    var state = new ScenarioGameState(231);
                    // Seed an advanced three-girl fixture from the extracted
                    // stage table, not guide conditions or guessed event flags.
                    foreach (var active in Enumerable.Range(0, 3))
                    {
                        state.WriteBitFlag(stages[active][0][0].Value<uint>(), 1);
                        state.WriteBitFlag(stages[active].Last[0].Value<uint>(), 1);
                        progression.Relationship((uint)active).SetNativeCandidateScores(
                            active == girl ? 249 : 220, 0);
                    }
                    progression.Relationship((uint)girl).SetCharacterType(type);
                    progression.Relationship((uint)girl).SetCharacterTypeChangeState(7);
                    var cross = $"condition_050{codes[girl]}_adv_append_cross_over";
                    var follow = $"condition_142{codes[girl]}_friend_part";
                    foreach (var query in new[] { cross, follow })
                        database.Evaluate(query, predicate =>
                        {
                            Require(predicate.Selector != 114,
                                "Ordinary rivalry must not be conflated with Retrospect's meet gate");
                            return true; // Structural audit only, not route selection.
                        });
                    var first = FindRivalryRoute(database, cross, progression, state, out var firstSlot);
                    Require(first != null, $"Missing initial cross-over: {girl}/{type}");
                    FriendModeHeadlessReplaySmokeTest.RunRoute(first.Token, state, progression,
                        scan, catalog, progression.Calendar.Day, firstSlot);
                    var timeFlag = ((uint)girl + 1u) << 24 | 2u;
                    Require(LovePlusFriendTimeFlags.IsEnabled(state, timeFlag,
                        (uint)progression.Calendar.Day, 23),
                        $"Original cross-over script did not write its time flag: {girl}/{type}");
                    Require(LovePlusFriendTimeFlags.IsEnabled(state, timeFlag,
                        (uint)progression.Calendar.Day + 1u, 23) &&
                        !LovePlusFriendTimeFlags.IsEnabled(state, timeFlag,
                            (uint)progression.Calendar.Day + 2u, 0),
                        "Original first cross-over must retain its inclusive one-day deadline");
                    // Let the script-authored one-day cooldown expire. The
                    // second event flag is deliberately NOT seeded here.
                    progression.Calendar.AdvanceDay();
                    progression.Calendar.AdvanceDay();
                    // Choose inputs qualifying a TYPE follow-up, not an
                    // unrelated first encounter with the other rival. The
                    // original SINF packs TYPE variants as 05/06/07 here.
                    var second = FindRivalryRoute(database, cross, progression, state, out var secondSlot,
                        result => ((result.Token >> 16) & 0xffu) >= 5 &&
                                  ((result.Token >> 16) & 0xffu) <= 7);
                    Require(second != null && second.Token != first.Token,
                        $"No distinct cross-over after first script and cooldown: {girl}/{type}");
                    FriendModeHeadlessReplaySmokeTest.RunRoute(second.Token, state, progression,
                        scan, catalog, progression.Calendar.Day, secondSlot);
                    Require(LovePlusFriendTimeFlags.IsEnabled(state, timeFlag,
                        (uint)progression.Calendar.Day, 23),
                        $"Second original cross-over script did not refresh its time flag: {girl}/{type}");
                    Require(LovePlusFriendTimeFlags.IsEnabled(state, timeFlag,
                        (uint)progression.Calendar.Day + 3u, 23) &&
                        !LovePlusFriendTimeFlags.IsEnabled(state, timeFlag,
                            (uint)progression.Calendar.Day + 4u, 0),
                        "Original TYPE cross-over must replace the deadline with three days");
                    var beforeRestore = JsonConvert.SerializeObject(state.CaptureSnapshot());
                    var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(
                        LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(
                            progression, state, 1, DateTimeOffset.UnixEpoch))));
                    progression = restored.Progression;
                    state = restored.ScenarioState;
                    Require(beforeRestore == JsonConvert.SerializeObject(state.CaptureSnapshot()),
                        "Cross-over flags, cooldowns and RNG changed on restore");
                    // Original STAT's 130..132 objects are the TYPE-specific
                    // cross-over reactions, not the unrelated 133..135 scenes.
                    // Search the script-authored live time window, including
                    // the weekday/category route-113 gate. Never seed its flag.
                    LovePlusFriendConditionResult reaction = null;
                    var reactionSlot = -1;
                    for (var elapsed = 0; elapsed <= 3 && reaction == null; elapsed++)
                    {
                        reaction = FindRivalryRoute(database, follow, progression, state,
                            out reactionSlot, IsCrossOverReaction);
                        if (reaction == null) progression.Calendar.AdvanceDay();
                    }
                    Require(reaction != null, $"Missing original cross-over reaction in live window: {girl}/{type}");
                    FriendModeHeadlessReplaySmokeTest.RunRoute(reaction.Token, state, progression,
                        scan, catalog, progression.Calendar.Day, reactionSlot);
                    Require(FindRivalryRoute(database, follow, progression, state, out _, IsCrossOverReaction) == null,
                        $"Completed cross-over reaction repeated: {girl}/{type}");
                    Require(database.Evaluate($"condition_143{codes[girl]}_friend_jealousy",
                        new LovePlusFriendConditionContext(progression, state, new LovePlusPlayerAbilityState(state),
                            1, 1, 0x0c, -1).Evaluate).Count == 0,
                        "Ordinary rivalry must not fabricate the unresolved selector-114 producer");
                    cases++;
                }
            }
            Debug.Log($"LOVEPLUS_FRIEND_CROSS_OVER_LIFECYCLE_OK cases={cases}");
        }

        private static bool IsCrossOverReaction(LovePlusFriendConditionResult candidate) =>
            ((candidate.Token >> 24) & 0xffffu) >= 0x130 &&
            ((candidate.Token >> 24) & 0xffffu) <= 0x132;

        private static LovePlusFriendConditionResult FindRivalryRoute(
            LovePlusFriendConditionDatabase database, string query,
            LovePlusProgressionState progression, ScenarioGameState state, out int selectedSlot,
            Func<LovePlusFriendConditionResult, bool> filter = null)
        {
            // Bounded candidate-input search. Selection uses the actual runtime
            // predicates with MeetCheck left at its ordinary default false.
            for (var slot = 0; slot < 4; slot++)
            for (byte category = 0; category < 0x30; category++)
            {
                var context = new LovePlusFriendConditionContext(progression, state,
                    new LovePlusPlayerAbilityState(state), 1, slot, category, -1);
                var result = database.Evaluate(query, context.Evaluate).FirstOrDefault(candidate =>
                    filter == null || filter(candidate));
                if (result != null)
                {
                    selectedSlot = slot;
                    return result;
                }
            }
            selectedSlot = -1;
            return null;
        }

        private static void Run(bool personalityOnly)
        {
            var repository = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var scan = LovePlusExternalContentScanner.Scan(Path.Combine(repository, "build", "LovePlusContent", "v1"), false);
            Require(scan.Status == LovePlusContentScanStatus.Available, "Original content unavailable");
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            var database = LovePlusFriendConditionDatabase.LoadFromResources();
            var queries = LovePlusFriendScheduleEventResolver.ReachableQueryNames.Where(name =>
                (!personalityOnly && name.EndsWith("_adv_00", StringComparison.Ordinal)) ||
                name.EndsWith("_chara_type_event", StringComparison.Ordinal) ||
                (!personalityOnly && name.EndsWith("_friend_jealousy", StringComparison.Ordinal))).ToArray();
            var report = new List<object>();
            var routeCount = 0;
            foreach (var query in queries)
            foreach (var route in database.AllPossibleResults(query).GroupBy(row => row.Token).Select(group => group.First()))
            {
                var loaded = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, route.Token);
                var girl = loaded.Entry.id.StartsWith("script/t", StringComparison.Ordinal) ? 0 :
                    loaded.Entry.id.StartsWith("script/k", StringComparison.Ordinal) ? 1 : 2;
                foreach (var month in new[] { 4, 7, 10, 1 })
                foreach (var type in Enumerable.Range(0, 4).Where(type => LovePlusFriendModeNativeRules.IsCharacterTypeAllowed((uint)girl, type)))
                foreach (var wanted in personalityOnly ? Enumerable.Range(0, 5).Where(value => value == 4 ||
                    LovePlusFriendModeNativeRules.IsCharacterTypeAllowed((uint)girl, value)) : new[] { -1 })
                {
                    var frontier = new Queue<int[]>();
                    var seen = new HashSet<string>(StringComparer.Ordinal);
                    frontier.Enqueue(Array.Empty<int>());
                    var branches = new List<object>();
                    while (frontier.Count > 0)
                    {
                        var prefix = frontier.Dequeue();
                        if (!seen.Add(string.Join(",", prefix))) continue;
                        Require(seen.Count <= 1024, $"Choice graph exceeds audit bound: {query}/{route.Token:x16}");
                        var progression = new LovePlusProgressionState(day: 40,
                            originalDate: new LovePlusOriginalCalendarDate(2012, month, 9, LovePlusOriginalCalendarDateSeed.Id));
                        progression.Relationship((uint)girl).SetCharacterType(type);
                        if (wanted >= 0)
                            for (var candidate = 0; candidate < 4; candidate++)
                                if (candidate != LovePlusFriendModeNativeRules.NaturalCharacterType((uint)girl) &&
                                    LovePlusFriendModeNativeRules.IsCharacterTypeAllowed((uint)girl, candidate) &&
                                    (wanted == 4 || candidate == wanted))
                                    progression.Relationship((uint)girl).AddCharacterTypePoint(candidate, 5);
                        var state = new ScenarioGameState(231);
                        var path = new List<int>();
                        FriendModeHeadlessReplaySmokeTest.RunRoute(route.Token, state, progression, scan, catalog, 40, 2,
                            (choice, count) =>
                            {
                                if (choice >= prefix.Length)
                                    for (var option = 1; option < count; option++)
                                        frontier.Enqueue(path.Concat(new[] { option }).ToArray());
                                var selected = choice < prefix.Length ? prefix[choice] : 0;
                                path.Add(selected);
                                return selected;
                            });
                        var saved = LovePlusSaveCodec.Capture(progression, state, 1, DateTimeOffset.UnixEpoch);
                        var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(saved)));
                        var recaptured = LovePlusSaveCodec.Capture(restored.Progression, restored.ScenarioState,
                            1, DateTimeOffset.UnixEpoch);
                        Require(JsonConvert.SerializeObject(saved.progression) ==
                                JsonConvert.SerializeObject(recaptured.progression), "Branch progression changed on restore");
                        Require(JsonConvert.SerializeObject(state.CaptureSnapshot()) ==
                                JsonConvert.SerializeObject(restored.ScenarioState.CaptureSnapshot()), "Branch flags/RNG changed on restore");
                        var relation = progression.Relationship((uint)girl);
                        branches.Add(new { choices = path.ToArray(), final_type = relation.CharacterType,
                            transition = relation.CharacterTypeChangeState, contact = relation.ContactUnlocked,
                            tokimeki = relation.Tokimeki, phase = progression.FriendMode.Phase.ToString() });
                        routeCount++;
                    }
                    report.Add(new { query, token = $"0x{route.Token:x16}", script = loaded.Entry.id,
                        object_index = loaded.ScenarioObject.index, girl, month, type, wanted, branches });
                }
            }
            var output = Path.Combine(repository, "build", "friend-four-systems-20260920",
                personalityOnly ? "personality-branch-matrix.json" : "branch-matrix.json");
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            File.WriteAllText(output, JsonConvert.SerializeObject(new {
                source = "original STAT 5379 + script corpus; test fixtures are not production scheduling",
                query_count = queries.Length, cases = report.Count, paths = routeCount, results = report
            }, Formatting.Indented));
            Debug.Log($"LOVEPLUS_FRIEND_BRANCH_MATRIX_OK queries={queries.Length} cases={report.Count} paths={routeCount}");
        }

        private static void Require(bool condition, string detail)
        {
            if (!condition) throw new InvalidOperationException(detail);
        }
    }
}
