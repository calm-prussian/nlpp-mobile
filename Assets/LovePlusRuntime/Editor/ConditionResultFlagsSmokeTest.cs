using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class ConditionResultFlagsSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var database = LovePlusFriendConditionDatabase.LoadFromResources();
            var proof = JObject.Parse(File.ReadAllText("tools/data/condition_result_flags_native.json"));
            var dates = 0;
            foreach (var row in proof["date"])
            {
                var game = Game(row["rng"]);
                SeedFlags(game, row);
                var flagReads = new List<string>();
                var predicates = new List<string>();
                var bounds = new List<string>();
                var resolver = new LovePlusLoverDateEventResolver(database, identity => Read(game, identity, flagReads));
                var candidates = resolver.Collect((uint)row["girl"], predicate =>
                {
                    predicates.Add(Key(predicate));
                    return (string)row["policy"] != "none";
                });
                Need(predicates.SequenceEqual(row["visited"].Select(value => string.Join(":", value.Values<uint>()))), "Date predicate traversal");
                Need(flagReads.SequenceEqual(row["flag_reads"].Select(value => string.Join(":", value.Values<uint>()))), "Date flag-reader traversal");
                Need(candidates.Count == row["pool"].Count(), "Date pool size");
                for (var index = 0; index < candidates.Count; index++)
                    Need(candidates[index].Token == Token(row["pool"][index]["token"]) &&
                        candidates[index].NativeFlag == (byte)row["pool"][index]["flag"] &&
                        candidates[index].Result.Priority == (int)row["priority"], "Date pool/token/seen/priority");
                var selected = LovePlusLoverDateEventResolver.Pick(candidates, count =>
                {
                    bounds.Add("picker:" + count);
                    return (int)game.NextRandom((uint)count);
                });
                Need((selected?.Token ?? 0) == Token(row["selected"]) &&
                    game.CaptureRandomState().SequenceEqual(row["rng_after"].Values<uint>()) &&
                    bounds.SequenceEqual(row["draws"].Select(value => (string)value["owner"] + ":" + (uint)value["bound"])), "Date winner and RNG");
                dates++;
            }
            var sleep = LovePlusLoverSleepEventResolver.LoadFromResources();
            var refines = 0;
            foreach (var row in proof["refine"])
            {
                var game = new ScenarioGameState();
                SeedFlags(game, row);
                var flagReads = new List<string>();
                var allowed = new HashSet<string>(row["allowedPredicates"].Select(value => string.Join(":", value.Values<uint>())));
                var candidates = sleep.Collect(predicate => allowed.Contains(Key(predicate)), identity => Read(game, identity, flagReads));
                Need(flagReads.SequenceEqual(row["flag_reads"].Select(value => string.Join(":", value.Values<uint>()))), "Refine flag-reader traversal");
                Need(candidates.Count == row["results"].Count(), "Refine pool size");
                for (var index = 0; index < candidates.Count; index++)
                    Need(candidates[index].Result.Token == Token(row["results"][index]["token"]) &&
                        candidates[index].Subtype == (byte)row["results"][index]["subtype"] &&
                        candidates[index].Result.NativeFlag == (byte)row["results"][index]["flag"] &&
                        candidates[index].Result.Priority == (int)row["priority"], "Refine typed result/seen/priority");
                var bounds = new List<int>();
                var selected = LovePlusLoverSleepEventResolver.Pick(candidates, null, count => { bounds.Add(count); return 0; });
                Need((selected?.Result.Token ?? 0) == Token(row["selected"]) &&
                    selected?.Subtype == (byte)row["selectedSubtype"] &&
                    bounds.SequenceEqual(row["pickerBounds"].Values<int>()), "Refine original picker");
                refines++;
            }
            VerifyImmutableZeroIdentity(database);
            VerifyActualWriters(database, proof["roomProducers"]);
            LoverDateEventResolverSmokeTest.RunFromCommandLine();
            LoverSleepEventResolverSmokeTest.RunFromCommandLine();
            LoverRoomEventSmokeTest.RunFromCommandLine();
            LoverScheduleExecutionSmokeTest.RunFromCommandLine();
            LoverSchedulePlanSmokeTest.RunFromCommandLine();
            LoverSchedulePlanningSmokeTest.RunFromCommandLine();
            LoverSleepSessionSmokeTest.RunFromCommandLine();
            Debug.Log("CONDITION_RESULT_FLAGS_OK date=" + dates + " refine=" + refines + " writers=120 exact reader order/pools/RNG + historical resolvers/room/schedule/sleep");
        }

        private static void VerifyActualWriters(LovePlusFriendConditionDatabase database, JToken producers)
        {
            foreach (var row in producers)
            {
                var state = new ScenarioGameState();
                var zero = new ScenarioExpression { kind = "constant", value = 0 };
                //One actual extracted command is the writer boundary. This
                //does not execute or replace the room child's full UI script.
                var script = new ScenarioObjectIr
                {
                    entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "writer" } },
                    blocks = new[] { new ScenarioBasicBlock { label = "writer",
                        operations = new[] { row["writeOperation"].ToObject<ScenarioOperation>() },
                        state_out = new ScenarioBlockState { accumulator = zero, condition_flag = zero },
                        terminator = new ScenarioTerminator { op = "return", value = zero } } }
                };
                var runtime = new ScenarioRuntime(state, LovePlusNativeCommands.CreateDefault(null));
                Need(runtime.Start(script) == ScenarioRuntimeStatus.Completed && state.ReadBitFlag((uint)row["identity"]) == 1,
                    "Actual room native76 did not produce its SINF identity: " + row["token"]);
                var restored = ScenarioGameState.FromSnapshot(Newtonsoft.Json.JsonConvert.DeserializeObject<ScenarioGameStateSnapshot>(
                    Newtonsoft.Json.JsonConvert.SerializeObject(state.CaptureSnapshot())));
                var candidates = database.Evaluate((uint)row["queryHash"], _ => true, readResultFlag: restored.ReadBitFlag);
                Need(candidates.Single(candidate => candidate.Token == Token(row["token"])).NativeFlag == 1 &&
                    candidates.Count(candidate => candidate.NativeFlag != 0) == 1,
                    "Actual writer/serialized state/query reader lost the selected result identity.");
            }
        }

        private static void VerifyImmutableZeroIdentity(LovePlusFriendConditionDatabase database)
        {
            const string query = "condition_107tkn_home_date_player";
            var original = database.Evaluate(query, _ => true).ToArray();
            var before = database.Results.Select(row => row.NativeFlag).ToArray();
            database.Evaluate(query, _ => true, readResultFlag: _ => uint.MaxValue);
            Need(database.Results.Select(row => row.NativeFlag).SequenceEqual(before) &&
                database.Evaluate(query, _ => true).SequenceEqual(original), "Bound queries must not mutate the shared STAT resource");
            var failed = false;
            try { database.Evaluate(query, _ => true, readResultFlag: _ => throw new NotSupportedException("missing flag owner")); }
            catch (NotSupportedException) { failed = true; }
            Need(failed && database.Results.Select(row => row.NativeFlag).SequenceEqual(before), "Missing flag owner must fail without changing resource flags");
            //Explicit malformed/raw-resource boundary: identity zero must not
            //query a flag bank and must clear a retained source SINF flag.
            var raw = File.ReadAllBytes("unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes");
            var offset = 8;
            while (System.Text.Encoding.ASCII.GetString(raw, offset, 4) != "SINF")
                offset += 8 + BitConverter.ToInt32(raw, offset + 4);
            var selected = original[0];
            var at = offset + 8 + selected.Index * 16;
            Array.Clear(raw, at + 8, 4); raw[at + 15] = 255;
            var altered = LovePlusFriendConditionDatabase.Parse(raw);
            var calls = 0;
            var rows = altered.Evaluate(query, _ => true, readResultFlag: identity =>
            {
                Need(identity != 0, "Zero identity reached the flag bank"); calls++; return 256;
            });
            Need(calls == original.Length - 1 && rows.All(row => row.NativeFlag == 0) &&
                altered.Results[selected.Index].NativeFlag == 255, "Zero identity and byte truncation must preserve raw source flags");
        }

        private static void SeedFlags(ScenarioGameState state, JToken row)
        {
            foreach (var flag in row["flag_reads"]) state.WriteBitFlag((uint)flag[0], (uint)flag[1]);
        }
        private static uint Read(ScenarioGameState state, uint identity, ICollection<string> reads)
        {
            var value = state.ReadBitFlag(identity); reads.Add(identity + ":" + value); return value;
        }
        private static ScenarioGameState Game(JToken seed)
        {
            var snapshot = new ScenarioGameState().CaptureSnapshot();
            snapshot.random_state_words = seed.Values<uint>().ToArray();
            return ScenarioGameState.FromSnapshot(snapshot);
        }
        private static string Key(LovePlusFriendConditionPredicate predicate) => string.Join(":",
            unchecked((uint)predicate.Selector), unchecked((uint)predicate.Operand), predicate.Argument, predicate.AuxiliaryArgument);
        private static ulong Token(JToken value) => Convert.ToUInt64((string)value, 16);
        private static void Need(bool value, string message)
        {
            if (!value) throw new InvalidOperationException("Condition result flags: " + message);
        }
    }
}
