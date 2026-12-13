using System;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class KissSessionCountersSmokeTest
    {
        public static void RunFromCommandLine() => Debug.Log("LOVEPLUS_KISS_SESSION_COUNTERS_OK: " + Verify(Directory.GetCurrentDirectory()));
        private static ScenarioGameState Seed(ushort total, ushort pending)
        {
            var state = new ScenarioGameState();
            LovePlusKissSessionCounters.InitializeNewPlayer(state);
            //These are the serialized portable owner fields, never native VM keys.
            state.WriteNativeValue(0xa5f67109, total); state.WriteNativeValue(0xa5f6710a, pending);
            return state;
        }
        public static int Verify(string root)
        {
            var doc = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/kiss_session_counters_native.json")));
            var count = 0;
            foreach (var row in doc["increments"])
            {
                var state = Seed((ushort)row["total"], (ushort)row["pending"]);
                Require(LovePlusKissSessionCounters.TryApplyDelta(state, (short)row["delta"]), "Known counter rejected");
                Require(LovePlusKissSessionCounters.TryRead(state, out var total, out var pending) && total == (ushort)row["after"][0]
                    && pending == (ushort)row["after"][1], "Original counter conversion differs: " + row);
                count++;
            }
            foreach (var row in doc["thresholds"])
            {
                if (!(bool)row["player"] || !(bool)row["flag_owner"]) continue;
                var state = Seed(100, (ushort)row["pending"]); state.WriteBitFlag(LovePlusKissSessionCounters.CafeThresholdFlag, (uint)row["flag"]);
                Require(LovePlusKissSessionCounters.TryConsumeCafeThreshold(state, out var consumed) && consumed == row["writes"].HasValues,
                    "Original café threshold differs: " + row);
                Require(LovePlusKissSessionCounters.TryRead(state, out var total, out var pending) && total == (ushort)row["after"][0]
                    && pending == (ushort)row["after"][1], "Café threshold cleared the wrong counter");
                Require(state.ReadBitFlag(LovePlusKissSessionCounters.CafeThresholdFlag) == (consumed ? 1u : (uint)row["flag"]), "Café flag changed");
                var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
                Require(LovePlusKissSessionCounters.TryConsumeCafeThreshold(state, out var again) && !again
                    && before == JsonConvert.SerializeObject(state.CaptureSnapshot()), "Café threshold was consumed twice");
                count++;
            }
            var unknown = new ScenarioGameState();
            Require(!LovePlusKissSessionCounters.TryConsumeCafeThreshold(unknown, out _), "Missing legacy history became zero");
            LovePlusKissSessionCounters.RecordStarted(unknown);
            Require(!LovePlusKissSessionCounters.TryRead(unknown, out _, out _) && LovePlusKissSessionCounters.ReadKnownAdditionalStarts(unknown) == 1,
                "Legacy start manufactured a historical total");
            unknown.WriteBitFlag(LovePlusKissSessionCounters.CafeThresholdFlag, 1);
            Require(LovePlusKissSessionCounters.TryConsumeCafeThreshold(unknown, out var oldConsumed) && !oldConsumed, "Existing flag should short-circuit missing history");
            var partial = new ScenarioGameState();
            LovePlusKissSessionCounters.ClearPendingForCallingName(partial);
            Require(!LovePlusKissSessionCounters.TryRead(partial, out _, out _) &&
                LovePlusKissSessionCounters.TryConsumeCafeThreshold(partial, out var resetConsumed) && !resetConsumed,
                "Name selection must establish pending zero without manufacturing total history");
            for (var i = 0; i < 10; i++) LovePlusKissSessionCounters.RecordStarted(partial);
            Require(LovePlusKissSessionCounters.TryConsumeCafeThreshold(partial, out var afterReset) && afterReset &&
                !LovePlusKissSessionCounters.TryRead(partial, out _, out _), "Independent pending counter did not advance after original name reset");
            var fresh = new ScenarioGameState(); LovePlusRenewalKissStatistics.InitializeNewPlayer(fresh);
            Require(LovePlusKissSessionCounters.TryRead(fresh, out var freshTotal, out var freshPending) && freshTotal == 0 && freshPending == 0,
                "New player did not initialize independent session counters");
            var voices = new LovePlusRenewalVoiceCatalog(1);
            foreach (var tutorial in new[] { true, false })
            {
                var state = Seed(0, 0); var order = "";
                var kiss = tutorial ? new LovePlusRenewalTutorialKissSession(0, voices)
                    : new LovePlusRenewalOrdinaryKissSession(0, 1, 0, 0, 0,
                        new LovePlusRenewalOrdinaryContext(0, false, false, new DateTime(2026, 10, 25), 0, 0, 0), voices);
                kiss.FriendshipChanged += value => order += "F";
                kiss.SessionStarted += () => { order += "S"; LovePlusKissSessionCounters.RecordStarted(state); };
                Require(LovePlusKissSessionCounters.TryRead(state, out var before, out _) && before == 0,
                    "Constructing a Kiss session must not consume its native entry");
                kiss.Step(0, null, true, false, false);
                kiss.Step(0, null, true, false, false);
                Require(order == "FS" && kiss.AttemptCount == 0 && !kiss.Completed &&
                    LovePlusKissSessionCounters.TryRead(state, out var total, out var pending) && total == 1 && pending == 1,
                    "Kiss entry must record once after friendship, before actual input or completion");
                count++;
            }
            return count;
        }
        private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
