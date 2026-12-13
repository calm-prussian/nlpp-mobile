using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using LovePlus.Demo;

namespace LovePlus.Scenario.Editor
{
    public static class FriendConditionHistorySmokeTest
    {
        public static void RunFromCommandLine()
        {
            RunRootTraversalFromCommandLine();
            RunPreviousGradesFromCommandLine();
            TestRuntimeDayAdvance();
            Debug.Log("LOVEPLUS_FRIEND_CONDITION_HISTORY_OK");
        }

        public static void RunPreviousGradesFromCommandLine()
        {
            var database = LovePlusFriendConditionDatabase.LoadFromResources();
            var predicate5 = database.Predicates.Single(value => value.Index == 1611);
            var predicate4 = database.Predicates.Single(value => value.Index == 89);
            var predicate206 = database.Predicates.Single(value => value.Index == 1615);
            var progression = new LovePlusProgressionState(day: 1);
            var state = new ScenarioGameState();
            progression.FriendScheduleHistory.StageCompletedDay(0, new[] { 2, 2, 1, 3 });
            progression.FriendScheduleHistory.CommitDayAdvance(1);
            var context = new LovePlusFriendConditionContext(progression, state,
                new LovePlusPlayerAbilityState(state), 1, 0, 3, -1, new[] { 5, 5, 5, 5 });
            Require(context.Evaluate(predicate5),
                "Selector 5 must read previous grades [2,2,1,3], independently of current [5,5,5,5].");
            Require(!context.Evaluate(predicate4) && !context.Evaluate(predicate206),
                "Selectors 4 and 206 must still read current grades.");
            progression.FriendScheduleHistory.StageCompletedDay(1, new[] { 5, 5, 5, 5 });
            Require(context.Evaluate(predicate5), "A pending dream must not publish today's grades early.");
            var document = LovePlusSaveCodec.Capture(progression, state, 0);
            var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(document)));
            Require(restored.Progression.FriendScheduleHistory.PendingDay == 1 &&
                restored.Progression.FriendScheduleHistory.ReadPreviousGrades(1).SequenceEqual(new[] { 2, 2, 1, 3 }),
                "Previous and pending grades survive a cold save/load independently.");
            restored.Progression.Calendar.AdvanceDay();
            Require(restored.Progression.FriendScheduleHistory.CommitDayAdvance(2) &&
                !restored.Progression.FriendScheduleHistory.CommitDayAdvance(2), "Day copy commits once.");
            context = new LovePlusFriendConditionContext(restored.Progression, restored.ScenarioState,
                new LovePlusPlayerAbilityState(restored.ScenarioState), 2, 0, 3, -1, new[] { 4, 4, 4, 4 });
            Require(!context.Evaluate(predicate5) && context.Evaluate(predicate4) && context.Evaluate(predicate206),
                "Current excellent grades must not pass the previous-day predicate after a poor previous day.");
            document.progression.friend_schedule_history = null;
            var legacy = LovePlusSaveCodec.Restore(document);
            Require(legacy.Progression.FriendScheduleHistory.ReadPreviousGrades(1) == null,
                "A legacy save has unknown history, not fabricated previous grades.");
            context = new LovePlusFriendConditionContext(legacy.Progression, legacy.ScenarioState,
                new LovePlusPlayerAbilityState(legacy.ScenarioState), 1, 0, 3, -1, new[] { 4, 4, 4, 4 });
            Require(!context.Evaluate(predicate5), "Unknown legacy history fails selector 5 closed.");
            var fresh = new LovePlusProgressionState();
            Require(fresh.FriendScheduleHistory.ReadPreviousGrades(0).SequenceEqual(new[] { 5, 5, 5, 5 }),
                "A freshly initialized original previous owner starts unresolved.");
            var mismatched = false;
            try { progression.FriendScheduleHistory.CommitDayAdvance(3); }
            catch (InvalidOperationException) { mismatched = true; }
            Require(mismatched && progression.FriendScheduleHistory.PendingDay == 1,
                "A wrong day cannot publish or discard a pending history owner.");
            Debug.Log("LOVEPLUS_FRIEND_PREVIOUS_GRADES_OK");
        }

        private static void TestRuntimeDayAdvance()
        {
            var progression = new LovePlusProgressionState();
            var state = new ScenarioGameState();
            var story = new LovePlusStoryModeState();
            var session = new LovePlusStoryModeSession(progression, state, story,
                LovePlusStoryModeDemoContent.Create(), null);
            session.BeginOpening();
            var schedule = session.CompleteOpeningAndBuildSchedule(1);
            for (var slot = 0; slot < 4; slot++)
                session.CommitCandidate(slot, schedule.Slots[slot].Candidates.Select((candidate, index) => new { candidate, index })
                    .First(value => !value.candidate.EventState.IsEvent).index);
            session.ConfirmSchedule();
            for (var slot = 0; slot < 4; slot++)
            {
                var execution = session.ExecuteNextSlot();
                Require(!execution.IsStoryEvent && !execution.IsSilentSpecial, "Fixture must execute ordinary actions.");
                session.SettleNormalResult();
                session.AcknowledgeNormalResult();
            }
            var grades = schedule.Slots.Select(slot => slot.Grade).ToArray();
            Require(story.Phase == LovePlusStoryModePhase.DayComplete, "Ordinary day completed through the real host model.");
            session.SleepAndBuildNextDay();
            Require(progression.Calendar.Day == 1 && progression.FriendScheduleHistory.ReadPreviousGrades(1).SequenceEqual(grades),
                "The actual sleep/day-advance call site copies the completed four grades.");
        }

        public static void RunRootTraversalFromCommandLine()
        {
            var bytes = LovePlus.Content.LovePlusResources.Load<TextAsset>(LovePlusFriendConditionDatabase.ResourcePath).bytes;
            var database = LovePlusFriendConditionDatabase.Parse(bytes);
            var visited = new List<ushort>();
            // Controlled graph traversal: original 6ec104 + 66b7d0 returns
            // SINF 17182 when root COND 1587 fails and the second root passes.
            // This is not a claim that this counterfactual state occurs in play.
            var result = database.Evaluate("condition_142kby_friend_part", predicate =>
            {
                visited.Add(predicate.Index);
                return predicate.Index != 1587;
            });
            Require(result.Select(value => value.Index).SequenceEqual(new ushort[] { 17182 }),
                "A failed first root must not suppress the second native query root.");
            Require(visited.SequenceEqual(new ushort[] { 1587, 4328, 4993, 4331, 4330, 345, 4997, 4998 }),
                "Root and child predicate traversal must match the original ARM graph.");
            Require(database.Evaluate("condition_142kby_friend_part", _ => false).Count == 0,
                "Failed roots must not emit their children.");

            var mutated = bytes.ToArray();
            var node = Chunk(mutated, "NODE");
            var npos = Chunk(mutated, "NPOS");
            var hash = LovePlusFriendConditionDatabase.NameHash("condition_142kby_friend_part");
            var relativeBase = -1;
            for (var i = 0; i < LovePlusFriendConditionDatabase.OriginalQueryCount; i++)
                if (BitConverter.ToUInt32(mutated, npos + i * 8) == hash)
                    relativeBase = checked((int)BitConverter.ToUInt32(mutated, npos + i * 8 + 4));
            Require(relativeBase >= 0, "Original query root is present.");
            var lastRootAlternate = node + relativeBase + 57 * 10 + 8;
            Array.Copy(BitConverter.GetBytes((ushort)57), 0, mutated, lastRootAlternate, 2);
            var rejected = false;
            try { LovePlusFriendConditionDatabase.Parse(mutated).Evaluate("condition_142kby_friend_part", _ => false); }
            catch (FormatException) { rejected = true; }
            Require(rejected, "A root alternate cycle must fail rather than loop or silently omit roots.");
            Debug.Log("LOVEPLUS_FRIEND_CONDITION_ROOT_HISTORY_OK");
        }

        private static int Chunk(byte[] bytes, string tag)
        {
            for (var offset = 8; offset < bytes.Length; offset += 8 + BitConverter.ToInt32(bytes, offset + 4))
                if (Encoding.ASCII.GetString(bytes, offset, 4) == tag) return offset + 8;
            throw new InvalidDataException("Missing STAT chunk " + tag);
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
