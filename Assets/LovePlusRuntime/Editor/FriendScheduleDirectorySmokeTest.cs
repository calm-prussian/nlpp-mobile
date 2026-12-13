using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using LovePlus.Content;
using LovePlus.Demo;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    // Captured legal day95 input, not a synthetic flag/TYPE fixture.
    public static class FriendScheduleDirectorySmokeTest
    {
        public static void RunFreshPlayerFromCommandLine()
        {
            Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
            try
            {
                FriendScheduleExecutionOrderSmokeTest.RunFromCommandLine();
                StoryModeSchedulerSmokeTest.RunFromCommandLine();
                StoryModeScheduledEventSmokeTest.RunFromCommandLine();
                StoryModeDemoFlowSmokeTest.RunFromCommandLine();
                var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                var refreshFixed = Environment.GetEnvironmentVariable("LOVEPLUS_DIRECTORY_REFRESH") == "1";
                var output = Path.Combine(root, "build/friend-schedule-directory-fresh" + (refreshFixed ? "-cache" : "") + "-20260928");
                var suffix = "directory-fixed" + (refreshFixed ? "-cache" : "") + "-20260928";
                Require(!Directory.Exists(output), "Refusing to overwrite fresh regression");
                Directory.CreateDirectory(output);
                var sources = Sources(root);
                var typePath = Path.Combine(root, "docs/learning/friend-post-dream-evidence-v1.json");
                var types = JObject.Parse(File.ReadAllText(typePath));
                var upstreamPath = Path.Combine(root, "docs/learning/friend-personality-start-prerequisites-v1.json");
                var upstream = JObject.Parse(File.ReadAllText(upstreamPath));
                const int girl = 2, rival = 0, conditionType = 1; // Bounded test-player inputs only.
                var rawType = (int)types["cases"].Single(c => (int)c["girl"] == girl && (int)c["condition_type"] == conditionType)["character_type"];
                var preferred = upstream["cases"].Where(c => (int)c["girl"] == girl || (int)c["girl"] == rival)
                    .SelectMany(c => c["objects"]).SelectMany(c => c["tokens"])
                    .Select(t => Convert.ToUInt64(((string)t).Substring(2), 16)).ToHashSet();
                var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root, "build/LovePlusContent/v1"), false);
                var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
                var choice = new FriendRivalryChoicePlayer(scan, catalog, girl, rival, rawType);
                var events = new JArray();
                var planning = new JArray();
                JObject pending = null;
                FriendModeHeadlessReplaySmokeTest.Replay(girl, scan, catalog, false, rival,
                    new DateTime(2026, 4, 6), outputSuffix: suffix, requirePolicyCoverage: false,
                    deferDeclarationSelections: 100, preferReactionActions: true, preferPersonalityCandidates: true,
                    preferCrossOverToPersonality: true, preferredVisibleStoryTokens: preferred, questChoicePlanner: choice.Plan,
                    observeState: (progression, state, story, boundary, ev) =>
                    {
                        choice.Verify(ev, progression, state, story, boundary);
                        if (boundary != "morning-mail" && boundary != "schedule-before-execute" && boundary != "followup-before-execute") return;
                        var name = boundary == "morning-mail" ? "planning-" + progression.Calendar.Day + ".json" : "event-" + events.Count + ".json";
                        File.WriteAllText(Path.Combine(output, name), LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(
                            progression, state, 1, DateTimeOffset.UnixEpoch, storyMode: story)));
                        if (boundary == "morning-mail")
                        {
                            planning.Add(JObject.FromObject(new { day = progression.Calendar.Day, snapshot = name,
                                snapshot_sha256 = Hash(Path.Combine(output, name)) }));
                            return;
                        }
                        Require(pending == null && ev != null, "Unpaired fresh event");
                        pending = JObject.FromObject(new { day = progression.Calendar.Day, slot = progression.Calendar.DayPart,
                            boundary, token = "0x" + ev.Token.ToString("x16"), source = ev.StableEventId,
                            snapshot = name, snapshot_sha256 = Hash(Path.Combine(output, name)) });
                    }, observeLiveRuntime: (runtime, token, day, slot, boundary) =>
                    {
                        if (boundary == "opening") { Require(pending == null, "Pending opening"); return; }
                        Require(pending != null && (int)pending["day"] == day && (int)pending["slot"] == slot &&
                            (string)pending["token"] == "0x" + token.ToString("x16") && (string)pending["boundary"] == boundary,
                            "Fresh real root differs from selected event");
                        events.Add(pending);
                        pending = null;
                    });
                choice.RequireAllVerified();
                Require(pending == null, "Unexecuted fresh event");
                var replay = "build/friend-natural-quest-coverage/balanced-with-0-calendar-20260406-" + suffix + "-girl-2.json";
                var finalSources = Sources(root);
                Require(JToken.DeepEquals(JObject.FromObject(sources), JObject.FromObject(finalSources)), "Fresh sources changed");
                File.WriteAllText(Path.Combine(output, "report.json"), JObject.FromObject(new { completed = true,
                    girl, rival, condition_type = conditionType, preferred_raw_type = rawType, initial_date = "2026-04-06",
                    replay, replay_sha256 = Hash(Path.Combine(root, replay)), planning, events,
                    verified_dialogues = choice.VerifiedPlans, choice_plans = choice.Plans,
                    type_sha256 = Hash(typePath), upstream_sha256 = Hash(upstreamPath),
                    source_sha256 = sources, final_source_sha256 = finalSources }).ToString());
                Debug.Log("LOVEPLUS_SCHEDULE_DIRECTORY_FRESH_OK players=1");
                EditorApplication.Exit(0);
            }
            catch (Exception exception) { Debug.LogException(exception); EditorApplication.Exit(1); }
        }

        public static void RunFromCommandLine()
        {
            Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
            try
            {
                var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                var input = Path.Combine(root, "build/friend-gallery-paired-type-20260928");
                var parent = JObject.Parse(File.ReadAllText(Path.Combine(input, "report.json")));
                Require((bool)parent["completed"], "Incomplete parent");
                var player = parent["players"].Single(p => (string)p["identity"] == "pair-1-2-type-1");
                var repeated = player["events"].Where(e => ((string)e["source"]).Contains(":before-heroine:"))
                    .GroupBy(e => new { Day = (int)e["day"], Token = (string)e["token"] }).Single(g => g.Count() > 1);
                var checkpoint = player["planning"].Single(p => (int)p["day"] == repeated.Key.Day);
                var source = Path.Combine(input, (string)checkpoint["snapshot"]);
                Require(Hash(source) == (string)checkpoint["snapshot_sha256"], "Planning save changed");
                var target = Convert.ToUInt64(repeated.Key.Token.Substring(2), 16);
                var label = Environment.GetEnvironmentVariable("LOVEPLUS_DIRECTORY_PHASE") ?? "before";
                Require(label == "before" || label == "after", "Unknown bounded test phase");
                var refresh = Environment.GetEnvironmentVariable("LOVEPLUS_DIRECTORY_REFRESH") == "1";
                var output = Path.Combine(root, "build/friend-schedule-directory-" + (refresh ? "refresh-" : "") + label + "-20260928");
                Require(!Directory.Exists(output), "Refusing to overwrite diagnosis");
                Directory.CreateDirectory(output);
                var cases = new JArray();
                var sources = Sources(root);
                var okay = true;
                for (var repeat = 0; repeat < 2; repeat++)
                {
                    var saved = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(File.ReadAllText(source)));
                    var progression = saved.Progression;
                    var state = saved.ScenarioState;
                    var story = saved.StoryMode;
                    Require(story.Phase == LovePlusStoryModePhase.Planning, "Not natural planning boundary");
                    var resolver = new LovePlusFriendScheduleEventResolver(LovePlusFriendConditionDatabase.LoadFromResources());
                    var session = new LovePlusStoryModeSession(progression, state, story, LovePlusStoryModeDemoContent.Create(), resolver);
                    var refreshed = refresh && session.RefreshPlanningScheduleIfEventSetChanged(story.CurrentDaySchedule.DayKind);
                    var schedule = refresh ? story.CurrentDaySchedule : session.BuildSchedule(story.CurrentDaySchedule.DayKind);
                    var appearances = schedule.Slots.Where(s => s.Candidates.Any(c => c.EventState.Token == target))
                        .Select(s => s.Slot).ToArray();
                    var check = appearances.Length == 1;
                    okay &= check;
                    var name = "planning-" + repeat + ".json";
                    File.WriteAllText(Path.Combine(output, name), LovePlusSaveCodec.Serialize(
                        LovePlusSaveCodec.Capture(progression, state, 1, DateTimeOffset.UnixEpoch, storyMode: story)));
                    var events = new JArray();
                    if (check)
                    {
                        // Repeat the original player's category choices, not the stale cached event fields.
                        var selected = JObject.Parse(File.ReadAllText(Path.Combine(input, (string)repeated.First()["snapshot"])))
                            ["story_mode"]["current_day_schedule"]["slots"];
                        foreach (var slot in schedule.Slots)
                        {
                            var category = (int)selected[slot.Slot]["committed_candidate"]["action"]["category"];
                            var index = slot.Candidates.ToList().FindIndex(c => c.Action.Category == category);
                            Require(index >= 0, "Original player input no longer offered");
                            session.CommitCandidate(slot.Slot, index);
                        }
                        session.ConfirmSchedule();
                        var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root, "build/LovePlusContent/v1"), false);
                        var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
                        void Run(LovePlusEventState ev)
                        {
                            events.Add(JObject.FromObject(new { slot = progression.Calendar.DayPart,
                                token = "0x" + ev.Token.ToString("x16"), source = ev.StableEventId }));
                            var plan = player["choice_plans"].FirstOrDefault(p => (int)p["day"] == repeated.Key.Day &&
                                (int)p["slot"] == progression.Calendar.DayPart && (string)p["token"] == "0x" + ev.Token.ToString("x16"));
                            var selections = plan?["selected"]?.Values<int>().ToArray();
                            FriendModeHeadlessReplaySmokeTest.RunRoute(ev.Token, state, progression, scan, catalog,
                                progression.Calendar.Day, progression.Calendar.DayPart,
                                choiceSelector: (choice, count) => selections != null && choice < selections.Length ? selections[choice] : 0,
                                commandTalkSearch: session.CreateCommandTalkSearch());
                            session.CompleteScheduledEvent();
                        }
                        var executed = 0;
                        while (story.Phase == LovePlusStoryModePhase.ReadyToExecute)
                        {
                            Require(++executed <= 4, "Repeated action slot");
                            var execution = session.ExecuteNextSlot();
                            if (execution.IsStoryEvent) Run(execution.EventState);
                            if (story.Phase == LovePlusStoryModePhase.PresentingNormalResult)
                            {
                                session.SettleNormalResult();
                                var followup = session.AcknowledgeNormalResult();
                                if (followup != null) Run(followup);
                            }
                        }
                        Require(story.Phase == LovePlusStoryModePhase.DayComplete, "Day did not settle");
                        Require(events.Count(e => (string)e["token"] == repeated.Key.Token) == 1, "Repeated real target");
                        var final = LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(progression, state, 1,
                            DateTimeOffset.UnixEpoch, storyMode: story));
                        File.WriteAllText(Path.Combine(output, "final-" + repeat + ".json"), final);
                        var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(final));
                        Require(final == LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(restored.Progression,
                            restored.ScenarioState, 1, DateTimeOffset.UnixEpoch, storyMode: restored.StoryMode)), "Save roundtrip differs");
                    }
                    cases.Add(JObject.FromObject(new { repeat, appearances, check, refreshed, snapshot = name,
                        snapshot_sha256 = Hash(Path.Combine(output, name)), events, final_phase = (int)story.Phase }));
                }
                var finalSources = Sources(root);
                Require(JToken.DeepEquals(JObject.FromObject(sources), JObject.FromObject(finalSources)), "Sources changed during check");
                File.WriteAllText(Path.Combine(output, "report.json"), JObject.FromObject(new { label, refresh, passed = okay,
                    source, source_sha256 = Hash(source), target = repeated.Key.Token, cases,
                    code_sources = sources, final_code_sources = finalSources }).ToString());
                Require(okay, "Original547a7c directory rule failed: target appears in multiple normal-action slots");
                Debug.Log("LOVEPLUS_SCHEDULE_DIRECTORY_OK repeats=2");
                EditorApplication.Exit(0);
            }
            catch (Exception exception) { Debug.LogException(exception); EditorApplication.Exit(1); }
        }
        private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
        private static Dictionary<string, string> Sources(string root) => new[] { "LovePlusRuntime", "LovePlusDemo" }
            .SelectMany(m => Directory.GetFiles(Path.Combine(root, "Assets", m), "*.cs", SearchOption.AllDirectories))
            .OrderBy(p => p).ToDictionary(p => p.Substring(root.Length + 1), Hash);
        private static string Hash(string path)
        {
            using var hash = SHA256.Create();
            return BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant();
        }
    }
}
