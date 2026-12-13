#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class LoverTravelQueueSmokeTest
    {
        public static int Verify(string root)
        {
            var data = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_travel_queue_native.json")));
            var count = 0;
            foreach (var row in (JArray)data["cases"])
            {
                var queue = new LovePlusLoverTravelQueue();
                var candidates = ((JArray)row["candidates"]).Select(candidate => new LovePlusLoverTravelQueue.Candidate(
                    (ulong)candidate["token"], ((JArray)candidate["conditions"]).Select(c => new LovePlusLoverTravelQueue.TimeCondition(
                        (ushort)c["selector"], (ushort)c["operand"], (uint)c["argument"])).ToArray())).ToArray();
                queue.AppendQualifiedDay((byte)row["day"], (bool)row["earlier"], (uint)row["seconds"], candidates);
                var expected = (JArray)row["output"];
                Require(queue.Entries.Count == expected.Count, "Travel time-window queue count differs from original ARM, case " + count);
                for (var i = 0; i < expected.Count; i++)
                {
                    var actual = queue.Entries[i]; var e = expected[i];
                    Require(actual.Token == (ulong)e["token"] && actual.DueSeconds == (uint)e["due"] &&
                        actual.BeginSeconds == (uint)e["begin"] && actual.EndSeconds == (uint)e["end"] && actual.Day == (byte)e["day"],
                        "Travel queue fields/order differ from original ARM, case " + count + ", row " + i);
                }
                count++;
            }
            return count;
        }
        public static void RunFromCommandLine() => Debug.Log("LOVER_TRAVEL_QUEUE_SMOKE_PASS checks=" + Verify(Directory.GetCurrentDirectory()));
        private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
#endif
