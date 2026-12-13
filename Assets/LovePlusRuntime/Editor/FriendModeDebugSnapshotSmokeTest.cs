using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class FriendModeDebugSnapshotSmokeTest
    {
        [MenuItem("LovePlus/Verify Friend Mode Debug Snapshot")]
        public static void RunFromMenu()
        {
            RunAll();
            EditorUtility.DisplayDialog("LovePlus", "Friend Mode debug snapshot passed.", "OK");
        }

        public static void RunFromCommandLine()
        {
            try
            {
                RunAll();
                Debug.Log("LOVEPLUS_FRIEND_MODE_DEBUG_SNAPSHOT_OK");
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
            TestConditionStageProjection();
            var progression = new LovePlusProgressionState(
                originalDate: new LovePlusOriginalCalendarDate(
                    2012, 4, 1, LovePlusOriginalCalendarDateSeed.Id));
            var scenario = new ScenarioGameState();
            var abilities = new LovePlusPlayerAbilityState(scenario);
            abilities.InitializeOriginalDefaults();
            abilities.Set(0, 143);
            progression.Relationship(1).SetFriendship(250);
            progression.Relationship(1).SetCharacterType(3);
            progression.Relationship(1).AddCharacterTypePoint(1, 5);
            progression.Relationship(1).UnlockContact();
            scenario.WriteBitFlag(0x8B000000u, 1);
            LovePlusFriendQuestState.Activate(scenario, 160);
            LovePlusFriendQuestState.Arrange(scenario, 160, progression.Calendar.Day);
            scenario.WriteNativeValue(LovePlusFriendQuestState.ActionCountKey(160u), 3u);
            var story = new LovePlusStoryModeState(LovePlusPlayerProfile.CreateDefault());

            var randomBefore = scenario.CaptureSnapshot().random_state_words;
            var snapshot = LovePlusFriendModeDebugSnapshot.Capture(
                7, progression, scenario, story);
            var randomAfter = scenario.CaptureSnapshot().random_state_words;

            Require(snapshot.save_revision == 7 && snapshot.game_day == 0,
                "global debug snapshot values");
            Require(snapshot.abilities[0].value == 143,
                "exact ability value");
            var rinko = snapshot.relationships.Single(value => value.girl == 1);
            Require(rinko.encountered && rinko.friendship_rank == 3 &&
                    rinko.feeling == 128 && rinko.feeling_level == 2 &&
                    rinko.contact_unlocked && rinko.character_type_points[1] == 5,
                "relationship and personality projection");
            Require(snapshot.quests.Single().quest_id == 160 &&
                    snapshot.quests.Single().has_deadline &&
                    snapshot.quests.Single().current_action_count == 3 &&
                    snapshot.quests.Single().native_mode == 17 &&
                    snapshot.quests.Single().native_deadline_days == 6,
                "active ToDo count and native QDAT deadline projection");
            Require(snapshot.bit_flags.Any(value =>
                    value.id == 0x8B000000u && value.value == 1),
                "raw original flag projection");
            Require(randomBefore.SequenceEqual(randomAfter),
                "capturing debug state must not consume RNG");
            Require(snapshot.code_bin_sha256 ==
                    "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c",
                "debug snapshot identifies the original executable contract");

            var tracker = new LovePlusFriendModeDebugChangeTracker(16);
            tracker.Observe(snapshot, "initial");
            abilities.Add(0, 4);
            progression.Relationship(1).AddFriendship(25);
            progression.Relationship(1).AddFeeling(100);
            progression.Relationship(1).AddCharacterTypePoint(1, 2);
            LovePlusFriendQuestState.Complete(scenario, 160);
            scenario.WriteNativeValue(LovePlusFriendQuestState.ActionCountKey(160u), 4u);
            scenario.WriteBitFlag(0x8B000001u, 1);
            scenario.WriteU8Flag(0x123u, 7);
            var changed = tracker.Observe(
                LovePlusFriendModeDebugSnapshot.Capture(
                    7, progression, scenario, story),
                new LovePlusFriendModeDebugWriteSource
                {
                    source = "native-write",
                    script_owner = "lp2:script:k971",
                    script_object = 17,
                    token_call_depth = 1,
                    token = "0x10008c0000050000",
                    source_offset = 0x234,
                    native_command = 577,
                    native_command_name = "questFinish",
                    choice_ticket_id = 38,
                    choice_index = 2,
                    choice_value = 3,
                    choice_encoding = "OneBased"
                });
            Require(changed.observed_changes.Any(value =>
                    value.path == "ability.0.运动" &&
                    value.before == "143" && value.after == "147" &&
                    value.numeric_delta == 4),
                "ability change projection");
            Require(changed.observed_changes.Any(value =>
                    value.path == "girl.1.凛子.friendship" &&
                    value.numeric_delta == 25),
                "relationship change projection");
            Require(changed.observed_changes.Any(value =>
                    value.path == "girl.1.凛子.feeling" &&
                    value.numeric_delta == 100) &&
                    changed.observed_changes.Any(value =>
                    value.path == "girl.1.凛子.feeling_level" &&
                    value.numeric_delta == 1),
                "raw Feeling and native five-level change projection");
            Require(changed.observed_changes.Any(value =>
                    value.path == "girl.1.凛子.character_type_point.1" &&
                    value.numeric_delta == 2),
                "personality change projection");
            Require(changed.observed_changes.Any(value =>
                    value.path == "quest.160.state" && value.after == "2"),
                "ToDo change projection");
            Require(changed.observed_changes.Any(value =>
                    value.path == "quest.160.count" && value.numeric_delta == 1),
                "ToDo action-count change projection");
            Require(changed.observed_changes.Any(value =>
                    value.path == "quest.160.state" &&
                    value.source == "native-write" &&
                    value.script_owner == "lp2:script:k971" &&
                    value.script_object == 17 && value.token_call_depth == 1 &&
                    value.token == "0x10008c0000050000" &&
                    value.source_offset == 0x234 &&
                    value.native_command == 577 &&
                    value.native_command_name == "questFinish" &&
                    value.choice_ticket_id == 38 && value.choice_index == 2 &&
                    value.choice_value == 3 && value.choice_encoding == "OneBased"),
                "script/native/choice write provenance");
            Require(changed.observed_changes.Any(value =>
                    value.path == "bit_flag.0x8b000001" && value.after == "1") &&
                    changed.observed_changes.Any(value =>
                        value.path == "u8_flag.0x00000123" && value.after == "7"),
                "raw flag changes remain visible independently of derived milestones");
            Require(randomAfter.SequenceEqual(
                    scenario.CaptureSnapshot().random_state_words),
                "observing changes must not consume RNG");

            progression.Relationship(1).UnlockContact();
            progression.Relationship(1).RecordTelephoneCall();
            var hostChanged = tracker.Observe(
                LovePlusFriendModeDebugSnapshot.Capture(
                    7, progression, scenario, story),
                LovePlusFriendModeDebugWriteSource.HostWrite(
                    "friend-telephone-complete"));
            Require(hostChanged.observed_changes.Any(value =>
                    value.path == "girl.1.凛子.telephone_call_count" &&
                    value.source == "host-write" &&
                    value.host_writer == "friend-telephone-complete" &&
                    value.native_command == -1),
                "structured non-VM host writer provenance");

            progression.FriendMode.Communications.PendingMail.UpdateOwner(
                progression, 0, ownerStateBlocked: true);
            var mailPaused = tracker.Observe(
                LovePlusFriendModeDebugSnapshot.Capture(8, progression, scenario, story),
                LovePlusFriendModeDebugWriteSource.HostWrite("mail-owner-pause"));
            Require(mailPaused.pending_mail_suppress_next_pulse &&
                    mailPaused.observed_changes.Any(value =>
                        value.path == "mailbox.suppress_next_pulse" && value.numeric_delta == 1 &&
                        value.host_writer == "mail-owner-pause"),
                "mail resume latch is observable with change provenance");
            progression.FriendMode.MailCallbacks.Add10(2);
            progression.FriendMode.MailCallbacks.Add1C(3);
            var mailCallbacks = tracker.Observe(
                LovePlusFriendModeDebugSnapshot.Capture(9, progression, scenario, story),
                LovePlusFriendModeDebugWriteSource.HostWrite("friend-mail-proactive-sent"));
            Require(mailCallbacks.observed_changes.Any(value =>
                    value.path == "mail_callback_owner.+10" && value.numeric_delta == 2 &&
                    value.host_writer == "friend-mail-proactive-sent") &&
                mailCallbacks.observed_changes.Any(value =>
                    value.path == "mail_callback_owner.+1c" && value.numeric_delta == 3),
                "mail callback slots retain separate raw values and write provenance");
        }

        private static void TestConditionStageProjection()
        {
            var progression = new LovePlusProgressionState();
            var state = new ScenarioGameState();
            var story = new LovePlusStoryModeState(LovePlusPlayerProfile.CreateDefault());
            progression.Relationship(0).SetNativeCandidateScores(255, 0);
            var tracker = new LovePlusFriendModeDebugChangeTracker(16);
            var unknown = tracker.Observe(
                LovePlusFriendModeDebugSnapshot.Capture(1, progression, state, story), "unknown");
            Require(unknown.relationships[0].condition_relationship_stage == 0,
                "unintroduced high score must not display an available condition stage");
            FriendOriginalComponentFixture.Introduce(state, 0);
            var introduced = tracker.Observe(
                LovePlusFriendModeDebugSnapshot.Capture(2, progression, state, story), "introduced");
            Require(introduced.relationships[0].condition_relationship_stage == 18 &&
                introduced.observed_changes.Any(value =>
                    value.path == "girl.0.爱花.condition_relationship_stage" && value.numeric_delta == 18),
                "condition stage and its introduction delta must be distinct from story flags");
            // Original 7ac00c[0], tested against 726810 in the ARM oracle.
            state.WriteBitFlag(0x01000020u, 1);
            var refused = tracker.Observe(
                LovePlusFriendModeDebugSnapshot.Capture(3, progression, state, story), "refused");
            Require(refused.relationships[0].condition_relationship_stage == 0 &&
                refused.relationships[0].native_candidate_score == 255 &&
                refused.observed_changes.Any(value =>
                    value.path == "girl.0.爱花.condition_relationship_stage" && value.numeric_delta == -18),
                "refusal clears condition stage without inventing a score decrease");
            var rendered = new System.Text.StringBuilder();
            var append = typeof(LovePlus.Demo.LovePlusDemoBootstrap).GetMethod(
                "AppendFriendModeDebugSnapshot",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Require(append != null, "actual DEBUG snapshot formatter must exist");
            append.Invoke(null, new object[] { rendered, introduced });
            Require(rendered.ToString().Contains("剧情阶段=" + introduced.relationships[0].affection_stage +
                    " 条件好感阶段=18"),
                "actual DEBUG formatter must label both distinct stages");
        }

        public static void RunQuestPointsFromCommandLine()
        {
            var progression = new LovePlusProgressionState();
            var state = new ScenarioGameState();
            var story = new LovePlusStoryModeState(LovePlusPlayerProfile.CreateDefault());
            var tracker = new LovePlusFriendModeDebugChangeTracker(16);
            tracker.Observe(LovePlusFriendModeDebugSnapshot.Capture(1, progression, state, story), "before");
            LovePlusFriendQuestState.AddQuestPoints(state, 4);
            var result = tracker.Observe(LovePlusFriendModeDebugSnapshot.Capture(2, progression, state, story),
                LovePlusFriendModeDebugWriteSource.HostWrite("original-quest-result-mail"));
            Require(result.quest_points == 4 && result.observed_changes.Any(change =>
                change.path == "quest.points" && change.numeric_delta == 4 &&
                change.host_writer == "original-quest-result-mail"), "quest reward debug value and provenance");
            Debug.Log("LOVEPLUS_FRIEND_QUEST_POINT_DEBUG_OK");
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new UnityException(message);
        }
    }
}
