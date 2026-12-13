using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class FriendScheduleQuerySelectionSmokeTest
    {
        public static void RunRegressionFromCommandLine()
        {
            RunFromCommandLine();
            RunFirstResultFromCommandLine();
            RunRemainingOwnersFromCommandLine();
            FriendModePortableCommandSmokeTest.RunCommandTalkQueryFromCommandLine();
            // Last runner verifies real-script three-girl replays and exits.
            FriendScheduleExecutionOrderSmokeTest.RunRegressionFromCommandLine();
        }

        public static void RunFromCommandLine()
        {
            // Synthetic STAT storage, real parser/context/public schedule query.
            // Expectations come from 4054b4, 6ec104, 6ec28c and 729998 ARM tests,
            // not walkthrough events. No fixture is staged into production.
            var fixture = new Fixture();
            fixture.Query("condition_055tkn_rencounter_00", fixture.Row(0, 10));
            var state = State(0);
            for (var i = 0; i < 3; i++) state.PushEncounterLog(0);
            Require(Resolve(fixture, state)?.Token == Token(10),
                "three previous encounters must zero score, not exclude the only met girl");

            fixture = new Fixture();
            var codes = new[] { "tkn", "kby", "ang" };
            for (var girl = 0; girl < 3; girl++)
                fixture.Query("condition_055" + codes[girl] + "_rencounter_00",
                    fixture.Row((ushort)girl, (ulong)(10 + girl)));
            state = State(0, 1, 2);
            var abilities = new LovePlusPlayerAbilityState(state);
            var values = new[] { 200, 20, 30, 40 };
            for (var i = 0; i < 4; i++) abilities.Set(i, values[i]);
            Require(Resolve(fixture, state)?.HeroineIndex == 2, "signed packed score at schedule callsite");

            fixture = new Fixture();
            fixture.Query("condition_055tkn_rencounter_00", fixture.Row(0, 10, 0));
            fixture.Query("condition_142tkn_friend_part", fixture.Row(1, 11, 5));
            state = State(0);
            var randomBefore = state.CaptureSnapshot().random_state_words;
            Require(Resolve(fixture, state)?.Token == Token(11) &&
                randomBefore.SequenceEqual(state.CaptureSnapshot().random_state_words),
                "later descriptor's higher priority must clear earlier results without a random draw");

            fixture = new Fixture();
            fixture.Query("condition_055tkn_rencounter_00",
                fixture.Row(0, 10, 5, 2), fixture.Row(1, 11, 5));
            state = State(0);
            randomBefore = state.CaptureSnapshot().random_state_words;
            Require(Resolve(fixture, state)?.Token == Token(11) &&
                randomBefore.SequenceEqual(state.CaptureSnapshot().random_state_words),
                "SINF nativeFlag, not priority, defines selectable pool; one eligible means no RNG");

            fixture = new Fixture();
            fixture.Query("condition_055tkn_rencounter_00", fixture.Row(0, 10, -101));
            Require(Resolve(fixture, State(0)) == null, "owner minimum priority must be respected");

            fixture = new Fixture();
            fixture.Query("condition_055tkn_rencounter_00", fixture.Row(0, 10));
            fixture.Query("condition_142tkn_friend_part", fixture.Row(1, 0, 5));
            Require(Resolve(fixture, State(0))?.Token == Token(10),
                "zero token must be discarded before priority comparison");
            foreach (var invalid in new[] { 1ul << 23, 0x0b00000000000000ul })
            {
                fixture.Query("condition_142tkn_friend_part", fixture.Row(1, invalid, 5));
                Require(Resolve(fixture, State(0))?.Token == Token(10),
                    "reserved-bit or invalid-bank token must not replace a valid lower-priority result");
            }

            // Deliberately reverse graph traversal order. Native collector sorts
            // SINF indices within each descriptor, not across descriptor groups.
            foreach (var flag in new byte[] { 0, 2 })
            {
                fixture = new Fixture();
                fixture.Query("condition_055tkn_rencounter_00",
                    fixture.Row(2, 12, 0, flag), fixture.Row(1, 11, 0, flag));
                fixture.Query("condition_142tkn_friend_part", fixture.Row(0, 10, 0, flag));
                for (uint seed = 1; seed <= 12; seed++)
                {
                    state = State(0);
                    var snapshot = state.CaptureSnapshot();
                    snapshot.random_state = seed;
                    snapshot.random_state_words = Array.Empty<uint>();
                    state.RestoreSnapshot(snapshot);
                    var oracle = new ScenarioGameState();
                    oracle.RestoreSnapshot(state.CaptureSnapshot());
                    var expected = Token(new ulong[] { 11, 12, 10 }[oracle.NextRandom(3)]);
                    Require(Resolve(fixture, state)?.Token == expected &&
                        oracle.CaptureSnapshot().random_state_words.SequenceEqual(
                            state.CaptureSnapshot().random_state_words), "SINF pool order and exact RNG consumption");
                }
            }

            fixture = new Fixture();
            fixture.Query("condition_142tkn_friend_part_quest_noicon", fixture.Row(0, 10));
            Require(Resolve(fixture, State(0))?.StableEventId.Contains(":noicon:") == true,
                "selected descriptor identity must survive shared collection");
            Require(Resolve(fixture, State()) == null, "unmet girls remain unavailable");

            fixture = new Fixture();
            var rows = Enumerable.Range(0, 151).Select(i => fixture.Row((ushort)i,
                i == 150 ? 99ul : 10ul, i == 150 ? (short)5 : (short)0)).ToArray();
            fixture.Query("condition_055tkn_rencounter_00", rows);
            Require(Resolve(fixture, State(0))?.Token == Token(10),
                "native descriptor limit stops before unvisited higher-priority row 151");
            fixture.Query("condition_142tkn_friend_part", rows.Take(150).ToArray());
            fixture.Query("condition_143tkn_friend_jealousy", fixture.Row(151, 99, 5));
            Require(Resolve(fixture, State(0))?.Token == Token(10),
                "native combined capacity stops before a third descriptor can replace 300 matches");
            Debug.Log("LOVEPLUS_FRIEND_SCHEDULE_QUERY_SELECTION_OK");
        }

        public static void RunFirstResultFromCommandLine()
        {
            // Original 405028 / 404d54 query all descriptors for a girl, then
            // read the first collected result; they do not pick each query's
            // first match independently, and do not call the random picker.
            foreach (var queries in new[]
            {
                new[] { "condition_000tkn_appearance_00", "condition_050tkn_adv_append_cross_over" },
                new[] { "condition_001tkn_adv_00", "condition_002tkn_declaration_00" }
            })
            {
                var fixture = new Fixture();
                fixture.Query(queries[0], fixture.Row(0, 10, 0));
                fixture.Query(queries[1], fixture.Row(1, 11, 5));
                var state = State();
                var before = state.CaptureSnapshot().random_state_words;
                var result = new LovePlusFriendScheduleEventResolver(fixture.Build()).ResolveBeforeActionEvent(
                    new LovePlusProgressionState(), state, new LovePlusPlayerAbilityState(state),
                    1, 2, new LovePlusScheduleAction(0xc), new[] { 5, 5, 5, 5 });
                Require(result?.Token == Token(11) && result.HeroineIndex == 0,
                    "planning first-result owner must merge highest priority across descriptors: " + queries[0]);
                Require(before.SequenceEqual(state.CaptureSnapshot().random_state_words),
                    "planning first-result owner must not draw RNG");
                fixture.Query(queries[0], fixture.Row(2, 12, 5, 2));
                result = new LovePlusFriendScheduleEventResolver(fixture.Build()).ResolveBeforeActionEvent(
                    new LovePlusProgressionState(), state, new LovePlusPlayerAbilityState(state),
                    1, 2, new LovePlusScheduleAction(0xc), new[] { 5, 5, 5, 5 });
                Require(result?.Token == Token(12) &&
                    before.SequenceEqual(state.CaptureSnapshot().random_state_words),
                    "planning must retain first descriptor order and its flagged row without random selection");
            }
            Debug.Log("LOVEPLUS_FRIEND_PLANNING_FIRST_RESULT_OK");
        }

        public static void RunRemainingOwnersFromCommandLine()
        {
            var fixture = new Fixture();
            fixture.Query("condition_042tkn_dream_friend", fixture.Row(0, 10), fixture.Row(1, 11));
            var state = State(0);
            var oracle = new ScenarioGameState();
            oracle.RestoreSnapshot(state.CaptureSnapshot());
            var expected = Token(new ulong[] { 10, 11 }[oracle.NextRandom(2)]);
            var dream = new LovePlusFriendScheduleEventResolver(fixture.Build()).ResolveSleepDream(
                new LovePlusProgressionState(), state, new LovePlusPlayerAbilityState(state), 1);
            Require(dream?.Token == expected &&
                oracle.CaptureSnapshot().random_state_words.SequenceEqual(state.CaptureSnapshot().random_state_words),
                "SleepDream must use the original mode-1 picker, not always the first row");
            Require(dream.Type == 2 && dream.Subtype == 3, "original subtype-3 query requires EventState type 2");

            fixture = new Fixture();
            fixture.Query("condition_142tkn_friend_part_quest", fixture.Row(0, 10, 5, 2));
            fixture.RequireNoPartner("condition_142tkn_friend_part_quest");
            fixture.Query("condition_142kby_friend_part_quest", fixture.Row(1, 11));
            var progression = new LovePlusProgressionState();
            state = State(0, 1);
            var resolver = new LovePlusFriendScheduleEventResolver(fixture.Build());
            Require(resolver.ResolvePartQuest(progression, state, new LovePlusPlayerAbilityState(state),
                1, 2, -1) == null, "unspecified PartQuest must query its empty native descriptor, not all girls");
            var before = state.CaptureSnapshot().random_state_words;
            var quest = resolver.ResolvePartQuest(progression, state, new LovePlusPlayerAbilityState(state), 1, 2, 0);
            Require(quest?.EventState.Token == Token(10) &&
                before.SequenceEqual(state.CaptureSnapshot().random_state_words), "PartQuest reads first row without flag filtering");
            var save = LovePlusSaveCodec.Capture(progression, state, 1);
            save.progression.completed_event_ids = new[] { quest.EventState.StableEventId };
            var restored = LovePlusSaveCodec.Restore(save);
            Require(resolver.ResolvePartQuest(restored.Progression, restored.ScenarioState,
                new LovePlusPlayerAbilityState(restored.ScenarioState), 1, 2, 0)?.EventState.Token == Token(10),
                "original predicates, not portable completion history, govern repeating quest actions");

            foreach (var kind in new[] { LovePlusScheduleEventKind.SpecialDayFriend, LovePlusScheduleEventKind.MemorialDayFriend })
            {
                var suffix = kind == LovePlusScheduleEventKind.SpecialDayFriend ? "special_day_friend" : "memorial_day_friend";
                fixture = new Fixture();
                fixture.Query("condition_037kby_" + suffix, fixture.Row(0, 10));
                progression = new LovePlusProgressionState();
                progression.Relationship(0).SetNativeCandidateScores(20, 0);
                progression.Relationship(1).SetNativeCandidateScores(10, 0);
                state = State(0, 1);
                resolver = new LovePlusFriendScheduleEventResolver(fixture.Build());
                Require(resolver.ResolveCalendarEvent(kind, progression, state, new LovePlusPlayerAbilityState(state), 1, 0) == null,
                    "calendar owner must not fall back to a lower-ranked girl when its chosen girl has no match");
                fixture.Query("condition_037tkn_" + suffix, fixture.Row(1, 11, 0, 2), fixture.Row(2, 12));
                fixture.RequireNoPartner("condition_037tkn_" + suffix);
                resolver = new LovePlusFriendScheduleEventResolver(fixture.Build());
                before = state.CaptureSnapshot().random_state_words;
                Require(resolver.ResolveCalendarEvent(kind, progression, state, new LovePlusPlayerAbilityState(state), 1, 0)
                    ?.EventState.Token == Token(12) && before.SequenceEqual(state.CaptureSnapshot().random_state_words),
                    "calendar mode 0 chooses first unflagged row without RNG");
                fixture.Row(2, 12, 0, 1);
                resolver = new LovePlusFriendScheduleEventResolver(fixture.Build());
                oracle.RestoreSnapshot(state.CaptureSnapshot());
                expected = Token(new ulong[] { 11, 12 }[oracle.NextRandom(2)]);
                Require(resolver.ResolveCalendarEvent(kind, progression, state, new LovePlusPlayerAbilityState(state), 1, 0)
                    ?.EventState.Token == expected && oracle.CaptureSnapshot().random_state_words
                        .SequenceEqual(state.CaptureSnapshot().random_state_words),
                    "calendar mode 0 still draws from an entirely flagged pool");
            }
            Debug.Log("LOVEPLUS_FRIEND_REMAINING_QUERY_OWNERS_OK");
        }

        private static ScenarioGameState State(params int[] girls)
        {
            var state = new ScenarioGameState();
            var flags = new[] { 0x94000002u, 0x8b000002u, 0x81000002u };
            foreach (var girl in girls) state.WriteBitFlag(flags[girl], 1);
            return state;
        }

        private static ulong Token(ulong index) => index == 0 ? 0 : 0x1400170028040000ul | index;

        private static LovePlusEventState Resolve(Fixture fixture, ScenarioGameState state)
        {
            return new LovePlusFriendScheduleEventResolver(fixture.Build()).ResolvePostActionEvent(
                new LovePlusProgressionState(), state, new LovePlusPlayerAbilityState(state),
                1, 2, new LovePlusScheduleAction(7), new[] { 3, 3, 3, 3 });
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private sealed class Fixture
        {
            private readonly byte[] bytes;
            private readonly Dictionary<string, int> chunks = new Dictionary<string, int>();
            private ushort nextNode = 1;
            private ushort nextResultOffset;

            public Fixture()
            {
                bytes = (byte[])LovePlus.Content.LovePlusResources.Load<TextAsset>(LovePlusFriendConditionDatabase.ResourcePath).bytes.Clone();
                for (var offset = 8; offset < bytes.Length;)
                {
                    var length = BitConverter.ToInt32(bytes, offset + 4);
                    chunks.Add(Encoding.ASCII.GetString(bytes, offset, 4), offset + 8);
                    offset += 8 + length;
                }
                Array.Clear(bytes, chunks["NODE"], LovePlusFriendConditionDatabase.OriginalNodeCount * 10);
                Array.Clear(bytes, chunks["COND"], 12); // Native selector 0: true.
                for (var i = 0; i < LovePlusFriendConditionDatabase.OriginalQueryCount; i++)
                    Write(chunks["NPOS"] + i * 8 + 4, BitConverter.GetBytes(0u));
            }

            public ushort Row(ushort index, ulong token, short priority = 0, byte flag = 0)
            {
                var offset = chunks["SINF"] + index * 16;
                Write(offset, BitConverter.GetBytes(Token(token)));
                Write(offset + 12, BitConverter.GetBytes(priority));
                bytes[offset + 15] = flag;
                return index;
            }

            public void Query(string name, params ushort[] results)
            {
                var hash = LovePlusFriendConditionDatabase.NameHash(name);
                var npos = Enumerable.Range(0, LovePlusFriendConditionDatabase.OriginalQueryCount)
                    .Select(i => chunks["NPOS"] + i * 8)
                    .Single(offset => BitConverter.ToUInt32(bytes, offset) == hash);
                Write(npos + 4, BitConverter.GetBytes((uint)(nextNode * 10)));
                Write(chunks["NODE"] + nextNode * 10 + 2, BitConverter.GetBytes((ushort)results.Length));
                Write(chunks["NODE"] + nextNode * 10 + 4, BitConverter.GetBytes(nextResultOffset));
                foreach (var result in results)
                    Write(chunks["U16B"] + nextResultOffset++ * 2, BitConverter.GetBytes(result));
                nextNode++;
            }

            public void RequireNoPartner(string name)
            {
                var hash = LovePlusFriendConditionDatabase.NameHash(name);
                var npos = Enumerable.Range(0, LovePlusFriendConditionDatabase.OriginalQueryCount)
                    .Select(i => chunks["NPOS"] + i * 8)
                    .Single(offset => BitConverter.ToUInt32(bytes, offset) == hash);
                Array.Clear(bytes, chunks["COND"] + 12, 12);
                Write(chunks["COND"] + 12, BitConverter.GetBytes((short)6));
                Write(chunks["NODE"] + (int)BitConverter.ToUInt32(bytes, npos + 4),
                    BitConverter.GetBytes((ushort)1));
            }

            public LovePlusFriendConditionDatabase Build() => LovePlusFriendConditionDatabase.Parse(bytes);

            private void Write(int offset, byte[] value) => Buffer.BlockCopy(value, 0, bytes, offset, value.Length);
        }
    }
}
