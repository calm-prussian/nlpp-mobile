using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverScriptDateHistorySmokeTest
    {
        public static void RunFromCommandLine()
        {
            RunAll(Path.GetFullPath(Path.Combine(Application.dataPath, "..")));
            Debug.Log("LOVEPLUS_SCRIPT_DATE_HISTORY_OK: original270 producer FIFO/getter/143-7 parity; full clock persistence and unknown legacy tail.");
        }
        public static void RunAll(string root)
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_script_date_native.json")));
            var state = new ScenarioGameState(); var history = new LovePlusLoverScriptDateHistory(state);
            history.InitializeNewSave();
            for (var i = 0; i < 5; i++) Need(history.TryRead(i, out var empty) && !empty.HasValue, "Original zero-date constructor differs.");
            foreach (var row in proof["rows"])
            {
                var c = row["clock"].Values<uint>().ToArray();
                history.Record(new LovePlusLoverDateStageRules.Clock
                { year = c[0], month = (byte)c[1], day = (byte)c[2], weekday = (byte)c[3], hour = (byte)c[4],
                    minute = (byte)c[5], second = (byte)c[6], millisecond = (ushort)c[7] });
                for (var i = 0; i < 5; i++)
                {
                    Need(history.TryReadClock(i, out var actual), "Known FIFO clock was lost.");
                    var words = new uint[] { actual.year, actual.month, actual.day, actual.weekday, actual.hour, actual.minute, actual.second, actual.millisecond };
                    Need(words.SequenceEqual(row["clocks"][i].Values<uint>()) && (actual.year != 0) == ((int)row["available"][i] != 0),
                        "Original FIFO/getter differs.");
                }
                for (var i = 0; i < row["days"].Count(); i++)
                    Need(history.TryMatchesAge(new DateTime(2026, 10, 25, 17, 0, 0), (uint)row["days"][i], out var result) &&
                        result == ((int)row["predicates"][i] != 0), "Original143/7 differs: " + row);
                var save = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(
                    LovePlusSaveCodec.Capture(new LovePlusProgressionState(), state, 1, DateTimeOffset.UnixEpoch))));
                state = save.ScenarioState; history = new LovePlusLoverScriptDateHistory(state);
            }
            var legacy = new LovePlusLoverScriptDateHistory(new ScenarioGameState());
            Need(!legacy.TryRead(0, out _), "Unknown legacy history defaulted to an empty clock.");
            legacy.Record(new DateTime(2026, 10, 25));
            Need(legacy.TryRead(0, out var known) && known == new DateTime(2026, 10, 25) && !legacy.TryRead(1, out _),
                "New native receipt invented the old FIFO tail.");
        }
        private static void Need(bool success, string message) { if (!success) throw new InvalidOperationException(message); }
    }
}
