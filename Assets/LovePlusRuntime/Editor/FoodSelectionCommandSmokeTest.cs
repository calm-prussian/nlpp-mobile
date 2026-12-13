using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class FoodSelectionCommandSmokeTest
    {
        private const string Hash = "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c";
        private static int nativeCases, newNativeCases, contracts;
        public static void RunFromCommandLine() { Run(); Debug.Log("LOVEPLUS_FOOD_SELECTION_COMMANDS_OK"); }
        public static void Run()
        {
            nativeCases = newNativeCases = contracts = 0;
            var root = Directory.GetCurrentDirectory();
            ChoiceCases(Read(Path.Combine(root, "tools/data/lover_food_choice_native.json")));
            ElementCases(Read(Path.Combine(root, "tools/data/lover_food_element_native.json")));
            MenuCases(Read(Path.Combine(root, "tools/data/food_menu_opcode_native.json")));
            var proofRoot = Environment.GetEnvironmentVariable("LOVEPLUS_FOOD_SELECTION_NATIVE_PROOF");
            if (string.IsNullOrWhiteSpace(proofRoot)) proofRoot = Path.Combine(root, "build/food-selection-command-review-20261115");
            if (Directory.Exists(proofRoot)) NewOpcodeCases(proofRoot);
            else if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("LOVEPLUS_FOOD_SELECTION_NATIVE_PROOF")))
                throw new DirectoryNotFoundException("Explicit original Food selection proof directory: " + proofRoot);
            OwnerContracts();
            var output = Path.Combine(root, "build/food-selection-command-completion-20261115");
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output, "selection-core-smoke.json"), JsonConvert.SerializeObject(new
            {
                code_sha256 = Hash, retained_native_components = nativeCases,
                investigation_native_components = newNativeCases, host_contract_assertions = contracts,
                scope = "Public default14 handlers and retained Food tables against hash-locked original fixtures; " +
                    "independent Bit/RNG and lifecycle components. No UI, natural eligibility or device acceptance."
            }, Formatting.Indented));
        }

        private sealed class Fixture
        {
            public readonly ScenarioGameState State = new ScenarioGameState();
            public ScenarioGameState Bits = new ScenarioGameState();
            public readonly ScenarioRuntime Vm;
            public readonly LovePlusFoodSelectionCommands.Inputs Input;
            public readonly LovePlusSharedFlagCommands.Inputs Flags;
            public int Month = 10;
            public int? Hunger;
            public bool? DatePresent = false;
            public bool Live = true;
            public Fixture()
            {
                Vm = new ScenarioRuntime(State, LovePlusNativeCommands.CreateDefault(null))
                { RejectGenericPortableCommands = true, LoverScriptProcess = new LovePlusLoverScriptProcessState() };
                Flags = new LovePlusSharedFlagCommands.Inputs { ProcessPresent = true, BitOwnerPresent = true, BitState = Bits };
                Input = new LovePlusFoodSelectionCommands.Inputs
                {
                    Flags = Flags, Month = () => Month, DatePresent = () => DatePresent, DateHunger = () => Hunger,
                    NextRandom = State.NextRandom, FoodManagerPresent = true, FoodChildPresent = true,
                    Validate = () => { if (!Live) throw new InvalidOperationException("Retired Food selection fixture"); }
                };
                LovePlusFoodSelectionCommands.Bind(Vm, Input);
            }
            public void Eaten(int variant)
            {
                Bits = new ScenarioGameState(); Flags.BitState = Bits;
                for (var food = 0; food < 631; food++)
                    if (variant == 2 || variant == 1 && food % 3 == 0)
                        Bits.WriteBitFlag((uint)food + (food >= 1 && food <= 600 ? 0x0400013cu : 0x040003ebu), 1);
            }
            public uint Query(int native, params uint[] args)
            {
                Need(Vm.Start(Program(native, args)) == ScenarioRuntimeStatus.Completed,
                    "Food selection public handler failed: " + native + " " + Vm.Error);
                Need(Vm.PendingTicket == null && Vm.RegisteredAsyncCommands.Count == 0, "A synchronous Food table/choice command created UI or wait.");
                return Vm.ReturnValue;
            }
            public void Fails(int native, params uint[] args)
            {
                var before = Snapshot(State); var bits = Snapshot(Bits);
                Need(Vm.Start(Program(native, args)) == ScenarioRuntimeStatus.Faulted, "Unsupported Food input silently succeeded: " + native);
                Need(before == Snapshot(State) && bits == Snapshot(Bits), "Rejected Food input consumed RNG or changed a bank.");
            }
        }

        private static void ChoiceCases(JObject proof)
        {
            var f = new Fixture();
            foreach (var row in proof["rows"])
            {
                f.Month = (int)row["month"]; f.Hunger = (int)row["hunger"];
                f.DatePresent = f.Hunger >= 0; f.State.ReseedRandom((uint)row["seed"]); f.Eaten((int)row["eaten"]);
                var source = Snapshot(f.Bits);
                Need(f.Query(603, (uint)row["menu"]) == (uint)row["result"] &&
                    f.State.CaptureRandomState().SequenceEqual(row["random"].Values<uint>()), "Original263020 choice/shared RNG differs: " + row);
                Need(source == Snapshot(f.Bits), "Selection wrote its independent eaten bank or advanced that bank's RNG.");
                nativeCases++;
            }
            foreach (var row in proof["dispatch"])
            {
                f.Flags.Replay = (byte)row["replay"]; f.Month = 10; f.Hunger = (int)row["hunger"];
                f.DatePresent = f.Hunger >= 0; f.Eaten(0); f.State.ReseedRandom(123456789);
                var args = new[] { (uint)row["menu"], 123u }.Take((int)row["arity"]).Reverse().ToArray();
                Need(f.Query((int)row["native"], args) == (uint)row["result"] &&
                    f.State.CaptureRandomState().SequenceEqual(row["random"].Values<uint>()), "Original603/604 strict public dispatch differs: " + row);
                nativeCases++;
            }
            //Retain the existing isolated FoodSession contract as well as the
            //new explicit inputs. These are a subset of the same native288,
            //not additional independent original evidence.
            foreach (var row in proof["dispatch"].Where(row => (int)row["arity"] == 1 &&
                (int)row["menu"] == 1 && ((int)row["hunger"] == -1 || (int)row["hunger"] == 0)))
            {
                var state = new ScenarioGameState(); state.ReseedRandom(123456789);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                LovePlusLoverFoodSession.Register(commands);
                var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
                LovePlusLoverFoodSession.Attach(vm, new LovePlusLoverFoodSession(new DateTime(2026, 10, 15), 0,
                    () => 5, () => (int)row["hunger"] < 0 ? (int?)null : (int)row["hunger"], (byte)row["replay"]));
                Need(vm.Start(Program((int)row["native"], new uint[] { 1 })) == ScenarioRuntimeStatus.Completed &&
                    vm.ReturnValue == (uint)row["result"] && state.CaptureRandomState().SequenceEqual(row["random"].Values<uint>()),
                    "Delegating the old isolated FoodSession changed its original selection/RNG contract.");
            }
            foreach (var row in proof["empty_commands"].Where(row => (int)row["native"] != 607))
            {
                f.Flags.ProcessPresent = (bool)row["process_present"];
                var args = new uint[] { 316, 237, 1 }.Take((int)row["arity"]).ToArray();
                Need(f.Query((int)row["native"], args) == (uint)row["result"], "Original retail empty605/606 arity differs.");
                nativeCases++;
            }
        }

        private static void ElementCases(JObject proof)
        {
            var f = new Fixture();
            for (var food = 0; food < proof["sets"].Count(); food++)
            {
                for (var slot = 0; slot < 8; slot++)
                { Need(f.Query(611, (uint)slot, (uint)food) == (uint)proof["sets"][food][slot], "Original704x8 elements differ."); nativeCases++; }
                Need(f.Query(1084, (uint)food) == (uint)proof["recipes"][food], "Original first matching recipe differs."); nativeCases++;
                Need(f.Query(1179, (uint)food) == (uint)proof["portions"][food], "Original portion table differs."); nativeCases++;
            }
            var ids = new[] { 612, 613, 740 };
            var columns = new[] { 0, 1, 3 };
            for (var element = 0; element < proof["elements"].Count(); element++)
            {
                for (var column = 0; column < ids.Length; column++)
                { Need(f.Query(ids[column], (uint)element) == (uint)proof["elements"][element][columns[column]], "Original element property differs."); nativeCases++; }
                for (var girl = 0; girl < 3; girl++)
                { Need(f.Query(1083, (uint)element, (uint)girl) == (uint)proof["preferences"][element][girl], "Original explicit-girl preference differs."); nativeCases++; }
            }
            for (var food = 0; food < proof["memberships"].Count(); food++)
                for (var menu = 0; menu < proof["memberships"][food].Count(); menu++)
                { Need(f.Query(941, (uint)menu, (uint)food) == (uint)proof["memberships"][food][menu], "Original season-independent membership differs."); nativeCases++; }
            foreach (var row in proof["rows"].Where(row => (int)row["native"] != 614))
            {
                var presence = (int)row["presence"];
                f.Flags.ProcessPresent = presence >= 1;
                f.Input.FoodManagerPresent = presence >= 2; f.Input.FoodChildPresent = presence >= 3;
                var args = new[] { (uint)row["food"], (uint?)row["second"] ?? 0u, 0u }.Take((int)row["arity"]).Reverse().ToArray();
                Need(f.Query((int)row["native"], args) == (uint)row["result"], "Original element arity/owner/full-word domain differs: " + row);
                nativeCases++;
            }
        }

        private static void MenuCases(JObject proof)
        {
            var f = new Fixture();
            f.DatePresent = null; f.Flags.BitOwnerPresent = null;
            foreach (var group in new[] { "rows", "all_raw_months", "bounds", "lazy" })
                foreach (var row in proof[group])
                {
                    f.Flags.ProcessPresent = (bool)row["process_present"]; f.Flags.Replay = (byte)row["replay"];
                    f.Month = (int)row["raw_month"]; var before = Snapshot(f.State);
                    Need(f.Query((int)row["native"], row["args"].Values<uint>().ToArray()) == (uint)row["result"], "Original701/702 month/order/bounds differs: " + row);
                    Need(before == Snapshot(f.State), "Menu table lookup consumed RNG or wrote persistent state.");
                    nativeCases++;
                }
        }

        private static void NewOpcodeCases(string root)
        {
            var choicePath = Path.Combine(root, "choice-boundaries.json");
            if (File.Exists(choicePath))
            {
                var proof = Read(choicePath); var f = new Fixture();
                foreach (var group in new[] { "arity_owner_replay", "hunger_bit", "empty_replay", "archive", "sequence", "width" })
                    foreach (var row in proof[group])
                    {
                        f.Flags.ProcessPresent = (bool)row["process"]; f.Flags.Replay = (byte)row["replay"];
                        f.Flags.BitOwnerPresent = (bool)row["bit_owner"]; f.Month = (int)row["raw_month"];
                        f.Hunger = row["hunger"].Type == JTokenType.Null ? (int?)null : (int)row["hunger"];
                        f.DatePresent = f.Hunger.HasValue; f.Eaten((bool)row["eaten"] ? 2 : 0);
                        SetRandom(f.State, row["random_before"]);
                        var expected = row["recorded"].Type == JTokenType.Null ? (uint)row["result"] : (uint)row["callbacks"][0]["local_result"];
                        var bits = Snapshot(f.Bits);
                        Need(f.Query((int)row["native"], row["args"].Values<uint>().ToArray()) == expected &&
                            f.State.CaptureRandomState().SequenceEqual(row["random_after"].Values<uint>()) && bits == Snapshot(f.Bits),
                            "New original choice opcode/independent Bit/shared RNG differs: " + row);
                        newNativeCases++;
                    }
            }
            var elementPath = Path.Combine(root, "element-opcode-native.json");
            if (File.Exists(elementPath))
            {
                var proof = Read(elementPath); var f = new Fixture();
                foreach (var row in proof["rows"])
                {
                    f.Flags.ProcessPresent = (bool)row["process"]; f.Flags.Replay = (byte)row["replay"];
                    f.Input.FoodManagerPresent = (bool)row["manager"]; f.Input.FoodChildPresent = (bool)row["child"];
                    SetRandom(f.State, row["random_before"]); var args = row["args"].Values<uint>().ToArray();
                    var unsafeSlot = (int)row["native"] == 611 && args.Length == 2 && args[0] >= 8 &&
                        f.Flags.ProcessPresent && f.Input.FoodManagerPresent == true && f.Input.FoodChildPresent == true;
                    if (unsafeSlot) f.Fails(611, args);
                    else
                    {
                        var expected = row["recorded"].Type == JTokenType.Null ? (uint)row["result"] : (uint)row["callbacks"][0]["local_result"];
                        var before = Snapshot(f.State);
                        Need(f.Query((int)row["native"], args) == expected && before == Snapshot(f.State), "New original Food element opcode differs: " + row);
                    }
                    newNativeCases++;
                }
            }
        }

        private static void OwnerContracts()
        {
            var f = new Fixture(); f.Live = false; f.Fails(701, 26); f.Fails(1084, 1);
            f = new Fixture(); f.Vm.LoverScriptProcess = new LovePlusLoverScriptProcessState(); f.Fails(603, 1); f.Fails(1083, 58, 0);
            f = new Fixture(); f.Flags.BitOwnerPresent = null; f.Fails(603, 1);
            f = new Fixture(); f.DatePresent = null; f.Fails(604, 1);
            f = new Fixture(); f.DatePresent = true; f.Hunger = null; f.Fails(604, 1);
            f = new Fixture(); f.Input.FoodManagerPresent = null; f.Fails(611, 0, 1);
            f = new Fixture(); f.Input.FoodChildPresent = null; f.Fails(612, 58);
            //Independent tables need no FoodDraw, Date, flag binding or Process.
            var cold = new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(null)) { RejectGenericPortableCommands = true };
            foreach (var sample in new[] { (603, new uint[] { 1 }, 1u), (605, new uint[] { 316 }, 1u),
                (611, new uint[] { 0, 1 }, 0u), (701, new uint[] { 26 }, 0u), (702, new uint[] { 2, 26 }, 1u),
                (1083, new uint[] { 58, uint.MaxValue }, 1u), (1084, new uint[] { uint.MaxValue }, 10u),
                (1179, new uint[] { uint.MaxValue }, 3u) })
                Need(cold.Start(Program(sample.Item1, sample.Item2)) == ScenarioRuntimeStatus.Completed &&
                    cold.ReturnValue == sample.Item3, "Cold default query borrowed an unrelated owner.");

            f = new Fixture(); f.Vm.BindScriptClock(new DateTime(2026, 10, 15));
            LovePlusSharedFlagCommands.Bind(f.Vm, f.Flags);
            var globals = new LovePlusScriptGlobalInputs();
            LovePlusFoodSelectionCommands.Bind(f.Vm, globals);
            f.State.ReseedRandom(123456789); Need(f.Query(603, 1) == 320, "Fresh actual root's absent Date was replaced by hunger0.");
            var dateOwner = new object();
            using (globals.ObserveDateCreated(dateOwner, () => 2))
            {
                f.State.ReseedRandom(123456789); Need(f.Query(603, 1) == 315, "Later Date creation was hidden by a captured presence bool.");
            }
            f.State.ReseedRandom(123456789); Need(f.Query(604, 1) == 320, "Date lease retirement retained old hunger.");
            globals.InvalidateDateOwner(); f.Fails(603, 1);
            var typed = new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(null))
            { RejectGenericPortableCommands = true, LoverScriptProcess = new LovePlusLoverScriptProcessState(1) };
            typed.BindScriptClock(new DateTime(2026, 10, 15));
            LovePlusSharedFlagCommands.Bind(typed, new LovePlusSharedFlagCommands.Inputs { ProcessPresent = true, Replay = 1 });
            Need(typed.Start(Program(702, new uint[] { 2, 26 })) == ScenarioRuntimeStatus.Completed && typed.ReturnValue == 222,
                "A real typed Process with sealed flags/clock was mistaken for an absent component.");
            Need(typed.Start(Program(603, new uint[] { 1 })) == ScenarioRuntimeStatus.Completed && typed.ReturnValue == 1,
                "Typed replay1 required unneeded Date/RNG observations before the original guard.");
            f = new Fixture(); f.Vm.BindScriptClock(new DateTime(2026, 10, 15));
            LovePlusSharedFlagCommands.Bind(f.Vm, f.Flags);
            LovePlusFoodSelectionCommands.Bind(f.Vm, new LovePlusScriptGlobalInputs());
            f.Vm.BindScriptClock(new DateTime(2026, 11, 15));
            f.Fails(701, 26);
        }

        private static void SetRandom(ScenarioGameState state, JToken words)
        {
            var snapshot = state.CaptureSnapshot(); snapshot.random_state_words = words.Values<uint>().ToArray();
            snapshot.random_state = snapshot.random_state_words[3]; state.RestoreSnapshot(snapshot);
        }
        private static JObject Read(string path)
        {
            var value = JObject.Parse(File.ReadAllText(path));
            Need((string)value["code_sha256"] == Hash, "Unverified original Food selection evidence: " + path); return value;
        }
        private static string Snapshot(ScenarioGameState state) => JsonConvert.SerializeObject(state.CaptureSnapshot());
        private static ScenarioObjectIr Program(int native, uint[] args)
        {
            var result = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = 0 };
            return new ScenarioObjectIr
            {
                entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock
                {
                    label = "main", operations = new[] { new ScenarioOperation
                    { op = "call_native", function_id = native, argument_count = args.Length, source_offsets = new[] { 0, 1 },
                        arguments = args.Select((value, index) => new ScenarioArgument { push_index = index,
                            value = new ScenarioExpression { kind = "constant", value = value } }).ToArray() } },
                    state_out = new ScenarioBlockState { accumulator = result, condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                    terminator = new ScenarioTerminator { op = "return", value = result }
                } }
            };
        }
        private static void Need(bool value, string message)
        { contracts++; if (!value) throw new InvalidOperationException(message); }
    }
}
