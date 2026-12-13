using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using LovePlus.Content;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    // Bounded post-offer component search, not a full new-game simulator.
    // Original QDAT/STAT/script/mail owners decide effects and eligibility.
    // Frontier size, date seeds and search ranking are TEST budgets only.
    public static class FriendQuestSlotSearchSmokeTest
    {
        private const int FrontierLimit = 64;

        [Serializable]
        public sealed class Step
        {
            public string kind;
            public int day;
            public int slot;
            public string token;
            public int[] choices;
            public string incoming;
            public int reply;
            public int girl;
            public int metadata;
            public int query_metadata;
            public byte type;
            public byte subtype;
            public string source;
        }

        private sealed class Branch
        {
            public LovePlusSaveDocument Saved;
            public List<Step> Path;
        }

        [Serializable]
        public sealed class Report
        {
            public int quest;
            public string status = "bounded-search-unresolved";
            public int generated;
            public int deduplicated;
            public int pruned;
            public int failures;
            public int slots;
            public bool replay_verified;
            public bool mail_operations;
            public string initial_date;
            public List<Step> path;
        }

        public static void RunFocusedFromCommandLine() => Run(new[]
        {
            LovePlusFriendQuestNativeTable.MailMorningQuest,
            LovePlusFriendQuestNativeTable.MailSequenceQuest,
            LovePlusFriendQuestNativeTable.MailEveningQuest
        }, true);

        public static void RunFromCommandLine() => Run(null, true);

        public static void RunWithoutMailFromCommandLine() => Run(new[]
        {
            LovePlusFriendQuestNativeTable.MailMorningQuest,
            LovePlusFriendQuestNativeTable.MailSequenceQuest,
            LovePlusFriendQuestNativeTable.MailEveningQuest
        }, false);

        private static void Run(int[] selected, bool mailOperations)
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root, "build", "LovePlusContent", "v1"), false);
            Require(scan.Status == LovePlusContentScanStatus.Available, "Original content unavailable");
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            var contract = JObject.Parse(File.ReadAllText(Path.Combine(root, "docs", "learning", "friend-quest-table-v1.json")));
            var resolver = new LovePlusFriendScheduleEventResolver(LovePlusFriendConditionDatabase.LoadFromResources());
            var mailCatalog = LovePlusFriendMailNativeCatalog.LoadFromResources();
            var reports = new List<Report>();
            foreach (var row in contract["friend_rows"])
            {
                var id = (int)row["quest_id"];
                if (selected != null && !selected.Contains(id)) continue;
                var owner = contract["quest_condition_routes"].Single(value => (int)value["quest_id"] == id);
                var offer = owner["routes"].Single(value => ((string)value["query"]).EndsWith(
                    "_friend_part_quest_noicon", StringComparison.Ordinal));
                var token = ulong.Parse(((string)offer["token"]).Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                var loaded = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, token);
                var girl = loaded.Entry.id == "script/t971" ? 0 : loaded.Entry.id == "script/k971" ? 1 : 2;
                var report = new Report { quest = id, mail_operations = mailOperations };
                Debug.Log($"LOVEPLUS_QUEST_SLOT_SEARCH_BEGIN quest={id} mail={mailOperations}");
                using (var session = new LovePlusScenarioPlayerSession(loaded))
                {
                    // Seven real weekday starts, no artificial dayKind override.
                    for (var start = 0; start < 7 && report.status != "completed"; start++)
                    {
                        var date = new DateTime(2012, 4, 1).AddDays(start);
                        var p = new LovePlusProgressionState(originalDate: new LovePlusOriginalCalendarDate(
                            date.Year, date.Month, date.Day, "quest-slot-component-search"));
                        p.Relationship((uint)girl).SetNativeCandidateScores(20, 0);
                        var state = new ScenarioGameState(231);
                        FriendOriginalComponentFixture.Introduce(state, girl);
                        var initial = Capture(p, state);
                        report.initial_date = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                        var offerStep = ScriptStep(token, girl, 0, "friend-condition:noicon:" + id + ":2", 0, 0);
                        var frontier = ScriptBranches(new Branch { Saved = initial, Path = new List<Step>() },
                            offerStep, session, loaded).Where(value =>
                            LovePlusFriendQuestState.IsActive(ScenarioGameState.FromSnapshot(value.Saved.scenario_state), id) ||
                            LovePlusFriendQuestState.IsFinished(ScenarioGameState.FromSnapshot(value.Saved.scenario_state), id)).ToList();
                        for (var day = 0; day <= (int)row["days"] + 8 && frontier.Count != 0; day++)
                        {
                            for (var slot = 0; slot <= 4 && frontier.Count != 0; slot++)
                            {
                                var next = new List<Branch>();
                                foreach (var parent in frontier)
                                {
                                    var observed = Apply(parent, new Step { kind = "owner", day = day, slot = slot }, mailCatalog);
                                    if (CheckTerminal(observed, report, initial, session, loaded, mailCatalog)) break;
                                    foreach (var mailBranch in MailBranches(observed, slot, mailOperations, report, mailCatalog))
                                    {
                                        if (CheckTerminal(mailBranch, report, initial, session, loaded, mailCatalog)) break;
                                        var restored = LovePlusSaveCodec.Restore(mailBranch.Saved);
                                        // Choosing no quest candidate preserves a wait branch. It is
                                        // a component fixture, not simulated ability settlement.
                                        next.Add(mailBranch);
                                        if (slot == 4) continue;
                                        foreach (var metadata in new[] { -1, 0, 1, 2 })
                                        {
                                            var candidate = resolver.ResolvePartQuest(restored.Progression, restored.ScenarioState,
                                                new LovePlusPlayerAbilityState(restored.ScenarioState),
                                                LovePlusFriendModeDayKindResolver.Resolve(restored.Progression.Calendar), slot, metadata);
                                            if (candidate == null || (candidate.EventState.Token & ~0xfffful) != (token & ~0xfffful)) continue;
                                            var action = ScriptStep(candidate.EventState.Token, candidate.EventState.HeroineIndex,
                                                candidate.EventState.Subtype, candidate.EventState.StableEventId, day, slot,
                                                candidate.EventState.Type, candidate.EventState.MetadataIndex);
                                            action.query_metadata = metadata;
                                            foreach (var branch in ScriptBranches(mailBranch, action, session, loaded))
                                            {
                                                if (CheckTerminal(branch, report, initial, session, loaded, mailCatalog)) break;
                                                next.Add(branch);
                                            }
                                            if (report.status == "completed") break;
                                        }
                                        if (report.status == "completed") break;
                                    }
                                    if (report.status == "completed") break;
                                }
                                report.slots++;
                                if (report.status == "completed") break;
                                frontier = Prune(next, report);
                            }
                            if (report.status == "completed") break;
                            frontier = frontier.Select(value => Apply(value, new Step { kind = "day", day = day, slot = 4 }, mailCatalog)).ToList();
                        }
                    }
                }
                reports.Add(report);
                Debug.Log($"LOVEPLUS_QUEST_SLOT_SEARCH_RESULT quest={id} status={report.status} replay={report.replay_verified} pruned={report.pruned} failures={report.failures}");
                var output = Path.Combine(root, "build", "friend-quest-slot-search");
                Directory.CreateDirectory(output);
                File.WriteAllText(Path.Combine(output, mailOperations ? "with-mail.json" : "without-mail.json"),
                    JsonConvert.SerializeObject(reports, Formatting.Indented));
            }
            if (selected != null)
                Require(reports.Count == selected.Length && reports.All(value => mailOperations
                    ? value.status == "completed" && value.replay_verified : value.status != "completed"),
                    "Mail-only quest differential did not match original producer/reply chains");
            else
                Require(reports.Count == 45 && reports.Count(value => value.status == "completed") >= 43,
                    "Unified component search did not retain the 43 proven completion paths; inspect bounds/report");
            Debug.Log("LOVEPLUS_QUEST_SLOT_SEARCH_OK completed=" + reports.Count(value => value.status == "completed"));
        }

        private static List<Branch> MailBranches(Branch initial, int slot, bool enabled,
            Report report, LovePlusFriendMailNativeCatalog catalog)
        {
            var frontier = new List<Branch> { initial };
            // Search policy: interactions at the two home boundaries only.
            // Do not reply from a hidden UI during an action's slot transition.
            if (!enabled || (slot != 0 && slot != 4)) return frontier;
            var initialMail = LovePlusSaveCodec.Restore(initial.Saved).Progression.FriendMode.Communications.Mail
                .Where(value => value.Direction == LovePlusFriendMailDirection.Incoming).Select(value => value.Id).ToArray();
            foreach (var id in initialMail)
            {
                var next = new List<Branch>();
                foreach (var parent in frontier)
                {
                    next.Add(parent); // Leave unread/unanswered is a real branch.
                    var restored = LovePlusSaveCodec.Restore(parent.Saved);
                    var mail = restored.Progression.FriendMode.Communications.Mail.Single(value => value.Id == id);
                    if (!mail.IsRead) next.Add(Apply(parent, new Step { kind = "open", day = restored.Progression.Calendar.Day, slot = slot, incoming = id }, catalog));
                    foreach (var reply in LovePlusFriendModeMailReplyResolver.Options(mail, catalog))
                        next.Add(Apply(parent, new Step { kind = "reply", day = restored.Progression.Calendar.Day, slot = slot, incoming = id, reply = reply }, catalog));
                }
                frontier = Prune(next, report);
            }
            return frontier;
        }

        private static List<Branch> Prune(IEnumerable<Branch> values, Report report)
        {
            var all = values.ToList();
            report.generated += all.Count;
            var unique = all.GroupBy(value => Key(value.Saved)).Select(group => group.First()).ToList();
            report.deduplicated += all.Count - unique.Count;
            var eligible = unique.Select(value => new { Branch = value, State = ScenarioGameState.FromSnapshot(value.Saved.scenario_state) })
                .Where(value => !LovePlusFriendQuestState.IsFailed(value.State, report.quest)).ToList();
            report.pruned += Math.Max(0, eligible.Count - FrontierLimit);
            return eligible
                .OrderByDescending(value => value.State.SnapshotU8Flags().Sum(pair => (long)pair.Value))
                .ThenByDescending(value => LovePlusFriendQuestState.ReadActionCount(value.State, report.quest))
                .ThenByDescending(value => value.State.SnapshotBitFlags().Count(pair => pair.Value != 0))
                .Take(FrontierLimit).Select(value => value.Branch).ToList();
        }

        private static IEnumerable<Branch> ScriptBranches(Branch parent, Step step,
            LovePlusScenarioPlayerSession session, LovePlusLoadedScenario loaded)
        {
            var restored = LovePlusSaveCodec.Restore(parent.Saved);
            var ev = Event(step);
            LovePlusFriendScheduleEventResolver.PrepareForExecution(ev, restored.ScenarioState, restored.Progression.Calendar.Day);
            foreach (var choice in FriendQuestOriginalScriptSmokeTest.RunChoiceBranchesWithPaths(
                         Capture(restored.Progression, restored.ScenarioState), session, loaded, (int)(ev.Token & 0xfffful)))
            {
                LovePlusFriendScheduleEventResolver.RecordSuccessfulCompletion(ev, choice.Save.ScenarioState);
                var actual = ScriptStep(ev.Token, step.girl, step.subtype, step.source, step.day, step.slot, step.type, step.metadata);
                actual.choices = choice.Choices;
                actual.query_metadata = step.query_metadata;
                yield return Append(parent, actual, choice.Save);
            }
        }

        private static bool CheckTerminal(Branch branch, Report report, LovePlusSaveDocument initial,
            LovePlusScenarioPlayerSession session, LovePlusLoadedScenario loaded, LovePlusFriendMailNativeCatalog catalog)
        {
            var state = ScenarioGameState.FromSnapshot(branch.Saved.scenario_state);
            if (LovePlusFriendQuestState.IsFailed(state, report.quest)) report.failures++;
            if (!LovePlusFriendQuestState.IsFinished(state, report.quest)) return false;
            var replay = new Branch { Saved = initial, Path = new List<Step>() };
            foreach (var step in branch.Path)
            {
                if (step.kind != "script") { replay = Apply(replay, step, catalog); continue; }
                var restored = LovePlusSaveCodec.Restore(replay.Saved);
                var ev = Event(step);
                if (replay.Path.Count != 0)
                {
                    // Re-query eligibility as well as replaying the script.
                    // The initial offer is the explicit component-test boundary.
                    var query = LovePlusSaveCodec.Restore(replay.Saved);
                    var resolver = new LovePlusFriendScheduleEventResolver(LovePlusFriendConditionDatabase.LoadFromResources());
                    var candidate = resolver.ResolvePartQuest(query.Progression, query.ScenarioState,
                        new LovePlusPlayerAbilityState(query.ScenarioState),
                        LovePlusFriendModeDayKindResolver.Resolve(query.Progression.Calendar),
                        step.slot, step.query_metadata)?.EventState;
                    Require(candidate != null && candidate.Token == ev.Token &&
                        candidate.Type == ev.Type && candidate.Subtype == ev.Subtype &&
                        candidate.HeroineIndex == ev.HeroineIndex && candidate.MetadataIndex == ev.MetadataIndex &&
                        candidate.StableEventId == ev.StableEventId,
                        "Recorded quest candidate no longer satisfies its original conditions");
                }
                LovePlusFriendScheduleEventResolver.PrepareForExecution(ev, restored.ScenarioState, restored.Progression.Calendar.Day);
                var cursor = 0;
                FriendQuestOriginalScriptSmokeTest.RunEntry(restored.ScenarioState, session, loaded, (int)(ev.Token & 0xfffful), 0,
                    restored.Progression, count =>
                    {
                        Require(cursor < step.choices.Length && step.choices[cursor] < count, "Recorded script choice disappeared");
                        return step.choices[cursor++];
                    });
                Require(cursor == step.choices.Length, "Recorded script choice count changed");
                LovePlusFriendScheduleEventResolver.RecordSuccessfulCompletion(ev, restored.ScenarioState);
                replay = Append(replay, step, restored);
            }
            Require(Key(replay.Saved) == Key(branch.Saved), "Discovered quest path did not replay identical full state");
            report.status = "completed";
            report.path = branch.Path;
            report.replay_verified = true;
            return true;
        }

        private static Branch Apply(Branch parent, Step step, LovePlusFriendMailNativeCatalog catalog)
        {
            var restored = LovePlusSaveCodec.Restore(parent.Saved);
            var p = restored.Progression;
            var state = restored.ScenarioState;
            Require(p.Calendar.Day == step.day, "Search path calendar diverged");
            switch (step.kind)
            {
                case "owner":
                    if (step.slot > 0 && step.slot < 4) p.Calendar.AdvanceDayPart();
                    LovePlusFriendQuestMailResolver.ObserveOwnerSlot(p, state, step.slot, catalog);
                    break;
                case "day":
                    p.Calendar.AdvanceDay();
                    LovePlusFriendQuestState.ApplyOriginalDayAdvance(state, p.Calendar.Day);
                    break;
                case "open":
                    LovePlusFriendQuestMailResolver.OpenMail(p, state, step.incoming, catalog);
                    break;
                case "reply":
                    LovePlusFriendModeMailReplyResolver.Send(p, step.incoming, step.reply, state, catalog);
                    break;
                default: throw new InvalidOperationException("Unknown search step: " + step.kind);
            }
            return Append(parent, step, restored);
        }

        private static Branch Append(Branch parent, Step step, LovePlusLoadedSave result) => new Branch
        {
            Saved = Capture(result.Progression, result.ScenarioState),
            Path = parent.Path.Concat(new[] { step }).ToList()
        };

        private static Step ScriptStep(ulong token, int girl, byte subtype, string source, int day, int slot,
            byte type = 3, int metadata = -1) =>
            new Step { kind = "script", token = token.ToString("x16"), girl = girl, subtype = subtype, source = source,
                day = day, slot = slot, type = type, metadata = metadata };

        private static LovePlusEventState Event(Step step) => new LovePlusEventState(step.type, step.subtype,
            ulong.Parse(step.token, NumberStyles.HexNumber, CultureInfo.InvariantCulture), step.girl, step.metadata, step.source);

        private static LovePlusSaveDocument Capture(LovePlusProgressionState p, ScenarioGameState s) =>
            LovePlusSaveCodec.Capture(p, s, 1, DateTimeOffset.UnixEpoch);

        private static string Key(LovePlusSaveDocument saved) => JsonConvert.SerializeObject(saved, Formatting.None);

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
