using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class FriendModeHomeLifecycleSmokeTest
    {
        [MenuItem("LovePlus/Verify Friend Mode Home Lifecycle")]
        public static void RunFromMenu()
        {
            RunAll();
            EditorUtility.DisplayDialog(
                "LovePlus",
                "Friend Mode Home lifecycle passed.",
                "OK");
        }

        public static void RunFromCommandLine()
        {
            try
            {
                RunAll();
                Debug.Log("LOVEPLUS_FRIEND_MODE_HOME_LIFECYCLE_OK");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        public static void RunTodoParityFromCommandLine()
        {
            try
            {
                TestOrdinaryMailRunsOncePerMorning();
                TestOriginalProactiveMailComposeAndEffects();
                TestFriendTodoParityFixes();
                Debug.Log("LOVEPLUS_FRIEND_TODO_PARITY_OK");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        internal static void RunAll()
        {
            TestContactExchangeUsesOriginalTokens();
            TestTelephoneContactGateAndPersistence();
            TestDayEndMailPriorityAndBlocker();
            TestDayEndMailConsumeExactlyOnce();
            TestMailDictionaryContract();
            TestMailNativeTableContract();
            TestOriginalRandomAndMailEligibility();
            TestOrdinaryMailRunsOncePerMorning();
            TestMailTextResourceRouting();
            TestOriginalMailReplyOptionsAndEffects();
            TestOriginalMailToDoProgressEffects();
            TestOriginalQuestMailProductionAndPersistence();
            TestOriginalHintMailProducer();
            TestOriginalOverdueQuestMail();
            TestOriginalProactiveMailComposeAndEffects();
            TestFriendTodoParityFixes();
            TestCalendarDayKindUsesOriginalDate();
            TestFriendModeStateAndRelationshipPersistence();
            TestNativeMailStorage();
            TestPendingMailQueue();
            TestPendingMailOwnerPause();
        }

        private static void TestPendingMailOwnerPause()
        {
            for (var slot = 0; slot <= 4; slot++)
            for (var child = 0; child <= 1; child++)
            for (var closed = 0; closed <= 1; closed++)
            for (var busy = 0; busy <= 1; busy++)
            {
                var p = new LovePlusProgressionState();
                var queue = p.FriendMode.Communications.PendingMail;
                queue.Enqueue(594, 0, new ScenarioGameState());
                queue.UpdateOwner(p, slot, child != 0, closed != 0, busy != 0);
                var ownerGate = (slot == 0 || slot == 4) && busy != 0;
                Require(queue.ElapsedUnits == (child != 0 || closed != 0 || ownerGate ? 0 : 30000000L) &&
                    queue.SuppressNextPulse == (child == 0 && closed == 0 && ownerGate),
                    "original owner pause prefix matrix " + slot + "/" + child + "/" + closed + "/" + busy);
            }

            var paused = new LovePlusProgressionState();
            var state = new ScenarioGameState();
            var pending = paused.FriendMode.Communications.PendingMail;
            pending.Enqueue(594, 0, state);
            pending.UpdateOwner(paused, 0, ownerStateBlocked: true);
            pending.UpdateOwner(paused, 0, childPagePaused: true);
            pending.UpdateOwner(paused, 0, closed: true);
            Require(pending.SuppressNextPulse && pending.ElapsedUnits == 0,
                "child pause and shutdown must preserve an already latched suppression bit");
            pending.UpdateOwner(paused, 0);
            var save = LovePlusSaveCodec.Capture(paused, state, 1);
            var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(save)));
            var restoredQueue = restored.Progression.FriendMode.Communications.PendingMail;
            Require(restoredQueue.SuppressNextPulse && restoredQueue.ElapsedUnits == 30000000L,
                "resume suppression survives JSON save/restore before a whole tick");
            var remaining = restoredQueue.Capture()[0].remaining_ticks;
            restoredQueue.AdvanceOwner(restored.Progression, updates: 33);
            Require(!restoredQueue.SuppressNextPulse && restoredQueue.Capture()[0].remaining_ticks == remaining,
                "restored suppression is consumed once on the first whole tick");
            save.progression.friend_mode.schema = 5;
            Require(!LovePlusSaveCodec.Restore(save).Progression.FriendMode.Communications.PendingMail.SuppressNextPulse,
                "schema 5 has no recoverable original pause bit; do not invent one");

            var catalog = LovePlusFriendMailNativeCatalog.LoadFromResources();
            for (var steps = 0; steps < 160; steps += 7)
            {
                var singles = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Capture(paused, state, 1)).Progression;
                var batch = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Capture(paused, state, 1)).Progression;
                for (var frame = 0; frame < steps; frame++)
                    singles.FriendMode.Communications.PendingMail.AdvanceOwner(singles, catalog: catalog);
                batch.FriendMode.Communications.PendingMail.AdvanceOwner(batch, updates: steps, catalog: catalog);
                var expected = LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(singles, state, 1,
                    DateTimeOffset.Parse("2026-09-20T00:00:00Z")));
                var actual = LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(batch, state, 1,
                    DateTimeOffset.Parse("2026-09-20T00:00:00Z")));
                Require(actual == expected, "batched owner steps match individual native pulses at " + steps);
            }
        }

        private static void TestPendingMailQueue()
        {
            var paused = new LovePlusProgressionState();
            var pausedQueue = paused.FriendMode.Communications.PendingMail;
            pausedQueue.Enqueue(594, 0, new ScenarioGameState());
            var initialDelay = pausedQueue.Capture()[0].remaining_ticks;
            pausedQueue.AdvanceOwner(paused, updates: 1, suppressed: true);
            pausedQueue.AdvanceOwner(paused, updates: 99);
            Require(pausedQueue.Count == 1 && pausedQueue.Capture()[0].remaining_ticks == initialDelay - 2,
                "native resume suppression must survive sub-tick updates and skip exactly one pulse");
            var progression = new LovePlusProgressionState();
            var state = new ScenarioGameState();
            var queue = progression.FriendMode.Communications.PendingMail;
            queue.Enqueue(594, 0, state);
            var delay = queue.Capture()[0].remaining_ticks;
            var rngBefore = state.CaptureSnapshot().random_state_words;
            Require(!queue.Enqueue(594, 0, state) && queue.Capture()[0].remaining_ticks == delay &&
                !rngBefore.SequenceEqual(state.CaptureSnapshot().random_state_words),
                "pending dedup retains countdown but still consumes delay RNG");
            queue.Enqueue(594, 1, state);
            queue.Enqueue(595, 0, state);
            queue.Enqueue(596, 0, state);
            queue.Enqueue(597, 0, state);
            Require(queue.Capture().Select(value => value.native_mail_id)
                .SequenceEqual(new[] { 594, 595, 596, 597 }) && queue.Capture()[0].girl_selector == 1,
                "native pending capacity four evicts FIFO, with heroine in duplicate key");
            var save = LovePlusSaveCodec.Capture(progression, state, revision: 1);
            save.progression.friend_mode.pending_mail[0].remaining_ticks = 0;
            var restored = LovePlusSaveCodec.Restore(save).Progression;
            var pending = restored.FriendMode.Communications.PendingMail;
            var catalog = LovePlusFriendMailNativeCatalog.LoadFromResources();
            var rows = pending.Capture();
            Require(pending.AdvanceOwner(restored, updates: 34, suppressed: true, catalog: catalog).Count == 0 &&
                pending.Capture().Select(value => value.remaining_ticks).SequenceEqual(rows.Select(value => value.remaining_ticks)),
                "suppressed pulse consumes elapsed whole ticks without reducing pending delays");
            Require(pending.AdvanceOwner(restored, updates: 0, slotChanged: true, suppressed: true,
                catalog: catalog).Count == 3 && pending.Count == 1 && pending.Capture()[0].remaining_ticks == 0,
                "slot change overrides suppression, but never delivers zero-delay native records");
            for (var delta = -128; delta <= 127; delta++)
                Require(LovePlusFriendPendingMail.IncomingFeelingDelta(delta) ==
                    (delta / 4 == 0 ? 1 : delta / 4), "Friend incoming signed-byte scaling " + delta);

            var duplicate = LovePlusSaveCodec.Capture(progression, state, revision: 1);
            duplicate.progression.friend_mode.pending_mail[1] = duplicate.progression.friend_mode.pending_mail[0];
            var rejected = false;
            try { LovePlusSaveCodec.Restore(duplicate); }
            catch (FormatException) { rejected = true; }
            Require(rejected, "malformed duplicate pending queue is rejected");
            save.progression.friend_mode.schema = 4;
            Require(LovePlusSaveCodec.Restore(save).Progression.FriendMode.Communications.PendingMail.Count == 0,
                "old schema mail is not re-enqueued or rewarded on migration");

            var saturated = new LovePlusProgressionState(day: 21, dayPart: 0);
            saturated.Relationship(0).SetCharacterType(0);
            saturated.Relationship(0).AddFeeling(255);
            var saturatedState = new ScenarioGameState();
            saturatedState.WriteBitFlag(0x94000005u, 1);
            var incoming = saturated.FriendMode.Communications.ReceiveNative(0, 1, 21, 0);
            LovePlusFriendModeMailReplyResolver.Send(saturated, incoming.Id, 6, saturatedState, catalog);
            Require(saturated.Relationship(0).Feeling == 255,
                "native reply Feeling stays saturated; independent owner sendinfo cannot reduce it");
        }

        public static void RunMailStorageFromCommandLine()
        {
            try
            {
                TestNativeMailStorage();
                Debug.Log("LOVEPLUS_FRIEND_MAIL_STORAGE_OK");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        private static void TestNativeMailStorage()
        {
            var progression = new LovePlusProgressionState();
            var state = new ScenarioGameState();
            var box = progression.FriendMode.Communications;
            for (var i = 0; i < 120; i++)
            {
                var incoming = box.ReceiveNative(0, 1784, 0, 0);
                var sent = box.SendNative(0, 6, 0, 0);
                Require(incoming.NativeSlotIndex == i && sent.NativeSlotIndex == i,
                    "original inbox and outbox each have independent physical slots");
                if (i < 100)
                    Require(box.SetProtected(incoming.Id, true) && box.SetProtected(sent.Id, true),
                        "each native direction permits 100 protected records");
            }
            Require(box.Mail.Count == 240 && !box.SetProtected(box.Mail[200].Id, true),
                "native protection quota rejects the 101st, not the 101st stored mail");
            var evictedIncoming = box.Mail[200];
            var evictedSent = box.Mail[201];
            var newIncoming = box.ReceiveNative(0, 1783, 0, 0);
            var newSent = box.SendNative(0, 7, 0, 0);
            Require(newIncoming.NativeSlotIndex == 100 && newSent.NativeSlotIndex == 100 &&
                    !box.Mail.Contains(evictedIncoming) && !box.Mail.Contains(evictedSent) &&
                    box.NativeOrder(LovePlusFriendMailDirection.Incoming)[0] == newIncoming &&
                    box.NativeOrder(LovePlusFriendMailDirection.Outgoing)[0] == newSent,
                "full native owner recycles oldest unprotected and sorts newest first");
            Require(box.Mail.Select(value => value.Id).Distinct().Count() == 240,
                "recycling produces unique persistent mail identities");
            var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(
                LovePlusSaveCodec.Capture(progression, state, 1, DateTimeOffset.UnixEpoch))));
            box = restored.Progression.FriendMode.Communications;
            Require(box.IncomingSequence == 121 && box.OutgoingSequence == 121 &&
                    box.Mail.Count(value => value.IsProtected) == 200 &&
                    !box.Mail.Any(value => value.IsLegacyRetained), "new mailbox roundtrip preserves native metadata");
            var oldest = box.NativeOrder(LovePlusFriendMailDirection.Incoming).Last();
            Require(box.SetProtected(oldest.Id, false), "unprotect remains available at quota");
            Require(box.ReceiveNative(0, 1783, 0, 0).NativeSlotIndex == oldest.NativeSlotIndex,
                "unprotected oldest record becomes the next full-box candidate");
            foreach (var item in box.Mail.ToArray()) box.Delete(item.Id);
            var afterDelete = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Capture(
                restored.Progression, restored.ScenarioState, 2, DateTimeOffset.UnixEpoch));
            Require(afterDelete.Progression.FriendMode.Communications.ReceiveNative(0, 1783, 0, 0)
                    .NativeSequence == 123, "deleting all mail does not reset native sequence");

            // Raw native comparisons are unsigned, including overflow and ties.
            var snapshot = LovePlusSaveCodec.Capture(progression, state, 1, DateTimeOffset.UnixEpoch);
            foreach (var row in snapshot.progression.friend_mode.mail)
            {
                row.protected_mail = false;
                row.native_sequence = 0;
            }
            snapshot.progression.friend_mode.incoming_mail_sequence = uint.MaxValue;
            var tied = LovePlusSaveCodec.Restore(snapshot).Progression.FriendMode.Communications;
            var wrapped = tied.ReceiveNative(0, 1783, 0, 0);
            Require(wrapped.NativeSequence == 0 && wrapped.NativeSlotIndex == 119,
                "equal sequence recycles highest physical index; native counter wraps u32");

            progression = new LovePlusProgressionState();
            box = progression.FriendMode.Communications;
            for (var i = 0; i < 120; i++) box.ReceiveNative(0, 1784, 0, 0);
            snapshot = LovePlusSaveCodec.Capture(progression, state, 1, DateTimeOffset.UnixEpoch);
            snapshot.progression.friend_mode.schema = 3;
            var legacy = LovePlusSaveCodec.Restore(snapshot).Progression.FriendMode.Communications;
            Require(legacy.Mail.All(value => value.IsLegacyRetained && !value.IsProtected) &&
                    legacy.TryReceiveNative(0, 1783, 0, 0) == null &&
                    legacy.SendNative(0, 6, 0, 0) != null,
                "old inbox stays intact without inventing native lock bits or blocking the outbox");
            var released = legacy.Mail[7];
            legacy.ReleaseLegacyRetention(released.Id);
            Require(legacy.ReceiveNative(0, 1783, 0, 0).NativeSlotIndex == released.NativeSlotIndex &&
                    legacy.Mail.Count(value => value.IsLegacyRetained) == 119,
                "only explicitly released old mail becomes recyclable");

            progression = new LovePlusProgressionState();
            for (var i = 0; i < 120; i++) progression.FriendMode.Communications.SendNative(0, 6, 0, 0);
            snapshot = LovePlusSaveCodec.Capture(progression, state, 1, DateTimeOffset.UnixEpoch);
            snapshot.progression.friend_mode.schema = 3;
            var fullOutbox = LovePlusSaveCodec.Restore(snapshot);
            var replyTarget = fullOutbox.Progression.FriendMode.Communications.ReceiveNative(0, 1, 0, 0);
            var rejected = false;
            try
            {
                LovePlusFriendModeMailReplyResolver.Send(fullOutbox.Progression, replyTarget.Id, 6,
                    fullOutbox.ScenarioState);
            }
            catch (InvalidOperationException) { rejected = true; }
            Require(rejected && !replyTarget.IsRead && !replyTarget.IsReplied &&
                    fullOutbox.Progression.Relationship(0).Tokimeki == 0,
                "retained full outbox rejects before marking incoming replied or awarding send effects");
            var migratedAgain = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Capture(fullOutbox.Progression,
                fullOutbox.ScenarioState, 2, DateTimeOffset.UnixEpoch));
            Require(migratedAgain.Progression.FriendMode.Communications.Mail.Count(value => value.IsLegacyRetained) == 120,
                "saving schema 4 cannot silently release compatibility-retained old mail");
        }

        private static void RetainMailbox(ref LovePlusProgressionState progression, ref ScenarioGameState state)
        {
            // Allocation-failure fixture: compatibility retention, NOT 120
            // protected native records (the native UI permits only 100).
            var save = LovePlusSaveCodec.Capture(progression, state, 1,
                DateTimeOffset.Parse("2026-09-20T00:00:00Z"));
            foreach (var mail in save.progression.friend_mode.mail) mail.legacy_retained = true;
            var restored = LovePlusSaveCodec.Restore(save);
            progression = restored.Progression;
            state = restored.ScenarioState;
        }

        public static void RunOverdueMailFromCommandLine()
        {
            try
            {
                TestOriginalOverdueQuestMail();
                Debug.Log("LOVEPLUS_FRIEND_OVERDUE_MAIL_OK");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        private static void TestOriginalOverdueQuestMail()
        {
            var progression = new LovePlusProgressionState();
            var state = new ScenarioGameState();
            LovePlusFriendQuestState.Activate(state, 120);
            LovePlusFriendQuestState.Arrange(state, 120, 0);
            LovePlusFriendQuestNativeTable.TryGet(120, out _, out var days);
            for (var day = 0; day <= days; day++) progression.Calendar.AdvanceDay();
            state.WriteBitFlag(0x01000033, 1);
            LovePlusFriendQuestMailResolver.GenerateForTimeBand(progression, state, 6);
            Require(progression.FriendMode.Communications.Mail.Any(mail => mail.NativeMailId == 1783),
                "overdue successful quest must deliver original route-zero result mail 1783");
            Require(LovePlusFriendQuestState.IsFinished(state, 120) &&
                    !LovePlusFriendQuestState.IsActive(state, 120),
                "result delivery must complete the active quest through its owner");

            var catalog = LovePlusFriendMailNativeCatalog.LoadFromResources();
            for (var quest = 120; quest < 179; quest++)
            for (var route = 0; route < 3; route++)
            for (var success = 0; success < 2; success++)
            for (var count = 0; count < 4; count++)
            {
                if (!LovePlusFriendQuestNativeTable.TryGet(quest, out _, out days)) continue;
                progression = new LovePlusProgressionState();
                state = new ScenarioGameState();
                var girl = (quest - 120) / 20;
                var successFlag = new uint[] { 0x01000033, 0x02000032, 0x03000032 }[girl];
                var elapsedFlag = new uint[] { 0x01000034, 0x02000033, 0x03000033 }[girl];
                var overrides = new Dictionary<int, uint>
                {
                    { 145, 0x0200000c }, { 167, 0x0300000d }, { 168, 0x0300000e },
                    { 171, 0x03000011 }, { 174, 0x03000014 }
                };
                var routeFlags = new uint[,] { { 0x94000008, 0x94000012 },
                    { 0x8b000007, 0x8b000012 }, { 0x81000008, 0x81000012 } };
                if (route > 0) state.WriteBitFlag(routeFlags[girl, route - 1], 1);
                state.WriteBitFlag(successFlag, (uint)success);
                state.WriteBitFlag(elapsedFlag, 1);
                LovePlusFriendQuestState.Activate(state, quest);
                LovePlusFriendQuestState.Arrange(state, quest, 0);
                state.WriteNativeValue(LovePlusFriendQuestState.ActionCountKey((uint)quest), (uint)count);
                var passed = success != 0;
                if (overrides.TryGetValue(quest, out var flag))
                {
                    state.WriteU8Flag(flag, (uint)count);
                    passed = count >= 3;
                }
                var relationship = progression.Relationship((uint)girl);
                relationship.SetTokimeki(20);
                relationship.AddFeeling(70);
                var beforeFeeling = relationship.Feeling;
                for (var day = 0; day < days; day++) progression.Calendar.AdvanceDay();
                LovePlusFriendQuestMailResolver.GenerateForTimeBand(progression, state, 6, catalog);
                Require(LovePlusFriendQuestState.IsActive(state, quest), "deadline equality is not overdue");
                Require(progression.FriendMode.Communications.Mail.Count == 0, "no result at equality");
                progression.Calendar.AdvanceDay();
                LovePlusFriendQuestMailResolver.GenerateForTimeBand(progression, state, 5, catalog);
                Require(LovePlusFriendQuestState.IsActive(state, quest), "only result band finalizes overdue quest");
                LovePlusFriendQuestMailResolver.GenerateForTimeBand(progression, state, 6, catalog);
                var expectedMail = 1783 + route * 2 + (passed ? 0 : 1);
                var message = progression.FriendMode.Communications.Mail.Single();
                Require(message.NativeMailId == expectedMail && message.GirlSelector == girl,
                    "original result mail and recipient " + quest + "/" + route);
                Require(!LovePlusFriendQuestState.IsActive(state, quest) &&
                        (passed ? LovePlusFriendQuestState.IsFinished(state, quest) :
                            LovePlusFriendQuestState.IsFailed(state, quest)), "owner terminal state " + quest);
                var small = new[] { 0, 1, 2, 5, 10 }.Contains((quest - 120) % 20);
                var affectionDelta = small ? (passed ? 8 : 4) : (passed ? 15 : 5);
                Require(relationship.Tokimeki == LovePlusFriendModeNativeRules.ApplyFriendModeAffectionDelta(
                        20, affectionDelta, (uint)girl, state), "original capped affection " + quest);
                var received = catalog.Condition(expectedMail).RelationshipDelta / 4;
                var intermediate = LovePlusFriendModeNativeRules.ApplyGirlFeelingDelta(beforeFeeling,
                    received == 0 ? 1 : received);
                var feelingDelta = passed ? new[] { 15, 20, 30 }[route] :
                    (count >= 2 ? -5 : count == 1 ? -10 : -20);
                Require(relationship.Feeling == LovePlusFriendModeNativeRules.ApplyGirlFeelingDelta(
                    intermediate, feelingDelta), "incoming then result Feeling order " + quest);
                Require(LovePlusFriendQuestState.ReadQuestPoints(state) == (passed ? 4 : 0),
                    "only successful result grants quest points " + quest);
                Require(state.ReadBitFlag(successFlag) == 0 && state.ReadBitFlag(elapsedFlag) == 0,
                    "owner clears shared success and elapsed flags " + quest);
                Require(!LovePlusFriendQuestState.ConsumeScenarioTransition(state, quest),
                    "mail owner must not fabricate a script transition");
                LovePlusFriendQuestMailResolver.GenerateForTimeBand(progression, state, 6, catalog);
                Require(progression.FriendMode.Communications.Mail.Count == 1 &&
                        LovePlusFriendQuestState.ReadQuestPoints(state) == (passed ? 4 : 0),
                    "repeating result band cannot duplicate rewards");
            }

            // Full mailbox and save/reload: retry only after freeing a real slot.
            progression = new LovePlusProgressionState();
            state = new ScenarioGameState();
            LovePlusFriendQuestState.Activate(state, 120);
            LovePlusFriendQuestState.Arrange(state, 120, 0);
            LovePlusFriendQuestNativeTable.TryGet(120, out _, out days);
            for (var day = 0; day <= days; day++) progression.Calendar.AdvanceDay();
            state.WriteBitFlag(0x01000033, 1);
            for (var i = 0; i < LovePlusFriendModeCommunications.MaximumStoredMail; i++)
                progression.FriendMode.Communications.ReceiveNative(0, 1784, 0, 0);
            RetainMailbox(ref progression, ref state);
            var originalFeeling = progression.Relationship(0).Feeling;
            LovePlusFriendQuestMailResolver.GenerateForTimeBand(progression, state, 6, catalog);
            Require(LovePlusFriendQuestState.IsActive(state, 120) && state.ReadBitFlag(0x01000033) == 1 &&
                    progression.Relationship(0).Feeling == originalFeeling &&
                    LovePlusFriendQuestState.ReadQuestPoints(state) == 0,
                "full mailbox does not finalize, reward or clear task flags");
            var save = LovePlusSaveCodec.Capture(progression, state, revision: 1,
                savedAt: DateTimeOffset.Parse("2026-09-17T00:00:00Z"));
            var restore = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(save)));
            progression = restore.Progression;
            state = restore.ScenarioState;
            progression.FriendMode.Communications.Delete(progression.FriendMode.Communications.Mail[0].Id);
            LovePlusFriendQuestMailResolver.GenerateForTimeBand(progression, state, 6, catalog);
            Require(LovePlusFriendQuestState.IsFinished(state, 120) &&
                    LovePlusFriendQuestState.ReadQuestPoints(state) == 4,
                "restored full mailbox can retry when a slot becomes available");
            save = LovePlusSaveCodec.Capture(progression, state, revision: 2,
                savedAt: DateTimeOffset.Parse("2026-09-17T00:00:00Z"));
            restore = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(save)));
            LovePlusFriendQuestMailResolver.GenerateForTimeBand(restore.Progression, restore.ScenarioState, 6, catalog);
            Require(LovePlusFriendQuestState.ReadQuestPoints(restore.ScenarioState) == 4,
                "post-result save/reload cannot pay twice");

            // Clamp the same native scalar used by script command 749.
            LovePlusFriendQuestState.AddQuestPoints(state, int.MaxValue);
            Require(LovePlusFriendQuestState.ReadQuestPoints(state) == 0, "signed overflow precedes clamp");
            LovePlusFriendQuestState.AddQuestPoints(state, 100000001);
            Require(LovePlusFriendQuestState.ReadQuestPoints(state) == 100000000, "native quest point cap");
            LovePlusFriendQuestState.AddQuestPoints(state, -100000001);
            Require(LovePlusFriendQuestState.ReadQuestPoints(state) == 0, "native quest point floor");

            // A removal must not skip the next active record. Order follows IDs,
            // even when tasks were accepted in reverse order.
            progression = new LovePlusProgressionState(day: 30);
            state = new ScenarioGameState();
            foreach (var quest in new[] { 160, 140, 120 })
            {
                LovePlusFriendQuestState.Activate(state, quest);
                LovePlusFriendQuestState.Arrange(state, quest, 0);
                state.WriteBitFlag(new uint[] { 0x01000033, 0x02000032, 0x03000032 }[(quest - 120) / 20], 1);
            }
            LovePlusFriendQuestMailResolver.ObserveOwnerSlot(progression, state, 3, catalog);
            LovePlusFriendQuestMailResolver.ObserveOwnerSlot(progression, state, 4, catalog);
            Require(progression.FriendMode.Communications.Mail.Select(mail => mail.GirlSelector)
                    .SequenceEqual(new[] { 0, 1, 2 }) && LovePlusFriendQuestState.ReadQuestPoints(state) == 12,
                "owner slot transition resolves all overdue records in original ID order");
            LovePlusFriendQuestMailResolver.ObserveOwnerSlot(progression, state, 4, catalog);
            Require(progression.FriendMode.Communications.Mail.Count == 3,
                "observing the same owner slot cannot redeliver results");
            var text = LovePlusFriendMailTextCatalog.LoadFromResources();
            for (var girl = 0; girl < 3; girl++)
            for (var id = 1783; id <= 1788; id++)
                Require(!string.IsNullOrEmpty(text.ResolveIncoming(girl, id)),
                    "native quest result resolves localized original mail text " + girl + "/" + id);
        }

        private static void TestContactExchangeUsesOriginalTokens()
        {
            for (var girl = 0; girl < LovePlusProgressionState.GirlCount; girl++)
            {
                var token = LovePlusFriendModeContactExchangeResolver.TokenForGirl(girl);
                Require(
                    LovePlusFriendModeContactExchangeResolver.TryResolveGirl(
                        token, out var resolvedGirl) && resolvedGirl == girl,
                    "p050 route token preserves heroine identity");
            }
            Require(
                !LovePlusFriendModeContactExchangeResolver.TryResolveGirl(
                    0x1000320003000000ul, out _),
                "unknown p050 object fails closed");

        }

        private static void TestOriginalHintMailProducer()
        {
            var catalog = LovePlusFriendMailNativeCatalog.LoadFromResources();
            var progression = new LovePlusProgressionState(originalDate:
                new LovePlusOriginalCalendarDate(2012, 4, 2, "hint-mail-regression"));
            var state = new ScenarioGameState();
            LovePlusFriendQuestState.Activate(state, 154);
            LovePlusFriendQuestMailResolver.GenerateForTimeBand(progression, state, 2);
            var mail = progression.FriendMode.Communications.Mail.SingleOrDefault();
            Require(mail != null && mail.NativeMailId >= 1720 && mail.NativeMailId <= 1722,
                "original quest 154 morning hint producer must deliver from its first pool");
            Require(state.ReadU8Flag(0x02000014) == 0, "delivery alone does not read the hint");
            Require(LovePlusFriendQuestMailResolver.OpenMail(progression, state, mail.Id, catalog) &&
                    state.ReadU8Flag(0x02000014) == mail.NativeMailId - 1719,
                "opening original hint writes its answer before any reply");
            state.WriteU8Flag(0x02000014, 9);
            Require(!LovePlusFriendQuestMailResolver.OpenMail(progression, state, mail.Id, catalog) &&
                    state.ReadU8Flag(0x02000014) == 9, "already-read mail cannot rewrite the hint");
            LovePlusFriendQuestMailResolver.GenerateForTimeBand(progression, state, 3, catalog);
            Require(mail.IsReplyWindowClosed && state.ReadU8Flag(0x02000015) == mail.NativeMailId - 1719,
                "leaving morning remembers unanswered hint even if already read");
            var repeat = progression.FriendMode.Communications.ReceiveNative(1, 1723, 0, 0);
            LovePlusFriendQuestMailResolver.OpenMail(progression, state, repeat.Id, catalog);
            Require(state.ReadU8Flag(0x02000014) == state.ReadU8Flag(0x02000015),
                "repeat hint copies remembered answer, not its mail ordinal");
            var closed = progression.FriendMode.Communications.ReceiveNative(1, 1720, 0, 0);
            LovePlusFriendQuestMailResolver.GenerateForTimeBand(progression, state, 3, catalog);
            state.WriteU8Flag(0x02000014, 9);
            LovePlusFriendQuestMailResolver.OpenMail(progression, state, closed.Id, catalog);
            Require(state.ReadU8Flag(0x02000014) == 9, "late opening cannot learn an expired hint");

            foreach (var quest in new[] { 131, 134, 154 })
            {
                var girl = quest < 140 ? 0 : 1;
                var timer = girl == 0 ? 0x01000002u : 0x02000002u;
                var block = girl == 0 ? 0x01000033u : 0x02000032u;
                var elapsed = girl == 0 ? 0x01000034u : 0x02000033u;
                progression = new LovePlusProgressionState(originalDate:
                    new LovePlusOriginalCalendarDate(2012, 4, 2, "hint-gates"));
                state = new ScenarioGameState();
                LovePlusFriendQuestState.Activate(state, quest);
                state.WriteBitFlag(block, 1);
                LovePlusFriendQuestMailResolver.GenerateForTimeBand(progression, state, 2, catalog);
                Require(progression.FriendMode.Communications.Mail.Count == 0, "original hint block gate " + quest);
                state.WriteBitFlag(block, 0);
                state.WriteBitFlag(elapsed, 1);
                LovePlusFriendQuestMailResolver.GenerateForTimeBand(progression, state, 2, catalog);
                Require(progression.FriendMode.Communications.Mail.Count == 0, "original hint elapsed gate " + quest);
                state.WriteBitFlag(elapsed, 0);
                LovePlusFriendTimeFlags.SetClock(state, 0, 8);
                LovePlusFriendTimeFlags.Add(state, timer, 3);
                LovePlusFriendTimeFlags.Add(state, timer, 0);
                Require(LovePlusFriendTimeFlags.IsEnabled(state, timer, 0, 23) &&
                        !LovePlusFriendTimeFlags.IsEnabled(state, timer, 1, 8),
                    "Friend add resets today's deadline rather than extending an old deadline");
                LovePlusFriendQuestMailResolver.GenerateForTimeBand(progression, state, 2, catalog);
                Require(progression.FriendMode.Communications.Mail.Count == 0, "time cooldown suppresses mail " + quest);
                var saved = LovePlusSaveCodec.Capture(progression, state, revision: 1,
                    savedAt: DateTimeOffset.Parse("2026-09-17T00:00:00Z"));
                var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(saved)));
                progression = restored.Progression;
                state = restored.ScenarioState;
                Require(LovePlusFriendTimeFlags.IsEnabled(state, timer, 0, 23), "time bank persists separately");
                progression.Calendar.AdvanceDay();
                // Another heroine's expired task must not suppress this one.
                state.WriteBitFlag(0x03000033, 1);
                LovePlusFriendQuestMailResolver.GenerateForTimeBand(progression, state, 2, catalog);
                Require(progression.FriendMode.Communications.Mail.Count == 1, "expired cooldown permits mail " + quest);
            }
            foreach (var quest in new[] { 134, 154 })
            {
                progression = new LovePlusProgressionState(day: 5, originalDate:
                    new LovePlusOriginalCalendarDate(2012, 4, 7, "hint-weekend"));
                state = new ScenarioGameState();
                LovePlusFriendQuestState.Activate(state, quest);
                LovePlusFriendQuestMailResolver.GenerateForTimeBand(progression, state, 2, catalog);
                Require(progression.FriendMode.Communications.Mail.Count == (quest == 134 ? 0 : 1),
                    "only quest 134 excludes weekends " + quest);
            }

            progression = new LovePlusProgressionState();
            state = new ScenarioGameState();
            LovePlusFriendQuestState.Activate(state, 131);
            for (var i = 0; i < 4; i++)
            {
                LovePlusFriendQuestMailResolver.GenerateForTimeBand(progression, state, 2, catalog);
                var alternating = progression.FriendMode.Communications.Mail.Single();
                Require(alternating.NativeMailId == 1693 + i % 2, "hint alternation survives deletion");
                progression.FriendMode.Communications.Delete(alternating.Id);
            }
            progression = new LovePlusProgressionState();
            state = new ScenarioGameState();
            LovePlusFriendQuestState.Activate(state, 154);
            for (var i = 0; i < LovePlusFriendModeCommunications.MaximumStoredMail; i++)
                progression.FriendMode.Communications.ReceiveNative(1, 1720, i, 0);
            RetainMailbox(ref progression, ref state);
            state.WriteU8Flag(0x02000014, 2);
            LovePlusFriendQuestMailResolver.GenerateForTimeBand(progression, state, 2, catalog);
            Require(state.ReadU8Flag(0x02000014) == 2, "failed hint delivery must preserve read hint");
        }

        private static void TestOriginalQuestMailProductionAndPersistence()
        {
            var catalog = LovePlusFriendMailNativeCatalog.LoadFromResources();
            var progression = new LovePlusProgressionState();
            var state = new ScenarioGameState();
            var box = progression.FriendMode.Communications;
            LovePlusFriendQuestState.Activate(state, 167);
            LovePlusFriendQuestMailResolver.ObserveOwnerSlot(progression, state, 0, catalog);
            Require(box.Mail.Count == 0, "initial native owner observation is not a slot change");
            LovePlusFriendQuestMailResolver.ObserveOwnerSlot(progression, state, 4, catalog);
            LovePlusFriendQuestMailResolver.ObserveOwnerSlot(progression, state, 0, catalog);
            var morning = box.Mail.Single();
            Require(morning.NativeMailId >= 1739 && morning.NativeMailId <= 1741 &&
                    morning.GirlSelector == 2 && !morning.IsRead &&
                    LovePlusFriendModeMailReplyResolver.Options(morning, catalog).Count == 3,
                "original morning quest generates a Nene mail with original reply options");
            LovePlusFriendQuestMailResolver.ObserveOwnerSlot(progression, state, 0, catalog);
            Require(box.Mail.Count == 1, "same owner slot must not generate another mail");
            LovePlusFriendQuestMailResolver.ObserveOwnerSlot(progression, state, 1, catalog);
            Require(!morning.IsRead && !morning.IsReplied && morning.IsReplyWindowClosed &&
                    LovePlusFriendModeMailReplyResolver.Options(morning, catalog).Count == 0,
                "leaving morning closes native reply bit without marking mail read/replied");
            RoundTrip();
            morning = box.Mail.Single();
            Require(morning.IsReplyWindowClosed && !morning.IsRead,
                "reply expiry survives JSON save/load independently of read state");
            LovePlusFriendQuestState.Complete(state, 167);
            LovePlusFriendQuestState.Activate(state, 168);
            for (var i = 0; i < 7; i++)
            {
                LovePlusFriendQuestMailResolver.ObserveOwnerSlot(progression, state, 0, catalog);
                LovePlusFriendQuestMailResolver.ObserveOwnerSlot(progression, state, 4, catalog);
                var incoming = box.Mail.Last();
                Require(incoming.NativeMailId == 1745 + (i % 5) * 3,
                    "original sequence survives deletion and resets after fifth delivery: " + i);
                var before = state.ReadU8Flag(0x0300000eu);
                LovePlusFriendModeMailReplyResolver.Send(progression, incoming.Id,
                    catalog.ReplyOptions(incoming.NativeMailId)[0], state, catalog);
                Require(state.ReadU8Flag(0x0300000eu) == before + 1,
                    "generated mail -> original choice -> native quest counter");
                foreach (var mail in box.Mail.ToArray()) box.Delete(mail.Id);
                RoundTrip();
                LovePlusFriendQuestMailResolver.ObserveOwnerSlot(progression, state, 4, catalog);
                Require(box.Mail.Count == 0, "load at same day-end must not replay a delivery");
            }
            LovePlusFriendQuestState.Complete(state, 168);
            LovePlusFriendQuestState.Activate(state, 171);
            // condition.mlp, not the task generator, rejects low Feeling.
            progression.Relationship(2).SetCharacterType(1);
            progression.Relationship(2).AddFeeling(-progression.Relationship(2).Feeling);
            LovePlusFriendQuestMailResolver.GenerateForTimeBand(progression, state, 6, catalog);
            Require(box.Mail.Count == 0, "task generator must respect original Feeling eligibility");
            progression.Relationship(2).AddFeeling(255);
            LovePlusFriendQuestMailResolver.GenerateForTimeBand(progression, state, 6, catalog);
            var evening = box.Mail.Single();
            Require(evening.NativeMailId >= 1760 && evening.NativeMailId <= 1762,
                "native end-of-day band 6 can deliver evening quest mail");
            LovePlusFriendModeMailReplyResolver.Send(progression, evening.Id,
                catalog.ReplyOptions(evening.NativeMailId)[0], state, catalog);
            Require(state.ReadU8Flag(0x03000011u) == 1,
                "evening incoming/reply advances its original U8 counter");
            var count = box.Mail.Count;
            state.WriteBitFlag(LovePlusFriendQuestNativeTable.MailElapsedFlag, 1);
            LovePlusFriendQuestMailResolver.GenerateForTimeBand(progression, state, 6, catalog);
            Require(box.Mail.Count == count, "elapsed flag suppresses task mail production");

            progression = new LovePlusProgressionState();
            state = new ScenarioGameState();
            box = progression.FriendMode.Communications;
            LovePlusFriendQuestState.Activate(state, 168);
            for (var i = 0; i < 4; i++)
                LovePlusFriendQuestMailResolver.GenerateForTimeBand(progression, state, 6, catalog);
            while (box.Mail.Count < LovePlusFriendModeCommunications.MaximumStoredMail)
                box.ReceiveNative(2, 1742, 0, 0);
            RetainMailbox(ref progression, ref state);
            box = progression.FriendMode.Communications;
            LovePlusFriendQuestMailResolver.GenerateForTimeBand(progression, state, 6, catalog);
            Require(box.Mail.Count == LovePlusFriendModeCommunications.MaximumStoredMail,
                "full original mailbox rejects task mail without throwing or expanding capacity");
            foreach (var mail in box.Mail.ToArray()) box.Delete(mail.Id);
            LovePlusFriendQuestMailResolver.GenerateForTimeBand(progression, state, 6, catalog);
            Require(box.Mail.Single().NativeMailId == 1745,
                "original fifth-index reset still occurs when delivery fails");

            progression = new LovePlusProgressionState();
            state = new ScenarioGameState();
            box = progression.FriendMode.Communications;
            box.ReceiveNative(2, 1745, 0, 0);
            box.ReceiveNative(2, 1748, 0, 0);
            LovePlusFriendQuestState.Activate(state, 168);
            LovePlusFriendQuestMailResolver.GenerateForTimeBand(progression, state, 6, catalog);
            Require(box.Mail.Last().NativeMailId == 1751,
                "legacy save migrates demonstrable received sequence mail without inventing deleted history");

            void RoundTrip()
            {
                var saved = LovePlusSaveCodec.Capture(progression, state, revision: 1,
                    savedAt: DateTimeOffset.Parse("2026-09-17T00:00:00Z"));
                var restored = LovePlusSaveCodec.Restore(
                    LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(saved)));
                progression = restored.Progression;
                state = restored.ScenarioState;
                box = progression.FriendMode.Communications;
            }
        }

        private static void TestTelephoneContactGateAndPersistence()
        {
            var progression = new LovePlusProgressionState();
            Require(
                !LovePlusFriendModeTelephoneResolver.IsEnabled(progression),
                "Friend Home has no outgoing TelephoneSequence");

            progression.Relationship(1).UnlockContact();
            progression.Relationship(1).SetCharacterType(3);
            Require(
                !LovePlusFriendModeTelephoneResolver.IsEnabled(progression),
                "legacy contact must not bypass original Friend menu dispatch");
            var callable = LovePlusFriendModeTelephoneResolver.CallableGirlSelectors(
                progression);
            Require(callable.Count == 0, "Friend mode exposes no callable contacts");
            var rejected = false;
            try { LovePlusFriendModeTelephoneResolver.ConversationToken(progression, 1); }
            catch (InvalidOperationException) { rejected = true; }
            Require(rejected, "Friend mode must reject type-9 lover script routing");
            rejected = false;
            try { LovePlusFriendModeTelephoneResolver.RecordCall(progression, 1); }
            catch (InvalidOperationException) { rejected = true; }
            Require(rejected && progression.Relationship(1).TelephoneCallCount == 0,
                "a blocked call must not add rewards or history");
            // Legacy save fixture only: preserve previous calls without making
            // their old, incorrect unlock rule reachable again.
            progression.Relationship(1).RecordTelephoneCall();
            var call = progression.FriendMode.Communications.RecordCall(1, 9,
                LovePlusFriendTelephoneOutcome.Placed, 0, 0);
            progression.FriendMode.Communications.CompleteCall(
                call, LovePlusFriendTelephoneOutcome.Completed);
            Require(
                progression.Relationship(1).TelephoneCallCount == 1 &&
                progression.FriendMode.Communications.TelephoneCalls.Count == 1 &&
                progression.FriendMode.Communications.TelephoneCalls[0].GirlSelector == 1 &&
                progression.FriendMode.Communications.TelephoneCalls[0].TelephoneType == 9 &&
                progression.FriendMode.Communications.TelephoneCalls[0].Outcome ==
                    LovePlusFriendTelephoneOutcome.Completed,
                "a placed call is counted and retained for its heroine");

            var document = LovePlusSaveCodec.Capture(
                progression,
                new ScenarioGameState(),
                revision: 1,
                savedAt: DateTimeOffset.Parse("2026-07-28T00:00:00Z"));
            var restored = LovePlusSaveCodec.Restore(
                LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(document)));
            Require(
                restored.Progression.Relationship(1).ContactUnlocked &&
                !LovePlusFriendModeTelephoneResolver.IsEnabled(restored.Progression) &&
                restored.Progression.FriendMode.Communications.TelephoneCalls.Count == 1,
                "legacy contact and history survive without reopening Friend telephone");
        }

        private static void TestMailDictionaryContract()
        {
            var text = Encoding.UTF8.GetBytes("おはよう？\0");
            var bytes = new List<byte> { 1, 0 };
            for (ushort value = 1; value <= 8; value++)
            {
                bytes.Add((byte)(value & 0xff));
                bytes.Add((byte)(value >> 8));
            }
            bytes.Add(checked((byte)text.Length));
            bytes.AddRange(text);
            var entries = LovePlusFriendMailCatalog.Parse(0, bytes.ToArray(), 1);
            Require(
                entries.Count == 1 &&
                entries[0].GirlSelector == 0 &&
                entries[0].Index == 0 &&
                entries[0].Metadata.Count == 8 &&
                entries[0].Metadata[7] == 8 &&
                entries[0].Text == "おはよう？",
                "MDC parser preserves metadata and strict NUL-terminated UTF-8 text");

            var original = LovePlusFriendMailCatalog.LoadFromResources();
            Require(
                original.EntriesForGirl(0).Count == 599 &&
                original.EntriesForGirl(1).Count == 589 &&
                original.EntriesForGirl(2).Count == 634 &&
                original.Entry(0, 0).Text == "早安？还是早上好？",
                "all three staged Chinese MDC dictionaries retain original row counts");
        }

        private static void TestMailNativeTableContract()
        {
            var original = LovePlusFriendMailNativeCatalog.LoadFromResources();
            var first = original.Condition(1);
            var last = original.Condition(
                LovePlusFriendMailNativeCatalog.OriginalConditionCount);
            Require(
                original.Conditions.Count == 1832 &&
                original.SendInfo.Count == 647 &&
                first.EligibilityMask == 0x01fe85ffu &&
                first.Dedupe &&
                first.RelationshipDelta == 0 &&
                first.AttachmentValue == 6 &&
                first.TriggerCategory == 3 &&
                first.SendType == 3 &&
                last.EligibilityMask == 0x00dfffffu &&
                last.RestrictedValue == 0x01e6 &&
                original.SendInfoAt(0).First == 0 &&
                original.SendInfoAt(1).First == 2 &&
                original.SendInfoAt(1).Second == 3 &&
                original.SendInfoAt(646).Third == 0,
                "condition.mlp and sendinfo.mlp retain their exact native row contracts");

            Require(
                LovePlusFriendMailNativeCatalog.RelationshipStage(0, 0x3f) == 0 &&
                LovePlusFriendMailNativeCatalog.RelationshipStage(0, 0x40) == 1 &&
                LovePlusFriendMailNativeCatalog.RelationshipStage(0, 0xcc) == 4 &&
                LovePlusFriendMailNativeCatalog.CharacterTypeClass(0, 3) == 3 &&
                LovePlusFriendMailNativeCatalog.CharacterTypeClass(0, 2) == 2 &&
                LovePlusFriendMailNativeCatalog.CharacterTypeClass(0, 0) == 0 &&
                LovePlusFriendMailNativeCatalog.Season(4) == 0 &&
                LovePlusFriendMailNativeCatalog.Season(7) == 1 &&
                LovePlusFriendMailNativeCatalog.Season(10) == 2 &&
                LovePlusFriendMailNativeCatalog.Season(1) == 3,
                "mail relationship, character-type, and season tables match code.bin");

            var clockProgression = new LovePlusProgressionState();
            clockProgression.Relationship(0).SetCharacterType(0);
            clockProgression.Relationship(0).AddFeeling(-65);
            Require(
                original.Conditions.Count(value => value.UsesClockProbability) == 134 &&
                LovePlusFriendMailNativeCatalog.ClockProbabilityThreshold(
                    clockProgression, 0, 0, 0) == 15 &&
                LovePlusFriendMailNativeCatalog.ClockProbabilityThreshold(
                    clockProgression, 0, 6, 0) == 15 &&
                LovePlusFriendMailNativeCatalog.ClockProbabilityThreshold(
                    clockProgression, 0, 6, 30) == 55,
                "clock-probability rows use the original half-hour, stage, and rank tables");
            clockProgression.Relationship(0).SetNativeCandidateScores(13000, 0);
            clockProgression.Relationship(0).AddFeeling(141);
            Require(
                LovePlusFriendMailNativeCatalog.ClockProbabilityThreshold(
                    clockProgression, 0, 6, 30) == 85 &&
                LovePlusFriendMailNativeCatalog.ClockProbabilityThreshold(
                    clockProgression, 0, 23, 30) == 45,
                "Friend probability uses rank 1 and native 24:00 index-zero fallback, not Lover rank");
        }

        private static void TestOriginalRandomAndMailEligibility()
        {
            var random = new ScenarioGameState();
            Require(
                random.NextRandom(100) == 6 &&
                random.NextRandom(100) == 45 &&
                random.NextRandom(100) == 23 &&
                ScenarioGameState.NativeDateSeededRandom(2040, 100) == 31,
                "portable random draws match the original xorshift128 generator");

            var progression = new LovePlusProgressionState(
                day: 20,
                dayPart: 0,
                originalDate: LovePlusOriginalCalendarDateSeed.ForGameDay(20));
            // 00280c8c tests bit 15 for weekdays and bit 16 for holidays.
            // Supply Monday explicitly (same date+weekday+band seed 2040).
            var weekdaySave = LovePlusSaveCodec.Capture(progression, random, revision: 1);
            weekdaySave.progression.calendar.friend_day_kind_plus_one = 2;
            progression = LovePlusSaveCodec.Restore(weekdaySave).Progression;
            progression.Relationship(0).SetCharacterType(0);
            progression.Relationship(0).AddFeeling(127);
            var catalog = LovePlusFriendMailNativeCatalog.LoadFromResources();
            var first = catalog.Condition(1);
            Require(
                catalog.IsDeterministicallyEligible(first, progression, 0, 3),
                "date-seeded category-3 mail passes its exact stage/type/time/day/season masks");
            var sundaySave = LovePlusSaveCodec.Capture(progression, random, revision: 1);
            sundaySave.progression.calendar.friend_day_kind_plus_one = 1;
            var sundayProgression = LovePlusSaveCodec.Restore(sundaySave).Progression;
            Require(
                !catalog.IsDeterministicallyEligible(first, sundayProgression, 0, 3),
                "weekday-only mail must be rejected on Sunday (bit 16)");
            progression.FriendMode.Communications.Receive(
                0, 0, 0, progression.Calendar.Day, progression.Calendar.DayPart, 1);
            Require(
                !catalog.IsDeterministicallyEligible(first, progression, 0, 3),
                "condition.mlp dedupe byte rejects an already stored native mail ID");
        }

        private static void TestMailTextResourceRouting()
        {
            var text = LovePlusFriendMailTextCatalog.LoadFromResources();
            Require(
                text.ResolveIncoming(0, 1) == "早上好。\n今天也要\n加油哦？" &&
                text.ResolveIncoming(1, 1) == "早上好，好困" &&
                text.ResolveIncoming(2, 1) == "早上好，今天也加油哦" &&
                text.ResolveIncoming(0, 1832) == string.Empty,
                "mail IDs resolve through original INDX tables and the matching localized string IDs");
            Require(text.ResolveFriendDisplay("▲凛▲からのおはようだよ？", 1, "Richard") ==
                text.Resolve(0x020c, 0) + "からのおはようだよ？" &&
                text.ResolveFriendDisplay("▲主人公＊▲/▲未確認▲", 2, "Richard") == "Richard/▲未確認▲",
                "mail display binds native friend Rinko self-reference from TextResource, preserving unknown tokens");
            for (var girl = 0; girl < 3; girl++)
            {
                Require(text.ResolvePlayerCallingName("相川", "太郎", "あいかわ", "たろう", girl, 0, 0) ==
                    (girl == 1 ? "相川" : "相川君"), "native friend mail surname/suffix binding");
                var progression = new LovePlusProgressionState();
                var received = progression.FriendMode.Communications.ReceiveNative(girl, 1, 0, 0);
                Require(received.NativePlayerNameType == 0 && received.NativePlayerNameCode == 0,
                    "friend receipt retains original zero-initialized calling-name fields");
                var saved = LovePlusSaveCodec.Capture(progression, new ScenarioGameState(), revision: 1);
                saved.progression.friend_mode.mail[0].native_player_name_type = 1;
                saved.progression.friend_mode.mail[0].native_player_name_code = 958;
                var restoredState = LovePlusSaveCodec.Restore(saved);
                var restored = restoredState.Progression.FriendMode.Communications.Mail.Single();
                var roundTrip = LovePlusSaveCodec.Capture(restoredState.Progression,
                    restoredState.ScenarioState, revision: 2).progression.friend_mode.mail[0];
                Require(roundTrip.native_player_name_type == 1 &&
                    roundTrip.native_player_name_code == 958 &&
                    text.ResolvePlayerCallingName("相川", "太郎", "あいかわ", "たろう", girl,
                        restored.NativePlayerNameType, restored.NativePlayerNameCode) == "太郎",
                    "saved calling-name fields survive restoration, independently of present profile readings");
            }
        }

        private static void TestOriginalMailReplyOptionsAndEffects()
        {
            var catalog = LovePlusFriendMailNativeCatalog.LoadFromResources();
            var options = catalog.ReplyOptions(1);
            Require(
                options.Count == 3 && options[0] == 6 && options[1] == 7 && options[2] == 8,
                "condition.mlp +8/+10/+12 expose the original three reply choices");
            Require(
                LovePlusFriendMailNativeCatalog.FriendReplyRelationshipDelta(6, 69) == 4 &&
                LovePlusFriendMailNativeCatalog.FriendReplyRelationshipDelta(6, 70) == 8 &&
                LovePlusFriendMailNativeCatalog.FriendReplyRelationshipDelta(7, 29) == 4 &&
                LovePlusFriendMailNativeCatalog.FriendReplyRelationshipDelta(7, 30) == 8 &&
                LovePlusFriendMailNativeCatalog.FriendReplyRelationshipDelta(7, 70) == 16 &&
                LovePlusFriendMailNativeCatalog.FriendReplyRelationshipDelta(8, 59) == 8 &&
                LovePlusFriendMailNativeCatalog.FriendReplyRelationshipDelta(8, 60) == 16 &&
                LovePlusFriendMailNativeCatalog.FriendReplyRelationshipDelta(
                    8, 60, scheduledContext: true) == 4,
                "FUN_00281fa4 reply IDs 6/7/8 preserve the original probability thresholds");
            var text = LovePlusFriendMailTextCatalog.LoadFromResources();
            Require(
                text.ResolveOutgoing(0, options[0]) == "随意回复" &&
                text.ResolveOutgoing(1, options[0]) == "随意回复" &&
                text.ResolveOutgoing(2, options[0]) == "随意回复",
                "outgoing replies use shared 0x5002/0x5004/0x5006 text tables");

            var progression = new LovePlusProgressionState(day: 21, dayPart: 0);
            progression.Relationship(0).SetCharacterType(0);
            // Original 281fa4/280750 rejects 594/595 in Friend mode: neither
            // record has context bit 21. Reply Feeling still changes once.
            progression.Relationship(0).AddFeeling(-47);
            var scenarioState = new ScenarioGameState();
            scenarioState.WriteBitFlag(0x94000005u, 1);
            var incoming = progression.FriendMode.Communications.ReceiveNative(0, 1, 21, 0);
            var lastSlot = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Capture(
                progression, scenarioState, 1, DateTimeOffset.Parse("2026-09-17T00:00:00Z")));
            while (lastSlot.Progression.FriendMode.Communications.Mail.Count <
                   LovePlusFriendModeCommunications.MaximumStoredMail)
                lastSlot.Progression.FriendMode.Communications.ReceiveNative(0, 1784, 0, 0);
            var retainedProgression = lastSlot.Progression;
            var retainedState = lastSlot.ScenarioState;
            RetainMailbox(ref retainedProgression, ref retainedState);
            var resolution = LovePlusFriendModeMailReplyResolver.Send(
                progression,
                incoming.Id,
                options[0],
                scenarioState,
                catalog);
            Require(resolution.AutomaticResponse == null,
                "code.bin 27c11c enqueues a delayed response; sending cannot deliver it immediately");
            var pending = progression.FriendMode.Communications.PendingMail;
            Require(pending.Count == 0 && progression.FriendMode.Communications.Mail.Count == 2,
                "Friend reply must not queue Lover-only automatic responses");
            var beforeDelivery = progression.Relationship(0).Feeling;
            pending.AdvanceOwner(progression, updates: 1, catalog: catalog);
            var queuedSave = LovePlusSaveCodec.Capture(progression, scenarioState,
                revision: 2, savedAt: DateTimeOffset.Parse("2026-07-28T00:00:00Z"));
            var queuedRestored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(
                LovePlusSaveCodec.Serialize(queuedSave)));
            Require(queuedRestored.Progression.FriendMode.Communications.PendingMail.Count == 0 &&
                    queuedRestored.Progression.FriendMode.Communications.PendingMail.ElapsedUnits == 30000000L,
                "empty reply queue and sub-tick owner time survive JSON save/load");
            Require(queuedRestored.Progression.FriendMode.Communications.PendingMail.AdvanceOwner(
                queuedRestored.Progression, updates: 0, slotChanged: true, catalog: catalog).Count == 0,
                "owner slot change cannot invent a rejected automatic response");
            Require(
                incoming.IsReplied &&
                resolution.OutgoingMail.Direction == LovePlusFriendMailDirection.Outgoing &&
                resolution.OutgoingMail.NativeMailId == 6 &&
                resolution.FeelingDelta == 1 && beforeDelivery == 82 &&
                resolution.EvaluationDelta == 0 &&
                resolution.Callback10Delta == 1 && resolution.Callback1CDelta == 0 &&
                progression.Relationship(0).Feeling == beforeDelivery &&
                progression.Relationship(0).Tokimeki == 2 &&
                progression.Relationship(0).Evaluation == 0 &&
                progression.Relationship(0).NativeTieBreakScore == 0,
                "reply send separates independent owner callbacks from genuine heroine effects:" +
                " feeling=" + progression.Relationship(0).Feeling +
                " tie=" + progression.Relationship(0).NativeTieBreakScore);
            Require(
                LovePlusFriendModeMailReplyResolver.Options(incoming, catalog).Count == 0,
                "an incoming mail cannot be replied to twice");

            var lastSlotResolution = LovePlusFriendModeMailReplyResolver.Send(
                retainedProgression, incoming.Id, options[0], retainedState, catalog);
            Require(retainedProgression.FriendMode.Communications.PendingMail.Count == 0,
                "retained inbox does not make a Lover-only response eligible");
            var failedDelivery = retainedProgression.FriendMode.Communications.PendingMail.AdvanceOwner(
                retainedProgression, updates: 0, slotChanged: true, catalog: catalog);
            Require(lastSlotResolution.OutgoingMail != null &&
                    lastSlotResolution.AutomaticResponse == null && failedDelivery.Count == 0 &&
                    retainedProgression.FriendMode.Communications.PendingMail.Count == 0 &&
                    retainedProgression.FriendMode.Communications.Mail.Count ==
                        LovePlusFriendModeCommunications.MaximumStoredMail + 1 &&
                    retainedProgression.FriendMode.Communications.Mail[0].IsReplied,
                "full retained inbox does not block independent outbox or invent an auto-response");
            Require(retainedProgression.Relationship(0).Feeling ==
                        progression.Relationship(0).Feeling &&
                    retainedState.CaptureSnapshot().random_state_words.SequenceEqual(
                        scenarioState.CaptureSnapshot().random_state_words),
                "rejected auto-response keeps selection RNG and awards no incoming Feeling");

            var document = LovePlusSaveCodec.Capture(
                progression,
                new ScenarioGameState(),
                revision: 3,
                savedAt: DateTimeOffset.Parse("2026-07-28T00:00:00Z"));
            var restored = LovePlusSaveCodec.Restore(
                LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(document)));
            var restoredMail = restored.Progression.FriendMode.Communications.Mail;
            Require(
                restoredMail.Count == 2 &&
                restoredMail[0].IsReplied &&
                restoredMail[1].Direction == LovePlusFriendMailDirection.Outgoing &&
                restoredMail[1].NativeMailId == 6 &&
                restoredMail[0].NativeSlotIndex == restoredMail[1].NativeSlotIndex,
                "reply and outgoing native slots survive save restore without a phantom incoming mail");
        }

        private static void TestOriginalMailToDoProgressEffects()
        {
            var catalog = LovePlusFriendMailNativeCatalog.LoadFromResources();
            var progression = new LovePlusProgressionState(day: 21, dayPart: 0);
            var scenarioState = new ScenarioGameState();

            SendOriginalReplies(
                progression,
                scenarioState,
                catalog,
                girlSelector: 1,
                incomingIds: new[] { 1739, 1740, 1741 },
                outgoingIds: new[] { 550, 551, 552 });
            Require(
                scenarioState.ReadU8Flag(0x0300000du) == 3,
                "reply mails 550..552 increment the code.bin q167 U8 flag");

            SendOriginalReplies(
                progression,
                scenarioState,
                catalog,
                girlSelector: 1,
                incomingIds: new[] { 1745, 1748, 1751 },
                outgoingIds: new[] { 553, 556, 559 });
            Require(
                scenarioState.ReadU8Flag(0x0300000eu) == 3,
                "the positive q168 reply branches increment their native U8 flag");
            Require(
                LovePlusFriendMailNativeCatalog.ApplyFriendToDoProgress(
                    554, scenarioState) == 0 &&
                scenarioState.ReadU8Flag(0x0300000eu) == 3,
                "q168 neutral reply branches preserve native no-progress behavior");

            SendOriginalReplies(
                progression,
                scenarioState,
                catalog,
                girlSelector: 1,
                incomingIds: new[] { 1760, 1761, 1762 },
                outgoingIds: new[] { 568, 569, 570 });
            Require(
                scenarioState.ReadU8Flag(0x03000011u) == 3,
                "reply mails 568..570 increment the code.bin q171 U8 flag");

            foreach (var mailId in new[] { 571, 572, 573 })
            {
                Require(
                    LovePlusFriendMailNativeCatalog.ApplyFriendToDoProgress(
                        mailId, scenarioState) == 0x0200000cu,
                    "q145 special outgoing mail maps to its native progress flag");
            }
            Require(
                scenarioState.ReadU8Flag(0x0200000cu) == 3,
                "q145 special outgoing mails accumulate three native steps");

            scenarioState.WriteU8Flag(0x03000014u, 254);
            LovePlusFriendMailNativeCatalog.ApplyFriendToDoProgress(574, scenarioState);
            LovePlusFriendMailNativeCatalog.ApplyFriendToDoProgress(575, scenarioState);
            Require(
                scenarioState.ReadU8Flag(0x03000014u) == byte.MaxValue,
                "FUN_0027e6f8 mail progress saturates at 0xff");

            foreach (var route in new[]
                     {
                         (Quest: 145, Girl: 1, Flag: 0x0200000cu),
                         (Quest: 167, Girl: 2, Flag: 0x0300000du),
                         (Quest: 168, Girl: 2, Flag: 0x0300000eu),
                         (Quest: 171, Girl: 2, Flag: 0x03000011u),
                         (Quest: 174, Girl: 2, Flag: 0x03000014u)
                     })
            {
                Require(
                    HasOriginalQuestResultCandidate(
                        route.Quest,
                        route.Girl,
                        route.Flag,
                        progress: 3,
                        expectedSelector: 3),
                    "mail-driven ToDo progress reaches original result selector 3: " +
                    route.Quest);
            }
        }

        private static bool HasOriginalQuestResultCandidate(
            int questId,
            int girlSelector,
            uint progressFlag,
            uint progress,
            int expectedSelector)
        {
            var state = new ScenarioGameState();
            state.WriteGlobal(33, checked((uint)questId));
            state.WriteU8Flag(progressFlag, progress);
            // This is an accepted-task component fixture, not a new game.
            // Original 726810 needs the first encounter row even when a score
            // is supplied; mail progress must not introduce the heroine.
            FriendOriginalComponentFixture.Introduce(state, girlSelector);
            // Every one of these original result paths also requires the
            // heroine-scoped 0x33 bit written by its proposal script. Keep
            // this explicit fixture derived from the condition graph; the
            // mail side effect itself must not synthesize proposal state.
            state.WriteBitFlag(
                checked((uint)(girlSelector + 1) << 24) | 0x33u,
                1);
            LovePlusFriendQuestState.Activate(state, questId);
            var progression = new LovePlusProgressionState(
                originalDate: new LovePlusOriginalCalendarDate(
                    2026, 9, 15, "mail-todo-result-smoke"));
            progression.Relationship(checked((uint)girlSelector))
                .SetNativeCandidateScores(20, 0);
            var resolver = new LovePlusFriendScheduleEventResolver(
                LovePlusFriendConditionDatabase.LoadFromResources());
            var abilities = new LovePlusPlayerAbilityState(state);
            for (var dayKind = 0; dayKind <= 10; dayKind++)
            {
                for (var slot = 0; slot < 4; slot++)
                {
                    foreach (var metadataIndex in new[] { -1, 0, 1, 2 })
                    {
                        var candidate = resolver.ResolvePartQuest(
                            progression,
                            state,
                            abilities,
                            dayKind,
                            slot,
                            metadataIndex);
                        if (candidate != null &&
                            (int)(candidate.EventState.Token & 0xfffful) ==
                                expectedSelector)
                        {
                            return true;
                        }
                    }
                }
            }
            return false;
        }

        private static void SendOriginalReplies(
            LovePlusProgressionState progression,
            ScenarioGameState scenarioState,
            LovePlusFriendMailNativeCatalog catalog,
            int girlSelector,
            IReadOnlyList<int> incomingIds,
            IReadOnlyList<int> outgoingIds)
        {
            Require(
                incomingIds.Count == outgoingIds.Count,
                "mail ToDo fixture has paired incoming/outgoing IDs");
            for (var index = 0; index < incomingIds.Count; index++)
            {
                var incoming = progression.FriendMode.Communications.ReceiveNative(
                    girlSelector,
                    incomingIds[index],
                    progression.Calendar.Day,
                    progression.Calendar.DayPart);
                Require(
                    LovePlusFriendModeMailReplyResolver.Options(incoming, catalog)
                        .Contains(outgoingIds[index]),
                    "condition.mlp exposes the native ToDo reply option");
                LovePlusFriendModeMailReplyResolver.Send(
                    progression,
                    incoming.Id,
                    outgoingIds[index],
                    scenarioState,
                    catalog);
            }
        }

        private static void TestOrdinaryMailRunsOncePerMorning()
        {
            var catalog = LovePlusFriendMailNativeCatalog.LoadFromResources();
            var targetGirl = checked((int)new ScenarioGameState().NextRandom(
                LovePlusProgressionState.GirlCount));
            ScenarioGameState state = null;
            LovePlusProgressionState progression = null;
            // The original condition.mlp date/weekday/season masks make a
            // device-local "today" fixture nondeterministic. Find an eligible
            // date in the original resource, then test the one-mail-per-day rule.
            for (var month = 1; month <= 12 && progression == null; month++)
            {
                for (var day = 1; day <= 28 && progression == null; day++)
                {
                    var candidate = new LovePlusProgressionState(
                        day: 21, dayPart: 0,
                        originalDate: new LovePlusOriginalCalendarDate(
                            2026, month, day, "friend-mail-smoke"));
                    for (var girl = 0; girl < LovePlusProgressionState.GirlCount; girl++)
                    {
                        var relationship = candidate.Relationship(checked((uint)girl));
                        var introduction = candidate.FriendMode.Communications.ReceiveNative(girl, 448, 0, 0);
                        candidate.FriendMode.Communications.Delete(introduction.Id);
                        relationship.SetCharacterType(0);
                        relationship.AddFeeling(127);
                    }
                    if (!catalog.Conditions.Any(record =>
                            catalog.IsDeterministicallyEligible(
                                record, candidate, targetGirl, 3)))
                    {
                        continue;
                    }
                    progression = candidate;
                    state = new ScenarioGameState();
                }
            }
            Require(progression != null,
                "original condition.mlp has a deterministic morning mail fixture");
            var full = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Capture(progression, state, 1,
                DateTimeOffset.Parse("2026-09-17T00:00:00Z")));
            for (var i = 0; i < LovePlusFriendModeCommunications.MaximumStoredMail; i++)
                full.Progression.FriendMode.Communications.ReceiveNative(0, 1784, 0, 0);
            var retainedFull = LovePlusSaveCodec.Capture(full.Progression, full.ScenarioState, 1,
                DateTimeOffset.Parse("2026-09-20T00:00:00Z"));
            foreach (var item in retainedFull.progression.friend_mode.mail) item.legacy_retained = true;
            full = LovePlusSaveCodec.Restore(retainedFull);
            var feelingBefore = full.Progression.Relationship((uint)targetGirl).Feeling;
            Require(LovePlusFriendModeOrdinaryMailResolver.TryGenerateForCurrentDay(
                    full.ScenarioState, full.Progression, catalog) == null,
                "ordinary incoming allocation failure must not throw or block sleeping");
            Require(full.Progression.Relationship((uint)targetGirl).Feeling == feelingBefore,
                "failed ordinary receipt must not award Feeling");
            var first = LovePlusFriendModeOrdinaryMailResolver.TryGenerateForCurrentDay(
                state, progression, catalog);
            Require(
                first != null &&
                first.Direction == LovePlusFriendMailDirection.Incoming &&
                first.NativeMailId > 0 &&
                progression.FriendMode.Communications.Mail.Count == 1,
                "ordinary morning update selects and stores one native condition.mlp mail");
            Require(full.ScenarioState.CaptureSnapshot().random_state_words.SequenceEqual(
                    state.CaptureSnapshot().random_state_words),
                "mail allocation failure occurs after native candidate RNG consumption");
            full.Progression.FriendMode.Communications.Delete(full.Progression.FriendMode.Communications.Mail[0].Id);
            Require(LovePlusFriendModeOrdinaryMailResolver.TryGenerateForCurrentDay(
                    full.ScenarioState, full.Progression, catalog) == null,
                "failed daily mail attempt cannot be farmed by deleting a slot and retrying");
            Require(
                LovePlusFriendModeOrdinaryMailResolver.TryGenerateForCurrentDay(
                    state,
                    progression) == null &&
                progression.FriendMode.Communications.Mail.Count == 1,
                "ordinary mail update executes at most once per game day");
        }

        private static void TestOriginalProactiveMailComposeAndEffects()
        {
            Require(
                LovePlusFriendModeMailReplyResolver.ProactiveOptions(0)
                    .SequenceEqual(new[] { 1, 2, 3 }) &&
                LovePlusFriendModeMailReplyResolver.ProactiveOptions(1)
                    .Count == 0 &&
                LovePlusFriendModeMailReplyResolver.ProactiveOptions(2)
                    .Count == 0 &&
                LovePlusFriendModeMailReplyResolver.ProactiveOptions(3)
                    .Count == 0,
                "proactive compose options reproduce the Friend-filtered table and fail-close gated ID 5/577");

            var progression = new LovePlusProgressionState(day: 9, dayPart: 0);
            var relationship = progression.Relationship(1);
            var introduction = progression.FriendMode.Communications.ReceiveNative(1, 448, 0, 0);
            progression.FriendMode.Communications.Delete(introduction.Id);
            var state = new ScenarioGameState();
            state.WriteBitFlag(0x8B000005u, 1);
            LovePlusFriendQuestMailResolver.ObserveOwnerSlot(progression, state, 0);
            var resolution = LovePlusFriendModeMailReplyResolver.SendProactive(
                progression, 1, 1, state,
                LovePlusFriendMailNativeCatalog.LoadFromResources());
            Require(
                resolution.OutgoingMail.Direction ==
                    LovePlusFriendMailDirection.Outgoing &&
                resolution.OutgoingMail.GirlSelector == 1 &&
                resolution.OutgoingMail.NativeMailId == 1 &&
                relationship.Tokimeki == 2,
                "proactive mail uses the original outgoing writer and Friend +2 affection");

            foreach (var gatedMailId in new[] { 5, 571, 572, 573, 574, 575, 576 })
            {
                var rejected = false;
                try
                {
                    LovePlusFriendModeMailReplyResolver.SendProactive(
                        progression, 1, gatedMailId, state,
                        LovePlusFriendMailNativeCatalog.LoadFromResources());
                }
                catch (InvalidOperationException)
                {
                    rejected = true;
                }
                Require(rejected,
                    "unmapped proactive mail context must fail closed for " + gatedMailId);
            }

            var releasedSlot = resolution.OutgoingMail.NativeSlotIndex;
            Require(
                progression.FriendMode.Communications.Delete(
                    resolution.OutgoingMail.Id) &&
                progression.FriendMode.Communications.Mail.Count ==
                    (resolution.AutomaticResponse == null ? 0 : 1),
                "original mail delete action removes the selected saved-mail row");
            var reloaded = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(
                LovePlusSaveCodec.Capture(progression, state, 1))));
            Require(!LovePlusFriendModeMailReplyResolver.CanStartProactive(reloaded.Progression, reloaded.ScenarioState),
                "Deleting the outgoing record or reloading must not reopen compose in the same slot");
            try
            {
                LovePlusFriendModeMailReplyResolver.SendProactive(reloaded.Progression, 1, 1, reloaded.ScenarioState);
                throw new Exception("A repeated proactive send bypassed its commit guard");
            }
            catch (InvalidOperationException error) when (error.Message == LovePlusFriendModeMailReplyResolver.ProactiveLimitNotice)
            {
                Require(reloaded.Progression.Relationship(1).Tokimeki == 2, "Rejected mail changed the relationship");
            }
            LovePlusFriendQuestMailResolver.ObserveOwnerSlot(reloaded.Progression, reloaded.ScenarioState, 1);
            Require(LovePlusFriendModeMailReplyResolver.CanStartProactive(reloaded.Progression, reloaded.ScenarioState),
                "Native owner-slot change did not clear the Friend compose limit");
            var replacement = progression.FriendMode.Communications.SendNative(
                1, 1, progression.Calendar.Day, progression.Calendar.DayPart);
            Require(
                replacement.NativeSlotIndex == releasedSlot,
                "deleting mail releases its original native slot for reuse");
        }

        private static void TestFriendTodoParityFixes()
        {
            var catalog = LovePlusFriendMailNativeCatalog.LoadFromResources();

            // 1. FUN_006cc4d0: #145 (0x91) Rinko morning proactive override (571..573) & FUN_00288120 morning suppression.
            var rinkoState = new ScenarioGameState();
            rinkoState.WriteBitFlag(0x8B000005u, 1);
            LovePlusFriendQuestState.Activate(rinkoState, 145);
            var rinkoProg = new LovePlusProgressionState(
                day: 12,
                dayPart: 0,
                originalDate: new LovePlusOriginalCalendarDate(2026, 5, 11, "todo-145-smoke"));
            var rinkoIntro = rinkoProg.FriendMode.Communications.ReceiveNative(1, 448, 0, 0);
            rinkoProg.FriendMode.Communications.Delete(rinkoIntro.Id);
            rinkoProg.Relationship(1).SetCharacterType(0);
            rinkoProg.Relationship(1).AddFeeling(100);
            LovePlusFriendQuestMailResolver.ObserveOwnerSlot(rinkoProg, rinkoState, 0);

            Require(
                LovePlusFriendModeMailReplyResolver.ProactiveOptions(0, rinkoProg, rinkoState, 1)
                    .SequenceEqual(new[] { 571, 572, 573 }) &&
                LovePlusFriendModeMailReplyResolver.ProactiveOptions(0, rinkoProg, rinkoState, 0)
                    .SequenceEqual(new[] { 1, 2, 3 }) &&
                LovePlusFriendModeMailReplyResolver.ProactiveOptions(0, rinkoState, 1, 1)
                    .SequenceEqual(new[] { 1, 2, 3 }),
                "Quest #145 overrides phrases 0..2 to 571..573 only for Rinko in morning slot 0");

            LovePlusFriendModeMailReplyResolver.SendProactive(
                rinkoProg, 1, 571, rinkoState, catalog, originalLocalClock: new DateTime(2026, 5, 11, 7, 30, 0));
            Require(
                rinkoState.ReadU8Flag(0x0200000cu) == 1 &&
                rinkoProg.FriendMode.Communications.PendingMail.Count == 1,
                "Quest #145 proactive morning mail increments 0x0200000c and enqueues Rinko's reply");

            // FUN_00288120: advance RNG until the next NextRandom(3) == 1 (Rinko) and verify morning mail is suppressed while #145 is active.
            var probe = new ScenarioGameState();
            var verifiedSuppression = false;
            for (var draw = 0; draw < 64; draw++)
            {
                var snapshotWords = probe.CaptureRandomWords();
                if (probe.NextRandom(3) != 1) continue;
                var suppressedState = new ScenarioGameState();
                suppressedState.RestoreRandomWords(snapshotWords);
                LovePlusFriendQuestState.Activate(suppressedState, 145);
                var morningProg = new LovePlusProgressionState(
                    day: 13,
                    dayPart: 0,
                    originalDate: new LovePlusOriginalCalendarDate(2026, 5, 12, "todo-145-suppress"));
                for (var g = 0; g < 3; g++)
                {
                    var intro = morningProg.FriendMode.Communications.ReceiveNative(g, 448, 0, 0);
                    morningProg.FriendMode.Communications.Delete(intro.Id);
                    morningProg.Relationship((uint)g).SetCharacterType(0);
                    morningProg.Relationship((uint)g).AddFeeling(127);
                }
                Require(
                    LovePlusFriendModeOrdinaryMailResolver.TryGenerateForCurrentDay(
                        suppressedState, morningProg, catalog) == null,
                    "FUN_00288120 must suppress Rinko's spontaneous morning mail while Quest #145 is active");
                verifiedSuppression = true;
                break;
            }
            Require(verifiedSuppression, "found RNG state selecting Rinko for FUN_00288120 morning check");

            // 2. FUN_006cc4d0: #174 (0xae) Nene night proactive override (574..576).
            var neneState = new ScenarioGameState();
            neneState.WriteBitFlag(0x81000005u, 1);
            LovePlusFriendQuestState.Activate(neneState, 174);
            var neneProg = new LovePlusProgressionState(
                day: 14,
                dayPart: 3,
                originalDate: new LovePlusOriginalCalendarDate(2026, 5, 13, "todo-174-smoke"));
            var neneIntro = neneProg.FriendMode.Communications.ReceiveNative(2, 448, 0, 0);
            neneProg.FriendMode.Communications.Delete(neneIntro.Id);
            neneProg.Relationship(2).SetCharacterType(0);
            LovePlusFriendQuestMailResolver.ObserveOwnerSlot(neneProg, neneState, 4);

            Require(
                LovePlusFriendModeMailReplyResolver.ProactiveOptions(0, neneProg, neneState, 2)
                    .SequenceEqual(new[] { 574, 575, 576 }) &&
                LovePlusFriendModeMailReplyResolver.ProactiveOptions(0, neneState, 2, 3)
                    .SequenceEqual(new[] { 1, 2, 3 }),
                "Quest #174 overrides phrases 0..2 to 574..576 only for Nene in night slot >= 4");

            LovePlusFriendModeMailReplyResolver.SendProactive(
                neneProg, 2, 574, neneState, catalog, originalLocalClock: new DateTime(2026, 5, 13, 22, 0, 0));
            Require(
                neneState.ReadU8Flag(0x03000014u) == 1,
                "Quest #174 proactive night mail increments 0x03000014");

            // 3. FUN_00281fa4: #168 (0xa8) wrong-answer reply candidates & ActionCount increment.
            var expectedWrongReplies = new (int Outgoing, int Reply)[]
            {
                (554, 1747), (555, 1747),
                (557, 1750), (558, 1750),
                (560, 1753), (561, 1753),
                (563, 1756), (564, 1756),
                (566, 1759), (567, 1759)
            };
            foreach (var pair in expectedWrongReplies)
            {
                var cands = catalog.AutoResponseCandidates(pair.Outgoing);
                Require(
                    cands.Any(c => c.NativeMailId == pair.Reply),
                    $"Quest #168 wrong answer {pair.Outgoing} must include reply {pair.Reply}");
            }
            var quizState = new ScenarioGameState();
            for (var mailId = 553; mailId <= 567; mailId++)
            {
                LovePlusFriendMailNativeCatalog.ApplyFriendToDoProgress(mailId, quizState);
            }
            Require(
                LovePlusFriendQuestState.ReadActionCount(quizState, 168) == 15 &&
                quizState.ReadU8Flag(0x0300000eu) == 5,
                "Quest #168 increments ActionCount for all 15 answers and 0x0300000e for the 5 right answers");

            // 4. FUN_0066b7d0: readResultFlag marks seen events with NativeFlag=1 so unseen events win Pick.
            var db = LovePlusFriendConditionDatabase.LoadFromResources();
            var queryWithIdentity = LovePlusFriendScheduleEventResolver.ReachableQueryNames
                .FirstOrDefault(q =>
                {
                    var rows = db.AllPossibleResults(q).Where(r => r.NativeIdentity != 0).ToArray();
                    if (rows.Length < 2) return false;
                    var maxP = rows.Max(r => r.Priority);
                    return rows.Where(r => r.Priority == maxP).Select(r => r.NativeIdentity).Distinct().Count() >= 2;
                });
            Require(queryWithIdentity != null, "found reachable query with distinct NativeIdentity rows");
            var sampleRows = db.AllPossibleResults(queryWithIdentity).Where(r => r.NativeIdentity != 0).ToArray();
            var topPriority = sampleRows.Max(r => r.Priority);
            var topGroup = sampleRows.Where(r => r.Priority == topPriority).ToArray();
            var distinctIds = topGroup.Select(r => r.NativeIdentity).Distinct().ToArray();
            var unseenId = distinctIds[distinctIds.Length - 1];
            var seenState = new ScenarioGameState();
            for (var i = 0; i < distinctIds.Length - 1; i++)
            {
                seenState.WriteBitFlag(distinctIds[i], 1);
            }
            var evaluated = db.Evaluate(
                queryWithIdentity,
                _ => true,
                LovePlusFriendConditionDatabase.OriginalResultCount,
                seenState.ReadBitFlag);
            var topEvaluated = evaluated.Where(r => r.Priority == topPriority && r.NativeIdentity != 0).ToArray();
            var pickedToken = LovePlusLoverCallingTalkResolver.Pick(topEvaluated, _ => 0);
            var expectedUnseenTokens = topEvaluated.Where(r => r.NativeIdentity == unseenId).Select(r => r.Token).ToHashSet();
            Require(
                topEvaluated.Where(r => r.NativeIdentity != unseenId).All(r => r.NativeFlag == 1) &&
                topEvaluated.Where(r => r.NativeIdentity == unseenId).All(r => r.NativeFlag == 0) &&
                expectedUnseenTokens.Contains(pickedToken),
                "readResultFlag must deprioritize seen NativeIdentity rows in Pick");
        }

        private static void TestDayEndMailConsumeExactlyOnce()
        {
            var state = new ScenarioGameState();
            var progression = new LovePlusProgressionState();
            state.WriteBitFlag(0x94000038u, 1);

            var consumed = LovePlusFriendModeDayEndMailResolver.Consume(
                state,
                progression);
            var stored = progression.FriendMode.Communications.Mail[0];
            Require(
                consumed.HasPendingMail &&
                consumed.GirlSelector == 0 &&
                consumed.MessageSelector == 0x38 &&
                state.ReadBitFlag(0x94000038u) == 0 &&
                progression.FriendMode.Communications.UnreadCount == 1 &&
                stored.NativeSlotIndex == 0x38 &&
                progression.Relationship(0).MailReadCount == 0,
                "consuming mail clears only its flag and stores one unread row");

            Require(
                progression.FriendMode.Communications.MarkRead(stored.Id) &&
                !progression.FriendMode.Communications.MarkRead(stored.Id),
                "mail reports only the first transition to read");
            progression.Relationship(0).RecordMailRead();

            var empty = LovePlusFriendModeDayEndMailResolver.Consume(
                state,
                progression);
            Require(
                !empty.HasPendingMail &&
                progression.FriendMode.Communications.Mail.Count == 1 &&
                progression.FriendMode.Communications.UnreadCount == 0 &&
                progression.Relationship(0).MailReadCount == 1,
                "consumed mail cannot be stored or counted twice");
        }

        private static void TestCalendarDayKindUsesOriginalDate()
        {
            var sunday = new LovePlusOriginalCalendarDate(
                2012,
                4,
                1,
                LovePlusOriginalCalendarDateSeed.Id);
            Require(
                LovePlusLoverModeDayKindResolver.ResolveRegular(sunday) == 0 &&
                LovePlusLoverModeDayKindResolver.ResolveRegular(
                    sunday.AddDays(6)) == 6 &&
                LovePlusLoverModeDayKindResolver.ResolveRegular(
                    sunday.AddDays(7)) == 0,
                "regular day kinds track the original calendar date");

            Require(
                LovePlusLoverModeDayKindResolver.Resolve(Date(2012, 9, 23)) == 7 &&
                LovePlusLoverModeDayKindResolver.Resolve(Date(2012, 11, 18)) == 8,
                "Today queries 47/32 select native day kinds 7/8");

            var fiveDayBlocks = new[]
            {
                new DateTime(2012, 2, 27),
                new DateTime(2012, 5, 28),
                new DateTime(2012, 7, 2),
                new DateTime(2012, 10, 22),
                new DateTime(2012, 12, 10)
            };
            foreach (var start in fiveDayBlocks)
            {
                Require(
                    LovePlusLoverModeDayKindResolver.Resolve(Date(start.AddDays(-1))) != 9 &&
                    LovePlusLoverModeDayKindResolver.Resolve(Date(start)) == 9 &&
                    LovePlusLoverModeDayKindResolver.Resolve(Date(start.AddDays(4))) == 9 &&
                    LovePlusLoverModeDayKindResolver.Resolve(Date(start.AddDays(5))) != 9,
                    $"native five-day schedule block differs at {start:yyyy-MM-dd}");
            }

            Require(
                LovePlusLoverModeDayKindResolver.Resolve(Date(2012, 4, 6)) == 0 &&
                LovePlusLoverModeDayKindResolver.Resolve(Date(2012, 4, 7)) == 6,
                "school holidays select the Sunday table before weekday fallback");
            foreach (var value in new[]
                     {
                         new { Date = Date(2012, 4, 21), Expected = true },
                         new { Date = Date(2012, 5, 3), Expected = true },
                         new { Date = Date(2012, 5, 19), Expected = true },
                         new { Date = Date(2012, 4, 20), Expected = false },
                         new { Date = Date(2012, 5, 12), Expected = false },
                         new { Date = Date(2026, 4, 18), Expected = true },
                         new { Date = Date(2026, 5, 2), Expected = true },
                         new { Date = Date(2026, 5, 16), Expected = true }
                     })
            {
                Require(
                    (LovePlusLoverModeDayKindResolver.Resolve(value.Date) == 10) ==
                    value.Expected,
                    $"native day-kind 10 differs at " +
                    $"{value.Date.Year:0000}-{value.Date.Month:00}-{value.Date.Day:00}");
            }
        }

        private static LovePlusOriginalCalendarDate Date(DateTime date) =>
            Date(date.Year, date.Month, date.Day);

        private static LovePlusOriginalCalendarDate Date(int year, int month, int day) =>
            new LovePlusOriginalCalendarDate(
                year,
                month,
                day,
                LovePlusOriginalCalendarDateSeed.Id);

        private static void TestDayEndMailPriorityAndBlocker()
        {
            var state = new ScenarioGameState();
            state.WriteBitFlag(0x8b000038u, 1);
            state.WriteBitFlag(0x94000037u, 1);
            var first = LovePlusFriendModeDayEndMailResolver.Resolve(state);
            Require(
                first.HasPendingMail &&
                first.GirlSelector == 0 &&
                first.PendingFlag == 0x94000037u,
                "the original scan prioritizes the first heroine");

            state.WriteBitFlag(0x01000020u, 1);
            var blocked = LovePlusFriendModeDayEndMailResolver.Resolve(state);
            Require(
                blocked.HasPendingMail &&
                blocked.GirlSelector == 1 &&
                blocked.PendingFlag == 0x8b000038u,
                "a heroine blocker skips only that heroine");

            state.WriteBitFlag(0x02000020u, 1);
            Require(
                !LovePlusFriendModeDayEndMailResolver.Resolve(state).HasPendingMail,
                "the scan reports no mail when all pending heroines are blocked");
        }

        private static void TestFriendModeStateAndRelationshipPersistence()
        {
            var progression = new LovePlusProgressionState();
            var relationship = progression.Relationship(2);
            relationship.SetCharacterType(3);
            relationship.AddCharacterTypePoint(3, 7);
            relationship.SetNativeCandidateScores(41, 12);
            relationship.RecordMailRead();
            relationship.RecordTelephoneCall();
            progression.FriendMode.RequestEnding(uint.MaxValue);
            progression.FriendMode.Complete();

            var document = LovePlusSaveCodec.Capture(
                progression,
                new ScenarioGameState(),
                revision: 2,
                savedAt: DateTimeOffset.Parse("2026-07-28T00:00:00Z"));
            var restored = LovePlusSaveCodec.Restore(
                LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(document)));
            var restoredRelationship = restored.Progression.Relationship(2);
            Require(
                restored.Progression.FriendMode.IsCompleted &&
                restored.Progression.FriendMode.RawGameOverValue == uint.MaxValue &&
                restoredRelationship.CharacterType == 3 &&
                restoredRelationship.CharacterTypePoints[3] == 7 &&
                restoredRelationship.NativeCandidateScore == 41 &&
                restoredRelationship.NativeTieBreakScore == 12 &&
                restoredRelationship.MailReadCount == 1 &&
                restoredRelationship.TelephoneCallCount == 1,
                "Friend Mode lifecycle and per-girl native fields survive save restore");

            var previous = document.progression;
            previous.schema = 0;
            previous.friend_mode = null;
            foreach (var item in previous.relationships)
            {
                item.schema = 0;
                item.character_type = 0;
                item.character_type_points = null;
            }
            var migrated = LovePlusSaveCodec.Restore(document).Progression;
            Require(
                migrated.FriendMode.IsActive &&
                migrated.Relationship(2).CharacterType == 2 &&
                migrated.Relationship(2).CharacterTypePoints.Length == 4,
                "pre-Friend-Mode progression snapshots migrate deterministically");
        }

        private static void Require(bool condition, string label)
        {
            if (!condition)
            {
                throw new InvalidOperationException(
                    "Friend Mode Home lifecycle smoke failed: " + label);
            }
        }
    }
}
