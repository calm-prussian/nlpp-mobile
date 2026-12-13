using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Public cooking dispatcher versus the locked929-case opcode87
    /// golden. Bit/U8/TIME, VM state and RNG are independent roots. Typed reader
    /// fixtures check query-before-override; natural replay hosts are separate.</summary>
    public static class FoodProgressionNativeSmokeTest
    {
        private static int checks;
        private const string CodeHash = "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c";
        public static void RunFromCommandLine() => Debug.Log("LOVEPLUS_FOOD_PROGRESSION_NATIVE_PASS checks=" + RunChecks() +
            " original929/direct-and-bound-default/independent-Bit-U8-TIME-RNG/whole-bank-differences/arity-replay-owners/real-typed-reader/query-before-archive/explicit-unsafe-rejection; natural=0 graphics=0 device=0");

        public static int RunChecks()
        {
            checks = 0;
            var document = JObject.Parse(File.ReadAllText("tools/data/food_progression_commands_native.json"));
            Need((string)document["schema"] == "food-progression-command-native-v1" &&
                (string)document["code_sha256"] == CodeHash, "Food progression original input is not locked.");
            var rows = (JArray)document["cases"];
            Need(rows.Count == 929, "Food progression native coverage changed without review.");
            foreach (var row in rows)
                foreach (var bound in new[] { false, true }) Verify(row, bound);
            VerifyBindingRetirement();
            VerifyLazyDependencies(document);
            return checks;
        }

        private static void VerifyLazyDependencies(JObject document)
        {
            var source = (JObject)document["input_defaults"].DeepClone();
            source["native"] = 920; source["args"] = new JArray(0);
            var f = new Fixture(source, true);
            f.Input.ItemMasterPresent = true;
            f.Input.CategoryPresent = _ => throw new InvalidOperationException("An unrelated category was read.");
            Need(LoverDateScriptSmokeTest.Execute(f.Vm, LoverDateScriptSmokeTest.Call(920, 0)) == 0,
                "Original row0/genre16 does not require category3 or6.");
            f.Input.NextRandom = null;
            Need(LoverDateScriptSmokeTest.Execute(f.Vm, LoverDateScriptSmokeTest.Call(919, 1, 0)) == 1,
                "The original empty recipe pool must return1 without requiring RNG.");
            f.Input.Flags.TimeOwnerPresent = false;
            Need(LoverDateScriptSmokeTest.Execute(f.Vm, LoverDateScriptSmokeTest.Call(879, 300, 1)) == 2,
                "A non-tag24 meal must not require TIME/RNG.");
            f.Input.Flags.PlayerPresent = null;
            Need(LoverDateScriptSmokeTest.Execute(f.Vm, LoverDateScriptSmokeTest.Call(880)) == 0,
                "Absent TIME must short-circuit before unknown statistics.");
            f.Input.Flags.Replay = 1; f.Input.Flags.U8OwnerPresent = null;
            f.Input.Month = f.Input.Day = null;
            Need(LoverDateScriptSmokeTest.Execute(f.Vm, LoverDateScriptSmokeTest.Call(916, 17, 19)) == 2,
                "916 replay1 must preserve arity before reading dates/U8.");
            Need(f.Draws.Count == 0, "An unused random dependency was consumed.");
        }

        private sealed class Fixture
        {
            public readonly ScenarioGameState VmState = new(), Bits = new(), Bytes = new(), Time = new(), Rng = new();
            public readonly List<uint> Draws = new();
            public readonly NativeCommandRegistry Commands;
            public readonly ScenarioRuntime Vm;
            public readonly LovePlusFoodProgressionCommands.Inputs Input;
            public readonly LovePlusLoverItemInventory Inventory;
            public readonly Dictionary<uint, uint> InitialBits, InitialBytes;
            public readonly string VmBefore, InventoryBefore;

            public Fixture(JToken source, bool bound)
            {
                var replay = (byte)source["replay"];
                var present = (bool)source["process_present"];
                var seed = (uint)source["seed"];
                Rng.ReseedRandom(seed);
                foreach (var recipe in source["recipes"].Values<uint>()) Bits.WriteBitFlag(0x0400004e + recipe, 1);
                if (source["bits"] is JArray bitRows)
                    foreach (var pair in bitRows) Bits.WriteBitFlag((uint)pair[0], (uint)pair[1]);
                var skills = source["skills"].Values<uint>().ToArray();
                for (var i = 0; i < skills.Length; i++) Bytes.WriteU8Flag(0x04000137u + (uint)i, skills[i]);
                if (source["bytes"] is JArray byteRows)
                    foreach (var pair in byteRows) Bytes.WriteU8Flag((uint)pair[0], (uint)pair[1]);
                InitialBits = Nonzero(Bits.SnapshotBitFlags());
                InitialBytes = Nonzero(Bytes.SnapshotU8Flags());
                Inventory = LovePlusLoverItemInventory.CreateNew();
                for (var item = 0u; item < 513; item++) Inventory.SetStatus(item, (int)source["item_status"]);
                for (var item = 0; item < 60; item++) Inventory.specialAccessoryOwned[item] = (bool)source["owned"];
                InventoryBefore = JsonConvert.SerializeObject(Inventory);
                Commands = LovePlusNativeCommands.CreateDefault(null);
                Vm = new ScenarioRuntime(VmState, Commands) { RejectGenericPortableCommands = true,
                    LoverScriptProcess = present ? new LovePlusLoverScriptProcessState(replay) : null };
                var flags = new LovePlusSharedFlagCommands.Inputs
                {
                    ProcessPresent = present, Replay = replay,
                    BitOwnerPresent = (bool)source["bit_present"], BitState = Bits,
                    U8OwnerPresent = (bool)source["u8_present"], U8State = Bytes,
                    TimeOwnerPresent = (bool)source["time_present"], TimeState = Time,
                    ContextMode = (int)source["e4"], PlayerPresent = (bool)source["clock_present"],
                    PlayerDayCounter = () => (bool)source["clock_present"] ? (uint?)source["progress_day"] :
                        throw new InvalidOperationException("Absent statistics pointer was read.")
                };
                Input = new LovePlusFoodProgressionCommands.Inputs
                {
                    Flags = flags,
                    Month = () => (int)source["month"], Day = () => (int)source["day"],
                    EffectiveBackground = () => (int)source["background"],
                    NextRandom = maximum => { Draws.Add(maximum); return Rng.NextRandom(maximum); },
                    RelationshipPresent = (bool)source["relationship_present"],
                    RelationshipMode = (int)source["relationship_mode"], Girl = (uint)source["girl"],
                    DebugCookingOverride = (bool)source["debug"], ItemMasterPresent = (bool)source["master_present"],
                    CategoryPresent = _ => true, Inventory = Inventory
                };
                if (bound) LovePlusFoodProgressionCommands.Bind(Vm, Input);
                else Commands.Register((uint)source["native"], c => LovePlusFoodProgressionCommands.Execute(c, Input), replace: true);
                VmBefore = JsonConvert.SerializeObject(VmState.CaptureSnapshot());
            }
        }

        private static void Verify(JToken row, bool bound)
        {
            var label = (string)row["name"] + (bound ? " bound" : " direct");
            var source = row["input"];
            var native = (uint)source["native"];
            var args = source["args"].Values<uint>().ToArray();
            var f = new Fixture(source, bound);
            Need(f.Rng.CaptureRandomState().SequenceEqual(row["random_before"].Values<uint>()), label + " original RNG seed differs.");
            LovePlusLoverDateArchiveReader reader = null;
            uint? localResult = null;
            uint[] callbackRandom = null;
            try
            {
                if (row["recorded"] != null)
                {
                    Need(LovePlusLoverEventArchiveQueries.Records(native), label + " lacks original typed archive eligibility.");
                    reader = Reader((uint)row["recorded"]);
                    Need(f.Commands.TryGetHandler(native, out var query), label + " has no actual query to archive.");
                    var actualReader = reader;
                    f.Commands.Register(native, c =>
                    {
                        var result = query(c);
                        if (result.IsSuspended) throw new InvalidOperationException("A synchronous cooking query started a wait.");
                        localResult = result.ReturnValue;
                        callbackRandom = f.Rng.CaptureRandomState();
                        //Actual reader writes its final word even when its
                        //return flag is false. Do not zero that high half.
                        Need(actualReader.HasReadableWord, label + " has no archive low word.");
                        ushort low = 0, high = 0;
                        actualReader.ReadWord(ref low);
                        Need(actualReader.HasReadableWord, label + " has no archive high word.");
                        actualReader.ReadWord(ref high);
                        return ScenarioCommandResult.Completed(low | (uint)high << 16);
                    }, replace: true);
                }
                var status = f.Vm.Start(Program(native, args));
                if ((string)row["outcome"] == "native_memory_fault")
                {
                    Need(status == ScenarioRuntimeStatus.Faulted &&
                        (f.Vm.Error is NotSupportedException || f.Vm.Error is InvalidOperationException),
                        label + " invented a safe native result for an original unsafe owner: " + f.Vm.Error);
                    //Original fault rows retain real pre-fault effects. They
                    //are evidence, not a requirement to reproduce native UB.
                    return;
                }
                Need(status == ScenarioRuntimeStatus.Completed && f.Vm.ReturnValue == (uint)row["result"],
                    label + " result differs; actual=" + f.Vm.ReturnValue + " expected=" + row["result"] + " error=" + f.Vm.Error);
                Need(f.Draws.SequenceEqual(row["draws"].Values<uint>()), label + " changed the number/order/bounds of shared RNG draws.");
                Need(f.Rng.CaptureRandomState().SequenceEqual(row["random_after"].Values<uint>()), label + " final original RNG differs.");
                EqualBank(Apply(f.InitialBits, row["bit_changes"]), Nonzero(f.Bits.SnapshotBitFlags()), label + " complete Bit bank");
                EqualBank(Apply(f.InitialBytes, row["byte_changes"]), Nonzero(f.Bytes.SnapshotU8Flags()), label + " complete U8 bank");
                var expectedTime = new ScenarioGameState();
                foreach (var record in row["time_changes"])
                {
                    Need((uint)record[1] == 1, label + " introduced an unreviewed TIME clear fixture.");
                    LovePlusFriendTimeFlags.SetDeadline(expectedTime, (uint)record[0], (uint)record[4], (byte)record[3], (byte)record[2]);
                    Need(LovePlusFriendTimeFlags.IsEnabled(f.Time, (uint)record[0], (uint)record[4], (int)record[3], (byte)record[2]) &&
                        !LovePlusFriendTimeFlags.IsEnabled(f.Time, (uint)record[0], (uint)record[4], (int)record[3] + 1, (byte)record[2]),
                        label + " TIME endpoint/kind differs.");
                }
                EqualBank(Nonzero(expectedTime.SnapshotNativeValues()), Nonzero(f.Time.SnapshotNativeValues()), label + " complete TIME bank");
                if (row["recorded"] != null)
                {
                    var callback = row["callbacks"][0];
                    Need(localResult == (uint)callback["local_result"] && callbackRandom.SequenceEqual(callback["random"].Values<uint>()),
                        label + " archive skipped or replaced the original local query/RNG.");
                    Need(!reader.HasReadableWord, label + " typed override consumed the wrong word count.");
                }
            }
            finally
            {
                reader?.Dispose();
                Need(f.Vm.PendingTicket == null && f.Vm.RegisteredAsyncCommands.Count == 0, label + " created an unproved UI/async task.");
                Need(JsonConvert.SerializeObject(f.VmState.CaptureSnapshot()) == f.VmBefore,
                    label + " borrowed the VM root for independent flags or RNG.");
                Need(f.Bits.SnapshotU8Flags().Count == 0 && f.Bits.SnapshotNativeValues().Count == 0 &&
                    f.Bytes.SnapshotBitFlags().Count == 0 && f.Bytes.SnapshotNativeValues().Count == 0 &&
                    f.Time.SnapshotBitFlags().Count == 0 && f.Time.SnapshotU8Flags().Count == 0 &&
                    f.Rng.SnapshotBitFlags().Count == 0 && f.Rng.SnapshotU8Flags().Count == 0 && f.Rng.SnapshotNativeValues().Count == 0,
                    label + " mixed independent Bit/U8/TIME/RNG roots.");
                Need(JsonConvert.SerializeObject(f.Inventory) == f.InventoryBefore, label + " mutated ItemMaster while querying/cooking.");
            }
        }

        private static void VerifyBindingRetirement()
        {
            var source = JObject.FromObject(new
            {
                native = 919, replay = 0, process_present = true, bit_present = true, u8_present = true,
                time_present = true, clock_present = true, relationship_present = true, e4 = 0,
                relationship_mode = 2, girl = 0, master_present = false, owned = false, month = 10, day = 16,
                progress_day = 9785, background = 302, item_status = 6, seed = 99, skills = new[] { 0, 0, 0, 0, 0 },
                recipes = new[] { 1, 2, 106 }, debug = false
            });
            var f = new Fixture(source, true);
            f.Vm.LoverScriptProcess = new LovePlusLoverScriptProcessState();
            var rng = f.Rng.CaptureRandomState();
            Need(f.Vm.Start(Program(919, new uint[] { 1, 0 })) == ScenarioRuntimeStatus.Faulted && f.Vm.Error is InvalidOperationException &&
                f.Rng.CaptureRandomState().SequenceEqual(rng), "An old cooking VM borrowed a replacement Process.");
            Need(f.Vm.Start(Program(919, new uint[] { 0 })) == ScenarioRuntimeStatus.Completed && f.Vm.ReturnValue == 1,
                "Wrong arity consulted a retired cooking owner.");
        }

        private static LovePlusLoverDateArchiveReader Reader(uint value)
        {
            var archive = LovePlusLoverDateArchive.CreateNew(); archive.BeginRecord();
            archive.AppendWord((ushort)value); archive.AppendWord((ushort)(value >> 16));
            var reader = new LovePlusLoverDateArchiveReader(archive);
            Need(reader.Select(0, 0), "Actual typed reader failed to select the controlled two-word event.");
            return reader;
        }
        private static Dictionary<uint, uint> Apply(Dictionary<uint, uint> before, JToken changes)
        {
            var result = new Dictionary<uint, uint>(before);
            foreach (var row in changes)
            {
                var key = (uint)row[0]; var value = (uint)row[1];
                if (value == 0) result.Remove(key); else result[key] = value;
            }
            return result;
        }
        //All four native banks start constructor-zeroed. Omitted zero cells
        //have the same value as explicit zero writes; compare every nonzero
        //cell, including any unexpected key outside the expected write set.
        private static Dictionary<uint, uint> Nonzero(IReadOnlyDictionary<uint, uint> values) =>
            values.Where(row => row.Value != 0).ToDictionary(row => row.Key, row => row.Value);
        private static Dictionary<uint, uint> Nonzero(IReadOnlyDictionary<uint, byte> values) =>
            values.Where(row => row.Value != 0).ToDictionary(row => row.Key, row => (uint)row.Value);
        private static void EqualBank(Dictionary<uint, uint> expected, Dictionary<uint, uint> actual, string label)
        {
            Need(expected.Count == actual.Count && expected.All(row => actual.TryGetValue(row.Key, out var value) && value == row.Value),
                label + " differs; expected=" + JsonConvert.SerializeObject(expected) + " actual=" + JsonConvert.SerializeObject(actual));
        }
        private static ScenarioObjectIr Program(uint native, uint[] args)
        {
            var result = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = 1 };
            return new ScenarioObjectIr
            {
                entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock { label = "main", operations = new[] { new ScenarioOperation
                {
                    op = "call_native", function_id = native, argument_count = args.Length, source_offsets = new[] { 1 },
                    arguments = args.Select((value, index) => new ScenarioArgument { push_index = index,
                        value = new ScenarioExpression { kind = "constant", value = value } }).ToArray()
                } }, state_out = new ScenarioBlockState { accumulator = result,
                    condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                    terminator = new ScenarioTerminator { op = "return", value = result } } }
            };
        }
        private static void Need(bool value, string message) { checks++; if (!value) throw new InvalidOperationException(message); }
    }
}
