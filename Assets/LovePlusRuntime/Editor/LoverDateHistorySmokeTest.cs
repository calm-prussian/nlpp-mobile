using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateHistorySmokeTest
    {
        public static void RunFromCommandLine()
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath,
                "../tools/data/lover_date_history_native.json")));
            foreach (var row in proof["rows"])
            {
                var state = NewState();
                var selector = (short)row["selector"];
                var key = selector == 53 ? LovePlusLoverStatisticsState.ClockCounterA4Key :
                    selector == 159 ? LovePlusLoverStatisticsState.DateEvaluationKey :
                    selector == 160 ? LovePlusLoverStatisticsState.ClockCounterB8Key : LovePlusLoverStatisticsState.ContactDaysKey;
                state.WriteNativeValue(key, (uint)row["value"]);
                Require(Context(state, DateTime.Today).Evaluate(selector, (uint)row["argument"], 77,
                    (short)row["operand"]) == (bool)row["result"], "Native scalar reader difference: " + row);
            }
            foreach (var row in proof["date_rows"])
            {
                var state = NewState();
                if (row["date"].Type != JTokenType.Null)
                    new LovePlusLoverStatisticsState(state).RecordDateStarted(DateTime.Parse((string)row["date"]));
                Require(Context(state, DateTime.Parse((string)row["current"])).Evaluate(155,
                    (uint)row["argument"], 77, (short)row["operand"]) == (bool)row["result"],
                    "Native date boundary difference: " + row);
            }
            foreach (var row in proof["evaluations"])
            {
                var state = NewState();
                state.WriteNativeValue(LovePlusLoverStatisticsState.DateEvaluationKey, (uint)row["before"]);
                new LovePlusLoverStatisticsState(state).RecordDateEvaluation((uint)row["value"]);
                Require(state.ReadNativeValue(LovePlusLoverStatisticsState.DateEvaluationKey) == (uint)row["after"],
                    "Native date evaluation writer difference: " + row);
            }
            foreach (var row in proof["counters"])
            {
                var state = NewState();
                var statistics = new LovePlusLoverStatisticsState(state);
                state.WriteNativeValue(LovePlusLoverStatisticsState.ClockCounterB8Key, (uint)row["before"]);
                statistics.TryAdvanceClockCounters((uint)row["elapsed"]);
                Require(state.ReadNativeValue(LovePlusLoverStatisticsState.ClockCounterB8Key) == (uint)row["after"],
                    "Native clock counter difference: " + row);
                statistics.RecordDateStarted(new DateTime(2026, 10, 24));
                Require(state.ReadNativeValue(LovePlusLoverStatisticsState.ClockCounterB8Key) == (uint)row["reset"],
                    "Actual date start must reset original clock counter.");
            }
            foreach (var row in proof["constants"])
                Require(!Context(new ScenarioGameState(), DateTime.Today).Evaluate((short)row["selector"],
                    (uint)row["argument"], 77, (short)row["operand"]), "Original unconditional predicate changed.");
            VerifyMissingHistoryAndSave();
            Debug.Log("LOVEPLUS_LOVER_DATE_HISTORY_OK nativeReaderCases=2128; writers=40; constants=84");
        }

        private static void VerifyMissingHistoryAndSave()
        {
            var old = new ScenarioGameState();
            old.WriteNativeValue(LovePlusLoverStatisticsState.AvailabilityKey, 1);
            var context = Context(old, new DateTime(2026, 10, 24, 18, 0, 0));
            foreach (short selector in new short[] { 155, 159, 160 })
                Require(!context.TryEvaluate(selector, 0, 0, 0, out _, out _), "Legacy unknown history became zero.");
            var statistics = new LovePlusLoverStatisticsState(old);
            statistics.RecordDateStarted(new DateTime(2026, 10, 24));
            Require(context.Evaluate(155, 1, 0, 0) && context.Evaluate(160, 0, 0, 0), "Observed date failed to establish history.");
            Require(!context.TryEvaluate(159, 0, 0, 0, out _, out _), "Date start invented an outcome.");
            statistics.RecordDateEvaluation(4);
            var progression = new LovePlusProgressionState();
            var save = LovePlusSaveCodec.Capture(progression, old, 0);
            var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(save)));
            var restoredContext = Context(restored.ScenarioState, new DateTime(2026, 10, 24, 18, 0, 0));
            Require(restoredContext.Evaluate(155, 1, 0, 0) && restoredContext.Evaluate(159, 4, 0, 0) &&
                restoredContext.Evaluate(160, 0, 0, 0), "Date history did not survive save/load.");
        }

        private static ScenarioGameState NewState()
        {
            var state = new ScenarioGameState();
            new LovePlusLoverStatisticsState(state).InitializeNewSave();
            return state;
        }

        private static LovePlusLoverDreamConditionContext Context(ScenarioGameState state, DateTime date) =>
            new LovePlusLoverDreamConditionContext(state, new LovePlusLoverDreamProgressionInput(
                new LovePlusProgressionState(), date, scenarioState: state));

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
