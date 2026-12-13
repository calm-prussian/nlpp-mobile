using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class StoryModeRecoverySmokeTest
    {
        [MenuItem("LovePlus/Verify Story Mode Recovery M7")]
        public static void RunFromMenu()
        {
            RunAll();
            EditorUtility.DisplayDialog("LovePlus", "Story Mode recovery M7 passed.", "OK");
        }

        public static void RunFromCommandLine()
        {
            try
            {
                RunAll();
                Debug.Log("LOVEPLUS_STORY_MODE_RECOVERY_M7_OK");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        private static void RunAll()
        {
            TestPlanningResume();
            for (var completedSlots = 1; completedSlots <= 3; completedSlots++)
            {
                TestNormalResultResume(completedSlots);
            }
            TestInterruptedScheduledEventRetry();
            TestCorruptPrimaryFallsBackToBackup();
        }

        private static void TestPlanningResume()
        {
            WithStore("planning", (store, root) =>
            {
                var persistent = CreateStartedSession(store);
                var storySession = CreateScheduledDay(persistent, CreateContent());
                CommitAllNormal(storySession);
                persistent.Save(FixedTime(1));

                var restored = Load(store);
                Require(restored.StoryMode.Phase == LovePlusStoryModePhase.Planning &&
                        !restored.StoryMode.CurrentDaySchedule.Confirmed &&
                        restored.StoryMode.CurrentDaySchedule.Slots.All(value =>
                            value.State == LovePlusScheduleSlotState.Committed),
                    "four committed planning slots resume before confirmation");
            });
        }

        private static void TestNormalResultResume(int completedSlots)
        {
            WithStore("normal-" + completedSlots, (store, root) =>
            {
                var persistent = CreateStartedSession(store);
                var session = CreateScheduledDay(persistent, CreateContent());
                CommitAllNormal(session);
                session.ConfirmSchedule();

                for (var index = 0; index < completedSlots; index++)
                {
                    var execution = session.ExecuteNextSlot();
                    Require(!execution.IsStoryEvent, "partial resume fixture remains ordinary");
                    if (index + 1 < completedSlots)
                    {
                        session.SettleNormalResult();
                        session.AcknowledgeNormalResult();
                    }
                }
                persistent.Save(FixedTime(10 + completedSlots));

                var restored = Load(store);
                var restoredSchedule = restored.StoryMode.CurrentDaySchedule;
                Require(restored.StoryMode.Phase ==
                            LovePlusStoryModePhase.PresentingNormalResult &&
                        restored.StoryMode.LastNormalResult != null &&
                        restored.StoryMode.LastNormalResult.ActionPoint == 2 &&
                        restored.StoryMode.LastNormalResult.FatiguePoint == 1 &&
                        restoredSchedule.Slots.Count(value =>
                            value.State == LovePlusScheduleSlotState.Completed) == completedSlots &&
                        restored.Progression.Calendar.DayPart == completedSlots - 1 &&
                        restored.StoryMode.LastNormalResult.NeedsSettlement,
                    $"normal result resumes after slot {completedSlots}");

                var resumedSession = new LovePlusStoryModeSession(
                    restored.Progression,
                    restored.ScenarioState,
                    restored.StoryMode,
                    CreateContent());
                resumedSession.SettleNormalResult();
                resumedSession.AcknowledgeNormalResult();
                Require(restored.StoryMode.Phase == LovePlusStoryModePhase.ReadyToExecute,
                    $"slot {completedSlots} result can continue exactly once");
            });
        }

        private static void TestInterruptedScheduledEventRetry()
        {
            WithStore("event-retry", (store, root) =>
            {
                var persistent = CreateStartedSession(store);
                var session = CreateScheduledDay(persistent, CreateContent(includeEvent: true));
                session.CommitCandidate(0, 0);
                session.CommitCandidate(1, 1);
                session.CommitCandidate(2, 0);
                session.CommitCandidate(3, 0);
                session.ConfirmSchedule();
                persistent.Save(FixedTime(20));

                session.ExecuteNextSlot();
                session.SettleNormalResult();
                session.AcknowledgeNormalResult();
                var scheduled = session.ExecuteNextSlot();
                Require(scheduled.IsStoryEvent && scheduled.EventState.Token == 0x7007ul,
                    "scheduled event starts with committed token");
                persistent.BeginEvent(scheduled.EventState.StableEventId);
                persistent.AbortEvent();
                session.AbortScheduledEvent("interrupted smoke event");
                persistent.Save(FixedTime(21));

                var restored = Load(store);
                Require(restored.StoryMode.Phase == LovePlusStoryModePhase.Faulted &&
                        restored.Progression.Calendar.DayPart == 1 &&
                        restored.StoryMode.CurrentDaySchedule.Slots[1].State ==
                            LovePlusScheduleSlotState.Committed &&
                        restored.StoryMode.CurrentDaySchedule.Slots[1]
                            .CommittedCandidate.EventState.Token == 0x7007ul,
                    "interrupted event preserves slot, calendar and token");
                var retrySession = new LovePlusStoryModeSession(
                    restored.Progression,
                    restored.ScenarioState,
                    restored.StoryMode,
                    CreateContent(includeEvent: true));
                retrySession.RecoverFromFault();
                var retry = retrySession.ExecuteNextSlot();
                Require(retry.IsStoryEvent && retry.EventState.Token == 0x7007ul &&
                        restored.Progression.Calendar.DayPart == 1,
                    "interrupted scheduled event retries without ordinary settlement");
            });
        }

        private static void TestCorruptPrimaryFallsBackToBackup()
        {
            WithStore("backup", (store, root) =>
            {
                var persistent = CreateStartedSession(store);
                var backupAbility = new LovePlusPlayerAbilityState(persistent.ScenarioState).Get(0);
                persistent.Save(FixedTime(30));
                new LovePlusPlayerAbilityState(persistent.ScenarioState).Set(0, 99);
                persistent.Save(FixedTime(31));
                File.WriteAllText(Path.Combine(root, "autosave.json"), "{broken");

                var recovered = store.Load("autosave");
                var restored = LovePlusSaveCodec.Restore(recovered);
                Require(recovered.revision == 1 &&
                        new LovePlusPlayerAbilityState(restored.ScenarioState).Get(0) ==
                            backupAbility,
                    "corrupt primary falls back to the last validated backup");
            });
        }

        private static LovePlusPersistentSession CreateStartedSession(
            LovePlusJsonSaveStore store)
        {
            var persistent = new LovePlusPersistentSession(store);
            persistent.StartNewGame(new LovePlusPlayerProfile(
                "测试", "主人公", "てすと", "しゅじんこう", 7, 22));
            return persistent;
        }

        private static LovePlusStoryModeSession CreateScheduledDay(
            LovePlusPersistentSession persistent,
            LovePlusScheduleContent content)
        {
            var session = new LovePlusStoryModeSession(
                persistent.Progression,
                persistent.ScenarioState,
                persistent.StoryMode,
                content,
                originalEvents: null);
            session.BeginOpening();
            session.CompleteOpeningAndBuildSchedule(dayKind: 0);
            return session;
        }

        private static void CommitAllNormal(LovePlusStoryModeSession session)
        {
            for (var slot = 0; slot < LovePlusCalendarState.OriginalDayPartCount; slot++)
            {
                session.CommitCandidate(slot, 0);
            }
        }

        private static LovePlusScheduleContent CreateContent(bool includeEvent = false)
        {
            var normal = new LovePlusNormalActionDefinition(
                "m7-normal",
                "M7 ordinary action",
                new LovePlusScheduleAction(0x07),
                Array.Empty<int>(),
                new[] { 0, 1, 2, 3 },
                new[] { 100, 0, 0, 0, 0 },
                new IReadOnlyList<int>[]
                {
                    new[] { 1, 0, 0, 0 },
                    new[] { 0, 0, 0, 0 },
                    new[] { 2, 0, 0, 0 }, // Neutral source before grade 0's 0.5 multiplier.
                    new[] { 0, 0, 0, 0 },
                    new[] { 0, 0, 0, 0 }
                },
                2,
                1,
                LovePlusStoryContentStatus.Verified,
                "M7 recovery fixture",
                null);
            if (!includeEvent)
            {
                return new LovePlusScheduleContent(
                    new[] { normal },
                    Array.Empty<LovePlusStoryEventCondition>());
            }
            var storyEvent = new LovePlusStoryEventCondition(
                "m7-event",
                LovePlusScheduleEventKind.PartQuest,
                new LovePlusScheduleAction(0x23),
                new LovePlusEventState(2, 0x20, 0x7007ul, 1, 0, "m7-event"),
                0,
                0,
                new[] { 0 },
                new[] { 1 },
                null,
                -1,
                -1,
                100,
                null,
                LovePlusStoryContentStatus.Verified,
                "M7 recovery fixture");
            return new LovePlusScheduleContent(new[] { normal }, new[] { storyEvent });
        }

        private static LovePlusPersistentSession Load(LovePlusJsonSaveStore store)
        {
            var restored = new LovePlusPersistentSession(store);
            Require(restored.TryLoad(), "saved session is loadable");
            return restored;
        }

        private static DateTimeOffset FixedTime(int minute) =>
            new DateTimeOffset(2026, 7, 22, 12, minute, 0, TimeSpan.Zero);

        private static void WithStore(
            string label,
            Action<LovePlusJsonSaveStore, string> action)
        {
            var root = Path.Combine(
                Path.GetTempPath(),
                "loveplus-story-m7-" + label + "-" + Guid.NewGuid().ToString("N"));
            try
            {
                action(new LovePlusJsonSaveStore(root), root);
            }
            finally
            {
                if (Directory.Exists(root))
                {
                    Directory.Delete(root, recursive: true);
                }
            }
        }

        private static void Require(bool condition, string label)
        {
            if (!condition)
            {
                throw new InvalidOperationException(
                    "Story Mode recovery M7 smoke failed: " + label);
            }
        }
    }
}
