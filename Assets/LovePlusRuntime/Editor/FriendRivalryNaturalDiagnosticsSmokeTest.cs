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
    public static class FriendRivalryNaturalDiagnosticsSmokeTest
    {
        public static void RunFromCommandLine()
        {
            Run(new DateTime(2026, 1, 6), 95, "friend-rivalry-natural-diagnostics");
        }

        public static void RunSaturdayFromCommandLine()
        {
            Run(new DateTime(2026, 1, 10), 92, "friend-rivalry-saturday-diagnostics");
        }

        public static void RunDeferredWindowFromCommandLine()
        {
            Run(new DateTime(2026, 1, 10), 92, "friend-rivalry-deferred-window-diagnostics", 3);
        }

        public static void RunEarlierWindowFromCommandLine()
        {
            Run(new DateTime(2026, 1, 10), 92, "friend-rivalry-earlier-window-diagnostics", 2);
        }

        public static void RunReachableWindowFromCommandLine()
        {
            Run(new DateTime(2026, 1, 10), 92, "friend-rivalry-reachable-window-diagnostics", 2, true);
        }

        public static void RunPostFeelingSpringWindowFromCommandLine()
        {
            // The current four-season baseline actually reaches a TYPE producer
            // in this calendar. Search existing actions, not hypothetical flags.
            Run(new DateTime(2026, 4, 6), 95, "friend-rivalry-post-feeling-spring-diagnostics", 0, true);
        }

        public static void RunPostFeelingSpringDeferredFromCommandLine()
        {
            Run(new DateTime(2026, 4, 6), 95, "friend-rivalry-post-feeling-spring-deferred", 1, true);
        }

        public static void RunDayKindWindowFromCommandLine()
        {
            // The matrix observes Nene's TYPE producer earlier on this actual
            // Rinko/Nene player route. Do not move the original deadline.
            Run(new DateTime(2026, 1, 6), 90, "friend-rivalry-day-kind-window", 0, true, 1, 2);
        }

        public static void RunDayKindDeferredFromCommandLine()
        {
            // The preceding real player reaches a legal ordinary-action window
            // before the original score predicate is satisfied. Repeat with two
            // alternate offered actions, not an edited deadline or score.
            Run(new DateTime(2026, 1, 6), 90, "friend-rivalry-day-kind-deferred", 2, true, 1, 2);
        }

        public static void RunChoicePlayerFromCommandLine()
        {
            Run(new DateTime(2026, 1, 6), 0, "friend-rivalry-byte-native-choice-player",
                0, true, 1, 2, optimizeDialogue: true);
        }

        public static void RunChoicePlayerPairsFromCommandLine()
        {
            try
            {
                var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                var directory = Path.Combine(root, "build/friend-rivalry-choice-pair-search");
                Directory.CreateDirectory(directory);
                var probes = new List<object>();
                for (var girl = 0; girl < 3; girl++)
                for (var rival = 0; rival < 3; rival++)
                {
                    if (girl == rival) continue;
                    var name = "friend-rivalry-choice-pair-" + girl + "-" + rival;
                    var passed = Run(new DateTime(2026, 1, 6), 0, name,
                        0, true, girl, rival, false, true, true);
                    probes.Add(new { opening_girl = girl, rival_girl = rival,
                        directory = name, natural_reaction_verified = passed });
                    File.WriteAllText(Path.Combine(directory, "report.json"), JsonConvert.SerializeObject(new
                    {
                        scope = "Six bounded legal test players; negative routes are not unreachable-event proofs",
                        probes
                    }, Formatting.Indented));
                }
                Debug.Log("LOVEPLUS_FRIEND_RIVALRY_CHOICE_PAIR_SEARCH_COMPLETE players=" + probes.Count);
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        public static void RunDayKindWeekdaySearchFromCommandLine()
        {
            try
            {
                var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                var directory = Path.Combine(root, "build/friend-rivalry-day-kind-weekday-search");
                Directory.CreateDirectory(directory);
                var probes = new List<object>();
                // Jan 6 already has a retained negative. These six new-game
                // dates cover the other weekdays under the SAME two-deferral
                // player policy. No runtime date, flag or RNG is edited.
                foreach (var day in new[] { 3, 4, 5, 7, 8, 9 })
                {
                    var name = "friend-rivalry-day-kind-weekday-202601" + day.ToString("00");
                    var passed = Run(new DateTime(2026, 1, day), 90, name, 2, true, 1, 2, false);
                    probes.Add(new { directory = name, natural_reaction_verified = passed });
                    File.WriteAllText(Path.Combine(directory, "report.json"), JsonConvert.SerializeObject(new
                    {
                        scope = "Bounded new-game calendar inputs; stop on first actual natural reaction",
                        probes
                    }, Formatting.Indented));
                    if (!passed) continue;
                    Debug.Log("LOVEPLUS_FRIEND_RIVALRY_WEEKDAY_SEARCH_OK directory=" + name);
                    EditorApplication.Exit(0);
                    return;
                }
                throw new InvalidOperationException("No natural reaction in the remaining six weekday players");
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        private static bool Run(DateTime initialDate, int firstObservedDay, string outputDirectory,
            int deferTypeSelections = 0, bool preferReactionActions = false, int openingGirl = 2, int rivalGirl = 1,
            bool exitEditor = true, bool optimizeDialogue = false, bool observeAfterType = false)
        {
            var traceType = Application.GetStackTraceLogType(LogType.Log);
            Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
            try
            {
                var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                var output = Path.Combine(root, "build", outputDirectory);
                Directory.CreateDirectory(output);
                var proof = JObject.Parse(File.ReadAllText(Path.Combine(root,
                    "docs/learning/friend-rivalry-reaction-paths-v1.json")));
                var paths = proof["paths"].ToArray();
                var database = LovePlusFriendConditionDatabase.LoadFromResources();
                var crossOverTokens = new HashSet<ulong>(new[] { "tkn", "kby", "ang" }
                    .SelectMany(code => database.AllPossibleResults(
                        "condition_050" + code + "_adv_append_cross_over"))
                    .Select(result => result.Token));
                var predicates = database.Predicates.ToDictionary(value => (int)value.Index);
                var wanted = new HashSet<ulong>(paths.Select(row => Convert.ToUInt64(
                    ((string)row["token"]).Substring(2), 16)));
                var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root,
                    "build/LovePlusContent/v1"), false);
                var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
                var choicePlayer = optimizeDialogue ? new FriendRivalryChoicePlayer(scan, catalog, openingGirl, rivalGirl) : null;
                var reports = new List<object>();
                var checkpoints = 0;
                var fullPathMatches = 0;
                var naturalReactions = 0;
                FriendModeHeadlessReplaySmokeTest.Replay(openingGirl, scan, catalog, false, rivalGirl,
                    initialDate,
                    (progression, state, story, boundary, ev) =>
                    {
                        choicePlayer?.Verify(ev, progression, state, story, boundary);
                        if (ev != null && boundary.EndsWith("-script", StringComparison.Ordinal) &&
                            wanted.Contains(ev.Token)) naturalReactions++;
                        var typeCross = ev != null && boundary.EndsWith("-script", StringComparison.Ordinal) &&
                            crossOverTokens.Contains(ev.Token) &&
                            ((ev.Token >> 16) & 0xffu) >= 5 && ((ev.Token >> 16) & 0xffu) <= 7;
                        // Skip expensive hypothetical-context snapshots before
                        // the first producer in pair searches. Actual script
                        // observations and full-save verification above still
                        // run from day zero; no gameplay or RNG work is skipped.
                        if (observeAfterType && checkpoints == 0 && !typeCross) return;
                        if (!typeCross && (progression.Calendar.Day < firstObservedDay || boundary != "pre-execute")) return;
                        var before = Save(progression, state, story);
                        if (typeCross)
                        {
                            File.WriteAllText(Path.Combine(output, "natural-type-cross-over.json"), before);
                            checkpoints++;
                        }
                        var contexts = new List<object>();
                        var current = story.CurrentDaySchedule;
                        foreach (var slot in current.Slots)
                        foreach (var category in slot.Candidates.Select(candidate => candidate.Action.Category).Distinct())
                        {
                            // Copy actual natural state. Probe existing candidate
                            // inputs only; never advance the calendar or write a
                            // hypothetical flag into the live replay.
                            var copy = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(before));
                            var dayKind = LovePlusFriendModeDayKindResolver.Resolve(copy.Progression.Calendar);
                            var context = new LovePlusFriendConditionContext(copy.Progression,
                                copy.ScenarioState, new LovePlusPlayerAbilityState(copy.ScenarioState),
                                dayKind, slot.Slot, category, -1);
                            var values = proof["predicates"].Select(row => (int)row["index"])
                                .ToDictionary(index => index, index => context.Evaluate(predicates[index]));
                            var expected = paths.Where(path => path["predicates"].Values<int>().All(index => values[index]))
                                .Select(path => Convert.ToUInt64(((string)path["token"]).Substring(2), 16)).ToHashSet();
                            var actual = new HashSet<ulong>(new[] { "tkn", "kby", "ang" }
                                .SelectMany(code => database.Evaluate("condition_142" + code + "_friend_part", context.Evaluate))
                                .Where(result => wanted.Contains(result.Token)).Select(result => result.Token));
                            Require(actual.SetEquals(expected), "Extracted paths differ from actual condition tree");
                            fullPathMatches += expected.Count;
                            string nativeSnapshot = null;
                            if (expected.Count > 0 && slot.Slot >= progression.Calendar.DayPart)
                            {
                                nativeSnapshot = "qualified-day-" + progression.Calendar.Day +
                                    "-owner-" + progression.Calendar.DayPart + ".json";
                                File.WriteAllText(Path.Combine(output, nativeSnapshot), before);
                            }
                            contexts.Add(new
                            {
                                slot = slot.Slot, category,
                                not_elapsed = slot.Slot >= copy.Progression.Calendar.DayPart,
                                native_snapshot = nativeSnapshot,
                                predicate_values = nativeSnapshot == null ? null : values,
                                offered = slot.Candidates.Where(candidate => candidate.Action.Category == category)
                                    .Select(candidate => new { source = candidate.Source.ToString(),
                                        token = "0x" + candidate.EventState.Token.ToString("x16") }).ToArray(),
                                committed = slot.CommittedCandidate?.Action.Category == category,
                                eligible = expected.Select(token => "0x" + token.ToString("x16")).OrderBy(value => value).ToArray(),
                                // Nene's naturally observed TYPE event is the
                                // target. All girls' paths above are still
                                // checked against the real graph.
                                paths = paths.Where(path => (int)path["girl"] == 2).Select(path => new
                                {
                                    token = (string)path["token"],
                                    failed = path["predicates"].Values<int>().Where(index => !values[index]).ToArray()
                                }).ToArray()
                            });
                        }
                        Require(Save(progression, state, story) == before, "Diagnostics changed live state/RNG");
                        reports.Add(new
                        {
                            day = progression.Calendar.Day, slot = progression.Calendar.DayPart, boundary,
                            token = ev == null ? null : "0x" + ev.Token.ToString("x16"),
                            contexts
                        });
                    }, outputDirectory, deferTypeSelections, preferReactionActions,
                    questChoicePlanner: choicePlayer == null ? null : choicePlayer.Plan);
                choicePlayer?.RequireAllVerified();
                if (choicePlayer != null)
                    File.WriteAllText(Path.Combine(output, "dialogue-plans.json"), JsonConvert.SerializeObject(new
                    {
                        scope = "Test-player choices only; full live results checked against isolated original-script branches",
                        verified = choicePlayer.VerifiedPlans, plans = choicePlayer.Plans
                    }, Formatting.Indented));
                File.WriteAllText(Path.Combine(output, "condition-report.json"), JsonConvert.SerializeObject(new
                {
                    source = "Natural Nene/Rinko replay; copies only; no advanced state injection",
                    opening_girl = openingGirl, rival_girl = rivalGirl,
                    initial_date = initialDate.ToString("yyyy-MM-dd"),
                    type_deferrals = deferTypeSelections,
                    prefer_reaction_actions = preferReactionActions,
                    dialogue_search = optimizeDialogue,
                    replay_clock = "explicit-local-08:00-morning-22:00-bedtime-v1",
                    checkpoints, natural_reactions = naturalReactions,
                    full_path_matches = fullPathMatches, observations = reports
                }, Formatting.Indented));
                // The legacy player has one fixed checkpoint. A searched legal
                // player may encounter more; require a producer, not exactly one.
                var producerVerified = optimizeDialogue ? checkpoints > 0 : checkpoints == 1;
                if (!exitEditor && (!producerVerified || (preferReactionActions && naturalReactions == 0)))
                {
                    Debug.Log("LOVEPLUS_FRIEND_RIVALRY_PLAYER_NEGATIVE directory=" + outputDirectory +
                        " checkpoints=" + checkpoints + " natural_reactions=" + naturalReactions);
                    return false;
                }
                Require(producerVerified, "Expected natural TYPE checkpoint, got " + checkpoints);
                Require(!preferReactionActions || naturalReactions > 0,
                    "A qualified legal action did not execute a natural reaction");
                Debug.Log("LOVEPLUS_FRIEND_RIVALRY_NATURAL_DIAGNOSTICS_OK checkpoints=" + checkpoints +
                    " path_matches=" + fullPathMatches + " natural_reactions=" + naturalReactions);
                if (exitEditor) EditorApplication.Exit(0);
                return true;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                if (!exitEditor) throw;
                EditorApplication.Exit(1);
                return false;
            }
            finally
            {
                Application.SetStackTraceLogType(LogType.Log, traceType);
            }
        }

        private static string Save(LovePlusProgressionState progression, ScenarioGameState state,
            LovePlusStoryModeState story) => LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(
                progression, state, 1, DateTimeOffset.UnixEpoch, storyMode: story));

        private static void Require(bool condition, string detail)
        {
            if (!condition) throw new InvalidOperationException("Natural rivalry diagnostics: " + detail);
        }
    }
}
