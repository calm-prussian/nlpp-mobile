using System;
using System.IO;
using LovePlus.Demo;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverInterruptCheckpointSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var directory = Path.Combine(Path.GetTempPath(), "lover-interrupt-" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new LovePlusJsonSaveStore(directory);
                var persistent = new LovePlusPersistentSession(store);
                persistent.StartNewGame();
                persistent.StoryMode.BeginOpening(); persistent.StoryMode.CompleteOpening();
                persistent.Progression.FriendMode.Complete(0);
                persistent.Progression.LoverMode.CompleteConfession(0, persistent.Progression.Relationship(0),
                    persistent.Progression.Calendar.OriginalDate);
                persistent.StoryMode.CompleteFriendMode();
                var host = Host(persistent);
                var now = new DateTime(2026, 10, 25, 9, 0, 0);
                host.InitializeLoverHome(observedTime: now);
                var descriptor = host.TryBeginMandatoryLoverTutorial(now);
                Require(LovePlusStoryModeSession.IsMandatoryTutorialEvent(descriptor), "Original mandatory winner was lost.");
                Require(persistent.Progression.LoverMode.CurrentSleep == null, "Tutorial acquired a sleep owner.");
                persistent.BeginLoverInterruptCheckpoint(); persistent.Save();
                persistent.BeginEvent("tutorial-checkpoint-fixture");
                persistent.ScenarioState.WriteBitFlag(LovePlusLoverHomeInterruptResolver.TutorialStartedFlag, 1);
                persistent.ScenarioState.WriteGlobal(43, 77);
                persistent.AbortEvent(); persistent.Save();
                var restored = new LovePlusPersistentSession(store);
                Require(restored.TryLoad() && restored.ScenarioState.ReadBitFlag(
                    LovePlusLoverHomeInterruptResolver.TutorialStartedFlag) == 0 &&
                    restored.ScenarioState.ReadGlobal(43) == 0 && Host(restored).IsExecutingLoverHomeInterrupt,
                    "Interrupted tutorial exposed its early flag or lost selected event.");
                Require(persistent.RollbackScheduledEventCheckpoint(), "Tutorial checkpoint did not roll back.");
                persistent.BeginLoverInterruptCheckpoint();
                persistent.BeginEvent("tutorial-checkpoint-fixture");
                persistent.ScenarioState.WriteBitFlag(LovePlusLoverHomeInterruptResolver.TutorialStartedFlag, 1);
                persistent.CompleteEvent(); Host(persistent).CompleteScheduledEvent();
                var diskPath = Path.Combine(directory, persistent.SlotName + ".json");
                var diskBefore = File.ReadAllBytes(diskPath);
                var revision = persistent.Revision;
                var savedAt = persistent.SavedAtUtc;
                var rejected = false;
                try { persistent.SaveCompletedLoverAction(); } catch (InvalidOperationException) { rejected = true; }
                Require(rejected && persistent.HasScheduledEventCheckpoint, "Home checkpoint was accepted as an action owner.");
                var blocked = Path.Combine(directory, persistent.SlotName + ".tmp");
                Directory.CreateDirectory(blocked);
                var failed = false;
                try { persistent.SaveCompletedLoverHomeInterrupt(); }
                catch (IOException) { failed = true; }
                catch (UnauthorizedAccessException) { failed = true; }
                Require(failed && persistent.HasScheduledEventCheckpoint && persistent.Revision == revision &&
                    persistent.SavedAtUtc == savedAt && System.Linq.Enumerable.SequenceEqual(diskBefore, File.ReadAllBytes(diskPath)),
                    "Failed Home commit released its checkpoint, advanced identity or replaced durable roots.");
                Require(persistent.RollbackScheduledEventCheckpoint() && Host(persistent).IsExecutingLoverHomeInterrupt &&
                    persistent.ScenarioState.ReadBitFlag(LovePlusLoverHomeInterruptResolver.TutorialStartedFlag) == 0,
                    "Failed Home commit could not restore the actual pending script and early writes.");
                Directory.Delete(blocked);
                persistent.BeginLoverInterruptCheckpoint(); persistent.BeginEvent("tutorial-checkpoint-retry");
                persistent.ScenarioState.WriteBitFlag(LovePlusLoverHomeInterruptResolver.TutorialStartedFlag, 1);
                persistent.CompleteEvent(); Host(persistent).CompleteScheduledEvent();
                persistent.SaveCompletedLoverHomeInterrupt();
                Require(!persistent.HasScheduledEventCheckpoint && persistent.Revision == revision + 1,
                    "Successful Home retry did not publish one revision and retire its checkpoint.");
                rejected = false;
                try { persistent.SaveCompletedLoverHomeInterrupt(); } catch (InvalidOperationException) { rejected = true; }
                Require(rejected && persistent.Revision == revision + 1, "Completed Home result saved twice through its old checkpoint.");
                restored = new LovePlusPersistentSession(store);
                Require(restored.TryLoad() && restored.StoryMode.Phase == LovePlusStoryModePhase.LoverHome &&
                    Host(restored).TryBeginMandatoryLoverTutorial(now) == null,
                    "Completed tutorial replayed or did not return Home.");

                // M-06 Part 2 regression: when a Lover scheduled event faults after checkpoint rollback,
                // AbortScheduledEvent leaves Phase==Faulted with PendingFollowupEvent set.
                // RecoverLoverHomeFromFault must restore Phase==LoverHome so EnterLoverHome succeeds.
                var faultHost = Host(restored);
                faultHost.BeginLoverHomeSecondary(new LovePlusEventState(2, 0x2c, 0x1400760495000000ul, 0));
                restored.BeginLoverHomeSecondaryCheckpoint();
                Require(restored.RollbackScheduledEventCheckpoint() &&
                    restored.StoryMode.Phase == LovePlusStoryModePhase.ExecutingScenario,
                    "Fault rollback did not return to ExecutingScenario boundary.");
                faultHost = Host(restored);
                faultHost.AbortScheduledEvent("Injected Lover scenario fault");
                Require(restored.StoryMode.Phase == LovePlusStoryModePhase.Faulted &&
                    restored.StoryMode.PendingFollowupEvent != null,
                    "AbortScheduledEvent did not record Faulted state.");
                faultHost.RecoverLoverHomeFromFault();
                Require(restored.StoryMode.Phase == LovePlusStoryModePhase.LoverHome &&
                    restored.StoryMode.PendingFollowupEvent == null &&
                    restored.StoryMode.Fault == null,
                    "RecoverLoverHomeFromFault did not restore LoverHome cleanly.");
                faultHost.EnterLoverHome();
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
            Debug.Log("LOVEPLUS_LOVER_INTERRUPT_CHECKPOINT_OK selected/restart/rollback/atomic-write-failure/retry/commit/no-repeat/fault-recovery");
        }

        private static LovePlusStoryModeSession Host(LovePlusPersistentSession persistent) =>
            new LovePlusStoryModeSession(persistent.Progression, persistent.ScenarioState,
                persistent.StoryMode, LovePlusStoryModeDemoContent.Create());
        private static void Require(bool condition, string detail)
        { if (!condition) throw new InvalidOperationException(detail); }
    }
}
