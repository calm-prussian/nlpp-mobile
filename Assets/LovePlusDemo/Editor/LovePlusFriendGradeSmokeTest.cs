using System;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusFriendGradeSmokeTest
    {
        [Serializable]
        private sealed class Fixture
        {
            public string schema;
            public string code_sha256;
            public GradeCase[] grades;
            public ActionCase[] actions;
        }

        [Serializable]
        private sealed class GradeCase
        {
            public uint raw;
            public int grade;
        }

        [Serializable]
        private sealed class ActionCase
        {
            public uint raw;
            public int grade;
            public int category;
            public int current;
            public int[] expected;
        }

        private static ScenarioGameState StateForNextWord(uint raw)
        {
            var state = new ScenarioGameState();
            var snapshot = state.CaptureSnapshot();
            // With the first word zero, xorshift returns w ^ (w >> 19).
            // This inverse sets up the real state transition, without mocking RNG.
            snapshot.random_state_words = new[] { 0u, 0u, 0u, raw ^ (raw >> 19) };
            state.RestoreSnapshot(snapshot);
            return state;
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        public static void RunSuiteFromCommandLine()
        {
            RunFromCommandLine();
            LovePlus.Scenario.Editor.FriendScheduleExecutionOrderSmokeTest.RunFromCommandLine();
            LovePlus.Scenario.Editor.StoryModeSchedulerSmokeTest.RunFromCommandLine();
            // The save/recovery runner explicitly exits the editor; keep it last.
            LovePlus.Scenario.Editor.StoryModeRecoverySmokeTest.RunFromCommandLine();
        }

        public static void RunFromCommandLine()
        {
            var fixture = JsonUtility.FromJson<Fixture>(File.ReadAllText(Path.Combine(
                Application.dataPath, "..", "build", "friend-grade-native.json")));
            Require(fixture.schema == "friend-grade-native-v1" &&
                fixture.code_sha256 == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c",
                "Original grade fixture identity");
            Require(fixture.grades.Length >= 10000 && fixture.actions.Length == 800,
                "Complete grade and grade-to-ability matrix");
            var resolver = new LovePlusNormalActionResolver(LovePlusStoryModeDemoContent.Create());
            foreach (var row in fixture.grades)
            {
                var state = StateForNextWord(row.raw);
                var result = resolver.Resolve(new LovePlusScheduleAction(7), state);
                Require(result.Grade == row.grade,
                    $"Grade mismatch raw={row.raw}: production={result.Grade}, ARM={row.grade}");
                var expectedState = new[] { 0u, 0u, row.raw ^ (row.raw >> 19), row.raw };
                Require(state.CaptureSnapshot().random_state_words.SequenceEqual(expectedState),
                    "Grade must consume exactly one native random word");
                Require(new LovePlusPlayerAbilityState(state).Snapshot().All(value => value == 0),
                    "Grade preparation must not apply an ability effect");
                var restored = ScenarioGameState.FromSnapshot(state.CaptureSnapshot());
                Require(restored.NextRandom(100) == state.NextRandom(100),
                    "Save/restore must continue the same RNG stream after the float draw");
            }
            foreach (var raw in new[] { 0u, 99u, 0x400000u, uint.MaxValue })
            {
                foreach (var bound in new[] { 0u, 1u, 2u, 12u, 100u, uint.MaxValue })
                {
                    var state = StateForNextWord(raw);
                    Require(state.NextRandom(bound) == (bound == 0 ? 0u : raw % bound),
                        "Existing integer random consumers must retain modulo behavior");
                    Require(state.CaptureSnapshot().random_state_words[3] == raw,
                        "Integer RNG must still consume a word, including bound zero");
                }
            }
            foreach (var row in fixture.actions)
            {
                var state = StateForNextWord(row.raw);
                var abilities = new LovePlusPlayerAbilityState(state);
                for (var axis = 0; axis < 4; axis++) abilities.Set(axis, row.current);
                var action = new LovePlusScheduleAction(checked((byte)row.category));
                var pending = resolver.Resolve(action, state);
                Require(pending.Grade == row.grade, "Native grade before actual settlement");
                var result = resolver.ApplyResolved(action, state, pending);
                Require(result.ResultingAbilities.SequenceEqual(row.expected),
                    $"Native grade-to-ability mismatch category={row.category}, current={row.current}, raw={row.raw}");
                var randomState = state.CaptureSnapshot().random_state_words;
                resolver.ApplyResolved(action, state, result);
                Require(abilities.Snapshot().SequenceEqual(row.expected) &&
                    randomState.SequenceEqual(state.CaptureSnapshot().random_state_words),
                    "Already settled result must neither redraw nor add effects twice");
            }
            Debug.Log($"LOVEPLUS_FRIEND_GRADE_NATIVE_OK grades={fixture.grades.Length} actions={fixture.actions.Length}");
        }
    }
}
