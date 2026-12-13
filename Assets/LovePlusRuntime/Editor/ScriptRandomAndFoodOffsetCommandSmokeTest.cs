using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class ScriptRandomAndFoodOffsetCommandSmokeTest
    {
        private static int checks, cases;
        public static void RunFromCommandLine()
        {
            checks = cases = 0;
            var randomBytes = File.ReadAllBytes("tools/data/script_random_native.json");
            var foodBytes = File.ReadAllBytes("tools/data/food_table_offset_native.json");
            Need(Digest(randomBytes) == "c904f262a8531c459fafb64e15f269c014912f31dd1487bf7ea9c7d4393f1790" &&
                Digest(foodBytes) == "28687c838dceb83648e394b5b72d95d5b7d2e3ab6b1b878d16213cadefa4d22e" &&
                Digest(File.ReadAllBytes("extracted/partition0/exefs/code.bin")) == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c",
                "Locked657/82/1080 fixture or original code changed.");
            var random = JObject.Parse(System.Text.Encoding.UTF8.GetString(randomBytes));
            var food = JObject.Parse(System.Text.Encoding.UTF8.GetString(foodBytes));
            foreach (var proof in new[] { random, food }) Need((string)proof["code_sha256"] ==
                "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c", "Native code identity differs.");
            Need((string)random["schema"] == "loveplus-script-random-native-v1" &&
                (string)food["schema"] == "loveplus-food-table-offset-native-v1", "Native fixture schema differs.");
            foreach (var row in random["cases"].Concat(random["consumption"])) RandomCase(row);
            Lifetime(); Archive(random);
            foreach (var row in food["cases"]) FoodCase(row);
            FoodAbi(food); NativeOn(food); NativeOff(); SharedFoodDraw(); FoodLifetime();
            Debug.Log("LOVEPLUS_SCRIPT_RANDOM_FOOD_OFFSET_PASS checks=" + checks + " cases=" + cases +
                " original657-82/full-u32/signed-bound/shared-RNG/archive/root-admission/nested/resume/typed-Process; original1080/Scene83/cache/TRS/model-load/retirement; graphics=separate-food-suite natural_qualification=0 device=0");
        }
        private static void RandomCase(JToken row)
        {
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var state = new ScenarioGameState(); state.BindRandomStream(new ScenarioRandomStream(17));
            var process = new LovePlusLoverScriptProcessState((byte)row["replay"]);
            var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true, LoverScriptProcess = process };
            var input = new LovePlusScriptRandomCommands.Inputs(); LovePlusScriptRandomCommands.Bind(vm, input);
            var native = (int)row["native"]; var initial = native == 657 ? (uint)row["before"] : (uint)row["override"];
            var before = Gameplay(state);
            vm.OperationExecuting += operation => { if (operation.source_offsets[0] == 20) input.ProcessPresent = (bool)row["process_present"]; };
            Need(vm.Start(Program(Call(657, 10, initial), Call(native, 20, row["arguments"].Values<uint>().ToArray()))) == ScenarioRuntimeStatus.Completed &&
                vm.ReturnValue == (uint)row["result"], "Actual657/82 differs: " + row + " " + vm.Error);
            Need(LovePlusScriptRandomCommands.ReadOverride(vm) == (native == 657 ? (uint)row["after"] : initial), "Wrong Process+2a0 field.");
            Need(state.CaptureRandomState().SequenceEqual(row["rng_after"].Values<uint>()), "Original bounded RNG words/consumption differ.");
            Need(Gameplay(state) == before && vm.PendingTicket == null && vm.RegisteredAsyncCommands.Count == 0, "Random command wrote gameplay/wait state.");
            cases++;
        }
        private static void Lifetime()
        {
            const ulong childToken = 0x1403840000110000UL;
            var state = new ScenarioGameState(); state.BindRandomStream(new ScenarioRandomStream(17));
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var seen = new List<uint>();
            commands.Register(65001, c => { seen.Add(LovePlusScriptRandomCommands.ReadOverride(c.Runtime)); return ScenarioCommandResult.Completed(); });
            commands.Register(65002, _ => ScenarioCommandResult.CallingScript(childToken));
            var child = Program(Call(65001, 100), Call(657, 110, 0xfffffffe), Call(82, 120, 7));
            child.index = 1; child.route = new ScenarioDispatchRoute { dispatch_route_high = (uint)(childToken >> 32), dispatch_route_low = 0x110000 };
            var process = new LovePlusLoverScriptProcessState();
            var vm = new ScenarioRuntime(state, commands, scriptResolver: new ScenarioScriptCatalog().Add(child)) { LoverScriptProcess = process };
            var starts = 0; vm.ExecutionStarted += (_, __, ___) => starts++;
            Need(vm.Start(Program(Call(657, 10, 3), Call(65002, 20), Call(65001, 30), Call(82, 40, 7))) == ScenarioRuntimeStatus.Completed &&
                vm.ReturnValue == 2 && seen.SequenceEqual(new uint[] { 3, 0xfffffffe }) && starts == 1,
                "Nested CALL/RETURN cleared/separated the actual override: " + vm.Error);
            var other = new ScenarioRuntime(state, commands) { LoverScriptProcess = process };
            Need(LovePlusScriptRandomCommands.ReadOverride(other) == 0xfffffffe, "Two VMs borrowing one actual Process split+2a0.");
            var rejected = false;
            try { other.Start(Program(Call(82, 10, 7)), entrySelector: 99); } catch (Exception) { rejected = true; }
            Need(rejected && LovePlusScriptRandomCommands.ReadOverride(vm) == 0xfffffffe, "Rejected root reset the shared override.");
            Need(other.Start(Program(Call(82, 10, 7))) == ScenarioRuntimeStatus.Completed && LovePlusScriptRandomCommands.ReadOverride(vm) == uint.MaxValue,
                "An admitted root failed to clear the shared override.");
            var ticket = new ScenarioAsyncTicket(ScenarioTicketKind.Timer, 1);
            commands.Register(65000, _ => ScenarioCommandResult.Suspended(ticket));
            Need(vm.Start(Program(Call(657, 10, 3), Call(65000, 20), Call(82, 30, 7))) == ScenarioRuntimeStatus.Suspended,
                "Lifetime terminal did not suspend.");
            rejected = false;
            try { vm.Start(Program(Call(82, 0, 7))); } catch (InvalidOperationException) { rejected = true; }
            Need(rejected && LovePlusScriptRandomCommands.ReadOverride(vm) == 3, "Active root rejection cleared+2a0.");
            Need(vm.Resume(ticket) == ScenarioRuntimeStatus.Completed && vm.ReturnValue == 3, "Resume reset the override.");
            var input = new LovePlusScriptRandomCommands.Inputs { Validate = () => throw new InvalidOperationException("Retired host") };
            LovePlusScriptRandomCommands.Bind(vm, input);
            Need(vm.Start(Program(Call(657, 0))) == ScenarioRuntimeStatus.Completed, "Short657 consulted its retired effect owner.");
            Need(vm.Start(Program(Call(82, 0, 7))) == ScenarioRuntimeStatus.Faulted, "Retired random owner remained usable.");
            cases++;
        }
        private static void Archive(JObject original)
        {
            foreach (var forced in new uint[] { uint.MaxValue, 3 })
            {
                var stream = new ScenarioRandomStream(17); var source = new ScenarioGameState(); source.BindRandomStream(stream);
                var progression = new LovePlusProgressionState();
                progression.LoverMode.CompleteConfession(0, progression.Relationship(0), progression.Calendar.OriginalDate);
                progression.OpeningProfile.SetRoomStyle(0);
                for (var axis = 0; axis < 4; axis++) new LovePlusPlayerAbilityState(source).Set(axis, 20 + axis);
                var profile = LovePlusPlayerProfile.CreateDefault(); var clock = new DateTime(2026, 11, 14, 12, 0, 0);
                var archive = LovePlusLoverDateArchive.CreateNew(); var root = archive.BeginRecord();
                var writer = new LovePlusLoverEventArchiveWriter(archive); writer.Start(0x1403840000100000UL, 2, 17); writer.RecordQuery(82, 0x9876beef);
                var entry = LovePlusLoverArchiveSummaryState.CreateCaptured(LovePlusLoverArchiveSummaryState.EncodeClock(clock),
                    LovePlusLoverArchiveSummaryState.EncodeClock(clock), 10, root, 0x02000000,
                    LovePlusLoverDiaryContextSnapshot.Capture(profile, progression, source));
                var before = Gameplay(source); var sourceArchive = JsonConvert.SerializeObject(archive.CaptureSnapshot());
                using var context = LovePlusLoverDiaryReplayContext.Apply(entry, source, progression, profile);
                using var reader = new LovePlusLoverDateArchiveReader(archive); Need(reader.Select(root, 0), "Archive82 root selection failed.");
                using var session = new LovePlusLoverEventReplaySession(context, reader, 2, processRandom: stream);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                commands.Register(33, c => ScenarioCommandResult.Completed((uint)c.Arguments.Count), replace: true);
                commands.Register(181, c => ScenarioCommandResult.Completed((uint)c.Arguments.Count), replace: true);
                var vm = new ScenarioRuntime(session.State, commands); session.Bind(commands, vm, (_, __) => { }, _ => { });
                Need(vm.Start(Program(Call(657, 10, forced), Call(82, 20, 7))) == ScenarioRuntimeStatus.Completed && vm.ReturnValue == 0x9876beef &&
                    !reader.HasReadableWord, "Ordinary82 did not run the real raw command before archive replacement: " + vm.Error);
                var native = original["archive_cases"].Single(row => (byte)row["replay"] == 1 && (int)row["prefetch"] == 0 && (uint)row["override"] == forced);
                Need(source.CaptureRandomState().SequenceEqual(native["rng_after"].Values<uint>()) &&
                    source.CaptureRandomState().SequenceEqual(session.State.CaptureRandomState()), "Archive82 cloned or skipped the actual shared RNG.");
                session.Complete(vm);
                Need(Gameplay(source) == before && JsonConvert.SerializeObject(archive.CaptureSnapshot()) == sourceArchive, "Replay82 wrote source gameplay/archive.");
                cases++;
            }
        }
        private static void FoodCase(JToken row)
        {
            using var manager = FreshFood();
            manager.ReceiveTableOffsetGirl(2); manager.SetFoodsetTransform(12, 19, 23, 30 / Degrees, 40 / Degrees, 50 / Degrees);
            var scene = new LovePlusFoodTableOffsetCommands.Scene(); scene.ObserveFoodDraw(manager); var broadcasts = new List<uint>();
            scene.CurrentGirlPublished += broadcasts.Add;
            var commands = LovePlusNativeCommands.CreateDefault(null); var state = new ScenarioGameState(); var before = Gameplay(state); var rng = state.CaptureRandomState();
            var vm = new ScenarioRuntime(state, commands) { LoverScriptProcess = new LovePlusLoverScriptProcessState((byte)row["replay"]) };
            LovePlusFoodTableOffsetCommands.Bind(vm, new LovePlusFoodTableOffsetCommands.Inputs
            {
                ProcessPresent = (bool)row["process_present"], FoodDraw = () => scene.FoodDraw,
                CurrentGirl = () => (int)row["hidden"] == 0 && (int)row["relationship_mode"] == 2 ? (uint)row["girl"] : uint.MaxValue,
                PublishCurrentGirl = scene.PublishCurrentGirl
            });
            Need(vm.Start(Program(Call(1080, 10, row["arguments"].Values<uint>().ToArray()))) == ScenarioRuntimeStatus.Completed && vm.ReturnValue == (uint)row["result"], "1080 ABI differs: " + row);
            var expected = row["transform"].Values<float>().ToArray();
            Need(manager.FoodsetPosition.Zip(expected.Take(3), Near).All(v => v) && manager.FoodsetRotation.Zip(expected.Skip(3).Take(3), Near).All(v => v) &&
                Near(manager.TableOffsetY, (float)row["cached_offset"]), "1080 current TRS or retained9e0 differs: " + row);
            var publish = (bool)row["process_present"] && (uint)row["argument"] == 0;
            Need(broadcasts.Count == (publish ? 1 : 0) && (broadcasts.Count == 0 || broadcasts[0] ==
                ((int)row["hidden"] == 0 && (int)row["relationship_mode"] == 2 ? (uint)row["girl"] : uint.MaxValue)), "Scene83 was skipped or synthesized for a nonzero1080.");
            Need(Gameplay(state) == before && rng.SequenceEqual(state.CaptureRandomState()) && vm.PendingTicket == null && vm.RegisteredAsyncCommands.Count == 0,
                "1080 changed gameplay/RNG/wait registration."); cases++;
        }
        private static void FoodAbi(JObject proof)
        {
            foreach (var row in proof["abi"])
            {
                using var manager = FreshFood(); var scene = new LovePlusFoodTableOffsetCommands.Scene(); scene.ObserveFoodDraw(manager);
                var publishes = 0; scene.CurrentGirlPublished += _ => publishes++;
                var commands = LovePlusNativeCommands.CreateDefault(null); var vm = new ScenarioRuntime(new ScenarioGameState(), commands);
                LovePlusFoodTableOffsetCommands.Bind(vm, new LovePlusFoodTableOffsetCommands.Inputs
                { ProcessPresent = (bool)row["process_present"], FoodDraw = () => (bool)row["food_present"] ? manager : null,
                    CurrentGirl = () => uint.MaxValue, PublishCurrentGirl = scene.PublishCurrentGirl });
                Need(vm.Start(Program(Call(1080, 0, row["arguments"].Values<uint>().ToArray()))) == ScenarioRuntimeStatus.Completed &&
                    vm.ReturnValue == (uint)row["result"] && publishes == row["messages"].Count(m => (uint)m["words"][1] == 0x83),
                    "1080 original arity/global-absence/u32 boundary differs: " + row);
                cases++;
            }
        }
        private static void NativeOn(JObject proof)
        {
            foreach (var row in proof["on_cases"])
            {
                using var manager = FreshFood(); manager.ReceiveTableOffsetGirl(2); manager.SetFoodsetTransform(12, 19, 23, 30 / Degrees, 40 / Degrees, 50 / Degrees);
                var scene = new LovePlusFoodTableOffsetCommands.Scene(); scene.ObserveFoodDraw(manager); var broadcasts = 0;
                scene.CurrentGirlPublished += _ => broadcasts++;
                var commands = LovePlusNativeCommands.CreateDefault(null); var state = new ScenarioGameState(); var before = state.CaptureRandomState();
                var vm = new ScenarioRuntime(state, commands) { LoverScriptProcess = new LovePlusLoverScriptProcessState((byte)row["replay"]) };
                LovePlusFoodTableOffsetCommands.Configure(commands, vm, new LovePlusFoodTableOffsetCommands.Inputs
                { ProcessPresent = (bool)row["process_present"], FoodDraw = () => scene.FoodDraw, CurrentGirl = () => uint.MaxValue, PublishCurrentGirl = scene.PublishCurrentGirl });
                Need(vm.Start(Program(Call(33, 0, row["arguments"].Values<uint>().ToArray()))) == ScenarioRuntimeStatus.Completed &&
                    vm.ReturnValue == (uint)row["result"] && broadcasts == row["messages"].Count() && manager.TableOffsetY == (float)row["cached_offset"] &&
                    state.CaptureRandomState().SequenceEqual(before), "Original3D33 did not produce its raw Scene83/arity/cache: " + row + " " + vm.Error);
                cases++;
            }
        }
        private static void SharedFoodDraw()
        {
            using var bank = new LovePlusLoverRecipeMenuBank();
            LovePlusLoverFoodManagerState Manager() => new LovePlusLoverFoodManagerState(null, 0,
                m => m.CompleteInitialLoad(m.PendingTicket), m => m.CompleteFoodsetPresentation(m.PendingTicket), () => { }, recipeMenuBank: bank);
            var commands = LovePlusNativeCommands.CreateDefault(null); var state = new ScenarioGameState();
            var vm = new ScenarioRuntime(state, commands) { LoverScriptProcess = new LovePlusLoverScriptProcessState() };
            var scene = new LovePlusFoodTableOffsetCommands.Scene();
            LovePlusFoodTableOffsetCommands.Configure(commands, vm, new LovePlusFoodTableOffsetCommands.Inputs
            { FoodDraw = () => scene.FoodDraw, CurrentGirl = () => 2, PublishCurrentGirl = scene.PublishCurrentGirl });
            using (var first = Manager())
            {
                scene.ObserveFoodDraw(first);
                Need(!first.ObservedTableOffsetY.HasValue, "An unobserved inherited FoodDraw fabricated constructor zero.");
                Need(vm.Start(Program(Call(1080, 0, 1))) == ScenarioRuntimeStatus.Completed && !first.ObservedTableOffsetY.HasValue,
                    "1080(nonzero) filled an unknown inherited9e0.");
                Need(vm.Start(Program(Call(33, 0, 1))) == ScenarioRuntimeStatus.Completed && first.TableOffsetY == -3.5f,
                    "Actual33 did not produce the shared bank cache before a model existed.");
                first.BeginInitialize(); first.BeginFoodset(316); first.ReleaseProcessPresentation();
                Need(first.TableOffsetY == -3.5f, "Model release cleared the original FoodDraw cache.");
            }
            using (var second = Manager())
            {
                scene.ObserveFoodDraw(second); second.BeginInitialize(); second.BeginFoodset(316);
                Need(second.TableOffsetY == -3.5f && second.FoodsetPosition[1] == -3.5f,
                    "Replacing a transaction manager reset the retained Date/Scheduled/ordinary FoodDraw bank.");
                Need(vm.Start(Program(Call(1080, 0, 1))) == ScenarioRuntimeStatus.Completed && second.TableOffsetY == -3.5f && second.FoodsetPosition[1] == 0,
                    "Temporary ignore erased the shared cache.");
                Need(vm.Start(Program(Call(33, 0, 2))) == ScenarioRuntimeStatus.Completed && second.TableOffsetY == 4,
                    "A second real character publication did not update the same shared FoodDraw.");
                bank.Invalidate(); Need(!second.ObservedTableOffsetY.HasValue, "Unproved Home transition invented a known FoodDraw height.");
                Need(vm.Start(Program(Call(1080, 0, 0))) == ScenarioRuntimeStatus.Completed && second.TableOffsetY == 4,
                    "Real Scene83 could not re-observe the invalidated global.");
            }
            cases++;
        }

        private static void NativeOff()
        {
            using var manager = FreshFood();
            var scene = new LovePlusFoodTableOffsetCommands.Scene();
            scene.ObserveFoodDraw(manager);
            var recipients = new List<uint>();
            scene.CurrentGirlPublished += recipients.Add;
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var process = new LovePlusLoverScriptProcessState();
            var vm = new ScenarioRuntime(new ScenarioGameState(), commands) { LoverScriptProcess = process };
            LovePlusFoodTableOffsetCommands.Configure(commands, vm, new LovePlusFoodTableOffsetCommands.Inputs
            { FoodDraw = () => scene.FoodDraw, CurrentGirl = () => 2, PublishCurrentGirl = scene.PublishCurrentGirl });
            foreach (var arguments in new[] { Array.Empty<uint>(), new[] { 1u, 2u, uint.MaxValue } })
            {
                Need(vm.Start(Program(Call(33, 0, 2), Call(34, 1, arguments))) == ScenarioRuntimeStatus.Completed &&
                    vm.ReturnValue == arguments.Length && process.StudioGirl == uint.MaxValue &&
                    process.LipSyncMode == 1 && manager.TableOffsetY == 0 &&
                    vm.RegisteredAsyncCommands.Count == 0 &&
                    recipients.SequenceEqual(new[] { 2u, uint.MaxValue }), "Native34 did not retire the actual Studio girl and publish Scene83.");
                recipients.Clear();
                cases++;
            }
        }
        private static void FoodLifetime()
        {
            using var manager = new LovePlusLoverFoodManagerState(null, 0, m => m.CompleteInitialLoad(m.PendingTicket),
                m => m.CompleteFoodsetPresentation(m.PendingTicket), () => { });
            manager.ReceiveTableOffsetGirl(1);
            Need(manager.TableOffsetY == -3.5f && manager.FoodsetPosition.All(v => v == 0), "Scene83 fabricated a nonexistent food model.");
            manager.BeginInitialize(); manager.BeginFoodset(316);
            Need(manager.FoodsetPosition[1] == -3.5f, "Original state8 did not apply the retained offset to a newly loaded model.");
            manager.SetFoodsetTableY(0); Need(manager.TableOffsetY == -3.5f && manager.FoodsetPosition[1] == 0, "1080(nonzero) erased9e0.");
            manager.ReleaseProcessPresentation(); manager.BeginInitialize(); manager.BeginFoodset(316);
            Need(manager.FoodsetPosition[1] == -3.5f, "Model teardown erased the actual FoodDraw cache.");
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var vm = new ScenarioRuntime(new ScenarioGameState(), commands) { LoverScriptProcess = new LovePlusLoverScriptProcessState() };
            var current = true; var scene = new LovePlusFoodTableOffsetCommands.Scene(); scene.ObserveFoodDraw(manager);
            LovePlusFoodTableOffsetCommands.Bind(vm, new LovePlusFoodTableOffsetCommands.Inputs { FoodDraw = () => scene.FoodDraw, CurrentGirl = () => 2,
                PublishCurrentGirl = scene.PublishCurrentGirl, Validate = () => { if (!current) throw new InvalidOperationException("Retired Scene83"); } });
            current = false;
            Need(vm.Start(Program(Call(1080, 0, 1, 2))) == ScenarioRuntimeStatus.Completed, "Wrong1080 arity consulted retired owners.");
            Need(vm.Start(Program(Call(1080, 0, 0))) == ScenarioRuntimeStatus.Faulted && manager.TableOffsetY == -3.5f, "Old VM revived Scene83.");
            var count = 0; var emptyScene = new LovePlusFoodTableOffsetCommands.Scene(); emptyScene.CurrentGirlPublished += _ => count++;
            LovePlusFoodTableOffsetCommands.Bind(vm, new LovePlusFoodTableOffsetCommands.Inputs { FoodDraw = () => null, CurrentGirl = () => 2, PublishCurrentGirl = emptyScene.PublishCurrentGirl });
            Need(vm.Start(Program(Call(1080, 0, 0))) == ScenarioRuntimeStatus.Completed && count == 1, "Missing FoodDraw suppressed the real Scene83 broadcast.");
            Need(vm.Start(Program(Call(1080, 0, uint.MaxValue))) == ScenarioRuntimeStatus.Completed && count == 1, "Nonzero1080 synthesized Scene83.");
            cases++;
        }
        private const float Degrees = .01745329238474369f;
        private static bool Near(float a, float b) => Math.Abs(a - b) < .0001f;
        public static LovePlusLoverFoodManagerState FreshFood(uint girl = 0)
        {
            var manager = new LovePlusLoverFoodManagerState(null, girl, m => m.CompleteInitialLoad(m.PendingTicket),
                m => m.CompleteFoodsetPresentation(m.PendingTicket), () => { });
            manager.BeginInitialize(); manager.BeginFoodset(316); return manager;
        }
        private static string Gameplay(ScenarioGameState state)
        {
            var json = JObject.FromObject(state.CaptureSnapshot()); json.Remove("random_state"); json.Remove("random_state_words"); return json.ToString(Formatting.None);
        }
        public static ScenarioOperation Call(int id, int offset, params uint[] args) => new()
        {
            op = "call_native", function_id = id, argument_count = args.Length, source_offsets = new[] { offset },
            arguments = args.Select((v, i) => new ScenarioArgument { push_index = i, value = new ScenarioExpression { kind = "constant", value = v } }).ToArray()
        };
        public static ScenarioObjectIr Program(params ScenarioOperation[] operations)
        {
            var result = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = operations.Last().source_offsets[0] };
            return new ScenarioObjectIr { route = new ScenarioDispatchRoute { dispatch_route_high = 0x14038400, dispatch_route_low = 0x100000 },
                entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock { label = "main", operations = operations,
                    state_out = new ScenarioBlockState { accumulator = result, condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                    terminator = new ScenarioTerminator { op = "return", value = result } } } };
        }
        private static string Digest(byte[] bytes)
        { using var sha = SHA256.Create(); return string.Concat(sha.ComputeHash(bytes).Select(value => value.ToString("x2"))); }
        private static void Need(bool value, string message) { checks++; if (!value) throw new InvalidOperationException(message); }
    }
}
