using System;
using System.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class FriendContactLifecycleSmokeTest
    {
        // Test vectors independently checked by test_friend_static_lifecycle
        // against original ARM 253118. These are not production rules.
        private static readonly uint[] Early = { 0x94000008, 0x8b000007, 0x81000008 };
        private static readonly uint[] Later = { 0x94000012, 0x8b000012, 0x81000012 };

        public static void RunRegressionFromCommandLine()
        {
            RunFromCommandLine();
            StoryModeSchedulerSmokeTest.RunFromCommandLine();
            StoryModeScheduledEventSmokeTest.RunFromCommandLine();
            FriendModeHomeLifecycleSmokeTest.RunAll();
            FriendMailCallbackOwnerSmokeTest.RunFromCommandLine();
            FriendModeDebugSnapshotSmokeTest.RunAll();
            StoryModeContentAuditSmokeTest.RunAll();
            LovePlusDemoEditorBridge.Invoke("LovePlus.Demo.Editor.LovePlusCommunicationsUiSmokeTest", "RunFromCommandLine");
            Debug.Log("LOVEPLUS_FRIEND_CONTACT_REGRESSION_OK");
        }

        public static void RunFromCommandLine()
        {
            var catalog = LovePlusFriendMailNativeCatalog.LoadFromResources();
            for (var girl = 0; girl < 3; girl++)
            {
                TestQualification(girl);
                TestLifecycle(girl, catalog);
                TestDeletionAndMigration(girl, catalog);
                TestStorageFailure(girl, catalog);
            }
            Debug.Log("LOVEPLUS_FRIEND_CONTACT_LIFECYCLE_OK");
        }

        private static void TestQualification(int girl)
        {
            for (var mask = 0; mask < 8; mask++)
            {
                var state = new ScenarioGameState();
                if ((mask & 1) != 0) state.WriteBitFlag(Early[girl], 1);
                if ((mask & 2) != 0) state.WriteBitFlag(Later[girl], 1);
                if ((mask & 4) != 0) state.WriteBitFlag(((uint)girl + 1) << 24 | 0x20, 1);
                Require(LovePlusFriendContactMailResolver.QualificationKind(state, girl) ==
                    ((mask & 4) != 0 ? 0 : (mask & 2) != 0 ? 2 : (mask & 1) != 0 ? 1 : 0),
                    "refusal/late/early priority must match original 253118");
            }
        }

        private static LovePlusProgressionState Progression() => new LovePlusProgressionState(
            day: 20, dayPart: 2, originalDate: new LovePlusOriginalCalendarDate(2012, 4, 2, "contact-arm-regression"));

        private static void TestLifecycle(int girl, LovePlusFriendMailNativeCatalog catalog)
        {
            var progression = Progression();
            var state = new ScenarioGameState();
            var box = progression.FriendMode.Communications;
            progression.Relationship((uint)girl).UnlockContact();
            Require(LovePlusFriendContactMailResolver.MailGirlSelectors(progression).Count == 0,
                "legacy contact flag must not open the native compose menu");
            LovePlusFriendContactMailResolver.CompleteAction(progression, state, 2, catalog);
            Require(box.Mail.Count == 0, "no first-date stage means no introduction");
            state.WriteBitFlag(Early[girl], 1);
            LovePlusFriendContactMailResolver.CompleteAction(progression, state, 2, catalog);
            Require(box.Mail.Count == 1 && box.Mail[0].NativeMailId == 446 &&
                box.ContactMailFlags == 1u << girl && !box.IsMailContactEnabled(girl),
                "qualification grants only the first flag and attempts 446");
            LovePlusFriendContactMailResolver.CompleteAction(progression, state, 2, catalog);
            Require(box.Mail.Count == 1, "qualification consumed exactly once");
            LovePlusFriendContactMailResolver.ObserveMailOwner(progression, 5, catalog);
            Require(box.Mail.Count == 1, "unread first mail blocks 448");
            box.MarkRead(box.Mail[0].Id);
            foreach (var band in new[] { 2, 3, 4, 6 })
                LovePlusFriendContactMailResolver.ObserveMailOwner(progression, band, catalog);
            Require(box.Mail.Count == 1, "only native band 5 requests 448");
            LovePlusFriendContactMailResolver.ObserveMailOwner(progression, 5, catalog);
            Require(box.Mail.Count == 2 && box.Mail[1].NativeMailId == 448 &&
                LovePlusFriendContactMailResolver.MailGirlSelectors(progression).SequenceEqual(new[] { girl }),
                "successful second receipt opens only this heroine's mail menu");
            var debug = LovePlusFriendModeDebugSnapshot.Capture(0, progression, state, new LovePlusStoryModeState())
                .relationships.Single(value => value.girl == girl);
            Require(debug.mail_qualification_kind == 1 && debug.mail_contact_notified &&
                debug.mail_menu_enabled && debug.mail_446_received && debug.mail_448_received,
                "debug exposes each native contact stage independently");
            LovePlusFriendContactMailResolver.ObserveMailOwner(progression, 5, catalog);
            Require(box.Mail.Count == 2, "no repeat introduction after unlock");
        }

        private static void TestDeletionAndMigration(int girl, LovePlusFriendMailNativeCatalog catalog)
        {
            var progression = Progression();
            var box = progression.FriendMode.Communications;
            var first = box.ReceiveNative(girl, 446, 20, 2);
            // Native follows receipt history when the saved record is absent,
            // even if deletion happened while unread.
            box.Delete(first.Id);
            var document = LovePlusSaveCodec.Capture(progression, new ScenarioGameState(), 1,
                DateTimeOffset.Parse("2026-09-20T00:00:00Z"));
            var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(document)));
            LovePlusFriendContactMailResolver.ObserveMailOwner(restored.Progression, 5, catalog);
            box = restored.Progression.FriendMode.Communications;
            Require(box.Mail.Single().NativeMailId == 448 && box.IsMailContactEnabled(girl),
                "deleted receipt history survives JSON save/reload");
            box.Delete(box.Mail.Single().Id);
            document = LovePlusSaveCodec.Capture(restored.Progression, restored.ScenarioState, 2,
                DateTimeOffset.Parse("2026-09-20T00:00:00Z"));
            restored = LovePlusSaveCodec.Restore(document);
            Require(restored.Progression.FriendMode.Communications.IsMailContactEnabled(girl),
                "deleting 448 cannot revoke the menu");
            document.progression.friend_mode.schema = 8;
            restored = LovePlusSaveCodec.Restore(document);
            Require(!restored.Progression.FriendMode.Communications.IsMailContactEnabled(girl),
                "schema 8 has no receipt proof once all mail is absent");
            var legacy = Progression();
            legacy.FriendMode.Communications.ReceiveNative(girl, 448, 20, 2);
            document = LovePlusSaveCodec.Capture(legacy, new ScenarioGameState(), 1,
                DateTimeOffset.Parse("2026-09-20T00:00:00Z"));
            document.progression.friend_mode.schema = 8;
            Require(LovePlusSaveCodec.Restore(document).Progression.FriendMode.Communications.IsMailContactEnabled(girl),
                "retained incoming 448 can reconstruct the menu on old-save migration");
        }

        private static void TestStorageFailure(int girl, LovePlusFriendMailNativeCatalog catalog)
        {
            var progression = Progression();
            var state = new ScenarioGameState();
            var box = progression.FriendMode.Communications;
            var first = box.ReceiveNative(girl, 446, 20, 2);
            box.Delete(first.Id);
            for (var i = 0; i < LovePlusFriendModeCommunications.MaximumStoredMail; i++)
                box.ReceiveNative(girl, 1, 20, 2);
            var document = LovePlusSaveCodec.Capture(progression, state, 1,
                DateTimeOffset.Parse("2026-09-20T00:00:00Z"));
            foreach (var item in document.progression.friend_mode.mail) item.legacy_retained = true;
            var restored = LovePlusSaveCodec.Restore(document);
            box = restored.Progression.FriendMode.Communications;
            LovePlusFriendContactMailResolver.ObserveMailOwner(restored.Progression, 5, catalog);
            Require(!box.IsMailContactEnabled(girl) && !box.HasReceivedContactMail(girl, 448),
                "failed storage cannot set menu or receipt flags");
            box.Delete(box.Mail[0].Id);
            LovePlusFriendContactMailResolver.ObserveMailOwner(restored.Progression, 5, catalog);
            Require(box.IsMailContactEnabled(girl), "follow-up can retry when a slot becomes available");
        }

        private static void Require(bool condition, string label)
        {
            if (!condition) throw new InvalidOperationException("Contact lifecycle: " + label);
        }
    }
}
