using System;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateResultsSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/lover_date_results_native.json"));
            Require((string)proof["schema"] == "loveplus-lover-date-results-native-v1", "Wrong results fixture");
            foreach (var row in proof["starts"])
            {
                var game = new ScenarioGameState();
                var statistics = new LovePlusLoverStatisticsState(game);
                statistics.InitializeNewSave();
                for (uint i = 0; i < 4; i++)
                {
                    game.WriteNativeValue(LovePlusLoverStatisticsState.DateStartCounterKey + i * 2, (uint)row["before"][(int)i]);
                    game.WriteNativeValue(LovePlusLoverStatisticsState.DateStartCounterKey + i * 2 + 1, (uint)row["previous"]);
                }
                statistics.RecordDateStartCounters((uint)row["kind"]);
                for (var i = 0; i < 4; i++)
                    Require(statistics.TryReadDateStartCounter(i, out var current, out var previous) &&
                        current == (short)row["after"][i] && previous == (short)row["after_previous"][i],
                        "Original start counter differs: " + row);
            }
            foreach (var row in proof["results"])
            {
                var game = new ScenarioGameState();
                var statistics = new LovePlusLoverStatisticsState(game);
                statistics.InitializeNewSave();
                game.WriteNativeValue(LovePlusLoverStatisticsState.LatestDateResultKey, (uint)row["before"]);
                statistics.RecordDateEvaluation((uint)row["history"]);
                var evaluation = new LovePlusLoverDateEvaluationState();
                evaluation.Add((int)row["points"], (int)row["possible"]);
                Require(statistics.RecordDateResult(evaluation.Grade, (byte)row["real_date"] != 0) &&
                    statistics.TryReadLatestDateResult(out var result) && result == (uint)row["result"] &&
                    game.ReadNativeValue(LovePlusLoverStatisticsState.DateEvaluationKey) == (uint)row["history_after"],
                    "Original result/history differs: " + row);
            }
            foreach (var row in proof["appointments"])
            {
                var snapshot = new LovePlusLoverAppointmentState().CaptureSnapshot();
                for (var i = 0; i < 4; i++)
                {
                    snapshot.records[i].date = new DateTime(2012, 4, 15, 12, 0, 0).ToString("O"); snapshot.records[i].native_empty_date_known=false;
                    snapshot.records[i].spot = 201 + i;
                    snapshot.records[i].status = (byte)row["before"][i];
                    snapshot.records[i].flags = (byte)(0xa0 + i);
                }
                var appointments = LovePlusLoverAppointmentState.Restore(snapshot);
                appointments.MarkDateExecuted();
                for (var i = 0; i < 4; i++)
                {
                    var record = appointments.Record(i);
                    Require(record.Status == (byte)row["after"][i] && record.Flags == (byte)row["flags"][i] &&
                        record.Spot == snapshot.records[i].spot && record.Date.Value.ToString("O") == snapshot.records[i].date,
                        "Original appointment completion differs: " + row);
                }
            }
            VerifyLegacyAndSave();
            Debug.Log("LOVEPLUS_LOVER_DATE_RESULTS_OK: original20 start,240 result,49 appointment cases; legacy availability and disk save/load.");
        }

        private static void VerifyLegacyAndSave()
        {
            var game = new ScenarioGameState();
            var statistics = new LovePlusLoverStatisticsState(game);
            statistics.RecordDateStartCounters(0);
            for (var i = 0; i < 4; i++)
                Require(!statistics.TryReadDateStartCounter(i, out _, out _), "Legacy start count became invented zero");
            Require(!statistics.TryReadLatestDateResult(out _), "Legacy result became zero");
            statistics.RecordDateResult(3, false);
            Require(statistics.TryReadLatestDateResult(out var result) && result == 3,
                "Observed result did not establish latest value");
            var context = new LovePlusLoverDreamConditionContext(game, new LovePlusLoverDreamProgressionInput(
                new LovePlusProgressionState(), DateTime.Today, scenarioState: game));
            Require(!context.TryEvaluate(159, 0, 0, 0, out _, out _), "Non-real date invented real date history");
            var before = JsonConvert.SerializeObject(game.CaptureSnapshot());
            Require(!statistics.RecordDateResult(5, true) && JsonConvert.SerializeObject(game.CaptureSnapshot()) == before,
                "Invalid result partially changed history");
            var refused = false;
            try { statistics.InitializeNewSave(); }
            catch (InvalidOperationException) { refused = true; }
            Require(refused && JsonConvert.SerializeObject(game.CaptureSnapshot()) == before,
                "New-save initialization overwrote already observed legacy statistics");
            game = new ScenarioGameState();
            statistics = new LovePlusLoverStatisticsState(game);
            statistics.InitializeNewSave();
            statistics.RecordDateStartCounters(0);
            statistics.RecordDateResult(4, true);
            var directory = Path.Combine(Application.dataPath, "../build/lover-implementation-20261024/date-result-save");
            var store = new LovePlusJsonSaveStore(directory);
            store.Save("result", LovePlusSaveCodec.Capture(new LovePlusProgressionState(), game, 1));
            Require(store.TryLoad("result", out var document), "Result save missing");
            var restored = LovePlusSaveCodec.Restore(document).ScenarioState;
            var read = new LovePlusLoverStatisticsState(restored);
            Require(read.TryReadDateStartCounter(0, out var current, out var previous) && current == 1 && previous == 0 &&
                read.TryReadDateStartCounter(1, out current, out previous) && current == 1 && previous == 0 &&
                read.TryReadLatestDateResult(out result) && result == 4 &&
                restored.ReadNativeValue(LovePlusLoverStatisticsState.DateEvaluationKey) == 4,
                "Date statistics lost during disk save/load");
        }

        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
