using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>
    /// Consumes freshly executed original ARM results, comparing the entire
    /// qualified pool and RNG successor, not merely the selected token's eligibility.
    /// Generate with python3 -m tools.LovePlusFriendQueryParity first.
    /// </summary>
    public static class FriendQueryNativeParitySmokeTest
    {
        public static void RunFidelityRegressionFromCommandLine()
        {
            FriendConditionHistorySmokeTest.RunFromCommandLine();
            LovePlusDemoEditorBridge.Invoke("LovePlus.Demo.Editor.LovePlusDeviceAcceptanceSavesSmokeTest", "RunFromCommandLine");
            RunFromCommandLine();
            ProcessRandomStreamSmokeTest.RunFromCommandLine();
            HomeDirectoryReloadSmokeTest.RunFromCommandLine();
            LovePlusDemoEditorBridge.Invoke("LovePlus.Demo.Editor.LovePlusFriendGradeSmokeTest", "RunFromCommandLine");
            FriendScheduleBoundaryAuditSmokeTest.RunFromCommandLine();
            NaturalDreamSmokeTest.RunFromCommandLine();
            LoverSleepHostSmokeTest.RunFromCommandLine();
            // Includes M0-M5 and ends with the three real-script replays.
            FriendScheduleQuerySelectionSmokeTest.RunRegressionFromCommandLine();
        }

        public static void RunFromCommandLine()
        {
            var folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../build/friend-query-parity"));
            var inputPath = Path.Combine(folder, "cases.json");
            var input = JObject.Parse(File.ReadAllText(inputPath));
            Require((string)input["schema"] == "loveplus-friend-query-parity-v1", "fixture schema");
            Require((string)input["code_sha256"] ==
                "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c", "original binary identity");
            // The selector is deliberately internal to the runtime assembly.
            // Reflection keeps this test from adding production-only test accessors.
            var type = typeof(LovePlusFriendConditionDatabase).Assembly.GetType(
                "LovePlus.Scenario.LovePlusFriendConditionSelection", true);
            var collect = type.GetMethod("Collect", BindingFlags.Public | BindingFlags.Static);
            var pick = type.GetMethod("PickIndex", BindingFlags.Public | BindingFlags.Static);
            var output = new JArray();
            foreach (var fixture in (JArray)input["cases"])
            {
                var name = (string)fixture["name"];
                var queries = (JArray)fixture["queries"];
                var database = BuildDatabase(fixture);
                var visited = new List<int>();
                var matches = (IEnumerable)collect.Invoke(null, new object[] {
                    database, TraceQueries(queries.Count, visited),
                    (Func<LovePlusFriendConditionPredicate, bool>)(_ => true)
                });
                var pool = new JArray();
                var results = new List<LovePlusFriendConditionResult>();
                foreach (var match in matches)
                {
                    var matchType = match.GetType();
                    var result = (LovePlusFriendConditionResult)matchType.GetProperty("Result").GetValue(match);
                    results.Add(result);
                    pool.Add(new JObject { ["token"] = result.Token.ToString("x16"),
                        ["query"] = (int)matchType.GetProperty("QueryIndex").GetValue(match),
                        ["flag"] = result.NativeFlag == 0 ? 0 : 1 });
                }
                var state = new ScenarioGameState();
                var snapshot = state.CaptureSnapshot();
                snapshot.random_state_words = fixture["rng"].ToObject<uint[]>();
                state.RestoreSnapshot(snapshot);
                var mode = (int)fixture["mode"];
                var index = mode == -1 ? (results.Count == 0 ? -1 : 0) :
                    (int)pick.Invoke(null, new object[] { results, state, mode != 0 });
                var actual = new JObject {
                    ["pool"] = pool,
                    ["selected"] = (index < 0 ? 0ul : results[index].Token).ToString("x16"),
                    ["rng"] = JArray.FromObject(state.CaptureSnapshot().random_state_words),
                    ["visited_queries"] = JArray.FromObject(visited)
                };
                output.Add(new JObject { ["name"] = name, ["actual"] = actual });
                foreach (var field in new[] { "pool", "selected", "rng", "visited_queries" })
                    Require(JToken.DeepEquals(actual[field], fixture["expected"][field]),
                        name + " " + field + " differs\nARM: " + fixture["expected"][field] + "\nUnity: " + actual[field]);
            }
            File.WriteAllText(Path.Combine(folder, "unity.json"), output.ToString(Formatting.None));
            Debug.Log("LOVEPLUS_FRIEND_QUERY_NATIVE_PARITY_OK cases=" + output.Count +
                " fields=full-pool,descriptor-source,selected-token,rng-successor,descriptor-stop");
        }

        private static IEnumerable<string> TraceQueries(int count, ICollection<int> visited)
        {
            for (var index = 0; index < count; index++)
            {
                visited.Add(index);
                yield return "parity_" + index;
            }
        }

        private static LovePlusFriendConditionDatabase BuildDatabase(JToken fixture)
        {
            var bytes = (byte[])LovePlus.Content.LovePlusResources.Load<TextAsset>(LovePlusFriendConditionDatabase.ResourcePath).bytes.Clone();
            var chunks = new Dictionary<string, int>();
            for (var offset = 8; offset < bytes.Length;)
            {
                var length = BitConverter.ToInt32(bytes, offset + 4);
                chunks.Add(Encoding.ASCII.GetString(bytes, offset, 4), offset + 8);
                offset += 8 + length;
            }
            Array.Clear(bytes, chunks["NODE"], LovePlusFriendConditionDatabase.OriginalNodeCount * 10);
            Array.Clear(bytes, chunks["COND"], 12);
            for (var i = 0; i < LovePlusFriendConditionDatabase.OriginalQueryCount; i++)
                Write(bytes, chunks["NPOS"] + i * 8 + 4, BitConverter.GetBytes(0u));
            var rows = (JArray)fixture["rows"];
            for (var i = 0; i < rows.Count; i++)
            {
                var offset = chunks["SINF"] + i * 16;
                Write(bytes, offset, BitConverter.GetBytes(Convert.ToUInt64((string)rows[i]["token"], 16)));
                Write(bytes, offset + 12, BitConverter.GetBytes((short)rows[i]["priority"]));
                bytes[offset + 15] = (byte)rows[i]["flag"];
            }
            var queries = (JArray)fixture["queries"];
            ushort resultOffset = 0;
            for (var i = 0; i < queries.Count; i++)
            {
                var npos = chunks["NPOS"] + i * 8;
                Write(bytes, npos, BitConverter.GetBytes(LovePlusFriendConditionDatabase.NameHash("parity_" + i)));
                Write(bytes, npos + 4, BitConverter.GetBytes((uint)((i + 1) * 10)));
                var node = chunks["NODE"] + (i + 1) * 10;
                Write(bytes, node + 2, BitConverter.GetBytes((ushort)((JArray)queries[i]).Count));
                Write(bytes, node + 4, BitConverter.GetBytes(resultOffset));
                // Preserve deliberately shuffled graph traversal order. Runtime
                // selection must independently recover the native SINF order.
                foreach (var row in (JArray)queries[i])
                    Write(bytes, chunks["U16B"] + resultOffset++ * 2, BitConverter.GetBytes((ushort)row));
            }
            // NPOS is a sorted hash table, even when its queries are synthetic.
            // Keep each hash paired with its node offset while restoring order.
            var sortedQueries = Enumerable.Range(0, LovePlusFriendConditionDatabase.OriginalQueryCount)
                .Select(i => new { Hash = BitConverter.ToUInt32(bytes, chunks["NPOS"] + i * 8),
                    Node = BitConverter.ToUInt32(bytes, chunks["NPOS"] + i * 8 + 4) })
                .OrderBy(query => query.Hash).ToArray();
            for (var i = 0; i < sortedQueries.Length; i++)
            {
                Write(bytes, chunks["NPOS"] + i * 8, BitConverter.GetBytes(sortedQueries[i].Hash));
                Write(bytes, chunks["NPOS"] + i * 8 + 4, BitConverter.GetBytes(sortedQueries[i].Node));
            }
            return LovePlusFriendConditionDatabase.Parse(bytes);
        }

        private static void Write(byte[] bytes, int offset, byte[] value) =>
            Buffer.BlockCopy(value, 0, bytes, offset, value.Length);

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Native query differential: " + message);
        }
    }
}
