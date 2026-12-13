using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverMainConditionSmokeTest
    {
        private sealed class Input : ILovePlusLoverDreamConditionInput
        {
            public readonly Dictionary<LovePlusLoverDreamField, long> Values = new Dictionary<LovePlusLoverDreamField, long>();
            public bool TryRead(LovePlusLoverDreamField field, int index, out long value) => Values.TryGetValue(field, out value);
            public bool TryWrite(LovePlusLoverDreamField field, int index, long value) => false;
        }

        public static void RunFromCommandLine()
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath,
                "../tools/data/lover_main_condition_native.json")));
            foreach (var row in proof["actions"])
            {
                var input = new Input();
                var selector = (short)row["selector"];
                input.Values[selector == 1 ? LovePlusLoverDreamField.CurrentActionCategory :
                    selector == 2 ? LovePlusLoverDreamField.PreviousActionCategory : LovePlusLoverDreamField.CurrentActionGrade] = (int)row["value"];
                Verify(new LovePlusLoverDreamConditionContext(new ScenarioGameState(), input), selector, row);
            }
            foreach (var row in proof["rng"])
            {
                var raw = (uint)row["roll"];
                var snapshot = new ScenarioGameState().CaptureSnapshot();
                snapshot.random_state_words = new[] { 0u, 1u, 0u, raw ^ raw >> 19 };
                var state = ScenarioGameState.FromSnapshot(snapshot);
                var input = new Input();
                input.Values[LovePlusLoverDreamField.IsFriendContext] = (int)row["friend"];
                input.Values[LovePlusLoverDreamField.IsLiveCalendarContext] = (int)row["live"];
                Verify(new LovePlusLoverDreamConditionContext(state, input), 194, row);
                Require((int)row["calls"] == 1 && state.CaptureRandomState().SequenceEqual(new[] { 1u, 0u, raw ^ raw >> 19, raw }),
                    "Random selector must consume exactly one word, including unconditional modes.");
            }
            foreach (var row in proof["dates"])
            {
                var state = new ScenarioGameState();
                var history = new LovePlusLoverEventDateHistory(state);
                history.InitializeNewSave();
                if ((int)row["recorded_day"] != 0)
                    history.Record((uint)row["girl"], (uint)row["kind"], new DateTime(2026, 10, (int)row["recorded_day"]));
                state = ScenarioGameState.FromSnapshot(JsonConvert.DeserializeObject<ScenarioGameStateSnapshot>(
                    JsonConvert.SerializeObject(state.CaptureSnapshot())));
                history = new LovePlusLoverEventDateHistory(state);
                Require(history.TryHasOtherGirlOn(new DateTime(2026, 10, (int)row["day"], (int)row["hour"], 0, 0),
                    (int)row["selected"], out var match), "Initialized history became unknown.");
                var input = new Input();
                input.Values[LovePlusLoverDreamField.OtherGirlHistoryOnConditionDay] = match ? 1 : 0;
                Verify(new LovePlusLoverDreamConditionContext(state, input), 224, row);
            }
            var progressions = new LovePlusProgressionState[3];
            for (var girl = 0; girl < 3; girl++)
            {
                progressions[girl] = new LovePlusProgressionState();
                progressions[girl].LoverMode.CompleteConfession(girl, progressions[girl].Relationship((uint)girl),
                    progressions[girl].Calendar.OriginalDate);
            }
            foreach (var row in proof["calendar"])
            {
                var date = DateTime.Parse((string)row["date"], System.Globalization.CultureInfo.InvariantCulture).AddHours(12);
                var state = new ScenarioGameState();
                var input = new LovePlusLoverDreamProgressionInput(progressions[(int)row["girl"]], date,
                    scenarioState: state, playerProfile: LovePlusPlayerProfile.CreateDefault())
                {
                    IsFriendContext = (int)row["friend"] != 0,
                    IgnoreFixedStudySessionCapacity = (int)row["live"] != 0
                };
                Verify(new LovePlusLoverDreamConditionContext(state, input), 54, row);
            }
            var directory = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath,
                "../tools/data/lover_directory_condition_native.json")));
            foreach (var row in directory["rows"])
            {
                var state = new ScenarioGameState();
                var date = row["date"] == null ? new DateTime(2026, 10, 25) :
                    DateTime.Parse((string)row["date"], System.Globalization.CultureInfo.InvariantCulture);
                var input = new LovePlusLoverDreamProgressionInput(progressions[0], date,
                    scenarioState: state, playerProfile: LovePlusPlayerProfile.CreateDefault())
                { IsFriendContext = false, IgnoreFixedStudySessionCapacity = true };
                Verify(new LovePlusLoverDreamConditionContext(state, input), (short)row["selector"], row);
            }
            var legacy = new LovePlusLoverEventDateHistory(new ScenarioGameState());
            Require(!legacy.TryHasOtherGirlOn(new DateTime(2026, 10, 25, 12, 0, 0), 0, out _), "Legacy history manufactured empty records.");
            legacy.Record(1, 0, new DateTime(2026, 10, 25));
            Require(legacy.TryHasOtherGirlOn(new DateTime(2026, 10, 25, 12, 0, 0), 0, out var knownMatch) && knownMatch,
                "A known matching record should not need unrelated unknown records.");
            Require(!legacy.TryHasOtherGirlOn(new DateTime(2026, 10, 26, 12, 0, 0), 0, out _), "One record invented all legacy history.");
            Debug.Log("LOVEPLUS_LOVER_MAIN_CONDITIONS_OK actions=2466 calendar=1440 rng=960 history=1728 directory=44216");
        }

        private static void Verify(LovePlusLoverDreamConditionContext context, short selector, JToken row)
        {
            Require(context.Evaluate(selector, (uint)row["argument"], (uint?)row["auxiliary"] ?? 0u, (short)row["operand"]) == (bool)row["result"],
                "Original main selector " + selector + " differs: " + row);
        }
        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
