using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverStudySessionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath,
                "../tools/data/lover_study_session_native.json")));
            foreach (var row in proof["rows"])
            {
                var state = new ScenarioGameState();
                var index = 0u;
                foreach (var record in row["records"])
                {
                    // Native time-group0 is 04000000..13, independent of bit/U8 owners.
                    state.WriteNativeValue(0xa5f50000u + index, (uint)record["metadata"]);
                    state.WriteNativeValue(0xa5f50100u + index, (uint)record["deadline"]);
                    state.WriteBitFlag(0x04000000u + index, 1);
                    state.WriteU8Flag(0x04000000u + index, 255);
                    index++;
                }
                var before = state.CaptureSnapshot();
                var actual = LovePlusLoverStudySessionQuery.CountFlags(state, (uint)row["elapsed"]);
                Require(actual == (int)row["count"], "Original study time-bank difference: " + row);
                Require(LovePlusLoverStudySessionQuery.Count(state, (uint)row["elapsed"],
                    new DateTime(2026, 10, 24), null, true) == actual, "Ignore-capacity path changed the original count.");
                Require(Newtonsoft.Json.JsonConvert.SerializeObject(before) ==
                    Newtonsoft.Json.JsonConvert.SerializeObject(state.CaptureSnapshot()), "Read-only time query mutated a deadline.");
            }
            Require(LovePlusLoverStudySessionQuery.Count(new ScenarioGameState(), 0,
                DateTime.Today, null, false) == 0, "Empty bank must bypass action capacity.");
            Debug.Log("LOVEPLUS_LOVER_STUDY_SESSION_OK timeBankCases=579");
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
