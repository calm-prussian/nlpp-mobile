using System;
using LovePlus.Demo;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverScriptBoundarySmokeTest
    {
        public static void RunFromCommandLine()
        {
            var directory = Path.Combine(Path.GetTempPath(), "loveplus-lover-boundary-" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new LovePlusJsonSaveStore(directory);
                var persistent = new LovePlusPersistentSession(store);
                persistent.StartNewGame(new LovePlusPlayerProfile("测试", "主人公", "てすと", "しゅじんこう", 7, 22),
                    new DateTime(2012, 4, 9));
                persistent.Progression.FriendMode.Complete(0);
                persistent.Progression.LoverMode.CompleteConfession(0, persistent.Progression.Relationship(0),
                    persistent.Progression.Calendar.OriginalDate);
                persistent.StoryMode.BeginOpening();
                persistent.StoryMode.CompleteOpening();
                persistent.StoryMode.CompleteFriendMode();
                var resolver = LovePlusLoverSleepEventResolver.LoadFromResources();
                var host = Host(persistent);
                // Explicit eligibility fixture tests transaction recovery, not natural unlocks.
                var selected = host.BeginLoverSleep(new DateTime(2012, 4, 9, 23, 0, 0),
                    request => resolver.Resolve(_ => true, null,
                        count => (int)persistent.ScenarioState.NextRandom((uint)count), request));
                Require(selected != null && selected.Token != 0, "No selected sleep fixture");
                var baseline = Snapshot(persistent);
                persistent.BeginLoverSleepCheckpoint();
                persistent.Save();
                persistent.BeginEvent("lover-boundary-fixture");
                Mutate(persistent);
                persistent.AbortEvent();
                Require(Snapshot(persistent) != baseline, "Fixture did not mutate state");
                persistent.Save(); // Must serialize the pre-script roots even after partial writes.
                var restarted = new LovePlusPersistentSession(store);
                Require(restarted.TryLoad() && Snapshot(restarted) == baseline,
                    "Restart exposed partial item/Active/flag/RNG state");
                Require(persistent.RollbackScheduledEventCheckpoint() && Snapshot(persistent) == baseline,
                    "Rollback did not restore every owner");
                Require(Host(persistent).CurrentExecutingEvent.Token == selected.Token,
                    "Rollback changed the chosen script");
                persistent.BeginLoverSleepCheckpoint();
                persistent.BeginEvent("lover-boundary-fixture");
                Mutate(persistent);
                persistent.CompleteEvent();
                Host(persistent).CompleteScheduledEvent();
                persistent.CommitScheduledEventCheckpoint();
                var committed = Snapshot(persistent);
                persistent.Save();
                restarted = new LovePlusPersistentSession(store);
                Require(restarted.TryLoad() && !restarted.HasScheduledEventCheckpoint &&
                    Snapshot(restarted) == committed, "Successful result did not survive restart");
                Require(restarted.Progression.PlayerActive.Current == 23 &&
                    restarted.Progression.LoverMode.Inventory.GetStatus(464) == 1 &&
                    restarted.ScenarioState.ReadGlobal(43) == 9, "Effects did not commit exactly once");
                var legacy = LovePlusSaveCodec.Capture(restarted.Progression, restarted.ScenarioState, 0,
                    storyMode: restarted.StoryMode);
                legacy.progression.player_active = null;
                Require(LovePlusSaveCodec.Restore(legacy).Progression.PlayerActive == null,
                    "Legacy save invented an Active owner");
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
            Debug.Log("LOVEPLUS_LOVER_SCRIPT_BOUNDARY_OK rollback/restart/commit/legacy");
        }

        private static void Mutate(LovePlusPersistentSession persistent)
        {
            persistent.Progression.PlayerActive.Add(-7);
            persistent.Progression.LoverMode.Inventory.RecordPurchase(464, 2012, 4, 9);
            persistent.ScenarioState.WriteGlobal(43, persistent.ScenarioState.ReadGlobal(43) + 9);
            persistent.ScenarioState.WriteBitFlag(0x94000006u, 1);
            persistent.ScenarioState.NextRandom(100);
        }

        private static LovePlusStoryModeSession Host(LovePlusPersistentSession persistent) =>
            new LovePlusStoryModeSession(persistent.Progression, persistent.ScenarioState,
                persistent.StoryMode, LovePlusStoryModeDemoContent.Create());

        private static string Snapshot(LovePlusPersistentSession persistent) =>
            LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(persistent.Progression,
                persistent.ScenarioState, 0, DateTimeOffset.UnixEpoch, persistent.StoryMode));

        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
