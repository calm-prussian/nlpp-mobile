using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateEventResolverSmokeTest
    {
        public static void RunFromCommandLine()
        {
            Verify(Path.GetFullPath(Path.Combine(Application.dataPath, "..")));
            Debug.Log("LOVEPLUS_LOVER_DATE_EVENT_RESOLVER_OK: original qualified collector and full graph/picker comparison; no dynamic144 execution claim.");
        }

        public static void Verify(string root)
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_date_event_native.json")));
            VerifyRecording(proof["recording"]);
            var database = LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes(Path.Combine(root,
                "unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes")));
            var resolver = new LovePlusLoverDateEventResolver(database);
            foreach (var group in proof["descriptors"])
            {
                var names = LovePlusLoverDateEventResolver.QueryNames((uint)group["girl"]);
                Require(names.SequenceEqual(group["names"].Values<string>()), "Original per-girl descriptor order.");
                Require(names.Select(LovePlusFriendConditionDatabase.NameHash).SequenceEqual(group["hashes"].Values<uint>()), "Original descriptor hashes.");
            }
            foreach (var fixture in proof["qualified"])
            {
                // This is the explicit already-qualified SINF boundary used by
                // the ARM oracle, not a fabricated condition eligibility owner.
                var rows = fixture["rows"].Select((row, index) => (LovePlusFriendConditionResult)Activator.CreateInstance(
                    typeof(LovePlusFriendConditionResult), BindingFlags.Instance | BindingFlags.NonPublic,
                    null, new object[] { (ushort)index, Token(row["token"]), 0u, (short)row["priority"], (byte)0, (byte)row["flag"] }, null)).ToArray();
                var queries = fixture["queries"].Select(query => query.Values<int>().Select(index => rows[index]).ToArray()).ToArray();
                var visits = new List<int>();
                var candidates = LovePlusLoverDateEventResolver.MergeQualifiedQueries(
                    Enumerable.Range(1, queries.Length).Select(value => (uint)value).ToArray(), hash =>
                    { visits.Add((int)hash - 1); return queries[hash - 1]; });
                var expected = fixture["expected"];
                Require(visits.SequenceEqual(expected["visited_queries"].Values<int>()), "Collector descriptor stopping order: " + fixture["name"]);
                ComparePool(candidates, expected["pool"]);
                for (var index = 0; index < candidates.Count; index++)
                    Require(candidates[index].QueryIndex == (int)expected["pool"][index]["query"], "Collector descriptor identity.");
                var game = Game(fixture["rng"]);
                var bounds = new List<uint>();
                var selected = LovePlusLoverDateEventResolver.Pick(candidates, count =>
                { bounds.Add((uint)count); return (int)game.NextRandom((uint)count); });
                Require((selected?.Token ?? 0) == Token(expected["selected"]), "Original mode1 picker: " + fixture["name"]);
                Require(bounds.SequenceEqual(expected["draws"].Values<uint>()) &&
                    game.CaptureRandomState().SequenceEqual(expected["rng"].Values<uint>()), "Original picker RNG: " + fixture["name"]);
            }
            foreach (var fixture in proof["graphs"])
            {
                var policy = (string)fixture["policy"];
                var game = Game(fixture["rng"]);
                var visited = new List<string>();
                var draws = new List<string>();
                var candidates = resolver.Collect((uint)fixture["girl"], predicate =>
                {
                    visited.Add(string.Join(":", unchecked((uint)predicate.Selector), unchecked((uint)predicate.Operand),
                        predicate.Argument, predicate.AuxiliaryArgument));
                    if (predicate.Selector == 194 && policy.EndsWith("Random194", StringComparison.OrdinalIgnoreCase))
                    {
                        Require(predicate.Argument == 0 && predicate.AuxiliaryArgument == 70 && predicate.Operand == 0,
                            "Unexpected random predicate fixture.");
                        draws.Add("predicate:100");
                        return game.NextRandom(100) < 70;
                    }
                    return policy != "none" && !(policy.StartsWith("zeroAbility", StringComparison.Ordinal) &&
                        predicate.Selector >= 81 && predicate.Selector <= 84);
                });
                ComparePool(candidates, fixture["pool"]);
                Require(visited.SequenceEqual(fixture["visited"].Select(row => string.Join(":", row.Values<uint>()))),
                    "Original full STAT predicate visitation/RNG order: " + policy);
                if (candidates.Count > 0) Require(candidates.All(candidate => candidate.Result.Priority == (int)fixture["priority"]), "Original selected priority.");
                var selected = LovePlusLoverDateEventResolver.Pick(candidates, count =>
                { draws.Add("picker:" + count); return (int)game.NextRandom((uint)count); });
                Require((selected?.Token ?? 0) == Token(fixture["selected"]), "Original graph winner.");
                Require(draws.SequenceEqual(fixture["draws"].Select(row => (string)row["owner"] + ":" + (uint)row["bound"])) &&
                    game.CaptureRandomState().SequenceEqual(fixture["rng_after"].Values<uint>()), "Original graph/picker RNG stream.");
                if (policy == "zeroAbilityRandom194") Require(draws.Contains("predicate:100"), "Zero ability must not suppress original194 RNG.");
            }
            Require(resolver.Collect(3, null).Count == 0, "Invalid girl follows original empty resolver.");
            var rejected = false;
            try { resolver.Collect(0, null); } catch (ArgumentNullException) { rejected = true; }
            Require(rejected, "Missing predicate owner must fail.");
            rejected = false;
            try { resolver.Collect(0, _ => throw new NotSupportedException("Owner unavailable")); }
            catch (NotSupportedException) { rejected = true; }
            Require(rejected, "Unknown predicate must not become false/success.");
            var multiple = resolver.Collect(0, _ => true);
            rejected = false;
            try { LovePlusLoverDateEventResolver.Pick(multiple, null); }
            catch (ArgumentNullException) { rejected = true; }
            Require(rejected, "Multiple eligible events require the actual RNG owner.");
            rejected = false;
            try { LovePlusLoverDateEventResolver.Pick(multiple, count => count); }
            catch (ArgumentOutOfRangeException) { rejected = true; }
            Require(rejected, "Invalid RNG output must not silently select an event.");
        }

        private static ScenarioGameState Game(JToken seed)
        {
            var snapshot = new ScenarioGameState().CaptureSnapshot();
            snapshot.random_state_words = seed.Values<uint>().ToArray();
            return ScenarioGameState.FromSnapshot(snapshot);
        }
        private static void VerifyRecording(JToken proof)
        {
            var fresh = LovePlusLoverDateEventRecording.CreateNewDate().CaptureSnapshot();
            Require(fresh.known && fresh.index == (ushort)proof["reset"]["index"] &&
                fresh.pending == (byte)proof["reset"]["pending"] && Hex(fresh.records) == (string)proof["reset"]["records"],
                "Original new Date recording reset.");
            foreach (var token in proof["excluded"])
                Require(LovePlusLoverDateEventRecording.IsExcluded(Token(token)), "Original exact token exclusion.");
            Require(!LovePlusLoverDateEventRecording.IsExcluded(0x1400360000010001ul), "Exclusion must not match a whole event bank/type.");
            foreach (var fixture in proof["cases"])
            {
                var source = new LovePlusLoverDateEventRecording.Snapshot
                {
                    known = true, records = Enumerable.Repeat((byte)0x5a, 8 * 0x58).ToArray(),
                    index = (ushort)fixture["count"], pending = 0x5a
                };
                var owner = LovePlusLoverDateEventRecording.FromSnapshot(source);
                byte? replay = fixture["replay"].Type == JTokenType.Null ? (byte?)null : (byte)fixture["replay"];
                owner.Record(Token(fixture["token"]), (sbyte)fixture["choice_cursor"], replay);
                var snapshot = owner.CaptureSnapshot();
                Require(Hex(snapshot.records) == (string)fixture["records_after"] &&
                    snapshot.index == (ushort)fixture["index_after"] && snapshot.pending == (byte)fixture["pending_after"],
                    "Original full eight-record mutation/index/pending comparison.");
                var restored = LovePlusLoverDateEventRecording.FromSnapshot(snapshot);
                source.records[0] ^= 0xff;
                snapshot.records[1] ^= 0xff;
                Require(Hex(owner.CaptureSnapshot().records) == (string)fixture["records_after"] &&
                    Hex(restored.CaptureSnapshot().records) == (string)fixture["records_after"], "Recording snapshot/source isolation.");
            }
            var unknown = LovePlusLoverDateEventRecording.FromSnapshot(null);
            Require(!unknown.IsKnown && !unknown.CaptureSnapshot().known && unknown.CaptureSnapshot().records == null,
                "Missing legacy owner must remain unknown.");
            var rejected = false;
            try { unknown.Record(0x1400080046000000ul, 0, null); }
            catch (InvalidOperationException) { rejected = true; }
            Require(rejected, "Unknown recording must not become a fresh Date.");
            rejected = false;
            try { LovePlusLoverDateEventRecording.FromSnapshot(new LovePlusLoverDateEventRecording.Snapshot { known = true }); }
            catch (ArgumentException) { rejected = true; }
            Require(rejected, "Malformed known recording must fail.");
        }

        private static string Hex(byte[] values) => BitConverter.ToString(values).Replace("-", "").ToLowerInvariant();
        private static ulong Token(JToken value) => ulong.Parse((string)value, NumberStyles.HexNumber);
        private static void ComparePool(IReadOnlyList<LovePlusLoverDateEventResolver.Candidate> actual, JToken expected)
        {
            Require(actual.Count == expected.Count(), "Original collector count.");
            for (var index = 0; index < actual.Count; index++)
                Require(actual[index].Token == Token(expected[index]["token"]) &&
                    actual[index].NativeFlag == (byte)expected[index]["flag"], "Original collector token/flag order at" + index);
        }
        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException("Date event resolver: " + message); }
    }
}
