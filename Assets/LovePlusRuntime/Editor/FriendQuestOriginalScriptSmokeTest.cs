using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using LovePlus.Content;
using LovePlus.Demo;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    // Executes original t971/object16, not a synthetic ToDo transition.
    public static class FriendQuestOriginalScriptSmokeTest
    {
        private const ulong Quest120Entry2 = 0x1403cb04b0000002ul;

        public static void RunBranchIsolationFromCommandLine()
        {
            var repository = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var scan = LovePlusExternalContentScanner.Scan(Path.Combine(repository, "build", "LovePlusContent", "v1"), false);
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            var loaded = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, Quest120Entry2);
            using (var session = new LovePlusScenarioPlayerSession(loaded))
            {
                var progression = new LovePlusProgressionState();
                var state = new ScenarioGameState(231);
                state.WriteGlobal(33, 120);
                LovePlusFriendQuestState.Activate(state, 120);
                var mail = progression.FriendMode.Communications.ReceiveNative(0, 1784, 0, 0);
                var initial = CaptureSearchBranch(progression, state);
                var original = LovePlusSaveCodec.Serialize(initial);
                // Actual original t971/object16 result entry, including native
                // 87/295 effects. The expected value already has native/script
                // evidence in RunFromCommandLine; it is not a game rule here.
                var result = RunChoiceBranches(initial, session, loaded, 3).Single();
                Require(result.Progression.Relationship(0).Feeling == 143,
                    "quest branch lost original result's relationship writeback");
                Require(LovePlusFriendQuestState.IsFinished(result.ScenarioState, 120),
                    "quest branch lost original result's scenario writeback");
                Require(LovePlusSaveCodec.Serialize(initial) == original,
                    "executing a choice branch mutated its saved parent");
                result.Progression.FriendMode.Communications.MarkRead(mail.Id);
                result.Progression.Relationship(0).SetTokimeki(250);
                result.ScenarioState.WriteGlobal(31, 99);
                var sibling = RunChoiceBranches(initial, session, loaded, 3).Single();
                Require(!sibling.Progression.FriendMode.Communications.Mail.Single().IsRead &&
                        sibling.Progression.Relationship(0).Feeling == 143 &&
                        sibling.ScenarioState.ReadGlobal(31) != 99,
                    "mailbox, relationship or scenario state leaked between sibling branches");
                var repeated = RunChoiceBranches(initial, session, loaded, 3).Single();
                Require(LovePlusSaveCodec.Serialize(CaptureSearchBranch(sibling.Progression, sibling.ScenarioState)) ==
                        LovePlusSaveCodec.Serialize(CaptureSearchBranch(repeated.Progression, repeated.ScenarioState)),
                    "identical parent/choice replay must be deterministic");
                var distinct = new List<LovePlusSaveDocument>();
                var keys = new HashSet<string>(StringComparer.Ordinal);
                AddDistinctState(distinct, keys, CaptureSearchBranch(sibling.Progression, sibling.ScenarioState));
                repeated.Progression.FriendMode.Communications.MarkRead(mail.Id);
                AddDistinctState(distinct, keys, CaptureSearchBranch(repeated.Progression, repeated.ScenarioState));
                Require(distinct.Count == 2,
                    "equal scenario flags with different mail state must remain distinct search branches");
                AddDistinctState(distinct, keys, CaptureSearchBranch(repeated.Progression, repeated.ScenarioState));
                Require(distinct.Count == 2, "identical complete branches must still deduplicate");
            }
            Debug.Log("LOVEPLUS_FRIEND_QUEST_BRANCH_ISOLATION_OK");
        }

        private static LovePlusSaveDocument CaptureSearchBranch(
            LovePlusProgressionState progression, ScenarioGameState state) =>
            LovePlusSaveCodec.Capture(progression, state, 1, DateTimeOffset.UnixEpoch);

        private static IEnumerable<LovePlusLoadedSave> RunChoiceBranches(
            LovePlusSaveDocument initial, LovePlusScenarioPlayerSession session,
            LovePlusLoadedScenario loaded, int selector)
        {
            return RunChoiceBranchesWithPaths(initial, session, loaded, selector).Select(value => value.Save);
        }

        internal static IEnumerable<(LovePlusLoadedSave Save, int[] Choices)> RunChoiceBranchesWithPaths(
            LovePlusSaveDocument initial, LovePlusScenarioPlayerSession session,
            LovePlusLoadedScenario loaded, int selector)
        {
            return ExploreChoiceBranches(loaded, selector, choose =>
            {
                // Restore on EVERY prefix attempt, including suspended partial
                // attempts. Mail, relationships, native flags and RNG belong to
                // this branch, not the outer search or a previous choice.
                var restored = LovePlusSaveCodec.Restore(initial);
                var choices = new List<int>();
                RunEntry(restored.ScenarioState, session, loaded, selector, 0,
                    restored.Progression, count =>
                    {
                        var selected = choose(count);
                        choices.Add(selected);
                        return selected;
                    });
                return (restored, choices.ToArray());
            });
        }

        [MenuItem("LovePlus/Verify Friend ToDo Original Script")]
        public static void RunFromMenu()
        {
            RunFromCommandLine();
            EditorUtility.DisplayDialog("LovePlus", "Original Friend ToDo script passed.", "OK");
        }

        public static void RunFromCommandLine()
        {
            RunBranchIsolationFromCommandLine();
            VerifyNativeQuestRecordLifecycle();
            VerifyNativeQuestOwnerCleanup();
            VerifyOriginalDayAdvanceQuestExpiry();
            var repository = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var scan = LovePlusExternalContentScanner.Scan(
                Path.Combine(repository, "build", "LovePlusContent", "v1"), false);
            Require(scan.Status == LovePlusContentScanStatus.Available, "content scan");
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            var loaded = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, Quest120Entry2);
            Require(loaded.Entry.id == "script/t971" && loaded.ScenarioObject.index == 16,
                "code.bin condition route must resolve original t971/object16");

            using (var session = new LovePlusScenarioPlayerSession(loaded))
            {
                var state = new ScenarioGameState();
                state.WriteGlobal(33, 120);
                state.WriteGlobal(0, 1);
                var acceptanceEvent = new LovePlusEventState(
                    3, 0, Quest120Entry2, 0, -1,
                    "friend-condition:noicon:120:0");
                LovePlusFriendScheduleEventResolver.PrepareForExecution(
                    acceptanceEvent, state, 7);
                Require(!LovePlusFriendQuestState.TryGetNativeDeadlineDifference(
                        state, 120, 7, out _),
                    "quest proposal must not arrange deadline before native questStart");
                var runtime = RunEntry(state, session, loaded, 2, 0);
                LovePlusFriendScheduleEventResolver.RecordSuccessfulCompletion(
                    acceptanceEvent, state);
                Require(runtime.Status == ScenarioRuntimeStatus.Completed &&
                        LovePlusFriendQuestState.IsActive(state, 120) &&
                        LovePlusFriendQuestState.ReadActionCount(state, 120) == 0 &&
                        LovePlusFriendQuestState.TryGetNativeDeadlineDifference(
                            state, 120, 7, out var daysLeft) && daysLeft == 4,
                    "original entry 2 acceptance must start quest without counting an action");

                var beforeTokimeki = state.ReadNativeValue(NativeKey(295, 0));
                var beforeFeeling = state.ReadNativeValue(
                    NativeKey(87, 0),
                    LovePlusFriendModeNativeRules.InitialGirlFeeling);
                runtime = RunEntry(state, session, loaded, 3, 0);
                Require(runtime.Status == ScenarioRuntimeStatus.Completed &&
                        LovePlusFriendQuestState.IsFinished(state, 120) &&
                        state.ReadBitFlag(0x01000036u) == 1 &&
                        state.ReadBitFlag(0x01000033u) == 0 &&
                        state.ReadBitFlag(0x01000034u) == 0 &&
                        state.ReadNativeValue(NativeKey(295, 0)) - beforeTokimeki == 8 &&
                        state.ReadNativeValue(NativeKey(87, 0)) - beforeFeeling == 15,
                    "original entry 3 must grant script rewards and run questFinish owner cleanup");

                state = new ScenarioGameState();
                state.WriteGlobal(33, 120);
                state.WriteGlobal(0, 0);
                var refusalEvent = new LovePlusEventState(
                    3, 0, Quest120Entry2, 0, -1,
                    "friend-condition:noicon:120:0");
                LovePlusFriendScheduleEventResolver.PrepareForExecution(
                    refusalEvent, state, 0);
                runtime = RunEntry(state, session, loaded, 2, 1);
                LovePlusFriendScheduleEventResolver.RecordSuccessfulCompletion(
                    refusalEvent, state);
                Require(runtime.Status == ScenarioRuntimeStatus.Completed &&
                        LovePlusFriendQuestState.IsCancelled(state, 120) &&
                        !LovePlusFriendQuestState.IsActive(state, 120) &&
                        !LovePlusFriendQuestState.TryGetNativeDeadlineDifference(
                            state, 120, 0, out _),
                    "scheduled original entry 2 refusal must stay cancelled");

                for (var count = 0; count < 3; count++)
                {
                    state = new ScenarioGameState();
                    state.WriteGlobal(33, 120);
                    state.WriteNativeValue(
                        LovePlusFriendQuestState.ActionCountKey(120),
                        checked((uint)count));
                    LovePlusFriendQuestState.Activate(state, 120);
                    runtime = RunEntry(state, session, loaded, 4, 0);
                    Require(runtime.Status == ScenarioRuntimeStatus.Completed &&
                            LovePlusFriendQuestState.IsFailed(state, 120) &&
                            state.ReadNativeValue(NativeKey(295, 0)) == 4 &&
                            unchecked((int)state.ReadNativeValue(NativeKey(87, 0))) ==
                                (count == 0 ? 108 : count == 1 ? 118 : 123),
                        "original entry 4 count-dependent failure rewards differ at " + count);
                }

                state = new ScenarioGameState();
                state.WriteGlobal(33, 120);
                LovePlusFriendQuestState.Activate(state, 120);
                var progression = new LovePlusProgressionState();
                runtime = RunEntry(state, session, loaded, 3, 0, progression);
                Require(runtime.Status == ScenarioRuntimeStatus.Completed &&
                        progression.Relationship(0).Feeling == 143,
                    "real t971 completion must update Friend relationship Feeling by native table delta");

                VerifyQuest120CandidateAfterAction(session, loaded);
            }

            VerifyAllFriendQuestAcceptanceRoutes(repository, scan, catalog);
            VerifyOriginalMailQuestChains(repository, scan, catalog);
            VerifyNaturalOfferToResultSearch(repository, scan, catalog);

            Debug.Log("LOVEPLUS_FRIEND_QUEST_ORIGINAL_SCRIPT_OK");
        }

        public static void VerifyNativeQuestRecordLifecycle()
        {
            var repository = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var contract = JObject.Parse(File.ReadAllText(Path.Combine(repository,
                "docs", "learning", "friend-quest-table-v1.json")))["record_state"];
            // Python executes these same tables/inputs against actual ARM queries.
            var modes = contract["qdat_modes"].Values<int>().ToArray();
            var groups = contract["arrangement_groups"]
                .Select(value => value["ids"].Values<int>().ToArray()).ToArray();
            for (var questId = 0; questId < modes.Length; questId++)
            {
                var mode = modes[questId] & 15;
                var group = mode >= 1 && mode <= groups.Length ? groups[mode - 1] : null;
                foreach (var bits in new uint[] { 0, 1, 2, 3, 4, 5, 6, 7, 0x8000, 0x8005 })
                {
                    foreach (var blocker in new[] { -1, group == null ? -1 : group.Last() })
                    {
                        var record = new ScenarioGameState();
                        record.WriteNativeValue(0xa5f20000u + (uint)questId, bits);
                        record.WriteNativeValue(0xa5f26000u + (uint)questId, 1);
                        if (blocker >= 0)
                        {
                            record.WriteNativeValue(0xa5f20000u + (uint)blocker, 5);
                            record.WriteNativeValue(0xa5f26000u + (uint)blocker, 1);
                        }
                        Require(LovePlusFriendQuestState.IsEligibleForArrangement(record, questId) ==
                                (group != null && (bits & 7) == 0 && blocker < 0),
                            "selector 241 ARM parity: " + questId + "/" + bits + "/" + blocker);
                    }
                    foreach (var set in contract["active_sets"])
                    {
                        var record = new ScenarioGameState();
                        record.WriteNativeValue(0xa5f20000u + (uint)questId, bits);
                        record.WriteNativeValue(0xa5f26000u + (uint)questId, 1);
                        Require(LovePlusFriendQuestState.AnyActive(record, (int)set["query"]) ==
                                (set["ids"].Values<int>().Contains(questId) && (bits & 1) != 0),
                            "selector 243 ARM parity: " + questId + "/" + bits);
                    }
                }
            }
            // Execute the same state space as the code.bin ARM oracle tests.
            foreach (var bits in new uint[] { 0, 1, 2, 3, 4, 5, 6, 7, 0x8000, 0x8005 })
            {
                foreach (var native in new[] { 576, 577, 578, 598 })
                {
                    var record = new ScenarioGameState();
                    record.WriteNativeValue(0xa5f20000u + 120, bits);
                    record.WriteNativeValue(0xa5f26000u + 120, 1);
                    record.WriteNativeValue(LovePlusFriendQuestState.ActionCountKey(120), 9);
                    LovePlusFriendQuestState.Arrange(record, 120, 1);
                    LovePlusFriendQuestState.StageArrangementDay(record, 120, 9);
                    switch (native)
                    {
                        case 576: LovePlusFriendQuestState.StartFromScenario(record, 120); break;
                        case 577: LovePlusFriendQuestState.CompleteFromScenario(record, 120); break;
                        case 578: LovePlusFriendQuestState.FailFromScenario(record, 120); break;
                        case 598: LovePlusFriendQuestState.CancelFromScenario(record, 120); break;
                    }
                    var expected = native == 576 ? bits | 1u : native == 598 ? bits | 4u :
                        (bits & 1) == 0 ? bits : (bits & ~1u) | (native == 577 ? 2u : 0u);
                    record = ScenarioGameState.FromSnapshot(record.CaptureSnapshot());
                    Require(LovePlusFriendQuestState.ReadRecordBits(record, 120) == expected &&
                            LovePlusFriendQuestState.IsActive(record, 120) == ((expected & 1) != 0) &&
                            LovePlusFriendQuestState.IsFinished(record, 120) == ((expected & 2) != 0) &&
                            LovePlusFriendQuestState.IsCancelled(record, 120) == ((expected & 4) != 0) &&
                            LovePlusFriendQuestState.ReadActionCount(record, 120) == 9,
                        "native record bit/count roundtrip mismatch: " + native + "/" + bits);
                    Require(LovePlusFriendQuestState.TryGetNativeDeadlineDifference(
                                record, 120, 1, out var difference) &&
                            difference == (native == 576 && (bits & 1) == 0 ? 12 : 4),
                        "native start guard/date write mismatch: " + native + "/" + bits);
                }
            }

            var state = new ScenarioGameState();
            LovePlusFriendQuestState.StageArrangementDay(state, 120, 9);
            LovePlusFriendQuestState.StartFromScenario(state, 120);
            LovePlusFriendQuestState.CancelFromScenario(state, 120);
            // Original FUN_003c567c sets bit 2 without clearing bit 0 or dates.
            Require(state.ReadNativeValue(0xa5f20000u + 120) == 5 &&
                    LovePlusFriendQuestState.IsActive(state, 120) &&
                    LovePlusFriendQuestState.TryGetNativeDeadlineDifference(
                        state, 120, 9, out var remaining) && remaining == 4,
                "native questCancel must retain active bit and original deadline");
            Require(!LovePlusFriendQuestState.IsEligibleForArrangement(state, 121),
                "combined active/cancelled bits must still block the shared native group");
            LovePlusFriendQuestState.FailFromScenario(state, 120);
            Require(!LovePlusFriendQuestState.IsEligibleForArrangement(state, 120) &&
                    LovePlusFriendQuestState.IsEligibleForArrangement(state, 121),
                "cancel bit blocks reoffering itself, not an inactive peer");

            var legacy = new ScenarioGameState();
            legacy.WriteNativeValue(0xa5f20000u + 120, 4); // Old Unity failure enum.
            LovePlusFriendQuestState.Arrange(legacy, 120, 1);
            Require(LovePlusFriendQuestState.ReadRecordBits(legacy, 120) == 0 &&
                    LovePlusFriendQuestState.IsFailed(legacy, 120) &&
                    !LovePlusFriendQuestState.IsCancelled(legacy, 120) &&
                    LovePlusFriendQuestState.IsEligibleForArrangement(legacy, 120),
                "legacy failed=4 must not become native cancellation");
            LovePlusFriendQuestState.StageArrangementDay(legacy, 120, 9);
            LovePlusFriendQuestState.StartFromScenario(legacy, 120);
            legacy = ScenarioGameState.FromSnapshot(legacy.CaptureSnapshot());
            Require(LovePlusFriendQuestState.IsActive(legacy, 120) &&
                    !LovePlusFriendQuestState.IsFailed(legacy, 120) &&
                    LovePlusFriendQuestState.TryGetNativeDeadlineDifference(
                        legacy, 120, 9, out var retryDays) && retryDays == 4,
                "legacy failed quest restart must replace its deadline and clear failure history");
            LovePlusFriendQuestState.FailFromScenario(legacy, 120);
            Require(LovePlusFriendQuestState.IsUnarranged(legacy, 120) &&
                    LovePlusFriendQuestState.IsFailed(legacy, 120),
                "native failure must leave query bits clear and retain only diagnostic history");
            var debug = LovePlusFriendModeDebugSnapshot.Capture(
                0, new LovePlusProgressionState(), legacy,
                new LovePlusStoryModeState(LovePlusPlayerProfile.CreateDefault()));
            Require(debug.quests.Any(value => value.quest_id == 120 && value.state == 0 &&
                        value.state_name.Contains("失败")),
                "debug snapshot must show failed history without inventing native bits");
            Debug.Log("LOVEPLUS_FRIEND_QUEST_RECORD_LIFECYCLE_OK");
        }

        public static void VerifyNativeQuestOwnerCleanup()
        {
            // FUN_003c302c, reached by owner callbacks 0x74 / 0x75.
            // Test constants are independent expectations from its literal pool,
            // never a production quest/guide configuration.
            foreach (var row in new[]
                     {
                         (Id: 120, Done: 0x01000036u, First: 0x01000033u,
                             Second: 0x01000034u, Counter: 0x01000017u),
                         (Id: 140, Done: 0x02000035u, First: 0x02000032u,
                             Second: 0x02000033u, Counter: 0x02000017u),
                         (Id: 160, Done: 0x03000035u, First: 0x03000032u,
                             Second: 0x03000033u, Counter: 0x03000015u)
                     })
            {
                foreach (var complete in new[] { true, false })
                {
                    var inactive = new ScenarioGameState();
                    if (complete)
                        LovePlusFriendQuestState.CompleteFromScenario(inactive, row.Id);
                    else
                        LovePlusFriendQuestState.FailFromScenario(inactive, row.Id);
                    Require(LovePlusFriendQuestState.IsUnarranged(inactive, row.Id),
                        "inactive owner callback invented a completed/failed record");
                    var state = new ScenarioGameState();
                    LovePlusFriendQuestState.StartFromScenario(state, row.Id);
                    state.WriteBitFlag(row.First, 1);
                    state.WriteBitFlag(row.Second, 1);
                    state.WriteU8Flag(row.Counter, 9);
                    state.WriteU8Flag(row.Counter + 1, 7);
                    // Include save/restore while the quest owns shared flags.
                    state = ScenarioGameState.FromSnapshot(state.CaptureSnapshot());
                    if (complete)
                        LovePlusFriendQuestState.CompleteFromScenario(state, row.Id);
                    else
                        LovePlusFriendQuestState.FailFromScenario(state, row.Id);
                    Require(state.ReadBitFlag(row.First) == 0 &&
                            state.ReadBitFlag(row.Second) == 0 &&
                            state.ReadU8Flag(row.Counter) == 0 &&
                            state.ReadU8Flag(row.Counter + 1) == 7 &&
                            state.ReadBitFlag(row.Done) == (complete ? 1u : 0u),
                        "native ToDo owner cleanup/reward bit missing: " + row.Id);

                    // Inactive old quest callbacks must not erase a new quest's
                    // flags; FUN_00743750 / FUN_007437f4 check record bit 0.
                    state.WriteBitFlag(row.First, 1);
                    state.WriteU8Flag(row.Counter, 5);
                    if (complete)
                        LovePlusFriendQuestState.CompleteFromScenario(state, row.Id);
                    else
                        LovePlusFriendQuestState.FailFromScenario(state, row.Id);
                    Require(state.ReadBitFlag(row.First) == 1 &&
                            state.ReadU8Flag(row.Counter) == 5,
                        "inactive quest callback cleared another quest's progress");
                }

                var cancelled = new ScenarioGameState();
                LovePlusFriendQuestState.StartFromScenario(cancelled, row.Id);
                cancelled.WriteBitFlag(row.First, 1);
                cancelled.WriteU8Flag(row.Counter, 9);
                LovePlusFriendQuestState.CancelFromScenario(cancelled, row.Id);
                Require(cancelled.ReadBitFlag(row.First) == 1 &&
                        cancelled.ReadU8Flag(row.Counter) == 9 &&
                        cancelled.ReadBitFlag(row.Done) == 0,
                    "native 598 / request 0x76 must not borrow completion cleanup");
            }
            Debug.Log("LOVEPLUS_FRIEND_QUEST_OWNER_CLEANUP_OK");
        }

        public static void VerifyOriginalDayAdvanceQuestExpiry()
        {
            foreach (var row in new[]
                     {
                         (Id: 120, Flag: 0x01000034u),
                         (Id: 140, Flag: 0x02000033u),
                         (Id: 160, Flag: 0x03000033u)
                     })
            {
                foreach (var startDay in new[] { 0, 19998 })
                {
                    var state = new ScenarioGameState();
                    LovePlusFriendQuestNativeTable.TryGet(row.Id, out _, out var days);
                    LovePlusFriendQuestState.StageArrangementDay(state, row.Id, startDay);
                    LovePlusFriendQuestState.StartFromScenario(state, row.Id);
                    LovePlusFriendQuestState.ApplyOriginalDayAdvance(state, startDay + days - 1);
                    Require(state.ReadBitFlag(row.Flag) == 0, "quest expired before its deadline");
                    LovePlusFriendQuestState.ApplyOriginalDayAdvance(state, startDay + days);
                    Require(state.ReadBitFlag(row.Flag) == 0, "quest expiry must be strict, not inclusive");
                    state = ScenarioGameState.FromSnapshot(state.CaptureSnapshot());
                    LovePlusFriendQuestState.ApplyOriginalDayAdvance(state, startDay + days + 1);
                    Require(state.ReadBitFlag(row.Flag) == 1 &&
                            LovePlusFriendQuestState.IsActive(state, row.Id) &&
                            LovePlusFriendQuestState.ReadActionCount(state, row.Id) == 0,
                        "day advance must set only the original expiry bit, not invent a result");
                    LovePlusFriendQuestState.CompleteFromScenario(state, row.Id);
                    LovePlusFriendQuestState.ApplyOriginalDayAdvance(state, startDay + days + 2);
                    Require(state.ReadBitFlag(row.Flag) == 0,
                        "inactive quest must not restore a cleared expiry bit");
                }
                var unarranged = new ScenarioGameState();
                LovePlusFriendQuestState.Activate(unarranged, row.Id);
                LovePlusFriendQuestState.ApplyOriginalDayAdvance(unarranged, 100);
                Require(unarranged.ReadBitFlag(row.Flag) == 0,
                    "missing old-save deadline must not be guessed");
            }
            Debug.Log("LOVEPLUS_FRIEND_QUEST_DAY_ADVANCE_EXPIRY_OK");
        }

        private static void VerifyNaturalOfferToResultSearch(
            string repository,
            LovePlusContentScanResult scan,
            LovePlusScenarioPlayerCatalogDocument catalog)
        {
            var contract = JObject.Parse(File.ReadAllText(Path.Combine(
                repository, "docs", "learning", "friend-quest-table-v1.json")));
            var resolver = new LovePlusFriendScheduleEventResolver(
                LovePlusFriendConditionDatabase.LoadFromResources());
            var completed = new List<int>();
            var failed = new List<int>();
            var unresolved = new List<int>();
            deepestChoicePath = 0;
            mixedChoicePathCount = 0;

            foreach (var row in contract["friend_rows"])
            {
                var questId = checked((int)row["quest_id"]);
                Debug.Log("LOVEPLUS_FRIEND_QUEST_SEARCH_BEGIN: " + questId);
                var owner = contract["quest_condition_routes"].Single(value =>
                    (int)value["quest_id"] == questId);
                var offer = owner["routes"].Single(value =>
                    ((string)value["query"]).EndsWith(
                        "_friend_part_quest_noicon", StringComparison.Ordinal));
                var offerToken = ulong.Parse(
                    ((string)offer["token"]).Substring(2),
                    NumberStyles.HexNumber,
                    CultureInfo.InvariantCulture);
                var loaded = LovePlusScenarioPlayerLoader.LoadRoute(
                    scan, catalog, offerToken);
                var girl = loaded.Entry.id == "script/t971" ? 0 :
                    loaded.Entry.id == "script/k971" ? 1 : 2;
                using (var session = new LovePlusScenarioPlayerSession(loaded))
                {
                    var deadlineDays = checked((int)row["days"]);
                    // Preserve the seven real calendar starts as the natural
                    // lifecycle baseline. Only if all seven remain unresolved, run
                    // one separate diagnostic pass over the complete native 0..10
                    // day-kind domain. Mixing both domains in one frontier changes
                    // pruning order and can hide a proven natural completion chain.
                    for (var searchPass = 0;
                         searchPass < 8 && !completed.Contains(questId);
                         searchPass++)
                    {
                        var exploreAllDayKinds = searchPass == 7;
                        var startDate = new DateTime(2012, 4, 1).AddDays(
                            exploreAllDayKinds ? 0 : searchPass);
                        var initialProgression = new LovePlusProgressionState(
                            originalDate: new LovePlusOriginalCalendarDate(
                                startDate.Year,
                                startDate.Month,
                                startDate.Day,
                                "quest-offer-to-result-search"));
                        initialProgression.Relationship(checked((uint)girl)).SetTokimeki(20);
                        var frontier = new List<LovePlusSaveDocument>();
                        var acceptedKeys = new HashSet<string>(StringComparer.Ordinal);
                        // Replay the original accepting choices in this calendar
                        // context. Preserve their relationship/mail effects too;
                        // a scenario-only snapshot is not a whole search state.
                        var offerState = new ScenarioGameState();
                        FriendOriginalComponentFixture.Introduce(offerState, girl);
                        offerState.WriteGlobal(33, checked((uint)questId));
                        var offerEvent = new LovePlusEventState(3, 0, offerToken, girl, -1,
                            "friend-condition:noicon:" + questId + ":2");
                        LovePlusFriendScheduleEventResolver.PrepareForExecution(offerEvent, offerState, 0);
                        foreach (var accepted in RunChoiceBranches(
                                     CaptureSearchBranch(initialProgression, offerState), session, loaded, 2))
                        {
                            var state = accepted.ScenarioState;
                            LovePlusFriendScheduleEventResolver.RecordSuccessfulCompletion(offerEvent, state);
                            if (LovePlusFriendQuestState.IsFinished(state, questId))
                            {
                                completed.Add(questId);
                                break;
                            }
                            if (LovePlusFriendQuestState.IsActive(state, questId))
                                AddDistinctState(frontier, acceptedKeys,
                                    CaptureSearchBranch(accepted.Progression, state));
                        }
                        for (var day = 0;
                             // One extra calendar week after expiry is a test
                             // budget, not a production deadline extension.
                             day <= deadlineDays + 8 && frontier.Count > 0 &&
                             !completed.Contains(questId);
                             day++)
                        {
                            var next = new List<LovePlusSaveDocument>();
                            var nextKeys = new HashSet<string>(StringComparer.Ordinal);
                            foreach (var saved in frontier)
                            {
                                var restored = LovePlusSaveCodec.Restore(saved);
                                var progression = restored.Progression;
                                var state = restored.ScenarioState;
                                LovePlusFriendQuestState.ApplyOriginalDayAdvance(
                                    state, progression.Calendar.Day);
                                if (LovePlusFriendQuestState.IsFinished(state, questId))
                                {
                                    completed.Add(questId);
                                    break;
                                }
                                if (LovePlusFriendQuestState.IsFailed(state, questId))
                                {
                                    if (!failed.Contains(questId)) failed.Add(questId);
                                    continue;
                                }

                                var candidates = new List<LovePlusScheduleCandidate>();
                                // In the final diagnostic pass, let the original
                                // condition graph reject invalid school/holiday
                                // combinations. No quest-specific day kind comes
                                // from guide text.
                                var firstDayKind = exploreAllDayKinds
                                    ? 0
                                    : LovePlusFriendModeDayKindResolver.Resolve(
                                        progression.Calendar);
                                var lastDayKind = exploreAllDayKinds
                                    ? 10
                                    : firstDayKind;
                                for (var dayKind = firstDayKind;
                                     dayKind <= lastDayKind;
                                     dayKind++)
                                {
                                    for (var slot = 0; slot < 4; slot++)
                                    {
                                        // FUN_00547c00 builds the generic question-mark
                                        // record (metadata -1/category 0x22) as well as
                                        // all three heroine-face records
                                        // (0..2/categories 0x23..0x25). Searching only
                                        // the current heroine silently misses valid
                                        // original ToDo actions.
                                        foreach (var metadataIndex in
                                                 new[] { -1, 0, 1, 2 })
                                        {
                                            var value = resolver.ResolvePartQuest(
                                                progression,
                                                state,
                                                new LovePlusPlayerAbilityState(state),
                                                dayKind,
                                                slot,
                                                metadataIndex);
                                            if (value != null &&
                                                (value.EventState.Token & ~0xfffful) ==
                                                    (offerToken & ~0xfffful) &&
                                                !candidates.Any(existing =>
                                                    existing.EventState.Token ==
                                                        value.EventState.Token &&
                                                    existing.Action.Category ==
                                                        value.Action.Category &&
                                                    existing.EventState.MetadataIndex ==
                                                        value.EventState.MetadataIndex))
                                            {
                                                candidates.Add(value);
                                            }
                                        }
                                    }
                                }
                                if (candidates.Count == 0)
                                {
                                    progression.Calendar.AdvanceDay();
                                    AddDistinctState(next, nextKeys, CaptureSearchBranch(progression, state));
                                    continue;
                                }

                                foreach (var candidate in candidates)
                                {
                                    var selector = checked((int)(
                                        candidate.EventState.Token & 0xfffful));
                                    var prepared = ScenarioGameState.FromSnapshot(
                                        state.CaptureSnapshot());
                                    LovePlusFriendScheduleEventResolver.PrepareForExecution(
                                        candidate.EventState, prepared,
                                        progression.Calendar.Day);
                                    foreach (var branch in RunChoiceBranches(
                                                 CaptureSearchBranch(progression, prepared), session, loaded, selector))
                                    {
                                        var trial = branch.ScenarioState;
                                        LovePlusFriendScheduleEventResolver
                                            .RecordSuccessfulCompletion(
                                                candidate.EventState, trial);
                                        if (LovePlusFriendQuestState.IsFinished(
                                                trial, questId))
                                        {
                                            completed.Add(questId);
                                            break;
                                        }
                                        if (LovePlusFriendQuestState.IsFailed(
                                                trial, questId))
                                        {
                                            if (!failed.Contains(questId))
                                            {
                                                failed.Add(questId);
                                            }
                                            continue;
                                        }
                                        branch.Progression.Calendar.AdvanceDay();
                                        AddDistinctState(next, nextKeys, CaptureSearchBranch(branch.Progression, trial));
                                    }
                                    if (completed.Contains(questId))
                                    {
                                        break;
                                    }
                                }
                                if (completed.Contains(questId)) break;
                            }
                            // Keep the most advanced original quest states first.
                            // A lexical/choice-order Take(64) systematically drops
                            // the successful branch of multi-visit ToDos once the
                            // frontier fans out. This ordering is generic native
                            // state, not a guide-derived answer table.
                            frontier = next
                                .Select(saved => new { Saved = saved, State = ScenarioGameState.FromSnapshot(saved.scenario_state) })
                                .OrderByDescending(value =>
                                    LovePlusFriendQuestState.IsFinished(value.State, questId))
                                .ThenByDescending(value =>
                                    LovePlusFriendQuestState.ReadActionCount(
                                        value.State, questId))
                                .ThenByDescending(value => SearchProgressScore(value.State))
                                .Take(256)
                                .Select(value => value.Saved)
                                .ToList();
                        }
                    }
                }

                if (!completed.Contains(questId)) unresolved.Add(questId);
            }

            completed = completed.Distinct().OrderBy(value => value).ToList();
            failed = failed.Distinct().OrderBy(value => value).ToList();
            unresolved = unresolved.Distinct().OrderBy(value => value).ToList();
            Debug.Log("LOVEPLUS_FRIEND_QUEST_NATURAL_SEARCH_COMPLETED: " +
                string.Join(",", completed));
            Debug.Log("LOVEPLUS_FRIEND_QUEST_NATURAL_SEARCH_FAILED: " +
                string.Join(",", failed));
            Debug.Log("LOVEPLUS_FRIEND_QUEST_NATURAL_SEARCH_UNRESOLVED: " +
                string.Join(",", unresolved));
            Debug.Log("LOVEPLUS_FRIEND_QUEST_CHOICE_TREE: maxDepth=" +
                deepestChoicePath + " mixedPaths=" + mixedChoicePathCount);
            Require(new[]
                    {
                        120, 121, 122, 123, 124, 125, 126, 127, 128, 129,
                        130, 131, 132, 133, 134, 140, 141, 142, 143, 144,
                        146, 147, 148, 149, 150, 151, 152, 153, 160, 161,
                        162, 163, 164, 165, 166, 169, 170, 172, 173
                    }.All(completed.Contains),
                "original offer-script-to-result search regressed a proven completion chain");
        }

        public static void RunMailChainsFromCommandLine()
        {
            var repository = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var scan = LovePlusExternalContentScanner.Scan(Path.Combine(repository, "build", "LovePlusContent", "v1"), false);
            VerifyOriginalMailQuestChains(repository, scan, LovePlusScenarioPlayerLoader.LoadCatalog(scan));
            Debug.Log("LOVEPLUS_FRIEND_QUEST_ALL_MAIL_CHAINS_OK");
        }

        private static void VerifyOriginalMailQuestChains(string repository,
            LovePlusContentScanResult scan, LovePlusScenarioPlayerCatalogDocument catalog)
        {
            var contract = JObject.Parse(File.ReadAllText(Path.Combine(repository,
                "docs", "learning", "friend-quest-table-v1.json")));
            var mailCatalog = LovePlusFriendMailNativeCatalog.LoadFromResources();
            var resolver = new LovePlusFriendScheduleEventResolver(
                LovePlusFriendConditionDatabase.LoadFromResources());
            foreach (var questId in new[] { 131, 134, 154, 167, 168, 171 })
            {
                var girl = questId < 140 ? 0 : questId < 160 ? 1 : 2;
                var isHint = questId < 160;
                var route = contract["quest_condition_routes"].Single(row =>
                    (int)row["quest_id"] == questId)["routes"].Single(row =>
                    ((string)row["query"]).EndsWith("_friend_part_quest_noicon", StringComparison.Ordinal));
                var token = ulong.Parse(((string)route["token"]).Substring(2),
                    NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                var loaded = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, token);
                using (var session = new LovePlusScenarioPlayerSession(loaded))
                {
                    var initialProgression = new LovePlusProgressionState(originalDate:
                        new LovePlusOriginalCalendarDate(2026, 9, 14, "native-mail-quest-chain"));
                    // This is an isolated offer fixture, not a new-game
                    // reachability claim. Never set quest progress/result bits.
                    initialProgression.Relationship((uint)girl).SetNativeCandidateScores(20, 0);
                    var offerState = new ScenarioGameState();
                    FriendOriginalComponentFixture.Introduce(offerState, girl);
                    var offer = new LovePlusEventState(3, 0, token, girl, -1,
                        "friend-condition:noicon:" + questId + ":2");
                    LovePlusFriendScheduleEventResolver.PrepareForExecution(offer, offerState, 0);
                    var accepted = RunChoiceBranches(CaptureSearchBranch(initialProgression, offerState),
                        session, loaded, 2).First(value =>
                        LovePlusFriendQuestState.IsActive(value.ScenarioState, questId));
                    var state = accepted.ScenarioState;
                    var progression = accepted.Progression;
                    LovePlusFriendScheduleEventResolver.RecordSuccessfulCompletion(offer, state);
                    LovePlusFriendQuestMailResolver.ObserveOwnerSlot(progression, state, 0, mailCatalog);
                    if (isHint)
                    {
                        // Cover the normal mail result AND the original script
                        // fallback when a full mailbox prevents result delivery.
                        VerifyHintQuestBranches(progression, state, resolver, session, loaded, token, questId, mailCatalog, false);
                        VerifyHintQuestBranches(progression, state, resolver, session, loaded, token, questId, mailCatalog, true);
                        continue;
                    }
                    var replied = 0;
                    for (var day = 0; day < 20 && !LovePlusFriendQuestState.IsFinished(state, questId); day++)
                    {
                        for (var slot = 0; slot <= 4; slot++)
                        {
                            LovePlusFriendQuestMailResolver.ObserveOwnerSlot(progression, state, slot, mailCatalog);
                            foreach (var mail in progression.FriendMode.Communications.Mail.ToArray())
                            {
                                var options = LovePlusFriendModeMailReplyResolver.Options(mail, mailCatalog);
                                if (options.Count == 0) continue;
                                LovePlusFriendModeMailReplyResolver.Send(progression, mail.Id, options[0], state, mailCatalog);
                                replied++;
                            }
                            if (slot >= 4) continue;
                            var dayKind = LovePlusFriendModeDayKindResolver.Resolve(progression.Calendar);
                            foreach (var metadata in new[] { -1, 0, 1, 2 })
                            {
                                var result = resolver.ResolvePartQuest(progression, state,
                                    new LovePlusPlayerAbilityState(state), dayKind, slot, metadata);
                                if (result == null || (result.EventState.Token & ~0xfffful) != (token & ~0xfffful)) continue;
                                var selector = (int)(result.EventState.Token & 0xfffful);
                                if (selector != 3) continue;
                                LovePlusFriendScheduleEventResolver.PrepareForExecution(result.EventState, state,
                                    progression.Calendar.Day);
                                RunEntry(state, session, loaded, selector, 0, progression);
                                LovePlusFriendScheduleEventResolver.RecordSuccessfulCompletion(result.EventState, state);
                                break;
                            }
                        }
                        progression.Calendar.AdvanceDay();
                        LovePlusFriendQuestState.ApplyOriginalDayAdvance(state, progression.Calendar.Day);
                    }
                    Require(replied >= 3 && LovePlusFriendQuestState.IsFinished(state, questId),
                        "original offer -> generated mail -> replies -> native result: " + questId);
                    Debug.Log("LOVEPLUS_FRIEND_QUEST_MAIL_CHAIN_OK: quest=" + questId + " replies=" + replied +
                        " result=" + (progression.FriendMode.Communications.Mail.Any(mail =>
                            mail.NativeMailId >= 1783 && mail.NativeMailId <= 1788) ? "mail" : "script"));
                }
            }
        }

        private static void VerifyHintQuestBranches(LovePlusProgressionState progression, ScenarioGameState initial,
            LovePlusFriendScheduleEventResolver resolver, LovePlusScenarioPlayerSession session,
            LovePlusLoadedScenario loaded, ulong token, int questId, LovePlusFriendMailNativeCatalog catalog,
            bool requireScriptResult)
        {
            var now = DateTimeOffset.Parse("2026-09-17T00:00:00Z");
            var diagnostics = new List<string>();
            var days = new List<string>();
            var frontier = new List<LovePlusSaveDocument> { LovePlusSaveCodec.Capture(progression, initial, 1, now) };
            // Include a post-deadline school day even across a holiday block.
            for (var day = 0; day < 20; day++)
            {
                for (var slot = 0; slot <= 4; slot++)
                {
                    var next = new List<LovePlusSaveDocument>();
                    foreach (var saved in frontier)
                    {
                        // Every search branch has independent mailbox, RNG,
                        // relationship and flags; sibling choices cannot leak.
                        var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(saved)));
                        var p = restored.Progression;
                        var state = restored.ScenarioState;
                        if (requireScriptResult && slot == 4 &&
                            LovePlusFriendQuestState.TryGetNativeDeadlineDifference(state, questId,
                                p.Calendar.Day, out var difference) && difference < 0)
                        {
                            // Test-only mailbox fixture, not a production bypass
                            // or a forged quest flag: native delivery must fail.
                            while (p.FriendMode.Communications.Mail.Count < LovePlusFriendModeCommunications.MaximumStoredMail)
                                p.FriendMode.Communications.ReceiveNative(0, 1784, p.Calendar.Day, 0);
                            var retained = LovePlusSaveCodec.Capture(p, state, 1, DateTimeOffset.UnixEpoch);
                            foreach (var item in retained.progression.friend_mode.mail) item.legacy_retained = true;
                            var held = LovePlusSaveCodec.Restore(retained);
                            p = held.Progression;
                            state = held.ScenarioState;
                        }
                        LovePlusFriendQuestMailResolver.ObserveOwnerSlot(p, state, slot, catalog);
                        if (LovePlusFriendQuestState.IsFinished(state, questId))
                        {
                            Require(!requireScriptResult && p.FriendMode.Communications.Mail.Any(mail =>
                                mail.NativeMailId >= 1783 && mail.NativeMailId <= 1788),
                                "hint quest mail result requires a real native notification");
                            Require(p.FriendMode.Communications.Mail.Any(mail => mail.IsRead), "hint chain opens original hint");
                            Debug.Log("LOVEPLUS_FRIEND_QUEST_HINT_CHAIN_OK: quest=" + questId + " day=" + day + " result=mail");
                            return;
                        }
                        if (!LovePlusFriendQuestState.IsActive(state, questId)) continue;
                        foreach (var mail in p.FriendMode.Communications.Mail.ToArray())
                            LovePlusFriendQuestMailResolver.OpenMail(p, state, mail.Id, catalog);
                        var found = false;
                        if (slot < 4)
                        {
                            foreach (var metadata in new[] { -1, 0, 1, 2 })
                            {
                                var result = resolver.ResolvePartQuest(p, state, new LovePlusPlayerAbilityState(state),
                                    LovePlusFriendModeDayKindResolver.Resolve(p.Calendar), slot, metadata);
                                if (result == null || (result.EventState.Token & ~0xfffful) != (token & ~0xfffful)) continue;
                                var selector = (int)(result.EventState.Token & 0xfffful);
                                if (diagnostics.Count < 30) diagnostics.Add(day + "/" + slot + ":" + selector +
                                    " count=" + LovePlusFriendQuestState.ReadActionCount(state, questId) +
                                    " u8=" + string.Join(",", state.SnapshotU8Flags().Select(pair => pair.Key.ToString("x") + "=" + pair.Value)));
                                if (selector != 3 && selector != 5) continue;
                                LovePlusFriendScheduleEventResolver.PrepareForExecution(result.EventState, state, p.Calendar.Day);
                                foreach (var branch in RunChoiceBranches(CaptureSearchBranch(p, state), session, loaded, selector))
                                {
                                    LovePlusFriendScheduleEventResolver.RecordSuccessfulCompletion(result.EventState, branch.ScenarioState);
                                    if (LovePlusFriendQuestState.IsFinished(branch.ScenarioState, questId))
                                    {
                                        Require(branch.Progression.FriendMode.Communications.Mail.Any(mail => mail.IsRead), "hint chain must open real mail");
                                        Debug.Log("LOVEPLUS_FRIEND_QUEST_HINT_CHAIN_OK: quest=" + questId + " day=" + day +
                                            " result=script fullMailboxFallback=" + requireScriptResult);
                                        return;
                                    }
                                    if (LovePlusFriendQuestState.IsActive(branch.ScenarioState, questId))
                                        next.Add(LovePlusSaveCodec.Capture(branch.Progression, branch.ScenarioState, 1, now));
                                }
                                found = true;
                                break;
                            }
                        }
                        else
                        {
                            p.Calendar.AdvanceDay();
                            LovePlusFriendQuestState.ApplyOriginalDayAdvance(state, p.Calendar.Day);
                        }
                        if (!found) next.Add(LovePlusSaveCodec.Capture(p, state, 1, now));
                    }
                    frontier = next.GroupBy(value => LovePlusSaveCodec.Serialize(value)).Select(group => group.First())
                        .OrderByDescending(value => SearchProgressScore(ScenarioGameState.FromSnapshot(value.scenario_state)))
                        .Take(256).ToList();
                    if (slot == 4 && frontier.Count != 0)
                    {
                        var best = ScenarioGameState.FromSnapshot(frontier[0].scenario_state);
                        days.Add(day + ":n=" + frontier.Count + " bits=" + string.Join(",", best.SnapshotBitFlags().Where(pair => pair.Value != 0).Select(pair => pair.Key.ToString("x"))) +
                            " u8=" + string.Join(",", best.SnapshotU8Flags().Select(pair => pair.Key.ToString("x") + "=" + pair.Value)));
                    }
                }
            }
            throw new InvalidOperationException("Original hint mail completion not reached within bounded search: " + questId + " " + string.Join(";", days) + " actions=" + string.Join(";", diagnostics));
        }

        private static void AddDistinctState(
            ICollection<LovePlusSaveDocument> values,
            ISet<string> keys,
            LovePlusSaveDocument candidate)
        {
            // Include communications, relationship axes and calendar in the
            // deduplication key. Equal script flags do not imply equal futures.
            var key = LovePlusSaveCodec.Serialize(candidate);
            if (keys.Add(key))
            {
                values.Add(candidate);
            }
        }

        private sealed class UnexploredChoice : Exception
        {
            public readonly int Count;
            public UnexploredChoice(int count)
            {
                Count = count;
            }
        }

        private static int deepestChoicePath;
        private static int mixedChoicePathCount;

        private static IEnumerable<T> ExploreChoiceBranches<T>(
            LovePlusLoadedScenario loaded, int selector, Func<Func<int, int>, T> execute)
        {
            // Explore each actual ticket independently. Repeating the same
            // ordinal for all choices misses paths such as [0, 2, 1]. Replays
            // always begin with the same state; partial branches never leak.
            var prefixes = new Queue<int[]>();
            prefixes.Enqueue(Array.Empty<int>());
            var attempts = 0;
            while (prefixes.Count > 0)
            {
                Require(attempts++ < 512,
                    "choice-tree search budget exhausted (not proof of an unreachable quest): " +
                    loaded.Entry.id + "/" + loaded.ScenarioObject.index + "/" + selector);
                var prefix = prefixes.Dequeue();
                var choice = 0;
                var result = default(T);
                var nextCount = 0;
                try
                {
                    result = execute(count =>
                    {
                        if (choice == prefix.Length) throw new UnexploredChoice(count);
                        return prefix[choice++];
                    });
                }
                catch (UnexploredChoice next)
                {
                    nextCount = next.Count;
                }
                if (nextCount == 0)
                {
                    deepestChoicePath = Math.Max(deepestChoicePath, prefix.Length);
                    if (prefix.Distinct().Take(2).Count() > 1) mixedChoicePathCount++;
                    yield return result;
                    continue;
                }
                for (var index = 0; index < nextCount; index++)
                {
                    prefixes.Enqueue(prefix.Concat(new[] { index }).ToArray());
                }
            }
        }

        private static ulong SearchProgressScore(ScenarioGameState state)
        {
            // Original 971 scripts use per-girl U8 counters and bit flags for
            // multi-step progress. Prefer states with more/larger writes while
            // preserving all semantics in the script and condition graph.
            var u8 = state.SnapshotU8Flags()
                .Aggregate(0ul, (value, pair) => value + pair.Value);
            var bits = checked((ulong)state.SnapshotBitFlags()
                .Count(pair => pair.Value != 0));
            return checked((u8 << 16) + bits);
        }

        private static void VerifyQuest120CandidateAfterAction(
            LovePlusScenarioPlayerSession session,
            LovePlusLoadedScenario loaded)
        {
            var state = new ScenarioGameState();
            FriendOriginalComponentFixture.Introduce(state, 0);
            state.WriteGlobal(33, 120);
            LovePlusFriendQuestState.Activate(state, 120);
            var progression = new LovePlusProgressionState(
                originalDate: new LovePlusOriginalCalendarDate(
                    2026, 9, 15, "quest-condition-regression"));
            progression.Relationship(0).SetTokimeki(20);
            var database = LovePlusFriendConditionDatabase.LoadFromResources();
            var resolver = new LovePlusFriendScheduleEventResolver(database);
            var abilities = new LovePlusPlayerAbilityState(state);
            var candidate = resolver.ResolvePartQuest(
                progression, state, abilities, dayKind: 1, slot: 1,
                metadataIndex: 0);
            Require(candidate != null &&
                    candidate.EventState.Token ==
                        ((Quest120Entry2 & ~0xfffful) | 5ul),
                "original active quest 120 must resolve its action entry");
            LovePlusFriendScheduleEventResolver.PrepareForExecution(
                candidate.EventState, state, 0);
            RunEntry(state, session, loaded, 5, 0);
            LovePlusFriendScheduleEventResolver.RecordSuccessfulCompletion(
                candidate.EventState, state);
            Require(LovePlusFriendQuestState.IsActive(state, 120),
                "scheduler must not complete quest 120 before original result entry");
            candidate = resolver.ResolvePartQuest(
                progression, state, abilities, dayKind: 1, slot: 1,
                metadataIndex: 0);
            Require(LovePlusFriendQuestState.ReadActionCount(state, 120) == 1 &&
                    state.ReadBitFlag(0x01000033u) == 1 &&
                    state.ReadBitFlag(0x01000034u) == 1 &&
                    candidate != null &&
                    candidate.EventState.Token ==
                        ((Quest120Entry2 & ~0xfffful) | 3ul),
                "original quest 120 action must expose its finish entry through the condition graph");
            LovePlusFriendScheduleEventResolver.PrepareForExecution(
                candidate.EventState, state, 0);
            RunEntry(state, session, loaded, 3, 0);
            LovePlusFriendScheduleEventResolver.RecordSuccessfulCompletion(
                candidate.EventState, state);
            Require(LovePlusFriendQuestState.IsFinished(state, 120),
                "original quest 120 natural action-to-finish path did not complete");
            Debug.Log("LOVEPLUS_FRIEND_QUEST120_NATURAL_COMPLETION_OK");
        }

        private static void VerifyAllFriendQuestAcceptanceRoutes(
            string repository,
            LovePlusContentScanResult scan,
            LovePlusScenarioPlayerCatalogDocument catalog)
        {
            var path = Path.Combine(repository, "docs", "learning",
                "friend-quest-table-v1.json");
            var contract = JObject.Parse(File.ReadAllText(path));
            var friendRows = contract["friend_rows"].ToArray();
            var crossQuestResults = new List<string>();
            var internalEntryExecutions = 0;
            var countBranchExecutions = 0;
            var activeCandidateRows = new List<string>();
            var actionTransitionRows = new List<string>();
            var conditionResolver = new LovePlusFriendScheduleEventResolver(
                LovePlusFriendConditionDatabase.LoadFromResources());
            Require(friendRows.Length == 45,
                "original condition contract must identify 45 Friend ToDo routes");
            foreach (var row in friendRows)
            {
                var questId = checked((int)row["quest_id"]);
                var routeOwner = contract["quest_condition_routes"].Single(value =>
                    (int)value["quest_id"] == questId);
                var scriptEvidence = contract["quest_script_evidence"].Single(value =>
                    (int)value["quest_id"] == questId);
                var internalSelectors = scriptEvidence["entry_selectors"]
                    .Select(value => (int)value).Where(value => value > 5).ToArray();
                Require(!routeOwner["routes"].Any(value =>
                        (int)value["entry_selector"] > 5),
                    "extra 971 entry unexpectedly became an original Friend condition route: " +
                    questId);
                var route = routeOwner["routes"].Single(value =>
                    ((string)value["query"]).EndsWith(
                        "_friend_part_quest_noicon", StringComparison.Ordinal));
                var token = ulong.Parse(
                    ((string)route["token"]).Substring(2),
                    NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                Require((token & 0xfffful) == 2,
                    "original Friend ToDo offer must use script selector 2");
                var candidate = LovePlusScenarioPlayerLoader.LoadRoute(
                    scan, catalog, token);
                var girl = candidate.Entry.id == "script/t971" ? 0 :
                    candidate.Entry.id == "script/k971" ? 1 : 2;
                var actionCandidate = ProbeActiveQuestCandidate(
                    conditionResolver, questId, girl, token,
                    out var actionDayKind, out var actionSlot);
                activeCandidateRows.Add(actionCandidate);
                Require((actionDayKind >= 0) == routeOwner["routes"].Any(value =>
                        (int)value["entry_selector"] == 5),
                    "original ToDo action-route reachability disagrees with condition graph: " +
                    questId);
                using (var session = new LovePlusScenarioPlayerSession(candidate))
                {
                    if (actionDayKind >= 0)
                    {
                        actionTransitionRows.Add(ProbeFirstActionTransitions(
                            conditionResolver, session, candidate, questId,
                            girl, token, actionDayKind, actionSlot,
                            checked((int)row["days"])));
                    }
                    var state = new ScenarioGameState();
                    state.WriteGlobal(33, checked((uint)questId));
                    var offerEvent = new LovePlusEventState(
                        3, 0, token,
                        candidate.Entry.id == "script/t971" ? 0 :
                            candidate.Entry.id == "script/k971" ? 1 : 2,
                        -1,
                        "friend-condition:noicon:" + questId + ":2");
                    LovePlusFriendScheduleEventResolver.PrepareForExecution(
                        offerEvent, state, 0);
                    var runtime = RunEntry(
                        state, session, candidate, 2, 0);
                    Require(runtime.Status == ScenarioRuntimeStatus.Completed &&
                            state.ReadGlobal(33) == questId,
                        "original Friend ToDo offer did not preserve its quest ID: " +
                        questId);
                    var offeredStatus = QuestStatusRows(state);
                    LovePlusFriendScheduleEventResolver.RecordSuccessfulCompletion(
                        offerEvent, state);
                    Require(offeredStatus.SequenceEqual(QuestStatusRows(state)),
                        "scheduler invented a quest status after original offer " +
                        questId);

                    state = new ScenarioGameState();
                    state.WriteGlobal(33, checked((uint)questId));
                    LovePlusFriendScheduleEventResolver.PrepareForExecution(
                        offerEvent, state, 0);
                    runtime = RunEntry(state, session, candidate, 2, -1);
                    Require(runtime.Status == ScenarioRuntimeStatus.Completed,
                        "original Friend ToDo alternate offer failed: " + questId);
                    offeredStatus = QuestStatusRows(state);
                    LovePlusFriendScheduleEventResolver.RecordSuccessfulCompletion(
                        offerEvent, state);
                    Require(offeredStatus.SequenceEqual(QuestStatusRows(state)),
                        "scheduler invented a quest status after alternate offer " +
                        questId);

                    foreach (var selector in new[] { 3, 4, 5 })
                    {
                        state = new ScenarioGameState();
                        state.WriteGlobal(33, checked((uint)questId));
                        LovePlusFriendQuestState.Activate(state, questId);
                        var eventState = new LovePlusEventState(
                            3, 0,
                            (token & ~0xfffful) | (ulong)(uint)selector,
                            candidate.Entry.id == "script/t971" ? 0 :
                                candidate.Entry.id == "script/k971" ? 1 : 2,
                            -1,
                            "friend-condition:part:" + questId + ":" + selector);
                        var schedulable = routeOwner["routes"].Any(value =>
                            (int)value["entry_selector"] == selector);
                        if (schedulable)
                        {
                            LovePlusFriendScheduleEventResolver.PrepareForExecution(
                                eventState, state, 0);
                        }
                        runtime = RunEntry(state, session, candidate, selector, 0);
                        var actualQuestId = checked((int)state.ReadGlobal(33));
                        if (actualQuestId != questId)
                        {
                            crossQuestResults.Add(
                                questId + "/" + selector + "->" + actualQuestId);
                        }
                        Require(runtime.Status == ScenarioRuntimeStatus.Completed &&
                                (selector == 5 ||
                                 (actualQuestId != questId
                                    ? LovePlusFriendQuestState.IsUnarranged(state, actualQuestId)
                                    : selector == 3
                                    ? LovePlusFriendQuestState.IsFinished(state, actualQuestId)
                                    : LovePlusFriendQuestState.IsFailed(state, actualQuestId))),
                            "original Friend ToDo result route/state mismatch: " +
                            questId + "/" + selector + "->" + actualQuestId);
                        if (schedulable)
                        {
                            var before = QuestStatusRows(state);
                            LovePlusFriendScheduleEventResolver.RecordSuccessfulCompletion(
                                eventState, state);
                            Require(before.SequenceEqual(QuestStatusRows(state)),
                                "scheduler invented a quest status after original script " +
                                questId + "/" + selector + "->" + actualQuestId);
                        }
                        if (selector == 5)
                        {
                            state = new ScenarioGameState();
                            state.WriteGlobal(33, checked((uint)questId));
                            LovePlusFriendQuestState.Activate(state, questId);
                            if (schedulable)
                            {
                                LovePlusFriendScheduleEventResolver.PrepareForExecution(
                                    eventState, state, 0);
                            }
                            runtime = RunEntry(state, session, candidate, selector, -1);
                            Require(runtime.Status == ScenarioRuntimeStatus.Completed,
                                "original Friend ToDo alternate action failed: " + questId);
                            if (schedulable)
                            {
                                var before = QuestStatusRows(state);
                                LovePlusFriendScheduleEventResolver.RecordSuccessfulCompletion(
                                    eventState, state);
                                Require(before.SequenceEqual(QuestStatusRows(state)),
                                    "scheduler invented a quest status after alternate action " +
                                    questId);
                            }
                        }
                    }

                    // questGetCount is read by 42 of the 45 original Friend
                    // objects. Exercise nonzero owner counts before assigning
                    // any target-count semantics to a quest from its script.
                    foreach (var selector in new[] { 4, 5 })
                    {
                        foreach (var count in new[] { 1u, 2u, 3u })
                        {
                            state = new ScenarioGameState();
                            state.WriteGlobal(33, checked((uint)questId));
                            state.WriteNativeValue(
                                LovePlusFriendQuestState.ActionCountKey(
                                    checked((uint)questId)), count);
                            LovePlusFriendQuestState.Activate(state, questId);
                            runtime = RunEntry(
                                state, session, candidate, selector, 0);
                            Require(runtime.Status == ScenarioRuntimeStatus.Completed,
                                "original Friend ToDo count branch failed: " +
                                questId + "/" + selector + "/" + count);
                            countBranchExecutions++;
                        }
                    }

                    // Selectors beyond 5 are present in original 971 objects but are
                    // not direct Friend condition results. Execute them as script
                    // entry coverage only; never turn them into scheduled events.
                    foreach (var selector in internalSelectors)
                    {
                        foreach (var choiceIndex in new[] { 0, -1 })
                        {
                            state = new ScenarioGameState();
                            state.WriteGlobal(33, checked((uint)questId));
                            LovePlusFriendQuestState.Activate(state, questId);
                            runtime = RunEntry(
                                state, session, candidate, selector, choiceIndex);
                            Require(runtime.Status == ScenarioRuntimeStatus.Completed,
                                "original 971 internal entry did not complete: " +
                                questId + "/" + selector + "/" + choiceIndex);
                            internalEntryExecutions++;
                        }
                    }

                    if (questId == 140)
                    {
                        VerifyQuest140CandidateAfterAction(session, candidate, token);
                    }
                    if (questId == 160)
                    {
                        VerifyQuest160DeadlineCandidate(session, candidate, token);
                    }
                }
            }
            Debug.Log("LOVEPLUS_FRIEND_QUEST_CROSS_RESULT_IDS: " +
                string.Join(",", crossQuestResults));
            Debug.Log("LOVEPLUS_FRIEND_QUEST_INTERNAL_ENTRY_EXECUTIONS: " +
                internalEntryExecutions);
            Debug.Log("LOVEPLUS_FRIEND_QUEST_COUNT_BRANCH_EXECUTIONS: " +
                countBranchExecutions);
            Debug.Log("LOVEPLUS_FRIEND_QUEST_ACTIVE_CANDIDATES: " +
                string.Join(",", activeCandidateRows));
            Debug.Log("LOVEPLUS_FRIEND_QUEST_FIRST_ACTION_TRANSITIONS: " +
                string.Join(",", actionTransitionRows));
        }

        private static string ProbeActiveQuestCandidate(
            LovePlusFriendScheduleEventResolver resolver,
            int questId,
            int girl,
            ulong offerToken,
            out int foundDayKind,
            out int foundSlot)
        {
            foundDayKind = -1;
            foundSlot = -1;
            var state = new ScenarioGameState();
            FriendOriginalComponentFixture.Introduce(state, girl);
            state.WriteGlobal(33, checked((uint)questId));
            LovePlusFriendQuestState.Activate(state, questId);
            var progression = new LovePlusProgressionState(
                originalDate: new LovePlusOriginalCalendarDate(
                    2026, 9, 15, "quest-candidate-probe"));
            progression.Relationship(checked((uint)girl)).SetTokimeki(20);
            var abilities = new LovePlusPlayerAbilityState(state);
            for (var dayKind = 0; dayKind <= 10; dayKind++)
            {
                for (var slot = 0; slot < 4; slot++)
                {
                    var candidate = resolver.ResolvePartQuest(
                        progression, state, abilities, dayKind, slot, girl);
                    if (candidate == null ||
                        (candidate.EventState.Token & ~0xfffful) !=
                        (offerToken & ~0xfffful))
                    {
                        continue;
                    }
                    foundDayKind = dayKind;
                    foundSlot = slot;
                    return questId + ":" + dayKind + "/" + slot + "/" +
                        (candidate.EventState.Token & 0xfffful);
                }
            }
            return questId + ":none";
        }

        private static string ProbeFirstActionTransitions(
            LovePlusFriendScheduleEventResolver resolver,
            LovePlusScenarioPlayerSession session,
            LovePlusLoadedScenario loaded,
            int questId,
            int girl,
            ulong offerToken,
            int dayKind,
            int slot,
            int delayDays)
        {
            var outcomes = new List<string>();
            foreach (var choice in new[] { 0, -1 })
            {
                var state = new ScenarioGameState();
                FriendOriginalComponentFixture.Introduce(state, girl);
                state.WriteGlobal(33, checked((uint)questId));
                LovePlusFriendQuestState.Activate(state, questId);
                LovePlusFriendQuestState.Arrange(state, questId, 0);
                var progression = new LovePlusProgressionState(
                    originalDate: new LovePlusOriginalCalendarDate(
                        2026, 9, 15, "quest-action-probe"));
                progression.Relationship(checked((uint)girl)).SetTokimeki(20);
                var abilities = new LovePlusPlayerAbilityState(state);
                var candidate = resolver.ResolvePartQuest(
                    progression, state, abilities, dayKind, slot, girl);
                Require(candidate != null &&
                        candidate.EventState.Token ==
                            ((offerToken & ~0xfffful) | 5ul),
                    "original ToDo action probe lost its initial route: " + questId);
                LovePlusFriendScheduleEventResolver.PrepareForExecution(
                    candidate.EventState, state, 0);
                RunEntry(state, session, loaded, 5, choice);
                var scriptStatus = QuestStatusRows(state);
                LovePlusFriendScheduleEventResolver.RecordSuccessfulCompletion(
                    candidate.EventState, state);
                Require(scriptStatus.SequenceEqual(QuestStatusRows(state)),
                    "scheduler invented a status after original ToDo action: " +
                    questId + "/" + choice);
                if ((questId == 121 && choice == 0) ||
                    questId == 162 || questId == 163 ||
                    (questId == 165 && choice == 0))
                {
                    Require(LovePlusFriendQuestState.IsFinished(state, questId),
                        "original ToDo action must finish through an internal script entry: " +
                        questId + "/" + choice);
                }
                var next = resolver.ResolvePartQuest(
                    progression, state, abilities, dayKind, slot, girl);
                var nextPosition = "day0:" + dayKind + "/" + slot;
                for (var nextDay = 0;
                     nextDay <= delayDays + 1 && next == null;
                     nextDay++)
                {
                    if (nextDay > 0)
                    {
                        progression.Calendar.AdvanceDay();
                    }
                    for (var nextDayKind = 0; nextDayKind <= 10 && next == null;
                         nextDayKind++)
                    {
                        for (var nextSlot = 0;
                             nextSlot < 4 && next == null;
                             nextSlot++)
                        {
                            next = resolver.ResolvePartQuest(
                                progression, state, abilities,
                                nextDayKind, nextSlot, girl);
                            if (next != null)
                            {
                                nextPosition = "day" + nextDay + ":" +
                                    nextDayKind + "/" + nextSlot;
                            }
                        }
                    }
                }
                outcomes.Add((choice == 0 ? "first" : "last") + "=" +
                    state.ReadGlobal(33) + "/" +
                    LovePlusFriendQuestState.ReadActionCount(state, questId) + "/" +
                    (LovePlusFriendQuestState.IsFinished(state, questId) ? "finished" :
                        LovePlusFriendQuestState.IsFailed(state, questId) ? "failed" :
                        LovePlusFriendQuestState.IsActive(state, questId) ? "active" :
                        "other") + "/" +
                    (next == null ? "none" :
                        next.EventState.Token.ToString("x16") + "@" + nextPosition));
                if (next != null &&
                    next.EventState.Token ==
                        ((offerToken & ~0xfffful) | 3ul))
                {
                    LovePlusFriendScheduleEventResolver.PrepareForExecution(
                        next.EventState, state, progression.Calendar.Day);
                    RunEntry(state, session, loaded, 3, 0);
                    var resultStatus = QuestStatusRows(state);
                    LovePlusFriendScheduleEventResolver.RecordSuccessfulCompletion(
                        next.EventState, state);
                    Require(resultStatus.SequenceEqual(QuestStatusRows(state)) &&
                            LovePlusFriendQuestState.IsFinished(state, questId),
                        "original ToDo result must finish without scheduler synthesis: " +
                        questId + "/" + choice);
                    outcomes[outcomes.Count - 1] += "=>finished";
                }
            }
            return questId + ":" + string.Join("|", outcomes);
        }

        private static void VerifyQuest140CandidateAfterAction(
            LovePlusScenarioPlayerSession session,
            LovePlusLoadedScenario loaded,
            ulong offerToken)
        {
            var state = new ScenarioGameState();
            FriendOriginalComponentFixture.Introduce(state, 1);
            state.WriteGlobal(33, 140);
            LovePlusFriendQuestState.Activate(state, 140);
            var progression = new LovePlusProgressionState(
                originalDate: new LovePlusOriginalCalendarDate(
                    2026, 9, 15, "quest-condition-regression"));
            progression.Relationship(1).SetTokimeki(20);
            var resolver = new LovePlusFriendScheduleEventResolver(
                LovePlusFriendConditionDatabase.LoadFromResources());
            var abilities = new LovePlusPlayerAbilityState(state);
            var candidate = resolver.ResolvePartQuest(
                progression, state, abilities, dayKind: 1, slot: 1,
                metadataIndex: 1);
            Require(candidate != null &&
                    candidate.EventState.Token == ((offerToken & ~0xfffful) | 5ul),
                "original active quest 140 must resolve its action entry");
            LovePlusFriendScheduleEventResolver.PrepareForExecution(
                candidate.EventState, state, 0);
            RunEntry(state, session, loaded, 5, 0);
            LovePlusFriendScheduleEventResolver.RecordSuccessfulCompletion(
                candidate.EventState, state);
            candidate = resolver.ResolvePartQuest(
                progression, state, abilities, dayKind: 1, slot: 1,
                metadataIndex: 1);
            Require(LovePlusFriendQuestState.IsActive(state, 140) &&
                    LovePlusFriendQuestState.ReadActionCount(state, 140) == 1 &&
                    state.ReadBitFlag(0x02000032u) == 0 &&
                    state.ReadBitFlag(0x02000033u) == 0 &&
                    candidate != null &&
                    candidate.EventState.Token == ((offerToken & ~0xfffful) | 5ul),
                "original quest 140 first choice only counts an action and remains active");
            LovePlusFriendScheduleEventResolver.PrepareForExecution(
                candidate.EventState, state, 0);
            RunEntry(state, session, loaded, 5, -1);
            LovePlusFriendScheduleEventResolver.RecordSuccessfulCompletion(
                candidate.EventState, state);
            Require(LovePlusFriendQuestState.IsActive(state, 140),
                "scheduler must not complete quest 140 before original result entry");
            candidate = resolver.ResolvePartQuest(
                progression, state, abilities, dayKind: 1, slot: 1,
                metadataIndex: 1);
            Debug.Log("LOVEPLUS_FRIEND_QUEST140_POST_ACTION: count=" +
                LovePlusFriendQuestState.ReadActionCount(state, 140) +
                " flag32=" + state.ReadBitFlag(0x02000032u) +
                " flag33=" + state.ReadBitFlag(0x02000033u) +
                " candidate=" + (candidate == null
                    ? "none" : candidate.EventState.Token.ToString("x16")));
            Require(LovePlusFriendQuestState.ReadActionCount(state, 140) == 2 &&
                    state.ReadBitFlag(0x02000032u) == 1 &&
                    state.ReadBitFlag(0x02000033u) == 1 &&
                    candidate != null &&
                    candidate.EventState.Token == ((offerToken & ~0xfffful) | 3ul),
                "original quest 140 action must expose its finish entry through the condition graph");
            LovePlusFriendScheduleEventResolver.PrepareForExecution(
                candidate.EventState, state, 0);
            RunEntry(state, session, loaded, 3, 0);
            LovePlusFriendScheduleEventResolver.RecordSuccessfulCompletion(
                candidate.EventState, state);
            Require(LovePlusFriendQuestState.IsFinished(state, 140),
                "original quest 140 natural action-to-finish path did not complete");
            Debug.Log("LOVEPLUS_FRIEND_QUEST140_NATURAL_COMPLETION_OK");
        }

        private static void VerifyQuest160DeadlineCandidate(
            LovePlusScenarioPlayerSession session,
            LovePlusLoadedScenario loaded,
            ulong offerToken)
        {
            var state = new ScenarioGameState();
            FriendOriginalComponentFixture.Introduce(state, 2);
            state.WriteGlobal(33, 160);
            LovePlusFriendQuestState.Activate(state, 160);
            LovePlusFriendQuestState.Arrange(state, 160, 0);
            var progression = new LovePlusProgressionState(
                originalDate: new LovePlusOriginalCalendarDate(
                    2026, 9, 1, "quest-condition-regression"));
            progression.Relationship(2).SetTokimeki(20);
            var resolver = new LovePlusFriendScheduleEventResolver(
                LovePlusFriendConditionDatabase.LoadFromResources());
            var abilities = new LovePlusPlayerAbilityState(state);
            var candidate = resolver.ResolvePartQuest(
                progression, state, abilities, dayKind: 1, slot: 0,
                metadataIndex: 2);
            Require(candidate != null &&
                    candidate.EventState.Token == ((offerToken & ~0xfffful) | 5ul),
                "original active quest 160 must resolve its action entry");
            LovePlusFriendScheduleEventResolver.PrepareForExecution(
                candidate.EventState, state, 0);
            RunEntry(state, session, loaded, 5, -1);
            LovePlusFriendScheduleEventResolver.RecordSuccessfulCompletion(
                candidate.EventState, state);
            Require(LovePlusFriendQuestState.IsActive(state, 160) &&
                    LovePlusFriendQuestState.ReadActionCount(state, 160) == 1 &&
                    state.ReadBitFlag(0x03000032u) == 0 &&
                    state.ReadBitFlag(0x03000033u) == 0,
                "original quest 160 first action must remain in progress");
            candidate = resolver.ResolvePartQuest(
                progression, state, abilities, dayKind: 1, slot: 0,
                metadataIndex: 2);
            Require(candidate != null &&
                    candidate.EventState.Token == ((offerToken & ~0xfffful) | 5ul),
                "original quest 160 must allow another action before the deadline");
            LovePlusFriendScheduleEventResolver.PrepareForExecution(
                candidate.EventState, state, 0);
            RunEntry(state, session, loaded, 5, 0);
            LovePlusFriendScheduleEventResolver.RecordSuccessfulCompletion(
                candidate.EventState, state);
            var progressingChoices = new List<int>();
            for (var attempt = 0;
                 attempt < 4 && state.ReadBitFlag(0x03000032u) == 0;
                 attempt++)
            {
                candidate = resolver.ResolvePartQuest(
                    progression, state, abilities, dayKind: 1, slot: 0,
                    metadataIndex: 2);
                Require(candidate != null &&
                        candidate.EventState.Token ==
                            ((offerToken & ~0xfffful) | 5ul),
                    "quest 160 action entry disappeared before the deadline");
                var previousProgress = state.ReadU8Flag(0x0300000au);
                ScenarioGameState progressed = null;
                var chosenChoice = -2;
                foreach (var choice in new[] { 0, 1, 2, 3, -1 })
                {
                    var trial = ScenarioGameState.FromSnapshot(
                        state.CaptureSnapshot());
                    try
                    {
                        LovePlusFriendScheduleEventResolver.PrepareForExecution(
                            candidate.EventState, trial, 0);
                        RunEntry(trial, session, loaded, 5, choice);
                        LovePlusFriendScheduleEventResolver.RecordSuccessfulCompletion(
                            candidate.EventState, trial);
                    }
                    catch (ArgumentOutOfRangeException)
                    {
                        continue;
                    }
                    if (trial.ReadU8Flag(0x0300000au) <= previousProgress)
                    {
                        continue;
                    }
                    progressed = trial;
                    chosenChoice = choice;
                    break;
                }
                Require(progressed != null,
                    "original quest 160 has no progressing choice at attempt " +
                    attempt);
                state = progressed;
                abilities = new LovePlusPlayerAbilityState(state);
                progressingChoices.Add(chosenChoice);
            }
            Require(LovePlusFriendQuestState.ReadActionCount(state, 160) < 6 &&
                    state.ReadU8Flag(0x0300000au) >= 3 &&
                    state.ReadBitFlag(0x03000032u) == 1 &&
                    state.ReadBitFlag(0x03000033u) == 0,
                "original quest 160 requires three progressing actions before six total actions");
            for (var day = 0; day < 6; day++)
            {
                progression.Calendar.AdvanceDay();
            }
            candidate = resolver.ResolvePartQuest(
                progression, state, abilities, dayKind: 1, slot: 0,
                metadataIndex: 2);
            Debug.Log("LOVEPLUS_FRIEND_QUEST160_AT_DEADLINE: count=" +
                LovePlusFriendQuestState.ReadActionCount(state, 160) +
                " u8a=" + state.ReadU8Flag(0x0300000au) +
                " choices=" + string.Join(",", progressingChoices) +
                " flag32=" + state.ReadBitFlag(0x03000032u) +
                " flag33=" + state.ReadBitFlag(0x03000033u) +
                " candidate=" + (candidate == null
                    ? "none" : candidate.EventState.Token.ToString("x16")));
            Require(candidate != null &&
                    candidate.EventState.Token ==
                        ((offerToken & ~0xfffful) | 3ul),
                "original quest 160 success flag must expose its finish entry at the deadline");
            LovePlusFriendScheduleEventResolver.PrepareForExecution(
                candidate.EventState, state, 6);
            RunEntry(state, session, loaded, 3, 0);
            LovePlusFriendScheduleEventResolver.RecordSuccessfulCompletion(
                candidate.EventState, state);
            Require(LovePlusFriendQuestState.IsFinished(state, 160),
                "original quest 160 result entry must finish its natural success path");
            Debug.Log("LOVEPLUS_FRIEND_QUEST160_NATURAL_COMPLETION_OK");

            var failedState = new ScenarioGameState();
            FriendOriginalComponentFixture.Introduce(failedState, 2);
            failedState.WriteGlobal(33, 160);
            LovePlusFriendQuestState.Activate(failedState, 160);
            LovePlusFriendQuestState.Arrange(failedState, 160, 0);
            var failedProgression = new LovePlusProgressionState(
                originalDate: new LovePlusOriginalCalendarDate(
                    2026, 9, 1, "quest-deadline-regression"));
            failedProgression.Relationship(2).SetTokimeki(20);
            for (var day = 0; day < 6; day++)
            {
                failedProgression.Calendar.AdvanceDay();
            }
            var failedCandidate = resolver.ResolvePartQuest(
                failedProgression, failedState,
                new LovePlusPlayerAbilityState(failedState), dayKind: 1,
                slot: 0, metadataIndex: 2);
            Require(failedCandidate != null &&
                    failedCandidate.EventState.Token ==
                        ((offerToken & ~0xfffful) | 4ul),
                "original quest 160 without enough progress must expose failure at the deadline");
            LovePlusFriendScheduleEventResolver.PrepareForExecution(
                failedCandidate.EventState, failedState, 6);
            RunEntry(failedState, session, loaded, 4, 0);
            LovePlusFriendScheduleEventResolver.RecordSuccessfulCompletion(
                failedCandidate.EventState, failedState);
            Require(LovePlusFriendQuestState.IsFailed(failedState, 160),
                "original quest 160 failure entry must finish its natural deadline path");
            Debug.Log("LOVEPLUS_FRIEND_QUEST160_NATURAL_FAILURE_OK");
        }

        private static string[] QuestStatusRows(ScenarioGameState state) =>
            state.SnapshotNativeValues()
                .Where(value => value.Key >= 0xA5F20000u &&
                                value.Key <= 0xA5F203E7u)
                .OrderBy(value => value.Key)
                .Select(value => value.Key + ":" + value.Value)
                .ToArray();

        internal static ScenarioRuntime RunEntry(
            ScenarioGameState state,
            LovePlusScenarioPlayerSession session,
            LovePlusLoadedScenario loaded,
            int selector,
            int choiceIndex,
            LovePlusProgressionState progression = null,
            Func<int, int> choose = null)
        {
            var commands = session.CreateCommandRegistry();
            if (progression != null)
            {
                LovePlusFriendModePortableCommands.Register(
                    commands, progression, _ => { },
                    (girl, name) => Require(girl < LovePlusProgressionState.GirlCount,
                        name + " requires a valid heroine"),
                    _ => { }, _ => { });
            }
            var runtime = new ScenarioRuntime(
                state, commands,
                new SceneDataPresentationDispatchHandler(
                    loaded.Presentations, session.Presentation),
                loaded.Scripts);
            var status = runtime.Start(loaded.ScenarioObject, selector);
            var resumes = 0;
            while (status == ScenarioRuntimeStatus.Suspended && resumes++ < 1024)
            {
                var ticket = runtime.PendingTicket;
                Require(ticket != null, "original quest entry suspended without a ticket");
                status = runtime.Resume(ticket,
                    ticket.Kind == ScenarioTicketKind.Choice
                        ? ticket.EncodeChoiceIndex(choose != null
                            ? choose(checked((int)ticket.Payload))
                            : choiceIndex < 0
                            ? checked((int)ticket.Payload - 1)
                            : choiceIndex)
                        : 0);
            }
            Require(status == ScenarioRuntimeStatus.Completed,
                "original quest entry " + selector + " did not complete: " +
                (runtime.Error?.Message ?? status.ToString()) + " after " + resumes +
                " resumes, ticket " + runtime.PendingTicket);
            return runtime;
        }

        private static uint NativeKey(uint functionId, uint selector) =>
            unchecked(0xA5000000u + functionId * 65537u + selector);

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
