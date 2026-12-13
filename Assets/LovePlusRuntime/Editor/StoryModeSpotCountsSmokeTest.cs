using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class StoryModeSpotCountsSmokeTest
    {
        // Generate test-only ARM replay first with tools.LovePlusFriendSpotCounts.
        public static void RunNativeParityFromCommandLine()
        {
            try
            {
                var fixture = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath,
                    "..", "build", "friend-spot-count-replay.json")));
                Require((string)fixture["schema"] == "friend-spot-count-replay-v1" &&
                    (string)fixture["code_sha256"] == LovePlusFriendSpotCountTable.CodeSha256,
                    "locked native fixture");
                var state = new ScenarioGameState();
                LovePlusSharedMapState.InitializeNewPlayer(state);
                state.WriteNativeValue(0xa5f60117u, 0xabcd81u); // independent bit/experience owner
                var fresh = JsonConvert.SerializeObject(state.CaptureSnapshot());
                Compare(state, (JArray)fixture["initial"], "explicit original new-game counters");
                Require(JsonConvert.SerializeObject(state.CaptureSnapshot()) == fresh,
                    "queries do not mutate game state or RNG");
                var operations = (JArray)fixture["operations"];
                var queries = (JArray)fixture["queries"];
                Require(queries.Count == 65540, "entire signed16 spot domain and helper aliases");
                var queryBoundary = (int)fixture["query_before_operation"];
                for (var index = 0; index < operations.Count; index++)
                {
                    if (index == queryBoundary)
                    {
                        foreach (var query in queries)
                            Require(LovePlusFriendSpotCounts.Read(state, 0, (int)query["spot"]) ==
                                (int)query["expected"], "native spot query " + query["spot"]);
                        foreach (var group in new uint[] { 7, 255, 256, uint.MaxValue })
                            Require(LovePlusFriendSpotCounts.Read(state, group, 1) ==
                                LovePlusFriendSpotCounts.Read(state, 0, 1), "361560 fallback owner");
                    }
                    var row = operations[index];
                    switch ((string)row["op"])
                    {
                        case "increment":
                            LovePlusFriendSpotCounts.Increment(state, (uint)row["group"], (int)row["spot"]);
                            break;
                        case "visit":
                            LovePlusFriendSpotCounts.RecordSpotVisit(state, (int)row["spot"],
                                (bool)row["date"], (bool)row["extra"]);
                            break;
                        case "clear":
                            LovePlusFriendSpotCounts.Clear(state, (uint)row["group"]);
                            break;
                        case "recent":
                            LovePlusFriendSpotCounts.ClearRecentCounters(state);
                            break;
                        case "restore":
                            LovePlusFriendSpotCounts.RestoreNativePayload(state, (uint)row["group"],
                                ((JArray)row["payload"]).Select(value => (byte)value).ToArray());
                            break;
                        default: throw new InvalidOperationException("Unknown native fixture operation");
                    }
                    Compare(state, (JArray)row["expected"], "step " + index + " " + row["op"]);
                    Require(LovePlusFriendSpotCounts.ReadDateCooldown(state) == (int)row["cooldown"],
                        "shared owner cooldown " + index);
                    Require(LovePlusFriendSpotHistory.ReadRecord(state, 23) == 0xabcd81u,
                        "counters must not overwrite the separate visit-bit/experience owner");
                    if (index % 17 == 0 || index == operations.Count - 1)
                    {
                        // Use the complete production save codec, including
                        // schema validation, not a test-only state serializer.
                        var saved = LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(
                            new LovePlusProgressionState(), state, index,
                            DateTimeOffset.Parse("2026-09-22T00:00:00Z")));
                        state = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(saved)).ScenarioState;
                        Compare(state, (JArray)row["expected"], "JSON restore " + index);
                        Require(LovePlusFriendSpotCounts.ReadDateCooldown(state) == (int)row["cooldown"],
                            "cooldown survives complete save codec round trip");
                    }
                }
                Debug.Log($"LOVEPLUS_SPOT_COUNTS_NATIVE_PARITY_OK operations={operations.Count} queries={queries.Count}");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        private static void Compare(ScenarioGameState state, JArray expected, string label)
        {
            Require(expected.Count == LovePlusFriendSpotCountTable.OwnerCount, "seven native owners");
            for (var group = 0; group < expected.Count; group++)
            {
                var buffer = Enumerable.Repeat((byte)0xe3, LovePlusFriendSpotCountTable.NativeSaveStride).ToArray();
                LovePlusFriendSpotCounts.WriteNativePayload(state, (uint)group, buffer);
                Require(buffer.Take(LovePlusFriendSpotCountTable.PayloadSize).SequenceEqual(
                    ((JArray)expected[group]).Select(value => (byte)value)), label + " group " + group);
                Require(buffer.Skip(LovePlusFriendSpotCountTable.PayloadSize).All(value => value == 0xe3),
                    "native save must leave reserved bytes unchanged");
            }
        }

        private static void Require(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }
    }
}
