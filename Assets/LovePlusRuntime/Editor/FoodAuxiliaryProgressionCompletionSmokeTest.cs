using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using LovePlus.Demo;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Original food awards/skills/table queries, independent owner banks
    /// and real VM dispatch. Natural replay and model graphics are separate.</summary>
    public static class FoodAuxiliaryProgressionCompletionSmokeTest
    {
        private const string CodeHash = "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c";
        private static int checks, skillRows, cookingRows, tableRows, opcodeRows;
        public static void RunFromCommandLine()
        {
            Run();
            VerifyHiddenPresentationGate();
            Debug.Log("LOVEPLUS_FOOD_AUXILIARY_PROGRESSION_UNITY_PASS checks=" + checks + " hidden-piece-transform-gate=1 graphics-assets=0 device=0");
        }
        public static void Run()
        {
            checks = skillRows = cookingRows = tableRows = opcodeRows = 0;
            using (var stream = File.OpenRead("extracted/partition0/exefs/code.bin"))
            using (var sha = SHA256.Create())
                Need(BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant() == CodeHash,
                    "Original code.bin changed.");
            VerifySkillGolden();
            VerifyCookingGolden();
            VerifyTableGolden();
            VerifyOpcodeProbe();
            VerifyRawAwardsAndSaving();
            VerifyLifetimeAndClock();
            VerifyComponentEntry();
            VerifyPieceCore();
            Console.WriteLine("FoodAuxiliaryProgressionCompletionSmokeTest PASS checks=" + checks +
                " skillRows=" + skillRows + " cookingRows=" + cookingRows + " tableRows=" + tableRows +
                " opcodeRows=" + opcodeRows + " CPU=1 graphics=0 device=0");
        }
        private static JObject Proof(string name)
        {
            var doc = JObject.Parse(File.ReadAllText("tools/data/" + name + ".json"));
            Need((string)doc["code_sha256"] == CodeHash, "Original fixture hash changed: " + name);
            return doc;
        }
        private sealed class Fixture
        {
            public readonly ScenarioGameState State = new(), Bits = new(), Bytes = new();
            public readonly NativeCommandRegistry Commands = LovePlusNativeCommands.CreateDefault(null);
            public readonly ScenarioRuntime Vm;
            public readonly LovePlusSharedFlagCommands.Inputs Flags;
            public readonly LovePlusFoodProgressionCommands.Inputs Input;
            public Fixture(byte replay = 0, bool process = true, bool? bits = true, bool? bytes = true,
                int? month = 10, int? day = 16)
            {
                Vm = new ScenarioRuntime(State, Commands) { RejectGenericPortableCommands = true,
                    LoverScriptProcess = process ? new LovePlusLoverScriptProcessState(replay) : null };
                Flags = new LovePlusSharedFlagCommands.Inputs { ProcessPresent = process, Replay = replay,
                    BitOwnerPresent = bits, BitState = Bits, U8OwnerPresent = bytes, U8State = Bytes };
                Input = new LovePlusFoodProgressionCommands.Inputs { Flags = Flags, Month = () => month,
                    Day = () => day, NextRandom = _ => throw new InvalidOperationException("Auxiliary food command consumed RNG.") };
                LovePlusFoodProgressionCommands.Bind(Vm, Input);
            }
            public uint Execute(uint native, params uint[] args)
            {
                var status = Vm.Start(Program(native, args));
                Need(status == ScenarioRuntimeStatus.Completed, "Native" + native + " failed: " + Vm.Error);
                return Vm.ReturnValue;
            }
            public void Fault(uint native, params uint[] args)
            {
                var beforeBits = Bank(Bits.SnapshotBitFlags()); var beforeBytes = Bank(Bytes.SnapshotU8Flags());
                Need(Vm.Start(Program(native, args)) == ScenarioRuntimeStatus.Faulted &&
                    (Vm.Error is NotSupportedException || Vm.Error is InvalidOperationException),
                    "Unsafe/unobserved or retired native" + native + " invented success: " + Vm.Error);
                Need(beforeBits == Bank(Bits.SnapshotBitFlags()) && beforeBytes == Bank(Bytes.SnapshotU8Flags()),
                    "Rejected auxiliary operation changed a flag bank.");
            }
        }
        private static void VerifySkillGolden()
        {
            foreach (var row in Proof("lover_food_skill_dispatch_native")["rows"].Where(r => (uint)r["native"] == 900))
            {
                var f = new Fixture((byte)row["replay"]);
                for (var i = 0u; i < 5; i++) f.Bytes.WriteU8Flag(0x04000137u + i, (uint)row["initial"]);
                var args = new[] { (uint)row["selector"], unchecked((uint)(int)row["increment"]), 0u }
                    .Take((int)row["arity"]).Reverse().ToArray();
                Need(f.Execute(900, args) == (uint)row["result"], "Original900 argc/replay result.");
                Need(Enumerable.Range(0, 5).Select(i => f.Bytes.ReadU8Flag(0x04000137u + (uint)i))
                    .SequenceEqual(row["skills"].Values<uint>()), "Original262a5c genre/signed overflow/clamp128.");
                Need(f.State.SnapshotU8Flags().Count == 0 && f.Bits.SnapshotBitFlags().Count == 0,
                    "Skill update borrowed VM state or Bit owner.");
                skillRows++;
            }
        }
        private static void VerifyCookingGolden()
        {
            foreach (var row in Proof("lover_food_cooking_record_native")["rows"].Where(r =>
                (uint)r["native"] == 881 || (uint)r["native"] == 882))
            {
                var f = new Fixture((byte)row["replay"]);
                foreach (var pair in ((JObject)row["initial"]).Properties()) f.Bytes.WriteU8Flag(uint.Parse(pair.Name), (uint)pair.Value);
                foreach (var flag in row["initial_bits"].Values<uint>()) f.Bits.WriteBitFlag(flag, 1);
                Need(f.Execute((uint)row["native"], row["args"].Values<uint>().Reverse().ToArray()) == (uint)row["result"],
                    "Original cooking record arity/replay result.");
                Need(Bank(f.Bytes.SnapshotU8Flags()) == JsonConvert.SerializeObject(((JObject)row["bytes"]).Properties()
                    .Select(pair => new KeyValuePair<uint, uint>(uint.Parse(pair.Name), (uint)pair.Value))
                    .Where(pair => pair.Value != 0).OrderBy(pair => pair.Key)), "Original complete U8 bank after881/882.");
                Need(f.Bits.SnapshotBitFlags().Where(pair => pair.Value != 0).Select(pair => pair.Key).OrderBy(flag => flag)
                    .SequenceEqual(row["bits"].Values<uint>().OrderBy(flag => flag)), "Original complete Bit bank after881/882.");
                Need(f.State.SnapshotU8Flags().Count == 0 && f.State.SnapshotBitFlags().Count == 0,
                    "Cooking award borrowed the VM's unrelated state.");
                cookingRows++;
            }
        }
        private static void VerifyTableGolden()
        {
            var proof = Proof("lover_food_recipe_query_native");
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var vm = new ScenarioRuntime(new ScenarioGameState(), commands) { RejectGenericPortableCommands = true };
            for (var food = 0; food < ((JArray)proof["metadata"]).Count; food++)
            {
                Need(vm.Start(Program(915, (uint)food)) == ScenarioRuntimeStatus.Completed &&
                    vm.ReturnValue == (uint)proof["metadata"][food], "Original915 immutable table byte.");
                tableRows++;
            }
            foreach (var row in proof["rows"].Where(r => (uint)r["native"] == 915))
            {
                var args = new[] { (uint)row["arg"], 0u, 0u }.Take((int)row["arity"]).Reverse().ToArray();
                Need(vm.Start(Program(915, args)) == ScenarioRuntimeStatus.Completed && vm.ReturnValue == (uint)row["result"],
                    "Original915 full-word row fallback/argc without Process.");
                tableRows++;
            }
            var f = new Fixture(process: false, bits: null, bytes: null, month: null, day: null);
            var validated = 0; f.Input.Validate = () => validated++;
            Need(f.Execute(915, 240) == 2 && validated == 1, "Pure table body still validates explicit owner lifetime.");
            Need(LovePlusLoverEventArchiveQueries.Records(915), "Original915 must remain an ordinary recorded query.");
        }
        private static void VerifyOpcodeProbe()
        {
            var path = Environment.GetEnvironmentVariable("LOVEPLUS_FOOD_AUXILIARY_NATIVE_PROOF") ??
                "build/food-auxiliary-command-review-20261116/six-auxiliary-opcode-native.json";
            if (!File.Exists(path)) return; //Tracked matrices above are always required.
            var doc = JObject.Parse(File.ReadAllText(path));
            Need((string)doc["code_sha256"] == CodeHash, "Complete-opcode auxiliary proof hash changed.");
            foreach (var row in doc["rows"].Concat(doc["width"]).Where(r =>
                new[] { 881u, 882u, 900u, 915u }.Contains((uint)r["native"])))
            {
                var native = (uint)row["native"];
                var f = new Fixture((byte)row["replay"], (int)row["presence"] >= 1,
                    (bool)row["bit"], (bool)row["byte"], (int)row["month"], (int)row["day"]);
                foreach (var flag in row["before"]["bits"].Values<string>()) f.Bits.WriteBitFlag(Convert.ToUInt32(flag, 16), 1);
                foreach (var pair in ((JObject)row["before"]["bytes"]).Properties())
                    f.Bytes.WriteU8Flag(Convert.ToUInt32(pair.Name, 16), (uint)pair.Value);
                var args = row["args"].Values<uint>().ToArray();
                if ((string)row["outcome"] != "returned") f.Fault(native, args);
                else
                {
                    Need(f.Execute(native, args) == (uint)row["result"], "Complete opcode87 result.");
                    foreach (var pair in ((JObject)row["after"]["bytes"]).Properties())
                        Need(f.Bytes.ReadU8Flag(Convert.ToUInt32(pair.Name, 16)) == (uint)pair.Value, "Complete opcode87 U8 effect.");
                    Need(f.Bits.SnapshotBitFlags().Where(pair => pair.Value != 0).Select(pair => pair.Key).OrderBy(flag => flag)
                        .SequenceEqual(row["after"]["bits"].Values<string>().Select(flag => Convert.ToUInt32(flag, 16)).OrderBy(flag => flag)),
                        "Complete opcode87 raw Bit bounds/independent owner effect.");
                }
                opcodeRows++;
            }
        }
        private static void VerifyRawAwardsAndSaving()
        {
            //These raw boundaries are original88-call opcode evidence, not a
            //normal-recipe-range policy. Full wrap can target another Bit bank.
            foreach (var pair in new[] {
                new uint[] { 0, 0x0400004e, 1 }, new uint[] { 107, 0x040000b9, 1 },
                new uint[] { 1618, 0x040006a0, 1 }, new uint[] { 1619, 0x040006a1, 0 },
                new uint[] { 65536, 0x0401004e, 0 }, new uint[] { 0xfbffffb2, 0, 0 },
                new uint[] { unchecked(0x01000001u - 0x0400004eu), 0x01000001, 1 } })
            {
                var f = new Fixture(month: 255, day: 128);
                Need(f.Execute(881, pair[0]) == 1 && f.Bits.ReadBitFlag(pair[1]) == pair[2] &&
                    (pair[2] != 0 || !f.Bits.SnapshotBitFlags().ContainsKey(pair[1])), "Raw full-word target respected all original Bit banks.");
                Need(f.Bytes.ReadU8Flag(0x0400022d) == (byte)pair[0] && f.Bytes.ReadU8Flag(0x0400022f) == 255 &&
                    f.Bytes.ReadU8Flag(0x04000230) == 128, "Raw target setter no-op must still retain lowbyte/month/day.");
            }
            var award = new Fixture();
            for (var recipe = 1u; recipe <= 5; recipe++) award.Bits.WriteBitFlag(0x0400004e + recipe, 1);
            Need(award.Execute(881, 1619) == 1 && award.Bits.ReadBitFlag(0x040000fa) == 1 &&
                award.Bits.ReadBitFlag(0x040000fe) == 1, "Out-of-bank request still counts actual existing recipes for notification.");
            var before = Bank(award.Bytes.SnapshotU8Flags());
            award.Input.Month = award.Input.Day = null;
            Need(award.Execute(881, 1) == 1 && Bank(award.Bytes.SnapshotU8Flags()) == before,
                "Duplicate award does not require or overwrite an unused date.");
            var absent = new Fixture(bits: null, bytes: false, month: null, day: null);
            Need(absent.Execute(881, 5) == 1 && absent.Bits.SnapshotBitFlags().Count == 0,
                "Known missing U8 suppresses the award without inventing unknown Bit/date inputs.");
            absent = new Fixture(bits: false, bytes: null, month: null, day: null);
            Need(absent.Execute(881, 5) == 1, "Known missing Bit suppresses the award before unknown U8/date.");
            var teasing = new Fixture(month: null, day: null);
            teasing.Bytes.WriteU8Flag(0x04000816, 255);
            Need(teasing.Execute(882) == 0 && teasing.Bytes.ReadU8Flag(0x04000816) == 255 &&
                teasing.Bytes.ReadU8Flag(0x04000817) == 1 && teasing.Bytes.ReadU8Flag(0x04000818) == 1,
                "882 saturates at255 and needs no clock or Bit owner.");
            teasing.Flags.BitOwnerPresent = null;
            Need(teasing.Execute(882) == 0, "882 must not inspect Bit presence.");
            var combined = new ScenarioGameState();
            foreach (var p in award.Bits.SnapshotBitFlags()) combined.WriteBitFlag(p.Key, p.Value);
            foreach (var p in award.Bytes.SnapshotU8Flags().Concat(teasing.Bytes.SnapshotU8Flags())) combined.WriteU8Flag(p.Key, p.Value);
            var saved = LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(new LovePlusProgressionState(), combined, 1, DateTimeOffset.UnixEpoch));
            var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(saved)).ScenarioState;
            Need(Bank(restored.SnapshotBitFlags()) == Bank(combined.SnapshotBitFlags()) &&
                Bank(restored.SnapshotU8Flags()) == Bank(combined.SnapshotU8Flags()), "881/882 real SaveCodec roundtrip.");
            var unknown = new Fixture(bits: null, bytes: true); unknown.Fault(881, 5);
            var replay = new Fixture(1, bits: null, bytes: null, month: null, day: null);
            Need(replay.Execute(881, 5) == 1 && replay.Execute(882) == 0 && replay.Execute(900, uint.MaxValue, 106) == 2,
                "Replay exactly1 returns before all write dependencies.");
        }
        private static void VerifyLifetimeAndClock()
        {
            var f = new Fixture();
            f.Vm.BindScriptClock(new DateTime(2026, 12, 31));
            LovePlusSharedFlagCommands.Bind(f.Vm, f.Flags);
            LovePlusLoverFoodSession.Attach(f.Vm, new LovePlusLoverFoodSession(new DateTime(2026, 1, 2), 0, () => 0));
            var validated = 0;
            LovePlusFoodProgressionCommands.BindProcess(f.Vm, () => validated++);
            Need(f.Execute(881, 5) == 1 && f.Bytes.ReadU8Flag(0x0400022f) == 12 && f.Bytes.ReadU8Flag(0x04000230) == 31 &&
                validated == 1, "Actual captured Process clock wins over stale component date.");
            f.Vm.BindScriptClock(new DateTime(2027, 1, 1));
            f.Fault(882); f.Fault(915, 240);
            var p = new Fixture();
            LovePlusFoodProgressionCommands.BindProcess(p.Vm);
            p.Vm.LoverScriptProcess = new LovePlusLoverScriptProcessState(0);
            p.Fault(881, 5); p.Fault(915, 240);
            var active = true; var guard = new Fixture();
            LovePlusFoodProgressionCommands.BindProcess(guard.Vm, () =>
            { if (!active) throw new InvalidOperationException("Actual scene has retired."); });
            Need(guard.Execute(915, 240) == 2, "Pure bound query is available before retirement.");
            active = false; guard.Fault(915, 240);
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var vm = new ScenarioRuntime(new ScenarioGameState(), commands)
                { LoverScriptProcess = new LovePlusLoverScriptProcessState(1), RejectGenericPortableCommands = true };
            Need(vm.Start(Program(881, 5)) == ScenarioRuntimeStatus.Completed && vm.ReturnValue == 1,
                "Observed replay1 Process does not need unobserved flag pointers for881.");
            Need(vm.Start(Program(882)) == ScenarioRuntimeStatus.Completed && vm.ReturnValue == 0,
                "Observed replay1 Process does not need unobserved flag pointers for882.");
            Need(vm.Start(Program(900, 3, 106)) == ScenarioRuntimeStatus.Completed && vm.ReturnValue == 2,
                "Observed replay1 Process does not need unobserved flag pointers for900.");
            vm.LoverScriptProcess = new LovePlusLoverScriptProcessState(0);
            Need(vm.Start(Program(882)) == ScenarioRuntimeStatus.Faulted && vm.Error is NotSupportedException,
                "Replay0 must not infer missing actual U8 from a missing binding.");
        }
        private static void VerifyComponentEntry()
        {
            var commands = LovePlusNativeCommands.CreateDefault(null);
            LovePlusLoverFoodSession.Register(commands);
            var state = new ScenarioGameState();
            var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            LovePlusLoverFoodSession.Attach(vm, new LovePlusLoverFoodSession(new DateTime(2026, 7, 15), 0, () => 0));
            Need(vm.Start(Program(881, 5)) == ScenarioRuntimeStatus.Completed && state.ReadBitFlag(0x04000053) == 1 &&
                state.ReadU8Flag(0x0400022f) == 7 && state.ReadU8Flag(0x04000230) == 15, "Existing component captured-date881 path.");
            Need(vm.Start(Program(882)) == ScenarioRuntimeStatus.Completed && state.ReadU8Flag(0x04000816) == 1,
                "Existing component882 delegates to reviewed body.");
            Need(vm.Start(Program(900, 3, 106)) == ScenarioRuntimeStatus.Completed && state.ReadU8Flag(0x0400013b) == 3,
                "Existing component900 delegates without changing genre algorithm.");
            Need(vm.Start(Program(915, 240)) == ScenarioRuntimeStatus.Completed && vm.ReturnValue == 2,
                "Existing915 registration delegates to Process-independent table body.");
        }
        private static void VerifyPieceCore()
        {
            foreach (var row in Proof("lover_food_piece_native")["commands"].Where(r =>
                (bool)r["present"] && ((uint)r["native"] == 827 || (uint)r["native"] == 828)))
            {
                using var manager = new LovePlusLoverFoodManagerState(null, 0, _ => { }, _ => { }, () => { });
                var args = row["args"].Values<uint>().ToArray();
                if ((uint)row["native"] == 827 && args.Length == 2)
                    manager.ChangePieceLength(unchecked((int)args[0]), unchecked((int)args[1]));
                if ((uint)row["native"] == 828 && args.Length == 1) manager.SetPieceType(args[0]);
                Need(new[] { manager.PieceLength, manager.PieceLengthTarget, manager.PieceLengthDuration, manager.PieceLengthElapsed }
                    .SequenceEqual(row["length"].Values<float>()) && manager.PieceType == (byte)row["kind"],
                    "Retained827 signed-float/828 byte core differs from original.");
            }
        }
        //Requires actual Unity objects; the CPU Run deliberately does not call it.
        public static void VerifyHiddenPresentationGate()
        {
            var piece = new GameObject("Hidden food piece gate");
            var parent = new GameObject("Food attachment gate");
            using var manager = new LovePlusLoverFoodManagerState(null, 0, _ => { }, _ => { }, () => { });
            try
            {
                var sample = piece.AddComponent<LovePlusFoodPiecePresentation>();
                manager.SetPieceType(1); manager.SetPieceVisible(false);
                var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                typeof(LovePlusFoodPiecePresentation).GetField("owner", flags).SetValue(sample, manager);
                typeof(LovePlusFoodPiecePresentation).GetField("attachment", flags).SetValue(sample, parent.transform);
                var chain = (List<Transform>)typeof(LovePlusFoodPiecePresentation).GetField("chain", flags).GetValue(sample);
                chain.Add(piece.transform); chain.Add(parent.transform);
                piece.transform.position = new Vector3(7, 8, 9);
                parent.transform.position = new Vector3(20, 30, 40);
                //No BONE/matrix host is bound: a hidden sample must return
                //before transform or skeleton publication, as2667c4 does.
                sample.Sample();
                Need(piece.transform.position == new Vector3(7, 8, 9), "Hidden type1 piece changed its transform.");
            }
            finally { UnityEngine.Object.DestroyImmediate(piece); UnityEngine.Object.DestroyImmediate(parent); }
        }
        private static string Bank(IReadOnlyDictionary<uint, uint> data) => JsonConvert.SerializeObject(
            data.Where(pair => pair.Value != 0).OrderBy(pair => pair.Key));
        private static string Bank(IReadOnlyDictionary<uint, byte> data) =>
            Bank(data.ToDictionary(pair => pair.Key, pair => (uint)pair.Value));
        private static ScenarioObjectIr Program(uint native, params uint[] args)
        {
            var result = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = 0 };
            return new ScenarioObjectIr { entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock { label = "main", operations = new[] { new ScenarioOperation {
                    op = "call_native", function_id = checked((int)native), argument_count = args.Length, source_offsets = new[] { 0, 1 },
                    arguments = args.Select((value, index) => new ScenarioArgument { push_index = index,
                        value = new ScenarioExpression { kind = "constant", value = value } }).ToArray() } },
                    state_out = new ScenarioBlockState { accumulator = result, condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                    terminator = new ScenarioTerminator { op = "return", value = result } } } };
        }
        private static void Need(bool condition, string message)
        { checks++; if (!condition) throw new InvalidOperationException(message); }
    }
}
