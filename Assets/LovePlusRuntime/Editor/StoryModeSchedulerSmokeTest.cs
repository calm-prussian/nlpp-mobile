using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class StoryModeSchedulerSmokeTest
    {
        [MenuItem("LovePlus/Verify Story Mode Scheduler M0-M3")]
        public static void RunFromMenu()
        {
            RunAll();
            EditorUtility.DisplayDialog("LovePlus", "Story Mode scheduler M0-M3 passed.", "OK");
        }

        public static void RunFromCommandLine()
        {
            RunAll();
            Debug.Log("LOVEPLUS_STORY_MODE_SCHEDULER_M0_M3_OK");
        }

        private static void RunAll()
        {
            TestPlayerProfile();
            TestCandidatePriorityAndDedupe();
            TestNormalAndEventExecution();
            TestForcedDateJumpsToNight();
            TestOrdinaryCategory21DoesNotExchangeContact();
            TestSaveV3AndV1Migration();
            TestReleaseBoundary();
        }

        private static void TestPlayerProfile()
        {
            var profile = new LovePlusPlayerProfile(
                "小早川▲", "Alex🎮", "こばやかわ", "あれっくす", "HN▼🎮",
                2, 29, LovePlusBloodType.B, "海外");
            Require(profile.DisplayName == "小早川▲ Alex🎮" &&
                    profile.BirthDay == 29 && profile.HandleName == "HN▼🎮" &&
                    profile.BloodType == LovePlusBloodType.B && profile.Birthplace == "海外",
                "player profile fields");
            Require(LovePlusPlayerProfileCatalog.BirthplaceRegions.Count == 7 &&
                    LovePlusPlayerProfileCatalog.FindReadings("そう", true)
                        .Select(candidate => candidate.Reading)
                        .SequenceEqual(new[] { "そう", "そー", "うー" }) &&
                    LovePlusPlayerProfileCatalog.FindReadings("そー", false)
                        .Single().NativeReadingCode >= 0,
                "native birthplace groups and code-bearing near-sound readings");
            RequireThrows<ArgumentOutOfRangeException>(() =>
                new LovePlusPlayerProfile("A", "B", "A", "B", 2, 30),
                "invalid birthday rejected");
        }

        private static void TestCandidatePriorityAndDedupe()
        {
            var normal = CreateNormal("normal-study", "学习", 7, 0);
            var forced = new LovePlusStoryEventCondition(
                "forced-pool",
                LovePlusScheduleEventKind.ForcedSpecial,
                new LovePlusScheduleAction(0x18),
                new LovePlusEventState(3, 0x0a),
                0,
                0,
                new[] { 0 },
                new[] { 0 },
                null,
                -1,
                -1,
                100,
                null,
                LovePlusStoryContentStatus.Verified,
                "synthetic forced-day smoke");
            var special = CreateEvent(
                "special-manaka",
                LovePlusScheduleEventKind.SpecialDayFriend,
                0x1c,
                7,
                0x1111,
                heroine: 0,
                metadata: -1,
                dayKind: 1,
                slots: new[] { 0, 1 });
            var genericPart = CreateEvent(
                "part-generic",
                LovePlusScheduleEventKind.PartQuest,
                0x22,
                0x20,
                0x2222,
                heroine: -1,
                metadata: -1,
                dayKind: 2,
                slots: new[] { 0, 1, 2, 3 });
            var manakaPart = CreateEvent(
                "part-manaka",
                LovePlusScheduleEventKind.PartQuest,
                0x23,
                0x20,
                0x2222,
                heroine: 0,
                metadata: 0,
                dayKind: 2,
                slots: new[] { 0, 1, 2, 3 });
            var content = new LovePlusScheduleContent(
                new[] { normal },
                new[] { forced, special, genericPart, manakaPart });
            var progression = new LovePlusProgressionState();
            var state = new ScenarioGameState();
            var builder = new LovePlusScheduleCandidateBuilder(content, null);

            var forcedDay = builder.Build(progression, state, dayKind: 0, generationRevision: 1);
            Require(forcedDay.Slots[0].Candidates.Count == 1 &&
                    forcedDay.Slots[0].Candidates[0].Source ==
                        LovePlusScheduleCandidateSource.ForcedSpecial &&
                    forcedDay.Slots[0].Candidates[0].Action.Category == 0x18,
                "forced special replaces slot candidates");
            Require(forcedDay.Slots[1].Candidates.Single().Source ==
                    LovePlusScheduleCandidateSource.Normal,
                "forced special does not replace unrelated slots");

            // FUN_00547c00/FUN_0025bfa4: a pending date flag supplied by
            // original scripts forces category 0x18 into all first 3 slots
            // of dayKind 0, regardless of synthetic content definitions.
            state.WriteBitFlag(0x01000010u, 1);
            var pendingDateDay = builder.Build(
                progression, state, dayKind: 0, generationRevision: 2);
            Require(pendingDateDay.Slots.Take(3).All(value =>
                    value.Candidates.Count == 1 &&
                    value.Candidates[0].Source ==
                        LovePlusScheduleCandidateSource.ForcedSpecial &&
                    value.Candidates[0].Action.Category == 0x18 &&
                    value.Candidates[0].EventState.Subtype == 0x0a),
                "original pending date flag did not force first three slots");
            state.WriteBitFlag(0x01000010u, 0);

            var specialDay = builder.Build(progression, state, dayKind: 1, generationRevision: 2);
            Require(specialDay.Slots[0].Candidates.Count == 1 &&
                    specialDay.Slots[0].Candidates[0].EventState.Token == 0x1111,
                "special friend event replaces normal actions");
            Require(specialDay.Slots[1].Candidates.Count == 1 &&
                    !specialDay.Slots[1].Candidates[0].EventState.IsEvent,
                "same event token is not emitted twice in one day");

            var partDay = builder.Build(progression, state, dayKind: 2, generationRevision: 3);
            Require(partDay.Slots[0].Candidates.Select(value => value.EventState.Token)
                    .SequenceEqual(new ulong[] { 0, 0x2222, 0x2222 }),
                "same-token part quests append after normal action in metadata order");
            Require(partDay.Slots.Skip(1).All(value =>
                    value.Candidates.Select(candidate => candidate.EventState.Token)
                        .SequenceEqual(new ulong[] { 0, 0x2222, 0x2222 })),
                "part quests remain available in every eligible slot");

            partDay.Commit(0, 2);
            var committed = partDay.Slots[0].CommittedCandidate;
            Require(committed.EventState.Token == 0x2222 &&
                    committed.Action.Category == 0x23 &&
                    !ReferenceEquals(committed, partDay.Slots[0].Candidates[2]) &&
                    !ReferenceEquals(committed.EventState,
                        partDay.Slots[0].Candidates[2].EventState),
                "committed candidate stores a deep EventState snapshot");
        }

        private static void TestForcedDateJumpsToNight()
        {
            foreach (var hasScript in new[] { false, true })
            {
                // Synthetic dispatch fixture, not a date-unlock condition.
                // Original 4cdcd0 supplies the category18 -> owner3 rule.
                var normal = CreateNormal("night-study", "学习", 7, 1);
                var events = hasScript ? new[]
                {
                    CreateEvent("date-fixture", LovePlusScheduleEventKind.ForcedSpecial,
                        0x18, 1, 0x1234, 0, -1, 0, new[] { 0, 1, 2 })
                } : Array.Empty<LovePlusStoryEventCondition>();
                var content = new LovePlusScheduleContent(new[] { normal }, events);
                var progression = new LovePlusProgressionState();
                var state = new ScenarioGameState();
                if (!hasScript) state.WriteBitFlag(0x01000010u, 1);
                var story = new LovePlusStoryModeState(new LovePlusPlayerProfile(
                    "高嶺", "太郎", "たかね", "たろう", 7, 22));
                var session = new LovePlusStoryModeSession(progression, state, story, content, null);
                session.BeginOpening();
                var schedule = session.CompleteOpeningAndBuildSchedule(0);
                for (var slot = 0; slot < 4; slot++) session.CommitCandidate(slot, 0);
                session.ConfirmSchedule();
                var execution = session.ExecuteNextSlot();
                if (hasScript)
                {
                    Require(execution.IsStoryEvent && progression.Calendar.DayPart == 0,
                        "Date must keep its original owner until its event finishes");
                    session.CompleteScheduledEvent();
                }
                else Require(execution.IsSilentSpecial, "Empty date fixture must remain silent");
                Require(progression.Calendar.DayPart == 3 &&
                    schedule.NextExecutableSlot().Slot == 3 &&
                    story.Phase == LovePlusStoryModePhase.ReadyToExecute &&
                    story.LastNormalResult == null && new LovePlusPlayerAbilityState(state).Get(0) == 0,
                    "Original category18 must jump directly to night without replaying date placeholders");
                Require(schedule.Slots.Take(3).All(value =>
                    value.State == LovePlusScheduleSlotState.Completed && value.Grade == 5),
                    "Skipped date placeholders must remain ungraded and cannot execute after save/restore");
                var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(
                    LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(progression, state, 1,
                        DateTimeOffset.UnixEpoch, storyMode: story))));
                session = new LovePlusStoryModeSession(restored.Progression, restored.ScenarioState,
                    restored.StoryMode, content, null);
                Require(restored.Progression.Calendar.DayPart == 3 &&
                    restored.StoryMode.CurrentDaySchedule.NextExecutableSlot().Slot == 3,
                    "Restoring a finished date must not replay skipped slots");
                var night = session.ExecuteNextSlot();
                Require(night.Slot == 3 && night.NormalResult != null && !night.IsSilentSpecial,
                    "Night must still execute once as an ordinary scheduled action");
            }
        }

        private static void TestNormalAndEventExecution()
        {
            var normal = CreateNormal("normal-study", "学习", 7, 1);
            var special = CreateEvent(
                "special-rinko",
                LovePlusScheduleEventKind.SpecialDayFriend,
                0x1c,
                7,
                0x4444,
                heroine: 1,
                metadata: -1,
                dayKind: 3,
                slots: new[] { 1 });
            var content = new LovePlusScheduleContent(new[] { normal }, new[] { special });
            var progression = new LovePlusProgressionState();
            var state = new ScenarioGameState();
            LovePlusFriendQuestState.Activate(state, 168);
            var story = new LovePlusStoryModeState(new LovePlusPlayerProfile(
                "高嶺", "太郎", "たかね", "たろう", 7, 22));
            var session = new LovePlusStoryModeSession(
                progression, state, story, content, null);
            session.BeginOpening();
            var schedule = session.CompleteOpeningAndBuildSchedule(dayKind: 3);
            for (var slot = 0; slot < LovePlusCalendarState.OriginalDayPartCount; slot++)
            {
                session.CommitCandidate(slot, 0);
            }
            session.ConfirmSchedule();

            progression.FriendMode.Communications.PendingMail.Enqueue(594, 0, state);
            var first = session.ExecuteNextSlot();
            Require(new LovePlusPlayerAbilityState(state).Get(0) == 0 &&
                    progression.Calendar.DayPart == 0 &&
                    progression.FriendMode.Communications.PendingMail.Count == 1,
                "Estimate must not apply abilities or advance mail before resource/UI readiness");
            var refusedEarlyAck = false;
            try { session.AcknowledgeNormalResult(); }
            catch (InvalidOperationException) { refusedEarlyAck = true; }
            Require(refusedEarlyAck, "Acknowledgement cannot bypass pending Estimate settlement");
            CheckResultRestore(session, content);
            var settled = session.SettleNormalResult();
            Require(!first.IsStoryEvent && first.NormalResult.Grade == 0 &&
                    settled.AbilityDeltas[0] == 1 &&
                    new LovePlusPlayerAbilityState(state).Get(0) == 1 &&
                    progression.Calendar.DayPart == 1 &&
                    progression.FriendMode.Communications.PendingMail.Count == 0,
                "normal action resolves grade and writes shared ability state");
            CheckResultRestore(session, content);
            session.SettleNormalResult();
            session.AcknowledgeNormalResult();

            var second = session.ExecuteNextSlot();
            Require(second.IsStoryEvent && second.EventState.Token == 0x4444 &&
                    new LovePlusPlayerAbilityState(state).Get(0) == 1 &&
                    progression.Calendar.DayPart == 1,
                "event branch does not apply normal-action effects before completion");
            session.CompleteScheduledEvent();
            Require(schedule.Slots[1].Grade == LovePlusScheduleSlot.UnresolvedGrade &&
                    progression.Calendar.DayPart == 2,
                "event branch retains unresolved grade and advances exactly once");

            for (var slot = 2; slot < LovePlusCalendarState.OriginalDayPartCount; slot++)
            {
                var execution = session.ExecuteNextSlot();
                Require(!execution.IsStoryEvent, "remaining slots are normal actions");
                Require(session.MailOwnerSlot == slot, "Preparation retains the current native slot");
                CheckResultRestore(session, content);
                session.SettleNormalResult();
                Require(session.MailOwnerSlot == slot + 1, "Phase 8 advances even night to sentinel 4");
                CheckResultRestore(session, content);
                session.AcknowledgeNormalResult();
            }
            Require(story.Phase == LovePlusStoryModePhase.DayComplete &&
                    schedule.IsComplete && progression.Calendar.Day == 0 &&
                    progression.Calendar.DayPart == 3 &&
                    new LovePlusPlayerAbilityState(state).Get(0) == 3,
                "four completed slots stop at the original 21:00 day-end sentinel");
            Require(progression.FriendMode.Communications.Mail.Any(mail => mail.NativeMailId == 1745),
                "real four-slot session reaches native mail band 6 although Calendar stays at slot 3");
            LovePlusFriendQuestState.Complete(state, 168);
            LovePlusFriendQuestState.Activate(state, 167);
            var nextSchedule = session.SleepAndBuildNextDay();
            Require(story.Phase == LovePlusStoryModePhase.Planning &&
                    progression.Calendar.Day == 1 &&
                    progression.Calendar.DayPart == 0 &&
                    nextSchedule.GameDay == 1,
                "sleep advances the calendar and builds the next day exactly once");
            Require(progression.FriendMode.Communications.Mail.Count == 3 &&
                    progression.FriendMode.Communications.Mail.Last().NativeMailId >= 1739 &&
                    progression.FriendMode.Communications.Mail.Last().NativeMailId <= 1741,
                "actual sleep wrap delivers the original morning quest mail");
        }

        private static void CheckResultRestore(LovePlusStoryModeSession session, LovePlusScheduleContent content)
        {
            var before = LovePlusSaveCodec.Capture(session.Progression, session.ScenarioState, 1,
                DateTimeOffset.UnixEpoch, storyMode: session.StoryMode);
            foreach (var legacy in session.StoryMode.LastNormalResult.NeedsSettlement
                ? new[] { false } : new[] { false, true })
            {
                var document = LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(before));
                if (legacy) document.story_mode.last_normal_result.settlement_stage = 0;
                var restored = LovePlusSaveCodec.Restore(document);
                var mailbox = restored.Progression.FriendMode.Communications;
                var mailCount = mailbox.Mail.Count;
                var queueCount = mailbox.PendingMail.Count;
                var resumed = new LovePlusStoryModeSession(restored.Progression, restored.ScenarioState,
                    restored.StoryMode, content, null);
                Require(mailbox.Mail.Count == mailCount && mailbox.PendingMail.Count == queueCount &&
                    resumed.MailOwnerSlot == session.MailOwnerSlot,
                    "Loading either side of settlement must not advance mail or replay delivery");
                var rng = restored.ScenarioState.CaptureSnapshot().random_state_words;
                var result = resumed.SettleNormalResult();
                Require(result.Grade == session.StoryMode.LastNormalResult.Grade &&
                    restored.ScenarioState.CaptureSnapshot().random_state_words.SequenceEqual(rng),
                    "Saved grade is reused without rerolling (fixture has no stochastic follow-up)");
                var settledJson = LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(
                    restored.Progression, restored.ScenarioState, 1, DateTimeOffset.UnixEpoch,
                    storyMode: restored.StoryMode));
                resumed.SettleNormalResult();
                Require(settledJson == LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(
                    restored.Progression, restored.ScenarioState, 1, DateTimeOffset.UnixEpoch,
                    storyMode: restored.StoryMode)),
                    "Repeated readiness callback must not apply abilities, points or mail twice");
                if (legacy)
                    Require(new LovePlusPlayerAbilityState(restored.ScenarioState).Snapshot()
                        .SequenceEqual(new LovePlusPlayerAbilityState(session.ScenarioState).Snapshot()),
                        "Legacy result already contains applied values and must not be applied again");
            }
        }

        private static void TestOrdinaryCategory21DoesNotExchangeContact()
        {
            // code.bin 4dde78 -> vtable +20 (3b3074), not +1c.
            var normal = CreateNormal("ordinary-21", "特别日程", 0x21, 0);
            var progression = new LovePlusProgressionState();
            progression.OpeningProfile.SetCharacter(0);
            var state = new ScenarioGameState();
            var story = new LovePlusStoryModeState(new LovePlusPlayerProfile(
                "高嶺", "太郎", "たかね", "たろう", 7, 22));
            var session = new LovePlusStoryModeSession(progression, state, story,
                new LovePlusScheduleContent(new[] { normal }, Array.Empty<LovePlusStoryEventCondition>()), null);
            session.BeginOpening();
            session.CompleteOpeningAndBuildSchedule(dayKind: 9);
            for (var slot = 0; slot < 4; slot++) session.CommitCandidate(slot, 0);
            session.ConfirmSchedule();
            for (var slot = 0; slot < 4; slot++)
            {
                Require(!session.ExecuteNextSlot().IsStoryEvent,
                    "ordinary category 0x21 must not dispatch p050 or opening p000");
                session.SettleNormalResult();
                session.AcknowledgeNormalResult();
            }
            Require(story.Phase == LovePlusStoryModePhase.DayComplete &&
                    !progression.Relationship(0).ContactUnlocked,
                "ordinary category 0x21 completes the day without granting contact");
        }

        private static void TestSaveV3AndV1Migration()
        {
            var normal = CreateNormal("normal-study", "学习", 7, 1);
            var content = new LovePlusScheduleContent(
                new[] { normal },
                Array.Empty<LovePlusStoryEventCondition>());
            var progression = new LovePlusProgressionState();
            var state = new ScenarioGameState();
            var story = new LovePlusStoryModeState(new LovePlusPlayerProfile(
                "姉ヶ崎", "一郎", "あねがさき", "いちろう", 12, 31));
            var session = new LovePlusStoryModeSession(progression, state, story, content);
            session.BeginOpening();
            session.CompleteOpeningAndBuildSchedule(dayKind: 7);
            session.CommitCandidate(0, 0);

            var document = LovePlusSaveCodec.Capture(
                progression,
                state,
                revision: 8,
                savedAt: DateTimeOffset.Parse("2026-07-22T12:00:00Z"),
                storyMode: story);
            var json = LovePlusSaveCodec.Serialize(document);
            var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(json));
            Require(document.schema == LovePlusSaveDocument.Schema &&
                    document.format_version == 3 &&
                    restored.StoryMode.Profile.FamilyName == "姉ヶ崎" &&
                    restored.StoryMode.Profile.HandleName == "一郎" &&
                    restored.StoryMode.Profile.BloodType == LovePlusBloodType.A &&
                    restored.StoryMode.Profile.Birthplace == "東京都" &&
                    restored.StoryMode.CurrentDaySchedule.Slots[0].CommittedIndex == 0 &&
                    restored.StoryMode.CurrentDaySchedule.Slots[1].CommittedIndex == -1,
                "Save v3 round-trips planning and committed candidate state");

            document.story_mode.profile.handle_name = null;
            document.story_mode.profile.blood_type = 0;
            document.story_mode.profile.birthplace = null;
            var migratedProfile = LovePlusSaveCodec.Restore(document).StoryMode.Profile;
            Require(migratedProfile.HandleName == "一郎" &&
                    migratedProfile.BloodType == LovePlusBloodType.A &&
                    migratedProfile.Birthplace == "東京都",
                "older save profile fields receive deterministic migration defaults");

            progression.OpeningProfile.SetCharacter(2);
            var legacy = LovePlusSaveCodec.Capture(
                progression,
                state,
                revision: 9,
                savedAt: DateTimeOffset.Parse("2026-07-22T12:01:00Z"));
            legacy.schema = LovePlusSaveDocument.LegacySchema;
            legacy.format_version = 1;
            legacy.story_mode = null;
            var legacyJson = JsonConvert.SerializeObject(legacy);
            var migrated = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(legacyJson));
            Require(migrated.StoryMode.OpeningCompleted &&
                    migrated.StoryMode.Phase == LovePlusStoryModePhase.Planning &&
                    migrated.StoryMode.CurrentDaySchedule == null,
                "Save v1 migrates to a safe planning boundary");
        }

        private static void TestReleaseBoundary()
        {
            var provisional = CreateNormal(
                "provisional-action", "开发行动", 8, 0,
                LovePlusStoryContentStatus.Provisional);
            var verified = CreateNormal(
                "verified-action", "已验证行动", 9, 0,
                LovePlusStoryContentStatus.Verified);
            Require(!new LovePlusScheduleContent(
                    new[] { provisional },
                    Array.Empty<LovePlusStoryEventCondition>()).IsReleaseReady,
                "provisional content blocks release readiness");
            Require(new LovePlusScheduleContent(
                    new[] { verified },
                    Array.Empty<LovePlusStoryEventCondition>()).IsReleaseReady,
                "verified content passes release readiness");
        }

        private static LovePlusNormalActionDefinition CreateNormal(
            string id,
            string displayName,
            byte category,
            int abilityZeroDelta,
            LovePlusStoryContentStatus status = LovePlusStoryContentStatus.Verified)
        {
            return new LovePlusNormalActionDefinition(
                id,
                displayName,
                new LovePlusScheduleAction(category),
                Array.Empty<int>(),
                new[] { 0, 1, 2, 3 },
                new[] { 100, 0, 0, 0, 0 },
                new IReadOnlyList<int>[]
                {
                    new[] { abilityZeroDelta, 0, 0, 0 },
                    new[] { 0, 0, 0, 0 },
                    // Neutral source row; grade 0 applies 0.5 to positives.
                    new[] { abilityZeroDelta > 0 ? abilityZeroDelta * 2 : abilityZeroDelta, 0, 0, 0 },
                    new[] { 0, 0, 0, 0 },
                    new[] { 0, 0, 0, 0 }
                },
                status,
                "scheduler smoke fixture");
        }

        private static LovePlusStoryEventCondition CreateEvent(
            string id,
            LovePlusScheduleEventKind kind,
            byte category,
            byte subtype,
            ulong token,
            int heroine,
            int metadata,
            int dayKind,
            int[] slots)
        {
            return new LovePlusStoryEventCondition(
                id,
                kind,
                new LovePlusScheduleAction(category),
                new LovePlusEventState(2, subtype, token, heroine, metadata, id),
                0,
                int.MaxValue,
                new[] { dayKind },
                slots,
                null,
                -1,
                -1,
                10,
                null,
                LovePlusStoryContentStatus.Verified,
                "scheduler smoke fixture");
        }

        private static void Require(bool condition, string label)
        {
            if (!condition)
            {
                throw new InvalidOperationException("Story Mode scheduler smoke failed: " + label);
            }
        }

        private static void RequireThrows<TException>(Action action, string label)
            where TException : Exception
        {
            try
            {
                action();
            }
            catch (TException)
            {
                return;
            }
            throw new InvalidOperationException(
                "Story Mode scheduler smoke did not reject: " + label);
        }
    }
}
