using System;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class FriendMailCallbackOwnerSmokeTest
    {
        public static void RunFromCommandLine()
        {
            TestIncomingEffects();
            TestEmojiAndParentSequence();
            var progression = new LovePlusProgressionState(day: 21);
            var state = new ScenarioGameState();
            state.WriteBitFlag(0x94000005u, 1);
            var girl = progression.Relationship(0);
            girl.SetCharacterType(0);
            girl.AddFeeling(255);
            var incoming = progression.FriendMode.Communications.ReceiveNative(0, 1, 21, 0);
            LovePlusFriendModeMailReplyResolver.Send(progression, incoming.Id, 6, state);
            Require(girl.Feeling == 255 && girl.Evaluation == 0,
                "288770 callback effects target independent owner slots, not recipient Feeling/Evaluation");
            Require(progression.FriendMode.MailCallbacks.Value10 == 1 &&
                progression.FriendMode.MailCallbacks.Value1C == 0,
                "Fixed +2 then sendinfo -1 updates +10; -5 clamps independent +1c at zero");
            foreach (var initial in new[] { 0, 1, 128, 254, 255 })
            foreach (var delta in new[] { -32768, -256, -5, -1, 0, 1, 2, 255, 32767 })
            {
                var owner = new LovePlusFriendMailCallbackState();
                owner.Add10(initial);
                owner.Add1C(initial);
                owner.Add10(delta);
                owner.Add1C(delta);
                var expected = Math.Max(0, Math.Min(255, (int)unchecked((short)(initial + delta))));
                Require(owner.Value10 == expected && owner.Value1C == expected,
                    "Callback slot arithmetic must match original ARM matrix");
            }
            progression.FriendMode.MailCallbacks.Add1C(128);
            var snapshot = LovePlusSaveCodec.Capture(progression, state, 1, DateTimeOffset.UnixEpoch);
            var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(snapshot)));
            Require(restored.Progression.FriendMode.MailCallbacks.Value10 == 1 &&
                restored.Progression.FriendMode.MailCallbacks.Value1C == 128,
                "Independent callback slots must survive JSON restore");
            var debug = LovePlusFriendModeDebugSnapshot.Capture(restored.Revision, restored.Progression,
                restored.ScenarioState, restored.StoryMode);
            Require(debug.mail_callback_value_10 == 1 && debug.mail_callback_value_1c == 128,
                "Debug must expose both raw owner slots independently of heroine values");
            snapshot.progression.friend_mode.schema = 6;
            var legacy = LovePlusSaveCodec.Restore(snapshot);
            Require(legacy.Progression.FriendMode.MailCallbacks.Value10 == 0 &&
                legacy.Progression.FriendMode.MailCallbacks.Value1C == 0 &&
                legacy.Progression.Relationship(0).Feeling == girl.Feeling,
                "Old saves must not fabricate owner history or retrospectively rewrite heroine state");
            snapshot.progression.friend_mode.schema = 7;
            snapshot.progression.friend_mode.mail_callback_value_1c = 256;
            var rejected = false;
            try { LovePlusSaveCodec.Restore(snapshot); }
            catch (FormatException) { rejected = true; }
            Require(rejected, "Reject out-of-range callback slots in new saves");
            Debug.Log("LOVEPLUS_FRIEND_MAIL_CALLBACK_OWNER_OK");
        }

        private static void TestEmojiAndParentSequence()
        {
            var catalog = LovePlusFriendMailNativeCatalog.LoadFromResources();
            for (var emoji = -1; emoji <= LovePlusFriendMailCallbackState.EmojiCount; emoji++)
            {
                var progression = new LovePlusProgressionState(day: 21);
                var state = new ScenarioGameState(100);
                var callbacks = progression.FriendMode.MailCallbacks;
                callbacks.Add10(128);
                callbacks.Add1C(128);
                var girl = progression.Relationship(0);
                var introduction = progression.FriendMode.Communications.ReceiveNative(0, 448, 0, 0);
                progression.FriendMode.Communications.Delete(introduction.Id);
                var beforeFeeling = girl.Feeling;
                var sent = LovePlusFriendModeMailReplyResolver.SendProactive(
                    progression, 0, 1, state, catalog, emoji);
                var table = (int[,])typeof(LovePlusFriendMailCallbackState).Assembly
                    .GetType("LovePlus.Scenario.LovePlusFriendModeNativeContract")
                    .GetField("MailEmoji", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)
                    .GetValue(null);
                var valid = emoji >= 0 && emoji < table.GetLength(0);
                var kind = valid ? table[emoji, 1] : 0;
                var delta = valid ? table[emoji, 2] : 0;
                var effects = catalog.SendInfoAt(1);
                Require(callbacks.Value10 == 128 + 2 + effects.SignedSecond + (kind == 1 ? delta : 0) &&
                    callbacks.Value1C == 128 + effects.SignedThird + (kind == 2 ? delta : 0),
                    "Both send callbacks precede emoji effects from original table");
                Require(girl.Feeling == beforeFeeling + (kind == 3 ? 1 : 0),
                    "Emoji Feeling uses Friend 27ba4c scale, not raw table value");
                Require(sent.Callback10Delta == callbacks.Value10 - 128 && sent.Callback1CDelta == callbacks.Value1C - 128,
                    "Debug send delta must include emoji, not only sendinfo");
                var box = progression.FriendMode.Communications;
                foreach (var pending in box.PendingMail.Capture())
                    Require(pending.parent_sequence == sent.OutgoingMail.NativeSequence,
                        "Auto response retains original outgoing sequence");
                box.PendingMail.Enqueue(594, 0, state, 0xFFFFFFFF);
                var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(
                    LovePlusSaveCodec.Capture(progression, state, 2, DateTimeOffset.UnixEpoch))));
                var delivered = restored.Progression.FriendMode.Communications.PendingMail.AdvanceOwner(
                    restored.Progression, updates: 0, slotChanged: true, state: restored.ScenarioState);
                var linked = System.Linq.Enumerable.Single(delivered, mail => mail.NativeMailId == 594);
                Require(linked.ParentSequence == 0xFFFFFFFF, "Save/receipt must retain unsigned parent sequence");
                var incoming = box.ReceiveNative(0, 1, 21, 0);
                var reply = LovePlusFriendModeMailReplyResolver.Send(progression, incoming.Id, 6, state, catalog, emoji);
                Require(reply.OutgoingMail.ParentSequence == incoming.NativeSequence,
                    "288d74 reply references incoming sequence, not incoming parent's sequence");
            }
        }

        private static void TestIncomingEffects()
        {
            var progression = new LovePlusProgressionState(day: 21);
            var state = new ScenarioGameState();
            var callbacks = progression.FriendMode.MailCallbacks;
            callbacks.Add10(5);
            callbacks.Add1C(128);
            var communications = progression.FriendMode.Communications;
            communications.PendingMail.Enqueue(594, 0, state);
            var delivered = communications.PendingMail.AdvanceOwner(progression, updates: 0, slotChanged: true);
            Require(delivered.Count == 1 && callbacks.Value10 == 4 && callbacks.Value1C == 128,
                "280190 successful receipt decrements independent +10 once, leaving +1c unchanged");
            var snapshot = LovePlusSaveCodec.Capture(progression, state, 1, DateTimeOffset.UnixEpoch);
            var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(snapshot)));
            restored.Progression.FriendMode.Communications.PendingMail.AdvanceOwner(
                restored.Progression, updates: 1000, slotChanged: true);
            Require(restored.Progression.FriendMode.MailCallbacks.Value10 == 4,
                "Restoring consumed queue must not reapply incoming callback");

            // Compatibility-retained inbox fixture (native protection quota is only 100).
            for (var i = 1; i < LovePlusFriendModeCommunications.MaximumStoredMail; i++)
                communications.ReceiveNative(0, 594, 21, 0);
            snapshot = LovePlusSaveCodec.Capture(progression, state, 1, DateTimeOffset.UnixEpoch);
            foreach (var mail in snapshot.progression.friend_mode.mail) mail.legacy_retained = true;
            restored = LovePlusSaveCodec.Restore(snapshot);
            progression = restored.Progression;
            state = restored.ScenarioState;
            communications = progression.FriendMode.Communications;
            callbacks = progression.FriendMode.MailCallbacks;
            communications.PendingMail.Enqueue(595, 0, state);
            Require(communications.PendingMail.AdvanceOwner(progression, updates: 0, slotChanged: true).Count == 0 &&
                communications.PendingMail.Count == 0 && callbacks.Value10 == 4,
                "Failed receipt consumes request without incoming callback");
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
