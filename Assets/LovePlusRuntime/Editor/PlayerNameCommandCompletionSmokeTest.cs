using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Real VM callers compared with full opcode87 ARM fixtures.
    /// The controlled candidate/RNG setup does not claim natural unlocks.</summary>
    public static class PlayerNameCommandCompletionSmokeTest
    {
        private static int checks, frames;
        private const uint Known = 0x4c510180, Codes = Known + 1, Kind = Known + 6;
        private static JObject proof;
        private sealed class Fixture
        {
            public ScenarioGameState State;
            public LovePlusLoverPlayerNameSession Session;
            public ScenarioRuntime Vm;
            public uint Rng;
            public readonly List<uint> Draws = new List<uint>();
        }

        public static string RunChecks()
        {
            checks = frames = 0;
            proof = JObject.Parse(File.ReadAllText("tools/data/calling-player-name-commands-native.json"));
            Need((string)proof["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c", "Original code identity.");
            foreach (var row in proof["present"].Concat(proof["constructor"]).Concat(new[] {proof["effective_kind"],proof["low_friendship"]}).Concat(proof["eligibility"]))
                Frame(row);
            var reused = Create(proof["reuse"][0]["before"]);
            foreach (var row in proof["reuse"]) Run(reused, row);
            MissingChild(); LegacyCandidatesAndProposals(); DefaultRelationshipRouting(); LifecycleAndLazyInputs(); IndependentBitOwner();
            return "LOVEPLUS_PLAYER_NAME_COMMAND_COMPLETION_PASS checks=" + checks + " originalFrames=" + frames +
                " opcode87/argc/tail-mode/mode2-reuse/unknown-mode/336-gates/337-direct/destroy/voice-only/actual-girl; no-Unity-UI/no-device-claim";
        }

        private static Fixture Create(JToken before)
        {
            var result = new Fixture { State = new ScenarioGameState(), Rng = (uint)before["rng"] };
            LovePlusLoverPlayerNameSession.InitializeNativeConstructor(result.State);
            for (uint i = 0; i < 5; i++)
            {
                result.State.WriteNativeValue(Codes + i, (uint)before["codes"][(int)i]);
                result.State.WriteNativeValue(LovePlusLoverPlayerNameSession.DailyValuesKey + i, (uint)before["daily"][(int)i]);
            }
            result.State.WriteNativeValue(Kind, (uint)before["kind"]);
            LovePlusCallingNameKissCounters.InitializeNewPlayer(result.State);
            result.State.WriteNativeValue(0xa5f6710e, (uint)before["area_five"]);
            var inputs = new LovePlusLoverPlayerNameSession.Inputs
            {
                ReadFriendshipLevel = girl => girl == (uint)before["relation_girl"] &&
                    ((int)before["relation_mode"] == 2 || (int)before["relation_mode"] == 3)
                    ? LovePlusLoverFeelingTick.FriendshipLevel((uint)before["friendship"]) : 0,
                ResetDailyRelationship = _ => { },
                Random = bound => { result.Draws.Add(bound); result.Rng = unchecked(result.Rng * 1664525 + 1013904223); return bound == 0 ? 0 : result.Rng % bound; },
                FindCallingReadings = (query, girl) =>
                {
                    Need(girl == 0, "Original fixture heroine was replaced by current rendering girl.");
                    return proof["readings"][query].Values<int>().ToArray();
                }
            };
            var profile = new LovePlusPlayerProfile("相川", "亘", "あいかわ", "わたる", 1, 1);
            result.Session = new LovePlusLoverPlayerNameSession(result.State, new LovePlusLoverModeState(), profile, null, inputs: inputs);
            if ((bool)before["owner_present"])
            {
                typeof(LovePlusLoverPlayerNameSession).GetField("entries", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(result.Session, before["candidates"].Select(e => new LovePlusLoverPlayerNameSession.Entry((int)e[0], (int)e[1])).ToArray());
                typeof(LovePlusLoverPlayerNameSession).GetField("selectedGirl", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(result.Session, (uint)before["selected_girl"]);
            }
            var registry = new NativeCommandRegistry();
            foreach (var id in new uint[] {334,335,336,337,973,974})
                registry.Register(id, c => result.Session.ExecuteCore(c, _ => throw new InvalidOperationException("Unexpected menu in nonblocking ARM matrix.")));
            result.Vm = new ScenarioRuntime(result.State, registry);
            return result;
        }

        private static void Frame(JToken row) { Run(Create(row["before"]), row); }
        private static void Run(Fixture fixture, JToken row)
        {
            fixture.Draws.Clear();
            var actual = Query(fixture.Vm, (int)row["native"], row["arguments"].Values<uint>().ToArray());
            Need(actual == (uint)row["result"], "Full opcode return differs: " + row["native"] + " " + row["arguments"]);
            var after = row["after"];
            Need(fixture.Session.IsCreated == (bool)after["owner_present"], "Candidate owner lifetime differs.");
            if (fixture.Session.IsCreated)
                Need(fixture.Session.Candidates.Select(e => e.Kind + ":" + e.Code).SequenceEqual(after["candidates"].Select(e => (int)e[0] + ":" + (int)e[1])),
                    "Original candidate list differs: " + row["native"] + " " + row["arguments"]);
            Need(Enumerable.Range(0,5).Select(i => fixture.State.ReadNativeValue(Codes + (uint)i)).SequenceEqual(after["codes"].Values<uint>()), "Saved pronunciation differs.");
            Need(fixture.State.ReadNativeValue(Kind) == (uint)after["kind"], "Raw saved name kind differs.");
            Need(Enumerable.Range(0,5).Select(i => fixture.State.ReadNativeValue(LovePlusLoverPlayerNameSession.DailyValuesKey + (uint)i))
                .SequenceEqual(after["daily"].Values<uint>()), "Active override/current/previous/bounds differ.");
            Need(fixture.Draws.SequenceEqual(row["draws"].Values<uint>()) && fixture.Rng == (uint)after["rng"], "Original RNG draw order/consumption differs.");
            frames++;
        }

        private static void MissingChild()
        {
            foreach (var row in proof["absence"].Where(r => (bool)r["process"]))
            {
                if ((int)row["native"] == 973) continue; //Blocking window contract is covered by the shared Process adapter.
                var fixture = Create(proof["constructor"][0]["before"]);
                Need(!fixture.Session.IsCreated, "A voice-only session allocated Process+178.");
                var before = fixture.State.CaptureSnapshot();
                Need(Query(fixture.Vm, (int)row["native"], row["arguments"].Values<uint>().ToArray()) == (uint)row["result"], "Missing child opcode differs.");
                Need(!fixture.Session.IsCreated && JToken.DeepEquals(JToken.FromObject(before), JToken.FromObject(fixture.State.CaptureSnapshot())), "Missing candidate command wrote persistent state.");
                frames++;
            }
        }

        private static void LegacyCandidatesAndProposals()
        {
            var original = JObject.Parse(File.ReadAllText("tools/data/lover_player_name_native.json"));
            Need((string)original["code_sha256"] == (string)proof["code_sha256"], "Original legacy component identity.");
            foreach (var row in original["sessions"])
            {
                var girl = (int)row["girl"]; var kind = (int)row["kind"]; var codes = row["codes"].Values<int>().ToArray();
                int[] Read(string query) => original["readings"].First(r => (string)r["query"] == query && (int)r["girl"] == girl)["codes"].Values<int>().ToArray();
                var draws = new List<uint>(); var rng = (uint)row["seed"];
                uint Random(uint bound) { draws.Add(bound); rng = unchecked(rng * 1664525 + 1013904223); return bound == 0 ? 0 : rng % bound; }
                var entries = LovePlusLoverPlayerNameSession.BuildCandidates((byte)row["mode"], kind, codes,
                    LovePlusLoverPlayerNameSession.MergeReadings(Read("あいかわ"), Read("わたる"), codes[kind]), 7, _ => true, Random);
                Need(entries.Select(e => e.Kind + ":" + e.Code).SequenceEqual(row["candidates"].Select(e => (int)e[0] + ":" + (int)e[1])) &&
                    draws.SequenceEqual(row["draws"].Values<uint>()) && rng == (uint)row["rng"], "Previously proved fresh three-heroine candidates/RNG regressed.");
                frames++;
            }
            foreach (var row in original["proposed"])
            {
                var fixture = Create(proof["constructor"][0]["before"]);
                for (uint i = 0; i < 5; i++) fixture.State.WriteNativeValue(Codes + i, 0);
                fixture.State.WriteNativeValue(Kind, 4);
                typeof(LovePlusLoverPlayerNameSession).GetField("entries", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(fixture.Session,
                    new[] {new LovePlusLoverPlayerNameSession.Entry((int)row["kind"], (int)row["code"])});
                Need(Query(fixture.Vm, 337) == 0 && fixture.State.ReadNativeValue(Kind) == (uint)row["result_kind"] &&
                    Enumerable.Range(0,5).Select(i => fixture.State.ReadNativeValue(Codes + (uint)i)).SequenceEqual(row["codes"].Values<uint>()),
                    "Original forced337 alias/invalid/0..5 behavior regressed.");
                frames++;
            }
        }

        private static void DefaultRelationshipRouting()
        {
            foreach (var mode in new[] {0,1,2,3,4})
            foreach (var match in new[] {false,true})
            {
                var state = new ScenarioGameState(); LovePlusLoverPlayerNameSession.InitializeNativeConstructor(state);
                state.WriteNativeValue(Codes + 1, 100);
                var lover = new LovePlusLoverModeState();
                Set(lover, "NativeMode", mode); Set(lover, "GirlId", match ? 1 : 0);
                Set(lover, "Availability", LovePlusLoverStateAvailability.Available); Set(lover, "Friendship", (int?)5000);
                var daily = LovePlusLoverRelationshipDaily.CreateNew(); daily.steady_42c = 14; daily.high_438 = 7;
                Set(lover, "DailyRelationship", daily);
                var session = new LovePlusLoverPlayerNameSession(state, lover, LovePlusPlayerProfile.CreateDefault(), null,
                    inputs: new LovePlusLoverPlayerNameSession.Inputs { FindCallingReadings = (_, girl) => new[] {955} });
                session.Create(1, 0);
                var matched = match && (mode == 2 || mode == 3);
                Need(session.Candidates[0].Kind == (matched ? 2 : 1), "268f5c mode2/3 matching relation routing.");
                Need(daily.steady_42c == (matched ? 0 : 14) && daily.high_438 == (matched ? 0 : 7), "Unrelated relation timers were reset.");
            }
        }

        private static void LifecycleAndLazyInputs()
        {
            var fresh = Create(proof["constructor"][0]["before"]);
            Need(Query(fresh.Vm, 334) == 0 && Query(fresh.Vm, 334, 999) == 1 && !fresh.Session.IsCreated, "Short334 read or created an owner.");
            Query(fresh.Vm, 334, 0, 0);
            var first = fresh.Session.Candidates[0]; var codes = fresh.State.SnapshotNativeValues();
            try { fresh.Session.RebindInputs(new LovePlusLoverPlayerNameSession.Inputs()); throw new Exception("Live child replaced its Process providers."); }
            catch (InvalidOperationException) {checks++;}
            Query(fresh.Vm, 974, 1, 2, 3);
            Need(!fresh.Session.IsCreated && codes.SequenceEqual(fresh.State.SnapshotNativeValues()), "974 cleared saved names.");
            Query(fresh.Vm, 334, 2, 0);
            Need(fresh.Session.Candidates[0].Kind == 5 && fresh.Session.Candidates[0].Code == -1 && first.Kind != 5,
                "A new owner retained a retired root's proposed candidate.");
            var unknown = Create(proof["constructor"][0]["before"]);
            Need(Query(unknown.Vm, 334, 255, 0) == 2 && unknown.Session.Candidates.Count == 1 && unknown.Session.Candidates[0].Kind == 5,
                "Fresh unknown mode did not retain native constructor state.");
        }

        private static void IndependentBitOwner()
        {
            var fixture = Create(proof["constructor"][0]["before"]);
            var bits = new ScenarioGameState(); var writes = new List<uint>();
            foreach (var key in new uint[] {0x04000003,0x04000004})
            { fixture.State.WriteBitFlag(key,1); bits.WriteBitFlag(key,1); }
            fixture.Session.RebindInputs(new LovePlusLoverPlayerNameSession.Inputs
            {
                ReadFriendshipLevel = _ => 0, ResetDailyRelationship = _ => { },
                FindCallingReadings = (query, _) => proof["readings"][query].Values<int>().ToArray(),
                WriteBitFlag = (key,value) => {writes.Add(key);bits.WriteBitFlag(key,value);}
            });
            Query(fixture.Vm,334,0,0);
            Need(writes.SequenceEqual(new uint[] {0x04000003,0x04000004}) &&
                bits.ReadBitFlag(0x04000003)==0 && bits.ReadBitFlag(0x04000004)==0 &&
                fixture.State.ReadBitFlag(0x04000003)==1 && fixture.State.ReadBitFlag(0x04000004)==1,
                "334 wrote request bits into Player NameState instead of its actual Process Bit owner.");
        }

        private static void Set(object target, string name, object value) => target.GetType().GetProperty(name).SetValue(target, value);
        private static uint Query(ScenarioRuntime vm, int native, params uint[] args)
        {
            var result = new ScenarioExpression {kind = "operation_result", operation = "call_native", source_offset = 10};
            var program = new ScenarioObjectIr { entry_points = new[] {new ScenarioEntryPoint {selector = 0,target = "main"}},
                blocks = new[] {new ScenarioBasicBlock {label = "main",operations = new[] {new ScenarioOperation {op = "call_native",function_id = native,
                    argument_count = args.Length,source_offsets = new[] {10},arguments = args.Select((v,i) => new ScenarioArgument {push_index = i,
                    value = new ScenarioExpression {kind = "constant",value = new JValue(v)}}).ToArray()}},
                    state_out = new ScenarioBlockState {accumulator = result,condition_flag = new ScenarioExpression {kind = "constant",value = 0}},
                    terminator = new ScenarioTerminator {op = "return",value = result}}}};
            Need(vm.Start(program) == ScenarioRuntimeStatus.Completed, "Actual VM command failed: " + native + " " + vm.Error);
            return vm.ReturnValue;
        }
        private static void Need(bool value, string reason) {checks++;if(!value)throw new InvalidOperationException(reason);}
    }
}
