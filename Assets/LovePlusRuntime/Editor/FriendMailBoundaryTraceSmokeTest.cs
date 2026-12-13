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
    // Resume already-selected events from sealed natural saves. The input
    // choices belong to the test player, never to production mail eligibility.
    public static class FriendMailBoundaryTraceSmokeTest
    {
        public static void RunFromCommandLine()
        {
            Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
            try
            {
                var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                var output = Path.Combine(root, "build/friend-mail-boundaries-20260929");
                Require(!Directory.Exists(output), "Refusing to overwrite mail evidence");
                Directory.CreateDirectory(output);
                var proofPath = Path.Combine(root, "docs/learning/friend-mail-qualification-v1.json");
                var proof = JObject.Parse(File.ReadAllText(proofPath));
                var initialMailId = (int)proof["contact_contract"]["initial_mail"];
                var parentPath = Path.Combine(root, (string)proof["report_path"]);
                Require(Hash(parentPath) == (string)proof["report_sha256"], "Parent report changed");
                var sources = Sources(root);
                var baseline = JObject.Parse(File.ReadAllText(Path.Combine(root, "docs/learning/friend-gallery-bedtime-mail-v1.json")));
                foreach (var p in ((JObject)baseline["source_sha256"]).Properties()
                    .Where(p => p.Name.Contains("/Runtime/")))
                    Require(sources.TryGetValue(p.Name, out var sha) && sha == (string)p.Value,
                        "Runtime differs from natural input: " + p.Name);
                var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root, "build/LovePlusContent/v1"), false);
                var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
                var mailCatalog = LovePlusFriendMailNativeCatalog.LoadFromResources();
                var runs = new JArray();
                foreach (var sample in proof["samples"])
                {
                    var girl = (int)sample["girl"];
                    var events = new JArray();
                    var boundaries = new JArray();
                    var continuation = new JArray();
                    var loaded = Load(sample["event"]);
                    var p = loaded.Progression;
                    var state = loaded.ScenarioState;
                    var story = loaded.StoryMode;
                    var session = Session(loaded);
                    var ev = session.CurrentExecutingEvent;
                    Require(ev != null && Hex(ev.Token) == (string)sample["event"]["token"],
                        "Save does not contain the selected root");
                    var writer = sample["original_script_path"]["writer"];
                    var earlyFlag = (uint)writer["flag"];
                    var consumedFlag = (uint)proof["contact_contract"]["qualification_flags"][girl];
                    Require(state.ReadBitFlag(earlyFlag) == 0 && state.ReadBitFlag(consumedFlag) == 0,
                        "Input already qualified");
                    var choices = sample["choice_plan"]["selected"].Values<int>().ToArray();
                    var answers = new JArray();
                    Save("before-script");
                    FriendModeHeadlessReplaySmokeTest.RunRoute(ev.Token, state, p, scan, catalog,
                        p.Calendar.Day, p.Calendar.DayPart, (index, count) =>
                        {
                            Require(index < choices.Length && choices[index] < count, "Choices diverged");
                            answers.Add(new JObject { ["index"] = index, ["count"] = count, ["selected"] = choices[index] });
                            return choices[index];
                        }, session.CreateCommandTalkSearch(), observeRuntime: runtime =>
                        {
                            runtime.ScriptCallStarted += (op, target) => events.Add(JObject.FromObject(new
                            {
                                kind = "call", target = op.token_hex, target_object = Hex(target.route.Key),
                                entry_selector = op.entry_selector, offsets = op.source_offsets
                            }));
                            runtime.NativeCommandStarted += c => Record("native-before", c);
                            runtime.NativeCommandExecuted += (c, result) => Record("native-after", c);
                            void Record(string kind, NativeCommandContext c)
                            {
                                if (c.Operation.function_id != 76) return;
                                events.Add(JObject.FromObject(new { kind, caller = Hex(runtime.CurrentScenarioObject.route.Key),
                                    offsets = c.Operation.source_offsets, arguments = c.Arguments,
                                    early = state.ReadBitFlag(earlyFlag), consumed = state.ReadBitFlag(consumedFlag) }));
                            }
                        });
                    Require(answers.Count == choices.Length, "Unconsumed dialogue inputs");
                    Require(state.ReadBitFlag(earlyFlag) == 1 && state.ReadBitFlag(consumedFlag) == 0,
                        "Qualification must be written in the script, not consumed there");
                    Require(InitialCount() == 0, "446 delivered before settlement");
                    Save("after-script");
                    session.CompleteScheduledEvent();
                    Save("after-script-completion");
                    if (story.Phase == LovePlusStoryModePhase.PresentingNormalResult)
                    {
                        session.SettleNormalResult();
                        Save("after-estimate-settlement");
                    }
                    Require(state.ReadBitFlag(consumedFlag) == 1 && InitialCount() == 1,
                        "Settlement did not consume qualification and deliver exactly one 446");
                    Require(!p.FriendMode.Communications.IsMailContactEnabled(girl), "Unread 446 opened contact");
                    var settled = Capture(loaded);
                    var resumed = Restore(settled);
                    var resumedSession = Session(resumed);
                    Require(Capture(resumed) == settled, "Restoring a settled save changed mail/state");
                    // Re-enter the actual settlement API only when the result is
                    // still on screen. It must be idempotent after a roundtrip.
                    if (resumed.StoryMode.Phase == LovePlusStoryModePhase.PresentingNormalResult)
                    {
                        resumedSession.SettleNormalResult();
                        Require(Capture(resumed) == settled, "Repeated settlement duplicated effects");
                    }
                    // Mail UI is reachable from the room, not the Estimate
                    // result panel. Finish today's remaining committed actions.
                    for (var step = 0; story.Phase != LovePlusStoryModePhase.DayComplete; step++)
                    {
                        Require(step < 20, "Could not return to room before reading");
                        StepSchedule();
                        Save("before-read-room-" + step);
                    }
                    Save("before-open-446");
                    var incoming = p.FriendMode.Communications.Mail.Single(m => m.GirlSelector == girl &&
                        m.NativeMailId == initialMailId);
                    Require(LovePlusFriendQuestMailResolver.OpenMail(p, state, incoming.Id, mailCatalog), "446 open failed");
                    Save("after-open-446");
                    Require(!p.FriendMode.Communications.IsMailContactEnabled(girl), "Read alone enabled contact");
                    var read = Capture(loaded);
                    Require(!LovePlusFriendQuestMailResolver.OpenMail(p, state, incoming.Id, mailCatalog), "Already-read mail opened twice");
                    Require(Capture(loaded) == read, "Repeated open duplicated effects");

                    // Independent legal reply to 446 while proactive contact is
                    // still locked. Main continuation deliberately does NOT reply.
                    var replying = Restore(read);
                    var replyOptions = LovePlusFriendModeMailReplyResolver.Options(
                        replying.Progression.FriendMode.Communications.Mail.Single(m => m.Id == incoming.Id), mailCatalog);
                    Require(replyOptions.Count > 0, "Initial letter has no native reply option");
                    var replyDate = replying.Progression.Calendar.OriginalDate;
                    var replyBefore = SaveLoaded("reply-446-before", replying);
                    var replyClock = new DateTime(replyDate.Year, replyDate.Month, replyDate.Day, 22, 0, 0);
                    LovePlusFriendModeMailReplyResolver.Send(replying.Progression, incoming.Id, replyOptions[0],
                        replying.ScenarioState, mailCatalog, originalLocalClock: replyClock);
                    var replyAfter = SaveLoaded("reply-446-after", replying);
                    var once = Capture(replying);
                    var duplicateRejected = false;
                    try
                    {
                        LovePlusFriendModeMailReplyResolver.Send(replying.Progression, incoming.Id, replyOptions[0],
                            replying.ScenarioState, mailCatalog, originalLocalClock: replyClock);
                    }
                    catch (InvalidOperationException) { duplicateRejected = true; }
                    Require(duplicateRejected && Capture(replying) == once, "Repeated reply mutated state");
                    var replyDelivered = new JArray();
                    for (var update = 1; update <= 150; update++)
                    {
                        foreach (var mail in replying.Progression.FriendMode.Communications.PendingMail.UpdateOwner(
                            replying.Progression, session.MailOwnerSlot, catalog: mailCatalog, state: replying.ScenarioState))
                            replyDelivered.Add(JObject.FromObject(new { update, id = mail.NativeMailId, parent = mail.ParentSequence }));
                        if (update == 17) replying = Restore(Capture(replying));
                    }
                    var replyEnd = SaveLoaded("reply-446-delivered", replying);
                    var replyBranch = new { template = replyOptions[0], beforeSend = replyBefore, afterSend = replyAfter,
                        end = replyEnd, delivered = replyDelivered, duplicate_rejected = duplicateRejected };

                    var startDay = p.Calendar.Day;
                    for (var step = 0; !p.FriendMode.Communications.IsMailContactEnabled(girl); step++)
                    {
                        Require(step < 40 && p.Calendar.Day <= startDay + 2, "Contact continuation budget exhausted");
                        StepSchedule();
                        Save("continuation-" + step);
                    }
                    void StepSchedule()
                    {
                        switch (story.Phase)
                        {
                            case LovePlusStoryModePhase.PresentingNormalResult:
                                session.SettleNormalResult();
                                session.AcknowledgeNormalResult();
                                break;
                            case LovePlusStoryModePhase.ReadyToExecute:
                                session.ExecuteNextSlot();
                                break;
                            case LovePlusStoryModePhase.ExecutingScenario:
                                var selected = session.CurrentExecutingEvent;
                                Require(selected != null, "Missing selected continuation event");
                                continuation.Add(JObject.FromObject(new { kind = "selected-root", day = p.Calendar.Day,
                                    slot = p.Calendar.DayPart, token = Hex(selected.Token), source = selected.StableEventId }));
                                FriendModeHeadlessReplaySmokeTest.RunRoute(selected.Token, state, p, scan, catalog,
                                    p.Calendar.Day, p.Calendar.DayPart, (index, count) => 0, session.CreateCommandTalkSearch());
                                session.CompleteScheduledEvent();
                                break;
                            case LovePlusStoryModePhase.DayComplete:
                                LovePlusFriendModeDayEndMailResolver.Consume(state, p);
                                session.SleepAndBuildNextDay();
                                break;
                            case LovePlusStoryModePhase.Planning:
                                foreach (var slot in story.CurrentDaySchedule.Slots)
                                {
                                    Require(slot.Candidates.Count > 0, "No offered continuation action");
                                    session.CommitCandidate(slot.Slot, 0);
                                    continuation.Add(JObject.FromObject(new { kind = "input", day = p.Calendar.Day, slot = slot.Slot,
                                        selected_index = 0, category = slot.Candidates[0].Action.Category }));
                                }
                                session.ConfirmSchedule();
                                break;
                            default: throw new InvalidOperationException("Unexpected mail continuation phase " + story.Phase);
                        }
                    }
                    var followup = p.FriendMode.Communications.Mail.Single(m => m.GirlSelector == girl &&
                        m.Direction == LovePlusFriendMailDirection.Incoming &&
                        m.NativeMailId == (int)proof["contact_contract"]["followup_mail"]);
                    Require(!followup.IsRead, "Reading 448 must not be necessary to enable contact");

                    for (var step = 0; story.Phase != LovePlusStoryModePhase.DayComplete; step++)
                    {
                        Require(step < 20, "Could not return to room for composing");
                        StepSchedule();
                        Save("before-compose-room-" + step);
                    }
                    Save("before-compose");
                    var enabled = Restore(Capture(loaded));
                    var ownerSlot = session.MailOwnerSlot;
                    Require(enabled.Progression.FriendMode.Communications.IsMailContactEnabled(girl), "Missing natural enabled contact");
                    var sendBranches = new JArray();
                    foreach (var hour in new[] { 8, 22 })
                    {
                        var sending = Restore(Capture(enabled));
                        var originalDate = sending.Progression.Calendar.OriginalDate;
                        var clock = new DateTime(originalDate.Year, originalDate.Month, originalDate.Day, hour, 0, 0);
                        var options = LovePlusFriendModeMailReplyResolver.ProactiveOptions(0);
                        Require(options.Count > 0, "No native compose option");
                        var beforeSend = SaveLoaded("send-" + hour + "-before", sending);
                        LovePlusFriendModeMailReplyResolver.SendProactive(sending.Progression, girl, options[0],
                            sending.ScenarioState, mailCatalog, originalLocalClock: clock);
                        var afterSend = SaveLoaded("send-" + hour + "-after", sending);
                        var pending = sending.Progression.FriendMode.Communications.PendingMail;
                        var queued = pending.Count;
                        var beforePause = Capture(sending);
                        for (var i = 0; i < 50; i++) pending.UpdateOwner(sending.Progression, ownerSlot, childPagePaused: true, catalog: mailCatalog);
                        for (var i = 0; i < 50; i++) pending.UpdateOwner(sending.Progression, ownerSlot, closed: true, catalog: mailCatalog);
                        Require(Capture(sending) == beforePause, "Paused/closed mail owner advanced");
                        var uninterrupted = Restore(beforePause);
                        var interrupted = Restore(beforePause);
                        var delivered = new JArray();
                        for (var update = 1; update <= 150; update++)
                        {
                            foreach (var mail in uninterrupted.Progression.FriendMode.Communications.PendingMail.UpdateOwner(
                                uninterrupted.Progression, ownerSlot, catalog: mailCatalog, state: uninterrupted.ScenarioState))
                                delivered.Add(JObject.FromObject(new { update, id = mail.NativeMailId, parent = mail.ParentSequence }));
                            interrupted.Progression.FriendMode.Communications.PendingMail.UpdateOwner(interrupted.Progression, ownerSlot, catalog: mailCatalog, state: interrupted.ScenarioState);
                            if (update == 17 || update == 99) interrupted = Restore(Capture(interrupted));
                            Require(Capture(uninterrupted) == Capture(interrupted), "Save/resume changed delivery at update " + update);
                        }
                        Require(uninterrupted.Progression.FriendMode.Communications.PendingMail.Count == 0, "Reply countdown did not finish");
                        var end = SaveLoaded("send-" + hour + "-delivered", uninterrupted);
                        sendBranches.Add(JObject.FromObject(new { hour, template = options[0], queued, beforeSend, afterSend, end, delivered,
                            save_resume_updates = new[] { 17, 99 }, paused_updates = 50, closed_updates = 50 }));
                    }
                    runs.Add(JObject.FromObject(new { girl, source = sample["event"], early_flag = earlyFlag, consumed_flag = consumedFlag,
                        choices = answers, events, boundaries, continuation, replyBranch,
                        send_source = "before-compose", sendBranches }));
                    Debug.Log("LOVEPLUS_FRIEND_MAIL_BOUNDARY_GIRL_OK " + girl);

                    int InitialCount() => p.FriendMode.Communications.Mail.Count(m => m.GirlSelector == girl &&
                        m.Direction == LovePlusFriendMailDirection.Incoming && m.NativeMailId == initialMailId);
                    void Save(string label)
                    {
                        var file = SaveLoaded(label, loaded);
                        boundaries.Add(JObject.FromObject(new { label, file, phase = story.Phase.ToString(),
                            day = p.Calendar.Day, slot = p.Calendar.DayPart, owner_slot = session.MailOwnerSlot,
                            early = state.ReadBitFlag(earlyFlag), consumed = state.ReadBitFlag(consumedFlag),
                            initial_count = InitialCount(), enabled = p.FriendMode.Communications.IsMailContactEnabled(girl) }));
                    }
                    object SaveLoaded(string label, LovePlusLoadedSave value)
                    {
                        var name = "girl-" + girl + "-" + label + ".json";
                        var path = Path.Combine(output, name);
                        Require(!File.Exists(path), "Duplicate boundary: " + name);
                        var saved = Capture(value);
                        Require(Capture(Restore(saved)) == saved, "Save roundtrip differs: " + label);
                        File.WriteAllText(path, saved);
                        return new { snapshot = name, sha256 = Hash(path) };
                    }
                    LovePlusLoadedSave Load(JToken record)
                    {
                        var path = Path.Combine(Path.GetDirectoryName(parentPath), (string)record["snapshot"]);
                        Require(Hash(path) == (string)record["snapshot_sha256"], "Input save changed");
                        return Restore(File.ReadAllText(path));
                    }
                }
                var finalSources = Sources(root);
                Require(JToken.DeepEquals(JObject.FromObject(sources), JObject.FromObject(finalSources)), "Sources changed during run");
                File.WriteAllText(Path.Combine(output, "report.json"), JObject.FromObject(new { completed = runs.Count == 3,
                    qualification_proof_sha256 = Hash(proofPath), source_sha256 = sources, final_source_sha256 = finalSources, runs }).ToString());
                Debug.Log("LOVEPLUS_FRIEND_MAIL_BOUNDARIES_OK girls=3");
                EditorApplication.Exit(0);
            }
            catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }

        private static LovePlusLoadedSave Restore(string json) => LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(json));
        private static string Capture(LovePlusLoadedSave s) => LovePlusSaveCodec.Serialize(
            LovePlusSaveCodec.Capture(s.Progression, s.ScenarioState, 1, DateTimeOffset.UnixEpoch, s.StoryMode));
        private static LovePlusStoryModeSession Session(LovePlusLoadedSave s) => new LovePlusStoryModeSession(s.Progression,
            s.ScenarioState, s.StoryMode, LovePlusStoryModeDemoContent.Create(),
            new LovePlusFriendScheduleEventResolver(LovePlusFriendConditionDatabase.LoadFromResources()));
        private static string Hex(ulong token) => "0x" + token.ToString("x16");
        private static void Require(bool condition, string reason) { if (!condition) throw new InvalidOperationException(reason); }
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
