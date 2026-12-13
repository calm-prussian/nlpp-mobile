using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverStatisticsSmokeTest
    {
        public static void RunClocksFromCommandLine()
        {
            RunFromCommandLine();
            LoverInvitationClockSmokeTest.RunFromCommandLine();
            LoverAttendanceSmokeTest.RunFromCommandLine();
            LoverLoginClockSmokeTest.RunFromCommandLine();
            LoverTravelClockSmokeTest.RunFromCommandLine();
            LoverTravelReturnSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_STATISTICS_CLOCK_COMPATIBILITY_OK");
        }

        public static void RunFromCommandLine()
        {
            VerifyQuestClockBoundary();
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath,
                "..", "tools/data/lover_statistics_native.json")));
            foreach (var row in proof["ability_writes"])
            {
                var game = new ScenarioGameState();
                var abilities = new LovePlusPlayerAbilityState(game);
                abilities.Set(0, (int)row["initial"]);
                var flags = (int)row["flags"];
                LovePlusOriginalAbilityEffectResolver.SetAbilityGrowthFlag(game, 0, 0, (flags & 1) != 0);
                LovePlusOriginalAbilityEffectResolver.SetAbilityGrowthFlag(game, 0, 1, (flags & 2) != 0);
                LovePlusOriginalAbilityEffectResolver.ApplyEffect(abilities, game, 0, (int)row["delta"]);
                Require(abilities.Get(0) == (int)row["value"], "Original97 ability differs: " + row);
            }
            foreach (var row in proof["contact_writes"])
                Require(LovePlusLoverStatisticsState.AddContactCounter((byte)row["before"], (short)row["delta"]) ==
                    (byte)row["after"], "Original contact wrap differs.");
            foreach (var row in proof["contact_days"])
                Require(LovePlusLoverStatisticsState.AdvanceContactDays((ushort)row["before"], (uint)row["elapsed"], (int)row["contacted"] != 0) ==
                    (ushort)row["after"], "Original contact day rollover differs.");
            foreach (var row in proof["mini_game_completions"])
                Require(LovePlusLoverStatisticsState.CompleteMiniGameCount((uint)row["before"], (int)row["cancelled"] != 0) ==
                    (uint)row["after"], "Original minigame completion differs.");
            foreach (var row in proof["quest_deadlines"])
                Require(LovePlusLoverQuestPredicates.RemainingWholeDays((int)row["due_day"] - 10,
                    new TimeSpan((int)row["hour"], (int)row["minute"], (int)row["second"])) ==
                    (int)row["difference"], "Original251 deadline truncation differs.");
            var state = new ScenarioGameState();
            var statistics = new LovePlusLoverStatisticsState(state);
            Require(!statistics.TryRead(203, 0, out _) && !statistics.TryBeginQuiz(), "Missing historical owner was invented.");
            statistics.InitializeNewSave();
            Require(statistics.TryRead(171, 0, out var dateState) && dateState == 2, "Original date state ctor differs.");
            var runtime = new ScenarioRuntime(state, LovePlusNativeCommands.CreateDefault(null)) { RejectGenericPortableCommands = true };
            runtime.BindScriptClock(new DateTime(2026, 10, 30, 9, 0, 0));
            var observedCompletion = false;
            runtime.ExecutionCompleted += (value, steps) =>
            {
                if (!observedCompletion)
                    Require(statistics.TryRead(204, 0, out var published) && published == 1, "Host observed quiz before final statistics.");
                observedCompletion = true;
            };
            state.WriteBitFlag(0x04000000, 1);
            Require(runtime.Start(QuizObject(true)) == ScenarioRuntimeStatus.Completed, "Quiz command faulted: " + runtime.Error);
            Require(statistics.TryRead(203, 0, out var count) && count == 1 &&
                statistics.TryRead(204, 0, out var correct) && correct == 1, "783 / scene completion were not wired.");
            Require(runtime.Start(QuizObject(false)) == ScenarioRuntimeStatus.Completed, "Empty scene faulted.");
            Require(statistics.TryRead(204, 0, out correct) && correct == 1, "Quiz marker leaked into next scene.");
            state.WriteBitFlag(0x04000000, 0);
            runtime.Start(QuizObject(true));
            Require(statistics.TryRead(203, 0, out count) && count == 2 &&
                statistics.TryRead(204, 0, out correct) && correct == 1, "Failed quiz counted as correct.");
            Require(statistics.TryRecordContactAtSpot(405) && statistics.TryRead(186, 20, out count) && count == 1,
                "Native contact map differs.");
            Require(statistics.TryCompleteMiniGame(1, false) && statistics.TryRead(220, 0, out count) && count == 1,
                "Minigame predicate order differs.");
            statistics.TryCompleteMiniGame(1, true);
            Require(statistics.TryRead(220, 0, out count) && count == 1, "Cancelled game counted.");
            var restored = new ScenarioGameState();
            restored.RestoreSnapshot(state.CaptureSnapshot());
            Require(new LovePlusLoverStatisticsState(restored).TryRead(204, 0, out correct) && correct == 1,
                "Persisted statistics did not round-trip.");
            Debug.Log("LOVEPLUS_LOVER_STATISTICS_OK: 540 ability, 40 contact, 36 minigame ARM cases; actual783 VM and scene lifecycle");
        }

        private static void VerifyQuestClockBoundary()
        {
            var progression = new LovePlusProgressionState();
            var state = new ScenarioGameState();
            var date = progression.Calendar.OriginalDate;
            var rtcDate = new DateTime(date.Year, date.Month, date.Day).AddDays(1);
            var input = new LovePlusLoverDreamProgressionInput(progression, rtcDate, scenarioState: state);
            var context = new LovePlusLoverDreamConditionContext(state, input);
            Require(context.TryEvaluate(251, 0, 3, 0, out var inactive, out _) && !inactive,
                "Inactive quest should stay false without requiring a migrated clock.");
            LovePlusFriendQuestState.Activate(state, 0);
            LovePlusFriendQuestState.Arrange(state, 0, progression.Calendar.Day);
            Require(!context.TryEvaluate(251, 0, 3, 0, out _, out _),
                "Active legacy quest deadline must not borrow an unrelated RTC epoch.");
        }

        private static ScenarioObjectIr QuizObject(bool quiz)
        {
            var zero = new ScenarioExpression { kind = "constant", value = 0 };
            return new ScenarioObjectIr
            {
                entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock
                {
                    label = "main",
                    operations = quiz ? new[] { new ScenarioOperation
                    {
                        op = "call_native", function_id = 783, function = "quizInitialize", argument_count = 1,
                        source_offsets = new[] { 0, 1 },
                        arguments = new[] { new ScenarioArgument { push_index = 0, value = zero } }
                    } } : Array.Empty<ScenarioOperation>(),
                    state_out = new ScenarioBlockState { accumulator = zero, condition_flag = zero },
                    terminator = new ScenarioTerminator { op = "return", value = zero }
                } }
            };
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
