using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class HomeDirectoryReloadSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var resolver = new LovePlusFriendScheduleEventResolver(DuplicateTokenQuery());
            var action = new LovePlusNormalActionDefinition("reload", "Reload",
                new LovePlusScheduleAction(0x0c), Array.Empty<int>(), new[] { 0, 1, 2, 3 },
                new[] { 100, 0, 0, 0, 0 },
                Enumerable.Range(0, 5).Select(_ => (IReadOnlyList<int>)new[] { 0, 0, 0, 0 }).ToArray(),
                0, 0, LovePlusStoryContentStatus.Verified, "Controlled reload directory fixture", null);
            var content = new LovePlusScheduleContent(new[] { action }, Array.Empty<LovePlusStoryEventCondition>());
            foreach (var phase in new[] { LovePlusStoryModePhase.ReadyToExecute,
                LovePlusStoryModePhase.PresentingNormalResult, LovePlusStoryModePhase.ExecutingScenario })
            {
                var session = Create(content, resolver, 42);
                for (var slot = 0; slot < 4; slot++) session.CommitCandidate(slot, 0);
                session.ConfirmSchedule();
                // Exercise the Home-load guard with an already-confirmed owner.
                // Rendering/script payload execution is outside this boundary test.
                SetPhase(session.StoryMode, phase);
                var saved = StoryJson(session);
                var original = session.StoryMode.CurrentDaySchedule;
                Require(!session.ResetPlanningInputSelections() && saved == StoryJson(session),
                    "confirmed input selection reset must be a no-op");
                var expected = ScenarioGameState.FromSnapshot(session.ScenarioState.CaptureSnapshot());
                var beforeRandom = expected.CaptureRandomState();
                new LovePlusScheduleCandidateBuilder(content, resolver).Build(session.Progression,
                    expected, 1, original.GenerationRevision + 1);
                Require(!beforeRandom.SequenceEqual(expected.CaptureRandomState()), "fixture must draw RNG");
                Require(session.RebuildHomeDirectoryAfterLoad(1), "unfinished saved Home must rebuild " + phase);
                Require(session.ScenarioState.CaptureRandomState().SequenceEqual(expected.CaptureRandomState()),
                    "reload must consume exactly one directory build " + phase);
                Require(ReferenceEquals(original, session.StoryMode.CurrentDaySchedule) && saved == StoryJson(session),
                    "reload replaced confirmed choices, grade, phase or revision " + phase);
                // Native 54afc8(schedule, 3) is authoritative, even before the
                // presentation phase moves to DayComplete.
                typeof(LovePlusScheduleSlot).GetProperty("State").SetValue(original.Slots[3],
                    LovePlusScheduleSlotState.Completed);
                var doneRandom = session.ScenarioState.CaptureRandomState();
                Require(!session.RebuildHomeDirectoryAfterLoad(1) &&
                    doneRandom.SequenceEqual(session.ScenarioState.CaptureRandomState()), "last done slot must skip build");
            }
            foreach (var phase in new[] { LovePlusStoryModePhase.Opening, LovePlusStoryModePhase.DayComplete,
                LovePlusStoryModePhase.Faulted, LovePlusStoryModePhase.LoverHome })
            {
                var session = Create(content, resolver, 42);
                SetPhase(session.StoryMode, phase);
                var before = session.ScenarioState.CaptureRandomState();
                Require(!session.RebuildHomeDirectoryAfterLoad(1) &&
                    before.SequenceEqual(session.ScenarioState.CaptureRandomState()), "excluded phase rebuilt " + phase);
            }
            var unchangedFound = false;
            for (uint seed = 1; seed <= 64 && !unchangedFound; seed++)
            {
                var session = Create(content, resolver, seed);
                var original = session.StoryMode.CurrentDaySchedule;
                session.CommitCandidate(0, 0);
                var cachedCandidates = original.Slots.SelectMany(slot => slot.Candidates).ToArray();
                var beforeEntry = session.ScenarioState.CaptureRandomState();
                Require(session.ResetPlanningInputSelections(), "Planning input must reset selections");
                Require(ReferenceEquals(original, session.StoryMode.CurrentDaySchedule) &&
                    cachedCandidates.Zip(original.Slots.SelectMany(slot => slot.Candidates), ReferenceEquals).All(value => value) &&
                    beforeEntry.SequenceEqual(session.ScenarioState.CaptureRandomState()) &&
                    original.Slots.All(slot => slot.State == LovePlusScheduleSlotState.Open &&
                        slot.CommittedIndex == -1 && slot.CommittedCandidate == null &&
                        slot.Grade == LovePlusScheduleSlot.UnresolvedGrade),
                    "Input entry must clear selections while preserving directory identity and RNG");
                session.CommitCandidate(0, 0);
                Require(session.RebuildHomeDirectoryAfterLoad(1), "Planning load must construct directory");
                var rebuilt = session.StoryMode.CurrentDaySchedule;
                Require(!ReferenceEquals(original, rebuilt) &&
                    rebuilt.Slots.All(slot => slot.State == LovePlusScheduleSlotState.Open),
                    "Planning load must discard unconfirmed selections even for identical candidates");
                var oldIds = original.Slots.SelectMany(slot => slot.Candidates).Select(candidate => candidate.EventState.StableEventId);
                var newIds = rebuilt.Slots.SelectMany(slot => slot.Candidates).Select(candidate => candidate.EventState.StableEventId);
                if (!oldIds.SequenceEqual(newIds)) continue;
                unchangedFound = true;
            }
            Require(unchangedFound, "no unchanged Planning fixture found");
            Debug.Log("LOVEPLUS_HOME_DIRECTORY_RELOAD_SMOKE_OK confirmed-preserved,one-build-rng,last-slot-done,phase-guards,planning-index-reset,input-cache-rng-retained");
        }

        private static LovePlusStoryModeSession Create(LovePlusScheduleContent content,
            LovePlusFriendScheduleEventResolver resolver, uint seed)
        {
            var state = new ScenarioGameState();
            state.BindRandomStream(new ScenarioRandomStream(seed));
            state.WriteBitFlag(0x94000002u, 1);
            var session = new LovePlusStoryModeSession(new LovePlusProgressionState(), state,
                new LovePlusStoryModeState(), content, resolver);
            session.BeginOpening();
            session.CompleteOpeningAndBuildSchedule(1);
            return session;
        }

        private static void SetPhase(LovePlusStoryModeState state, LovePlusStoryModePhase phase) =>
            typeof(LovePlusStoryModeState).GetProperty("Phase").SetValue(state, phase);

        private static string StoryJson(LovePlusStoryModeSession session) => JsonConvert.SerializeObject(
            LovePlusSaveCodec.Capture(session.Progression, session.ScenarioState, 0,
                storyMode: session.StoryMode).story_mode);

        private static LovePlusFriendConditionDatabase DuplicateTokenQuery()
        {
            var bytes = (byte[])LovePlus.Content.LovePlusResources.Load<TextAsset>(LovePlusFriendConditionDatabase.ResourcePath).bytes.Clone();
            var chunks = new Dictionary<string, int>();
            for (var offset = 8; offset < bytes.Length;)
            {
                var length = BitConverter.ToInt32(bytes, offset + 4);
                chunks.Add(Encoding.ASCII.GetString(bytes, offset, 4), offset + 8);
                offset += 8 + length;
            }
            void Write(int offset, byte[] value) => Buffer.BlockCopy(value, 0, bytes, offset, value.Length);
            Array.Clear(bytes, chunks["NODE"], LovePlusFriendConditionDatabase.OriginalNodeCount * 10);
            Array.Clear(bytes, chunks["COND"], 12);
            var hash = LovePlusFriendConditionDatabase.NameHash("condition_050tkn_chara_type_event");
            for (var index = 0; index < LovePlusFriendConditionDatabase.OriginalQueryCount; index++)
            {
                var offset = chunks["NPOS"] + index * 8;
                Write(offset + 4, BitConverter.GetBytes(BitConverter.ToUInt32(bytes, offset) == hash ? 10u : 0u));
            }
            Write(chunks["NODE"] + 12, BitConverter.GetBytes((ushort)2));
            for (ushort index = 0; index < 2; index++)
            {
                var offset = chunks["SINF"] + index * 16;
                Array.Clear(bytes, offset, 16);
                Write(offset, BitConverter.GetBytes(0x140017002804000aul));
                Write(chunks["U16B"] + index * 2, BitConverter.GetBytes(index));
            }
            return LovePlusFriendConditionDatabase.Parse(bytes);
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
