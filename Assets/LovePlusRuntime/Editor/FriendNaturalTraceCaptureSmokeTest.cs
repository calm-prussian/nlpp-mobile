using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using LovePlus.Content;
using LovePlus.Demo;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>
    /// Observe real script replay without altering its owners, candidates or RNG.
    /// Query scans are explicitly counterfactual evaluations of a natural checkpoint,
    /// not a claim that the production caller invokes every scanned query.
    /// </summary>
    public static class FriendNaturalTraceCaptureSmokeTest
    {
        private static readonly int[] CaptureDays = { 0, 7, 28, 56 };
        private static readonly DateTimeOffset Epoch = DateTimeOffset.Parse("2026-10-22T00:00:00Z");

        public static void RunFromCommandLine()
        {
            try
            {
                NaturalDreamSmokeTest.RunFromCommandLine();
                FriendOpeningProfileReplaySmokeTest.RunFromCommandLine();
                LovePlusDemoEditorBridge.Invoke("LovePlus.Demo.Editor.LovePlusBackgroundOwnerSmokeTest", "RunFromCommandLine");
                RunAll();
                Debug.Log("LOVEPLUS_FRIEND_NATURAL_TRACE_CAPTURE_OK");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        public static void RunAll()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var configuredOutput = Environment.GetEnvironmentVariable("LOVEPLUS_NATURAL_CAPTURE_OUTPUT");
            var output = string.IsNullOrWhiteSpace(configuredOutput)
                ? Path.Combine(root, "build/friend-natural-parity-20261022")
                : Path.GetFullPath(configuredOutput);
            Directory.CreateDirectory(output);
            var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root, "build/LovePlusContent/v1"), false);
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            var database = LovePlusFriendConditionDatabase.LoadFromResources();
            var observations = new JArray();
            var fixtures = new JArray();
            var callerChecks = new JArray();
            var routes = new JArray();
            foreach (var winterBalanced in new[] { false, true })
            for (var girl = 0; girl < LovePlusProgressionState.GirlCount; girl++)
            {
                var route = (winterBalanced ? "winter-balanced" : "spring-heroine") + "-girl-" + girl;
                var routeDirectory = Path.Combine(output, route);
                Directory.CreateDirectory(routeDirectory);
                var trace = new JArray();
                var previousGrades = Enumerable.Repeat(LovePlusScheduleSlot.UnresolvedGrade, 4).ToArray();
                var previousActions = new int[4];
                var fixtureKinds = new HashSet<string>();
                var scriptStarts = new Dictionary<string, LovePlusSaveDocument>();
                var scriptFixturePaths = new Dictionary<string, string>();
                var sequence = 0;
                var checkpointCount = 0;
                var finalDay = -1;
                var finalPartner = -1;
                FriendModeHeadlessReplaySmokeTest.Replay(girl, scan, catalog,
                    questPriority: false,
                    rivalGirl: winterBalanced ? (girl + 1) % 3 : -1,
                    initialDate: winterBalanced ? new DateTime(2026, 1, 10) : new DateTime(2026, 4, 6),
                    outputSuffix: "natural-parity-capture",
                    deferTypeSelections: winterBalanced ? 2 : 0,
                    preferReactionActions: winterBalanced,
                    requirePolicyCoverage: false,
                    observeState: (progression, state, story, boundary, ev) =>
                    {
                        var day = progression.Calendar.Day;
                        var schedule = story.CurrentDaySchedule;
                        var slot = boundary == "pre-execute" ? schedule.NextExecutableSlot().Slot
                            : schedule?.Slots.FirstOrDefault(value => value.State == LovePlusScheduleSlotState.Executing)?.Slot
                                ?? progression.Calendar.DayPart;
                        var document = LovePlusSaveCodec.Capture(progression, state, sequence++, Epoch.AddDays(day), story);
                        var encoded = LovePlusSaveCodec.Serialize(document);
                        var row = new JObject
                        {
                            ["sequence"] = sequence - 1, ["day"] = day, ["slot"] = slot,
                            ["boundary"] = boundary, ["phase"] = story.Phase.ToString(),
                            ["token"] = ev == null ? null : "0x" + ev.Token.ToString("x16"),
                            ["source"] = ev?.StableEventId,
                            ["state_sha256"] = Digest(encoded),
                            ["rng"] = JArray.FromObject(state.CaptureRandomState())
                        };
                        trace.Add(row);
                        if (CaptureDays.Contains(day))
                        {
                            var naturalPath = route + "/state-" + (sequence - 1).ToString("D4") + "-" + boundary + ".json";
                            File.WriteAllText(Path.Combine(output, naturalPath), encoded);
                            row["snapshot"] = naturalPath;
                        }
                        if (boundary == "pre-execute" && CaptureDays.Contains(day) && slot == day % 4)
                        {
                            var path = route + "/checkpoint-day-" + day + "-slot-" + slot + ".json";
                            File.WriteAllText(Path.Combine(output, path), encoded);
                            row["snapshot"] = path;
                            checkpointCount++;
                            var persistedPreviousGrades = progression.FriendScheduleHistory.ReadPreviousGrades(day);
                            Require(persistedPreviousGrades != null && persistedPreviousGrades.SequenceEqual(previousGrades),
                                "Persisted previous-day grades diverged from independently observed completed day");
                            previousGrades = persistedPreviousGrades.ToArray();
                            var selected = schedule.Slots[slot].CommittedCandidate;
                            var grades = schedule.Slots.Select(value => value.Grade).ToArray();
                            var previousCategory = slot == 0 ? 0 : schedule.Slots[slot - 1].CommittedCandidate.Action.Category;
                            foreach (var query in LovePlusFriendScheduleEventResolver.ReachableQueryNames)
                            {
                                // Friend query heroine is distinct from selector 6's partner: every
                                // live schedule group uses -1. Use each owner's real scalar context,
                                // rather than interpreting a query-name heroine as that partner.
                                var querySlot = slot;
                                var queryCategory = selected.Action.Category;
                                var queryGrades = grades;
                                var queryPreviousCategory = previousCategory;
                                var contextOrigin = "ResolveBeforeActionEvent/ResolvePostActionEvent";
                                if (query.EndsWith("_dream_friend", StringComparison.Ordinal))
                                {
                                    querySlot = 3;
                                    queryCategory = 0;
                                    queryGrades = Enumerable.Repeat(LovePlusScheduleSlot.UnresolvedGrade, 4).ToArray();
                                    queryPreviousCategory = 0;
                                    contextOrigin = "ResolveSleepDream";
                                }
                                else if (query.EndsWith("_special_day_friend", StringComparison.Ordinal) ||
                                    query.EndsWith("_memorial_day_friend", StringComparison.Ordinal))
                                {
                                    queryCategory = query.EndsWith("_special_day_friend", StringComparison.Ordinal)
                                        ? (byte)0x1c : (byte)0x1b;
                                    queryGrades = Enumerable.Repeat(LovePlusScheduleSlot.UnresolvedGrade, 4).ToArray();
                                    queryPreviousCategory = 0;
                                    contextOrigin = "ResolveCalendarEvent/ResolveOwnerQuery";
                                }
                                else if (query.EndsWith("_friend_part_quest", StringComparison.Ordinal))
                                {
                                    var queryGirl = query.Contains("tkn") ? 0 : query.Contains("kby") ? 1 : 2;
                                    queryCategory = checked((byte)(0x23 + queryGirl));
                                    queryGrades = Enumerable.Repeat(LovePlusScheduleSlot.UnresolvedGrade, 4).ToArray();
                                    queryPreviousCategory = 0;
                                    contextOrigin = "ResolvePartQuest/ResolveOwnerQuery";
                                }
                                var queryCopy = LovePlusSaveCodec.Restore(document);
                                var context = new LovePlusFriendConditionContext(queryCopy.Progression, queryCopy.ScenarioState,
                                    new LovePlusPlayerAbilityState(queryCopy.ScenarioState), schedule.DayKind, querySlot,
                                    queryCategory, -1, queryGrades, checked((byte)queryPreviousCategory));
                                var contextJson = JObject.FromObject(new
                                {
                                    dayKind = schedule.DayKind, slot = querySlot, category = queryCategory,
                                    previousCategory = queryPreviousCategory, grades = queryGrades, previousGrades, previousActions,
                                    selectedGirl = -1, meetCheck = false, activeRelationshipGirl = -1,
                                    relationshipPreviewMode = 0, relationshipPreviewGirl = -1,
                                    normalRelationshipType = 0, transientRelationshipType = 0
                                });
                                var before = queryCopy.ScenarioState.CaptureRandomState();
                                var predicateTrace = new JArray();
                                var results = database.Evaluate(query, predicate =>
                                {
                                    var result = context.Evaluate(predicate);
                                    predicateTrace.Add(new JObject { ["index"] = predicate.Index,
                                        ["selector"] = predicate.Selector, ["result"] = result });
                                    return result;
                                });
                                var after = queryCopy.ScenarioState.CaptureRandomState();
                                observations.Add(new JObject
                                {
                                    ["route"] = route, ["snapshot"] = path, ["query"] = query,
                                    ["context_origin"] = contextOrigin,
                                    ["context"] = contextJson.DeepClone(),
                                    ["indices"] = JArray.FromObject(results.Select(value => (int)value.Index)),
                                    ["tokens"] = JArray.FromObject(results.Select(value => "0x" + value.Token.ToString("x16"))),
                                    ["predicates"] = predicateTrace,
                                    ["rngBefore"] = JArray.FromObject(before), ["rngAfter"] = JArray.FromObject(after)
                                });
                            }
                            // Execute the same public session entry on restored owners. This retains
                            // confirmed-token reuse, grade-before-query and native RNG consumption.
                            // It is a separate observation from scanning every query independently.
                            var callerCopy = LovePlusSaveCodec.Restore(document);
                            var callerSession = new LovePlusStoryModeSession(callerCopy.Progression,
                                callerCopy.ScenarioState, callerCopy.StoryMode,
                                LovePlusStoryModeDemoContent.Create(), new LovePlusFriendScheduleEventResolver(database));
                            var callerRngBefore = callerCopy.ScenarioState.CaptureRandomState();
                            var execution = callerSession.ExecuteNextSlot();
                            var callerAfter = LovePlusSaveCodec.Capture(callerCopy.Progression,
                                callerCopy.ScenarioState, document.revision, Epoch.AddDays(day), callerCopy.StoryMode);
                            var afterPath = route + "/checkpoint-day-" + day + "-slot-" + slot + "-after-dispatch.json";
                            File.WriteAllText(Path.Combine(output, afterPath), LovePlusSaveCodec.Serialize(callerAfter));
                            callerChecks.Add(new JObject
                            {
                                ["route"] = route, ["entry"] = "LovePlusStoryModeSession.ExecuteNextSlot",
                                ["before"] = path, ["after"] = afterPath,
                                ["day"] = day, ["slot"] = slot,
                                ["confirmed_token"] = "0x" + selected.EventState.Token.ToString("x16"),
                                ["confirmed_source"] = selected.Source.ToString(),
                                ["confirmed_event_origin"] = selected.EventState.StableEventId,
                                ["dispatch_classification"] = selected.EventState.IsEvent
                                    ? "reuse-confirmed-event-no-requalification"
                                    : selected.Source == LovePlusScheduleCandidateSource.ForcedSpecial
                                        ? "forced-special" : "grade-then-execution-owner-query",
                                ["event_token"] = execution.EventState == null ? null : "0x" + execution.EventState.Token.ToString("x16"),
                                ["event_source"] = execution.EventState?.StableEventId,
                                ["grade"] = callerCopy.StoryMode.CurrentDaySchedule.Slots[slot].Grade,
                                ["phase"] = callerCopy.StoryMode.Phase.ToString(),
                                ["rngBefore"] = JArray.FromObject(callerRngBefore),
                                ["rngAfter"] = JArray.FromObject(callerCopy.ScenarioState.CaptureRandomState())
                            });
                            if (!selected.EventState.IsEvent && selected.Source == LovePlusScheduleCandidateSource.Normal)
                            {
                                var queryStage = LovePlusSaveCodec.Restore(document);
                                var action = selected.Action;
                                if (action.Category == LovePlusCategory02ActionResolver.Category && action.Variant == 0)
                                    action = LovePlusCategory02ActionResolver.Resolve(queryStage.ScenarioState);
                                var grade = new LovePlusNormalActionResolver(LovePlusStoryModeDemoContent.Create())
                                    .Resolve(action, queryStage.ScenarioState).Grade;
                                var queryGrades = grades.ToArray();
                                queryGrades[slot] = grade;
                                var queryInput = LovePlusSaveCodec.Capture(queryStage.Progression, queryStage.ScenarioState,
                                    document.revision, Epoch.AddDays(day), queryStage.StoryMode);
                                var queryPath = route + "/checkpoint-day-" + day + "-slot-" + slot + "-before-post-query.json";
                                File.WriteAllText(Path.Combine(output, queryPath), LovePlusSaveCodec.Serialize(queryInput));
                                var resolved = new LovePlusFriendScheduleEventResolver(database).ResolvePostActionEvent(
                                    queryStage.Progression, queryStage.ScenarioState, new LovePlusPlayerAbilityState(queryStage.ScenarioState),
                                    schedule.DayKind, slot, action, queryGrades, checked((byte)previousCategory));
                                Require((resolved?.Token ?? 0) == (execution.EventState?.Token ?? 0) &&
                                    queryStage.ScenarioState.CaptureRandomState().SequenceEqual(callerCopy.ScenarioState.CaptureRandomState()),
                                    "Split real grade/query entry diverged from ExecuteNextSlot");
                                ((JObject)callerChecks.Last)["post_query_input"] = queryPath;
                                ((JObject)callerChecks.Last)["post_query_grades"] = JArray.FromObject(queryGrades);
                                foreach (var query in LovePlusFriendScheduleEventResolver.ReachableQueryNames.Where(IsPostActionQuery))
                                {
                                    var isolated = LovePlusSaveCodec.Restore(queryInput);
                                    var context = new LovePlusFriendConditionContext(isolated.Progression, isolated.ScenarioState,
                                        new LovePlusPlayerAbilityState(isolated.ScenarioState), schedule.DayKind, slot,
                                        action.Category, -1, queryGrades, checked((byte)previousCategory));
                                    var predicateTrace = new JArray();
                                    var before = isolated.ScenarioState.CaptureRandomState();
                                    var result = database.Evaluate(query, predicate =>
                                    {
                                        var accepted = context.Evaluate(predicate);
                                        predicateTrace.Add(new JObject { ["index"] = predicate.Index,
                                            ["selector"] = predicate.Selector, ["result"] = accepted });
                                        return accepted;
                                    });
                                    observations.Add(new JObject
                                    {
                                        ["route"] = route, ["snapshot"] = queryPath, ["query"] = query,
                                        ["context_origin"] = "ResolvePostActionEvent-after-real-grade",
                                        ["context"] = JObject.FromObject(new
                                        {
                                            dayKind = schedule.DayKind, slot, category = action.Category, previousCategory,
                                            grades = queryGrades, previousGrades, previousActions, selectedGirl = -1,
                                            meetCheck = false, activeRelationshipGirl = -1, relationshipPreviewMode = 0,
                                            relationshipPreviewGirl = -1, normalRelationshipType = 0, transientRelationshipType = 0
                                        }),
                                        ["indices"] = JArray.FromObject(result.Select(value => (int)value.Index)),
                                        ["tokens"] = JArray.FromObject(result.Select(value => "0x" + value.Token.ToString("x16"))),
                                        ["predicates"] = predicateTrace,
                                        ["rngBefore"] = JArray.FromObject(before),
                                        ["rngAfter"] = JArray.FromObject(isolated.ScenarioState.CaptureRandomState())
                                    });
                                }
                            }
                            // Flush after each checkpoint so the native worker can start before all routes finish.
                            WriteReport();
                        }
                        if (boundary == "pre-execute" && slot == 3 && !fixtureKinds.Contains("normal-result"))
                        {
                            var copy = LovePlusSaveCodec.Restore(document);
                            var session = new LovePlusStoryModeSession(copy.Progression, copy.ScenarioState,
                                copy.StoryMode, LovePlusStoryModeDemoContent.Create(),
                                new LovePlusFriendScheduleEventResolver(database));
                            session.ExecuteNextSlot();
                            if (copy.StoryMode.Phase == LovePlusStoryModePhase.PresentingNormalResult &&
                                copy.StoryMode.LastNormalResult.NeedsSettlement)
                            {
                                var normal = LovePlusSaveCodec.Capture(copy.Progression, copy.ScenarioState,
                                    document.revision, Epoch.AddDays(day), copy.StoryMode);
                                var fixture = AddFixture("normal-result", normal, false, "clone-of-pre-execute-real-session", 0ul);
                                session.SettleNormalResult();
                                File.WriteAllText(Path.Combine(output, fixture, "after-settlement.json"),
                                    LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(copy.Progression,
                                        copy.ScenarioState, document.revision, Epoch.AddDays(day), copy.StoryMode)));
                            }
                        }
                        if ((boundary == "schedule-before-execute" || boundary == "followup-before-execute") && ev != null)
                        {
                            var key = day + ":" + slot + ":" + ev.Token;
                            scriptStarts[key] = document;
                            if (slot >= 2 && !fixtureKinds.Contains("script"))
                                scriptFixturePaths[key] = AddFixture("script", document, true, boundary, ev.Token);
                        }
                        if ((boundary == "schedule-script" || boundary == "followup-script") && ev != null)
                        {
                            var key = day + ":" + slot + ":" + ev.Token;
                            if (scriptFixturePaths.TryGetValue(key, out var fixturePath))
                                File.WriteAllText(Path.Combine(output, fixturePath, "after-script.json"), encoded);
                        }
                        if (boundary == "bedtime-mail" && schedule != null)
                        {
                            previousGrades = schedule.Slots.Select(value => value.Grade).ToArray();
                            previousActions = schedule.Slots.Select(value => (int)value.CommittedCandidate.Action.Category).ToArray();
                        }
                        if (boundary == "terminal")
                        {
                            finalDay = day;
                            finalPartner = progression.FriendMode.LoverGirlId;
                        }
                        Require(encoded == LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(
                            progression, state, document.revision, Epoch.AddDays(day), story)),
                            "Observation mutated live state at " + boundary);

                        string AddFixture(string kind, LovePlusSaveDocument source, bool checkpoint,
                            string sourceBoundary, ulong token)
                        {
                            Require(source.progression.opening_profile.room_style >= 0 &&
                                source.progression.opening_profile.first_person_style >= 0,
                                "Device fixture must retain real opening-script profile choices");
                            fixtureKinds.Add(kind);
                            var relative = route + "/device-" + kind;
                            var path = Path.Combine(output, relative);
                            var store = new LovePlusJsonSaveStore(path);
                            store.Save("save02", source);
                            if (checkpoint)
                            {
                                var persistent = new LovePlusPersistentSession(store, "save02",
                                    () => new DateTime(2026, 10, 22, 8, 0, 0));
                                Require(persistent.TryLoad(), "fixture reload");
                                persistent.BeginScheduledEventCheckpoint();
                                persistent.Save(Epoch.AddDays(day));
                            }
                            fixtures.Add(new JObject { ["route"] = route, ["kind"] = kind,
                                ["path"] = relative + "/save02.json", ["day"] = day, ["slot"] = slot,
                                ["token"] = "0x" + token.ToString("x16"), ["boundary"] = sourceBoundary,
                                ["phase"] = ((LovePlusStoryModePhase)source.story_mode.phase).ToString(),
                                ["pending_checkpoint"] = checkpoint,
                                ["opening_profile"] = JObject.FromObject(source.progression.opening_profile),
                                ["source_state_sha256"] = Digest(LovePlusSaveCodec.Serialize(source)) });
                            WriteReport();
                            return relative;
                        }
                    },
                    observeLiveRuntime: (runtime, token, day, slot, boundary) =>
                    {
                        runtime.ExecutionResumed += (ticket, result) =>
                        {
                            if (ticket.Kind != ScenarioTicketKind.Choice || slot < 2 || fixtureKinds.Contains("choice")) return;
                            var key = day + ":" + slot + ":" + token;
                            if (!scriptStarts.TryGetValue(key, out var source)) return;
                            var relative = route + "/device-choice";
                            var store = new LovePlusJsonSaveStore(Path.Combine(output, relative));
                            store.Save("save02", source);
                            var persistent = new LovePlusPersistentSession(store, "save02");
                            Require(persistent.TryLoad(), "choice fixture reload");
                            persistent.BeginScheduledEventCheckpoint();
                            persistent.Save(Epoch.AddDays(day));
                            fixtureKinds.Add("choice");
                            scriptFixturePaths[key] = relative;
                            fixtures.Add(new JObject { ["route"] = route, ["kind"] = "choice",
                                ["path"] = relative + "/save02.json", ["day"] = day, ["slot"] = slot,
                                ["token"] = "0x" + token.ToString("x16"), ["boundary"] = boundary,
                                ["phase"] = "ExecutingScenario", ["pending_checkpoint"] = true,
                                ["opening_profile"] = JObject.FromObject(source.progression.opening_profile),
                                ["observed_choice_options"] = ticket.Payload, ["observed_choice_result"] = result,
                                ["source_state_sha256"] = Digest(LovePlusSaveCodec.Serialize(source)) });
                            WriteReport();
                        };
                    });
                File.WriteAllText(Path.Combine(routeDirectory, "trace.json"), trace.ToString(Formatting.Indented));
                Require(checkpointCount >= 3, "Natural route produced fewer than three checkpoint dates");
                Require(fixtureKinds.Contains("normal-result") && fixtureKinds.Contains("script") && fixtureKinds.Contains("choice"),
                    "Natural device fixture classes missing for " + route);
                routes.Add(new JObject { ["route"] = route, ["final_day"] = finalDay,
                    ["final_partner"] = finalPartner, ["checkpoints"] = checkpointCount,
                    ["trace"] = route + "/trace.json", ["observed_boundaries"] = trace.Count });
                WriteReport();
                Debug.Log("LOVEPLUS_FRIEND_NATURAL_TRACE_ROUTE_OK route=" + route + " checkpoints=" + checkpointCount);
            }

            void WriteReport()
            {
                var report = new JObject
                {
                    ["schema"] = "loveplus-friend-natural-query-capture-v1",
                    ["scope"] = "Natural replay checkpoints; independent full condition graph scans, not production query-call sequence or native whole-game playback.",
                    ["history_source"] = "Previous grades read from the persistent owner and checked against the independently observed prior completed day; previous actions observed. No flags, grades, actions or predicates forced.",
                    ["condition_database_sha256"] = LovePlusFriendConditionDatabase.OriginalSha256,
                    ["routes"] = routes, ["observations"] = observations, ["caller_checks"] = callerChecks, ["device_fixtures"] = fixtures
                };
                File.WriteAllText(Path.Combine(output, "capture.json"), report.ToString(Formatting.Indented));
            }
        }

        private static bool IsPostActionQuery(string query) =>
            query.StartsWith("condition_055", StringComparison.Ordinal) ||
            query.StartsWith("condition_920", StringComparison.Ordinal) ||
            query.StartsWith("condition_921", StringComparison.Ordinal) ||
            query.StartsWith("condition_922", StringComparison.Ordinal) ||
            query.StartsWith("condition_051", StringComparison.Ordinal) ||
            query.EndsWith("_friend_part", StringComparison.Ordinal) ||
            query.EndsWith("_friend_part_quest_noicon", StringComparison.Ordinal) ||
            query.EndsWith("_friend_jealousy", StringComparison.Ordinal) ||
            query == "condition_011ply_action_command_friend";

        private static string Digest(string value)
        {
            using (var hash = SHA256.Create())
                return BitConverter.ToString(hash.ComputeHash(System.Text.Encoding.UTF8.GetBytes(value)))
                    .Replace("-", "").ToLowerInvariant();
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
