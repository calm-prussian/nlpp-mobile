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
    // Bounded alternative player answers on complete, naturally reached saves.
    // No flags, TYPE, score, date or RNG are assigned by this harness.
    public static class FriendGalleryPersonalityForkSmokeTest
    {
        public static void RunFromCommandLine()
        {
            Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
            try
            {
                var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                var output = Path.Combine(root, "build/friend-gallery-personality-forks-20260929");
                Require(!Directory.Exists(output), "Refusing to overwrite fork evidence");
                Directory.CreateDirectory(output);
                var basePath = Path.Combine(root, "docs/learning/friend-gallery-fixed-pairs-v1.json");
                var baseline = JObject.Parse(File.ReadAllText(basePath));
                var sources = Sources(root);
                var prior = (JObject)baseline["source_sha256"];
                foreach (var p in prior.Properties())
                    Require(sources.TryGetValue(p.Name, out var sha) && (sha == (string)p.Value ||
                        p.Name == "Assets/LovePlusRuntime/Runtime/StoryMode/LovePlusStoryModeModels.cs"), "Source changed: " + p.Name);
                // Python audit requires the exact boundary-save patch, not arbitrary model changes.
                Require(sources.Keys.Except(prior.Properties().Select(p => p.Name)).SequenceEqual(new[] {
                    "Assets/LovePlusRuntime/Editor/FriendBoundarySaveSmokeTest.cs",
                    "Assets/LovePlusRuntime/Editor/FriendGalleryPersonalityForkSmokeTest.cs" }), "Unexpected sources");
                const string parentFolder = "build/friend-schedule-directory-fresh-cache-20260928";
                var parentPath = Path.Combine(root, parentFolder, "report.json");
                var parent = JObject.Parse(File.ReadAllText(parentPath));
                var replayPath = Path.Combine(root, (string)parent["replay"]);
                Require(Hash(replayPath) == (string)parent["replay_sha256"], "Parent input log changed");
                var replay = JObject.Parse(File.ReadAllText(replayPath));
                var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root, "build/LovePlusContent/v1"), false);
                var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
                var database = LovePlusFriendConditionDatabase.LoadFromResources();
                var crossovers = new[] { "tkn", "kby", "ang" }.SelectMany(c =>
                    database.AllPossibleResults("condition_050" + c + "_adv_append_cross_over"))
                    .Select(r => r.Token).ToHashSet();
                var mailCatalog = LovePlusFriendMailNativeCatalog.LoadFromResources();
                var runs = new JArray();
                // The four recorded input boundaries; these are test cases, not runtime rules.
                foreach (var forkDay in new[] { 79, 81, 84, 87 })
                {
                    var original = parent["events"].Single(e => (int)e["day"] == forkDay && (int)e["slot"] == 2);
                    var plan = parent["choice_plans"].Single(e => (int)e["day"] == forkDay && (int)e["slot"] == 2 &&
                        (string)e["token"] == (string)original["token"]);
                    Require(plan["branches"].Count() == 2 && plan["selected"].Count() == 1, "Not a binary actual dialogue");
                    var source = Path.Combine(root, parentFolder, (string)original["snapshot"]);
                    Require(Hash(source) == (string)original["snapshot_sha256"], "Historical save changed");
                    var originalBytes = File.ReadAllText(source);
                    // Control executes only the same already-selected root, to expose answer effects.
                    var control = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(originalBytes));
                    var controlSession = Session(control.Progression, control.ScenarioState, control.StoryMode, database);
                    FriendModeHeadlessReplaySmokeTest.RunRoute(controlSession.CurrentExecutingEvent.Token,
                        control.ScenarioState, control.Progression, scan, catalog, forkDay, 2,
                        (choice, count) => { Require(choice == 0 && count == 2, "Control dialogue changed"); return (int)plan["selected"][0]; },
                        controlSession.CreateCommandTalkSearch());
                    var controlName = "day-" + forkDay + "-control-script.json";
                    File.WriteAllText(Path.Combine(output, controlName), Capture(control.Progression, control.ScenarioState, control.StoryMode));

                    var saved = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(originalBytes));
                    var progression = saved.Progression;
                    var state = saved.ScenarioState;
                    var story = saved.StoryMode;
                    var session = Session(progression, state, story, database);
                    Require(story.Phase == LovePlusStoryModePhase.ExecutingScenario &&
                        Hex(session.CurrentExecutingEvent.Token) == (string)original["token"], "Not an actual selected root");
                    var identity = "day-" + forkDay;
                    var events = new JArray();
                    var planning = new JArray();
                    var actions = new JArray();
                    FriendRivalryChoicePlayer choicePlayer = null;
                    string Save(string suffix)
                    {
                        var name = identity + "-" + suffix + ".json";
                        File.WriteAllText(Path.Combine(output, name), Capture(progression, state, story));
                        return name;
                    }
                    var restored = Save("restored");
                    void Run(LovePlusEventState ev, string boundary, bool initial = false)
                    {
                        var day = progression.Calendar.Day;
                        var slot = progression.Calendar.DayPart;
                        var before = Save("event-" + events.Count);
                        var choices = new JArray();
                        var nativeCalls = new JArray();
                        var boundaryEvent = boundary == "day-boundary";
                        var selector = initial || boundaryEvent ? null : choicePlayer.Plan(ev, progression, state, story);
                        FriendModeHeadlessReplaySmokeTest.RunRoute(ev.Token, state, progression, scan, catalog, day, slot,
                            choiceSelector: (choice, count) =>
                            {
                                if (initial) Require(choice == 0 && count == 2, "Fork dialogue changed");
                                var selected = initial ? 1 - (int)plan["selected"][0] : boundaryEvent ? 0 : selector(choice, count);
                                Require(selected >= 0 && selected < count, "Illegal player answer");
                                choices.Add(JObject.FromObject(new { choice, count, selected }));
                                return selected;
                            }, commandTalkSearch: session.CreateCommandTalkSearch(), observeRuntime: runtime =>
                                runtime.OperationExecuting += op =>
                                {
                                    if (op.op == "call_native" && op.function_id >= 297 && op.function_id <= 303)
                                        nativeCalls.Add(JObject.FromObject(new { caller = Hex(runtime.CurrentScenarioObject.route.Key),
                                            function = op.function_id, offset = op.source_offsets[0] }));
                                });
                        if (!initial && !boundaryEvent) choicePlayer.Verify(ev, progression, state, story, "fork-script");
                        var afterScript = Save("script-" + events.Count);
                        session.CompleteScheduledEvent();
                        var after = Save("after-" + events.Count);
                        events.Add(JObject.FromObject(new { day, slot, boundary, token = Hex(ev.Token), source = ev.StableEventId,
                            snapshot = before, snapshot_sha256 = Hash(Path.Combine(output, before)),
                            after_script = afterScript, after_script_sha256 = Hash(Path.Combine(output, afterScript)),
                            after, after_sha256 = Hash(Path.Combine(output, after)), choices, native_calls = nativeCalls }));
                    }
                    Run(session.CurrentExecutingEvent, (string)original["boundary"], true);
                    var girl = forkDay == 79 || forkDay == 84 ? 2 : 0;
                    var preferredType = progression.Relationship((uint)girl).CharacterType;
                    choicePlayer = new FriendRivalryChoicePlayer(scan, catalog, 2, 0, preferredType);
                    var iterations = 0;
                    while (story.Phase != LovePlusStoryModePhase.FriendModeCompleted)
                    {
                        Require(++iterations <= 100 && progression.Calendar.Day <= 100, "Fork exceeded bounded horizon");
                        if (story.Phase == LovePlusStoryModePhase.ExecutingScenario)
                        {
                            Require(story.CurrentDaySchedule == null, "Unexpected uncompleted root");
                            Run(session.CurrentExecutingEvent, "day-boundary");
                            continue;
                        }
                        if (story.Phase == LovePlusStoryModePhase.Planning)
                        {
                            var day = progression.Calendar.Day;
                            var name = Save("planning-" + day);
                            planning.Add(JObject.FromObject(new { day, snapshot = name, snapshot_sha256 = Hash(Path.Combine(output, name)) }));
                            foreach (var slot in story.CurrentDaySchedule.Slots)
                            {
                                var old = replay["player_actions"].Single(a => (int)a["day"] == day && (int)a["slot"] == slot.Slot);
                                var candidates = slot.Candidates.ToList();
                                var index = candidates.FindIndex(c => crossovers.Contains(c.EventState.Token));
                                var policy = index >= 0 ? "offered-original-cross-over" : "parent-action-category";
                                if (index < 0) index = candidates.FindIndex(c => c.Action.Category == (int)old["category"]);
                                if (index < 0) { index = 0; policy = "first-offered-action"; }
                                session.CommitCandidate(slot.Slot, index);
                                actions.Add(JObject.FromObject(new { day, slot = slot.Slot, selected_index = index,
                                    category = candidates[index].Action.Category, token = Hex(candidates[index].EventState.Token), policy }));
                            }
                            session.ConfirmSchedule();
                        }
                        var slots = 0;
                        while (story.Phase == LovePlusStoryModePhase.ReadyToExecute ||
                            story.Phase == LovePlusStoryModePhase.PresentingNormalResult)
                        {
                            if (story.Phase == LovePlusStoryModePhase.ReadyToExecute)
                            {
                                Require(++slots <= 4, "Repeated slot");
                                var execution = session.ExecuteNextSlot();
                                if (execution.IsStoryEvent) Run(execution.EventState, "schedule-before-execute");
                            }
                            if (story.Phase == LovePlusStoryModePhase.PresentingNormalResult)
                            {
                                session.SettleNormalResult();
                                var followup = session.AcknowledgeNormalResult();
                                if (followup != null) Run(followup, "followup-before-execute");
                            }
                        }
                        if (story.Phase == LovePlusStoryModePhase.FriendModeCompleted) break;
                        Require(story.Phase == LovePlusStoryModePhase.DayComplete, "Day did not settle");
                        // This player sends no optional home mail/calls after forking. Automatic owners still run.
                        LovePlusFriendModeDayEndMailResolver.Consume(state, progression);
                        session.SleepAndBuildNextDay();
                        if (story.Phase == LovePlusStoryModePhase.Planning)
                            LovePlusFriendModeOrdinaryMailResolver.TryGenerateForCurrentDay(state, progression, mailCatalog);
                    }
                    choicePlayer.RequireAllVerified();
                    var final = Save("final");
                    var roundtrip = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(File.ReadAllText(Path.Combine(output, final))));
                    Require(Capture(roundtrip.Progression, roundtrip.ScenarioState, roundtrip.StoryMode) == File.ReadAllText(Path.Combine(output, final)), "Final roundtrip changed");
                    Require(File.ReadAllText(source) == originalBytes, "Source save changed");
                    runs.Add(JObject.FromObject(new { identity, fork_day = forkDay, original_event = original,
                        original_selected = plan["selected"], alternate_selected = 1 - (int)plan["selected"][0],
                        source_snapshot = parentFolder + "/" + (string)original["snapshot"], source_snapshot_sha256 = Hash(source),
                        restored, restored_sha256 = Hash(Path.Combine(output, restored)), control = controlName,
                        control_sha256 = Hash(Path.Combine(output, controlName)), preferred_raw_type = preferredType,
                        girl, planning, actions, events, choice_plans = choicePlayer.Plans, verified_dialogues = choicePlayer.VerifiedPlans,
                        final, final_sha256 = Hash(Path.Combine(output, final)), final_day = progression.Calendar.Day,
                        final_phase = story.Phase.ToString(), save_roundtrip = true }));
                    var finalSources = Sources(root);
                    Require(JToken.DeepEquals(JObject.FromObject(sources), JObject.FromObject(finalSources)), "Sources changed during forks");
                    File.WriteAllText(Path.Combine(output, "report.json"), JObject.FromObject(new { completed = runs.Count == 4,
                        parent_sha256 = Hash(basePath), source_report = parentFolder + "/report.json", source_report_sha256 = Hash(parentPath),
                        source_sha256 = sources, final_source_sha256 = finalSources, runs }).ToString());
                    Debug.Log("LOVEPLUS_GALLERY_PERSONALITY_FORK_PLAYER_OK " + identity + " roots=" + events.Count);
                }
                Debug.Log("LOVEPLUS_GALLERY_PERSONALITY_FORK_OK players=4");
                EditorApplication.Exit(0);
            }
            catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }

        private static LovePlusStoryModeSession Session(LovePlusProgressionState p, ScenarioGameState s,
            LovePlusStoryModeState story, LovePlusFriendConditionDatabase database) => new LovePlusStoryModeSession(
                p, s, story, LovePlusStoryModeDemoContent.Create(), new LovePlusFriendScheduleEventResolver(database));
        private static string Capture(LovePlusProgressionState p, ScenarioGameState s, LovePlusStoryModeState story) =>
            LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(p, s, 1, DateTimeOffset.UnixEpoch, storyMode: story));
        private static string Hex(ulong value) => "0x" + value.ToString("x16");
        private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
        private static Dictionary<string, string> Sources(string root) => new[] { "LovePlusRuntime", "LovePlusDemo" }
            .SelectMany(m => Directory.GetFiles(Path.Combine(root, "Assets", m), "*.cs", SearchOption.AllDirectories))
            .OrderBy(p => p).ToDictionary(p => p.Substring(root.Length + 1), Hash);
        private static string Hash(string path)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant();
        }
    }
}
