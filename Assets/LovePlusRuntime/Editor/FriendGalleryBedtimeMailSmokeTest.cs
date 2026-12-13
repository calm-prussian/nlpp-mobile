using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using LovePlus.Demo;
using LovePlus.Content;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    // Player policy only: postpone an offered competition before special days,
    // then choose an offered encounter action. No event/state injection.
    public static class FriendGalleryBedtimeMailSmokeTest
    {
        public static void RunFromCommandLine()
        {
            Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
            try
            {
                var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                var output = Path.Combine(root, "build/friend-gallery-bedtime-mail-20260929");
                Require(!Directory.Exists(output), "Refusing to overwrite late-window evidence");
                Directory.CreateDirectory(output);
                var basePath = Path.Combine(root, "docs/learning/friend-gallery-offered-story-v1.json");
                var baseline = JObject.Parse(File.ReadAllText(basePath));
                var sources = Sources(root);
                var prior = (JObject)baseline["source_sha256"];
                foreach (var p in prior.Properties()) Require(sources.TryGetValue(p.Name, out var sha) && sha == (string)p.Value, "Source changed: " + p.Name);
                Require(sources.Keys.Except(prior.Properties().Select(p => p.Name)).SequenceEqual(new[] {
                    "Assets/LovePlusRuntime/Editor/FriendGalleryBedtimeMailSmokeTest.cs" }), "Unexpected sources");
                var parentPath = Path.Combine(root, (string)baseline["report_path"]);
                Require(Hash(parentPath) == (string)baseline["report_sha256"], "Parent report changed");
                var parent = JObject.Parse(File.ReadAllText(parentPath));
                var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root, "build/LovePlusContent/v1"), false);
                var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
                var database = LovePlusFriendConditionDatabase.LoadFromResources();
                var competition = database.AllPossibleResults("condition_050tkn_adv_append_cross_over").Select(r => r.Token).ToHashSet();
                var mainStories = new[] { "tkn", "ang" }.SelectMany(c => database.AllPossibleResults("condition_001" + c + "_adv_00"))
                    .Select(r => r.Token).ToHashSet();
                var mailCatalog = LovePlusFriendMailNativeCatalog.LoadFromResources();
                var runs = new JArray();
                foreach (var identity in new[] { "day-47", "day-33" })
                {
                    var old = parent["runs"].Single(r => (string)r["identity"] == identity);
                    var checkpoint = old["planning"].Single(p => (int)p["day"] == (identity == "day-47" ? 60 : 80));
                    var source = Path.Combine(Path.GetDirectoryName(parentPath), (string)checkpoint["snapshot"]);
                    Require(Hash(source) == (string)checkpoint["snapshot_sha256"], "Source save changed");
                    var originalBytes = File.ReadAllText(source);
                    var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(originalBytes));
                    var progression = restored.Progression;
                    var state = restored.ScenarioState;
                    var story = restored.StoryMode;
                    Require(story.Phase == LovePlusStoryModePhase.Planning, "Not an editable schedule boundary");
                    var session = new LovePlusStoryModeSession(progression, state, story, LovePlusStoryModeDemoContent.Create(),
                        new LovePlusFriendScheduleEventResolver(database));
                    var girl = (int)old["girl"];
                    var preferredType = (int)old["preferred_raw_type"];
                    var choicePlayer = new FriendRivalryChoicePlayer(scan, catalog, 2, 0, preferredType, girl, true);
                    var predicate = database.Predicates.First(p => p.Selector == 113 && p.Argument == girl && p.Operand == 0 && p.AuxiliaryArgument == 0);
                    var events = new JArray();
                    var planning = new JArray();
                    var actions = new JArray();
                    var mails = new JArray();
                    string Save(string suffix)
                    {
                        var name = identity + "-" + suffix + ".json";
                        File.WriteAllText(Path.Combine(output, name), Capture(progression, state, story));
                        return name;
                    }
                    var first = Save("restored");
                    void MailInput(string kind, int girl, string incomingId, int[] options, Action submit)
                    {
                        var before = Save("mail-before-" + mails.Count);
                        submit();
                        var after = Save("mail-after-" + mails.Count);
                        mails.Add(JObject.FromObject(new { day = progression.Calendar.Day, slot = progression.Calendar.DayPart,
                            kind, girl, incoming_id = incomingId, options,
                            before, before_sha256 = Hash(Path.Combine(output, before)), after, after_sha256 = Hash(Path.Combine(output, after)) }));
                    }
                    void BedtimeMail()
                    {
                        var date = progression.Calendar.OriginalDate;
                        var clock = new DateTime(date.Year, date.Month, date.Day, 22, 0, 0);
                        foreach (var incoming in progression.FriendMode.Communications.Mail
                            .Where(m => m.Direction == LovePlusFriendMailDirection.Incoming).ToArray())
                        {
                            if (!incoming.IsRead)
                                MailInput("open", incoming.GirlSelector, incoming.Id, Array.Empty<int>(), () =>
                                    LovePlusFriendQuestMailResolver.OpenMail(progression, state, incoming.Id, mailCatalog));
                            var options = LovePlusFriendModeMailReplyResolver.Options(incoming, mailCatalog);
                            if (options.Count != 0)
                                MailInput("reply", incoming.GirlSelector, incoming.Id, options.ToArray(), () =>
                                    LovePlusFriendModeMailReplyResolver.Send(progression, incoming.Id, options[0], state, mailCatalog,
                                        originalLocalClock: clock));
                        }
                        var recipient = new[] { 0, 2 }.Where(g => progression.FriendMode.Communications.IsMailContactEnabled(g))
                            .OrderBy(g => progression.Relationship((uint)g).NativeCandidateScore).DefaultIfEmpty(-1).First();
                        if (recipient < 0) return;
                        var phrases = LovePlusFriendModeMailReplyResolver.ProactiveOptions(0);
                        Require(phrases.Count > 0, "Native compose offers no phrase");
                        MailInput("proactive", recipient, null, phrases.ToArray(), () =>
                            LovePlusFriendModeMailReplyResolver.SendProactive(progression, recipient, phrases[0], state, mailCatalog,
                                originalLocalClock: clock));
                    }
                    void Run(LovePlusEventState ev, string boundary)
                    {
                        var day = progression.Calendar.Day;
                        var slot = progression.Calendar.DayPart;
                        var before = Save("event-" + events.Count);
                        var choice = boundary == "day-boundary" ? null : choicePlayer.Plan(ev, progression, state, story);
                        var answers = new JArray();
                        var nativeCalls = new JArray();
                        FriendModeHeadlessReplaySmokeTest.RunRoute(ev.Token, state, progression, scan, catalog, day, slot,
                            (index, count) =>
                            {
                                var answer = choice == null ? 0 : choice(index, count);
                                answers.Add(JObject.FromObject(new { choice = index, count, selected = answer }));
                                return answer;
                            }, session.CreateCommandTalkSearch(), observeRuntime: runtime =>
                                runtime.OperationExecuting += op =>
                                {
                                    if (op.op == "call_native" && op.function_id >= 297 && op.function_id <= 303)
                                        nativeCalls.Add(JObject.FromObject(new { caller = Hex(runtime.CurrentScenarioObject.route.Key),
                                            function = op.function_id, offset = op.source_offsets[0] }));
                                });
                        if (choice != null) choicePlayer.Verify(ev, progression, state, story, "late-script");
                        var script = Save("script-" + events.Count);
                        session.CompleteScheduledEvent();
                        var after = Save("after-" + events.Count);
                        events.Add(JObject.FromObject(new { day, slot, boundary, token = Hex(ev.Token), source = ev.StableEventId,
                            snapshot = before, snapshot_sha256 = Hash(Path.Combine(output, before)),
                            after_script = script, after_script_sha256 = Hash(Path.Combine(output, script)),
                            after, after_sha256 = Hash(Path.Combine(output, after)), choices = answers, native_calls = nativeCalls }));
                    }
                    var iterations = 0;
                    while (story.Phase != LovePlusStoryModePhase.FriendModeCompleted)
                    {
                        Require(++iterations <= 64 && progression.Calendar.Day <= 100, "Offered-story budget exceeded");
                        if (story.Phase == LovePlusStoryModePhase.ExecutingScenario)
                        {
                            Require(story.CurrentDaySchedule == null, "Unexpected pending slot");
                            Run(session.CurrentExecutingEvent, "day-boundary");
                            continue;
                        }
                        Require(story.Phase == LovePlusStoryModePhase.Planning, "Not morning");
                        var day = progression.Calendar.Day;
                        var snapshot = Save("planning-" + day);
                        var nextKind = (LovePlusFriendModeDayKindResolver.Resolve(progression.Calendar) + 1) % 7;
                        var allowCompetition = nextKind < LovePlusLoverModeDayKindResolver.FirstSpecialDayKind;
                        planning.Add(JObject.FromObject(new { day, snapshot, snapshot_sha256 = Hash(Path.Combine(output, snapshot)), next_day_kind = nextKind }));
                        foreach (var slot in story.CurrentDaySchedule.Slots)
                        {
                            var candidates = slot.Candidates.ToList();
                            var eligible = candidates.Select(c => new LovePlusFriendConditionContext(progression, state,
                                new LovePlusPlayerAbilityState(state), story.CurrentDaySchedule.DayKind, slot.Slot,
                                c.Action.Category, -1).Evaluate(predicate)).ToArray();
                            var index = allowCompetition ? candidates.FindIndex(c => competition.Contains(c.EventState.Token)) : -1;
                            var policy = "offered-cross-over";
                            if (index < 0) { index = candidates.FindIndex(c => mainStories.Contains(c.EventState.Token)); policy = "offered-original-main-story"; }
                            if (index < 0) { index = candidates.FindIndex(c => eligible[candidates.IndexOf(c)] && !competition.Contains(c.EventState.Token)); policy = "offered-encounter-action"; }
                            if (index < 0)
                            {
                                var oldAction = old["actions"].Single(a => (int)a["day"] == day && (int)a["slot"] == slot.Slot);
                                index = candidates.FindIndex(c => c.Action.Category == (int)oldAction["category"] && !competition.Contains(c.EventState.Token));
                                policy = "parent-category";
                            }
                            if (index < 0) { index = candidates.FindIndex(c => !competition.Contains(c.EventState.Token)); policy = "first-other-offered"; }
                            Require(index >= 0, "No legal deferral action");
                            session.CommitCandidate(slot.Slot, index);
                            actions.Add(JObject.FromObject(new { day, slot = slot.Slot, selected_index = index,
                                category = candidates[index].Action.Category, token = Hex(candidates[index].EventState.Token), policy,
                                encounter_predicate = predicate.Index, encounter_results = eligible, allow_competition = allowCompetition }));
                        }
                        session.ConfirmSchedule();
                        var slots = 0;
                        while (story.Phase == LovePlusStoryModePhase.ReadyToExecute)
                        {
                            Require(++slots <= 4, "Repeated slot");
                            var execution = session.ExecuteNextSlot();
                            if (execution.IsStoryEvent) Run(execution.EventState, "schedule-before-execute");
                            if (story.Phase == LovePlusStoryModePhase.PresentingNormalResult)
                            {
                                session.SettleNormalResult();
                                var followup = session.AcknowledgeNormalResult();
                                if (followup != null) Run(followup, "followup-before-execute");
                            }
                        }
                        if (story.Phase == LovePlusStoryModePhase.FriendModeCompleted) break;
                        Require(story.Phase == LovePlusStoryModePhase.DayComplete, "Day did not settle");
                        BedtimeMail();
                        LovePlusFriendModeDayEndMailResolver.Consume(state, progression);
                        session.SleepAndBuildNextDay();
                        if (story.Phase == LovePlusStoryModePhase.Planning)
                            LovePlusFriendModeOrdinaryMailResolver.TryGenerateForCurrentDay(state, progression, mailCatalog);
                    }
                    choicePlayer.RequireAllVerified();
                    var final = Save("final");
                    var copy = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(File.ReadAllText(Path.Combine(output, final))));
                    Require(Capture(copy.Progression, copy.ScenarioState, copy.StoryMode) == File.ReadAllText(Path.Combine(output, final)), "Final roundtrip differs");
                    Require(File.ReadAllText(source) == originalBytes, "Source save changed");
                    runs.Add(JObject.FromObject(new { identity, girl, preferred_raw_type = preferredType, personality_first = true,
                        fork_day = (int)checkpoint["day"], source_snapshot = source.Substring(root.Length + 1), source_snapshot_sha256 = Hash(source),
                        restored = first, restored_sha256 = Hash(Path.Combine(output, first)), events, planning, actions, mails,
                        choice_plans = choicePlayer.Plans, verified_dialogues = choicePlayer.VerifiedPlans,
                        final, final_sha256 = Hash(Path.Combine(output, final)), final_day = progression.Calendar.Day,
                        final_phase = story.Phase.ToString(), save_roundtrip = true }));
                    var finalSources = Sources(root);
                    Require(JToken.DeepEquals(JObject.FromObject(sources), JObject.FromObject(finalSources)), "Sources changed during late-window run");
                    File.WriteAllText(Path.Combine(output, "report.json"), JObject.FromObject(new { completed = runs.Count == 2,
                        parent_sha256 = Hash(basePath), source_report = (string)baseline["report_path"], source_report_sha256 = Hash(parentPath),
                        source_sha256 = sources, final_source_sha256 = finalSources, runs }).ToString());
                    Debug.Log("LOVEPLUS_GALLERY_BEDTIME_MAIL_PLAYER_OK " + identity + " roots=" + events.Count);
                }
                Debug.Log("LOVEPLUS_GALLERY_BEDTIME_MAIL_OK players=2");
                EditorApplication.Exit(0);
            }
            catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }
        private static string Capture(LovePlusProgressionState p, ScenarioGameState s, LovePlusStoryModeState story) =>
            LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(p, s, 1, DateTimeOffset.UnixEpoch, storyMode: story));
        private static string Hex(ulong token) => "0x" + token.ToString("x16");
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
