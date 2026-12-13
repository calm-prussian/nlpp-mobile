using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverFirstYearConditionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var document = JObject.Parse(File.ReadAllText("tools/data/lover_first_year_condition_native.json"));
            var profiles = new Dictionary<string, LovePlusProgressionState>();
            var state = new ScenarioGameState();
            var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
            var count = 0;
            foreach (var row in document["rows"])
            {
                var confession = (string)row["confession"];
                if (!profiles.TryGetValue(confession, out var progression))
                {
                    var save = LovePlusSaveCodec.Capture(new LovePlusProgressionState(), state, 1, DateTimeOffset.UnixEpoch);
                    save.progression.profile_confession_date = DateTime.ParseExact(confession, "yyyy-MM-dd", CultureInfo.InvariantCulture).ToString("O");
                    progression = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(save))).Progression;
                    profiles.Add(confession, progression);
                }
                var clock = DateTime.ParseExact((string)row["current"], "yyyy-MM-dd", CultureInfo.InvariantCulture);
                var input = new LovePlusLoverDreamProgressionInput(progression, clock, scenarioState: state)
                { NativeClockTime = clock.AddYears(-1) };
                var argument = (uint)row["argument"]; var auxiliary = (uint)row["auxiliary"]; var operand = (short)row["operand"];
                Need(new LovePlusLoverDreamConditionContext(state, input).Evaluate(51, argument, auxiliary, operand) == (bool)row["result"],
                    "Original selector51 year/request differs: " + row);
                var calling = new LovePlusLoverCallingConditionContext(state, input, () => 0, clock, null);
                Need(calling.Evaluate(51, argument, auxiliary, operand) == (bool)row["result"], "Calling context lost the actual profile year.");
                count++;
            }
            Need(JsonConvert.SerializeObject(state.CaptureSnapshot()) == before, "Read-only year query changed state/RNG.");
            var unknown = new LovePlusProgressionState();
            unknown.LoverMode.CompleteConfession(0, unknown.Relationship(0), unknown.Calendar.OriginalDate);
            var missing = new LovePlusLoverDreamConditionContext(state,
                new LovePlusLoverDreamProgressionInput(unknown, new DateTime(2026, 12, 24), scenarioState: state));
            var rejected = false;
            try { missing.Evaluate(51, 1, 0, 0); } catch (NotSupportedException) { rejected = true; }
            Need(rejected && JsonConvert.SerializeObject(state.CaptureSnapshot()) == before,
                "Unknown old profile date was guessed from relationship state or the current year.");
            LoverCommonConditionSmokeTest.RunFromCommandLine();
            LoverCallingConditionSmokeTest.RunFromCommandLine();
            LoverDateFoodProcessSmokeTest.RunFromCommandLine();
            Debug.Log("LOVER_FIRST_YEAR_CONDITION_OK cases=" + count + " common+calling/serialized profile/independent native clock/unknown old date + related regressions");
        }
        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
