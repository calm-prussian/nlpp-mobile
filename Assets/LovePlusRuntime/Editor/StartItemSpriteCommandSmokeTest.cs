using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Actual995 binding against locked A32 output; catalog/resource
    /// readiness is a declared component input, not natural UI qualification.</summary>
    public static class StartItemSpriteCommandSmokeTest
    {
        private static int checks, cases;
        public static void RunFromCommandLine()
        {
            checks = cases = 0;
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var bytes = File.ReadAllBytes(Path.Combine(root, "tools/data/start_item_sprite_native.json"));
            Need(Digest(bytes) == "db07557c968442caa69fbc224bd4e502f7c03f475a5cb3d1a16606b430874b32" &&
                Digest(File.ReadAllBytes(Path.Combine(root, "extracted/partition0/exefs/code.bin"))) ==
                "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c", "995 locked golden/code changed.");
            var fixture = JObject.Parse(System.Text.Encoding.UTF8.GetString(bytes));
            Need((string)fixture["schema"] == "loveplus-start-item-sprite-native-v1" && (string)fixture["code_sha256"] ==
                "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c", "995 original identity changed.");
            foreach (var row in fixture["cases"].Concat(fixture["archive_cases"]))
            {
                using var sprite = Fresh((int)row["initial_state"], (bool)row["giving"]);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var state = new ScenarioGameState(); state.BindRandomStream(new ScenarioRandomStream(995));
                var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
                var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true,
                    LoverScriptProcess = (bool)row["process_present"] ? new LovePlusLoverScriptProcessState((byte)row["replay"]) : null };
                var lookups = 0;
                if ((bool)row["process_present"] && (bool)row["sprite_present"])
                    LovePlusItemSpriteCommands.Configure(commands, vm, sprite, (category, item) =>
                    {
                        lookups++;
                        //Deliberately non-neutral legacy resolver:995 must
                        //override this hint and preserve the process's Giving.
                        return Request(category, item, !(bool)row["giving"]);
                    }, (byte)row["replay"]);
                var arguments = row["arguments"].Values<uint>().ToArray();
                Need(vm.Start(Program(995, arguments)) == ScenarioRuntimeStatus.Completed && vm.ReturnValue == (uint)row["result"] &&
                    vm.PendingTicket == null && vm.RegisteredAsyncCommands.Count == 0, "Actual995 changed ABI/wait semantics: " + vm.Error);
                Equal(sprite, row["after"], "opcode case" + cases);
                var rawCategory = arguments.Length >= 2 ? unchecked((byte)arguments.Last()) : (byte)5;
                var limit = rawCategory == 1 ? 36u : rawCategory == 2 ? 30u : rawCategory == 3 ? 60u : rawCategory == 4 ? 71u : rawCategory == 5 ? 0u : rawCategory == 6 ? 513u : 64u;
                var eligible = (bool)row["process_present"] && (bool)row["sprite_present"] && arguments.Length >= 2 && arguments[arguments.Length - 2] < limit;
                Need(lookups == (eligible ? 1 : 0), "995 converted/truncated an item before its full-u32 guard.");
                if (sprite.CurrentRequest != null)
                    Need(sprite.CurrentRequest.Category == (rawCategory <= 6 ? rawCategory : 0) && !sprite.CurrentRequest.Giving.HasValue,
                        "995 failed to use the original default metadata table or leaked a Giving hint.");
                Need(JsonConvert.SerializeObject(state.CaptureSnapshot()) == before, "995 wrote game state, inventory or RNG.");
                cases++;
            }
            foreach (var row in fixture["lifecycle"])
            {
                using var sprite = Fresh(1, (bool)row["giving"]);
                var commands = LovePlusNativeCommands.CreateDefault(null); var vm = new ScenarioRuntime(new ScenarioGameState(), commands);
                LovePlusItemSpriteCommands.Configure(commands, vm, sprite, (category, item) => Request(category, item, null), 1);
                foreach (var step in row["trace"])
                {
                    var op = (string)step["op"];
                    if (op == "request995") Need(vm.Start(Program(995, new uint[] { 26, 6 })) == ScenarioRuntimeStatus.Completed, "995 lifecycle request failed.");
                    else if (op == "close349") Need(vm.Start(Program(349, Array.Empty<uint>())) == ScenarioRuntimeStatus.Completed, "995 lifecycle349 failed.");
                    else sprite.Tick((long)step["snapshot"]["last_ns"]);
                    Equal(sprite, step["snapshot"], "995 lifecycle " + op);
                }
                Need(sprite.State == 1 && sprite.CurrentRequest == null, "995 timed/explicit close retained the item."); cases++;
            }
            Lifetime(); SameIcon();
            //The old351/352 generated native matrix and binding/business tests
            //must still pass after moving the Giving choice into the command.
            ItemSpriteSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_START_ITEM_SPRITE_COMMAND_PASS checks=" + checks + " cases=" + cases +
                " original497/archive6/lifecycle4; real995/default-absence/full-u32/last-byte/default-table/preserved-Giving/349/4s/same-icon/foreign-replaced-retired/no-state-RNG-wait; native351-352-regression=1 pixels=0 device=0");
        }

        private static void Lifetime()
        {
            var commands = LovePlusNativeCommands.CreateDefault(null); var state = new ScenarioGameState(); var vm = new ScenarioRuntime(state, commands);
            Need(vm.Start(Program(995, new uint[] { 26, 6 })) == ScenarioRuntimeStatus.Completed && vm.ReturnValue == 2, "An actually absent sprite did not retain arity.");
            using var sprite = Fresh(1, false);
            vm.ItemSpriteProcess = sprite;
            var unboundState = JsonConvert.SerializeObject(state.CaptureSnapshot());
            foreach (var arguments in new[] { Array.Empty<uint>(), new uint[] { uint.MaxValue } })
                Need(vm.Start(Program(995, arguments)) == ScenarioRuntimeStatus.Completed && vm.ReturnValue == arguments.Length &&
                    vm.PendingTicket == null && vm.RegisteredAsyncCommands.Count == 0 && sprite.CurrentRequest == null &&
                    sprite.ResourceGeneration == 0 && sprite.State == 1 && !sprite.Giving &&
                    JsonConvert.SerializeObject(state.CaptureSnapshot()) == unboundState,
                    "995 short arity consulted an existing unbound metadata/view owner or changed state.");
            Need(vm.Start(Program(995, new uint[] { 26, 6 })) == ScenarioRuntimeStatus.Faulted && vm.Error is NotSupportedException &&
                sprite.CurrentRequest == null && sprite.ResourceGeneration == 0,
                "An existing sprite without metadata binding was silently treated as absent.");
            LovePlusItemSpriteCommands.Configure(commands, vm, sprite, (category, item) => Request(category, item, null), 0);
            var foreign = new ScenarioRuntime(state, commands);
            Need(foreign.Start(Program(995, new uint[] { 26, 6 })) == ScenarioRuntimeStatus.Faulted, "995 accepted a foreign VM.");
            var generation = sprite.ResourceGeneration;
            Need(vm.Start(Program(995, new uint[] { 26, 6 })) == ScenarioRuntimeStatus.Completed, "Bound995 failed.");
            generation = sprite.ResourceGeneration;
            sprite.Dispose();
            Need(!sprite.CompleteItemResource(generation, true) && sprite.IsRetired, "A retired sprite accepted a resource callback.");
            Need(vm.Start(Program(995, Array.Empty<uint>())) == ScenarioRuntimeStatus.Faulted && vm.Error is ObjectDisposedException, "995 accepted a retired zero-argument callback.");
            using var fresh = Fresh(1, true);
            LovePlusItemSpriteCommands.Configure(commands, vm, fresh, (category, item) => Request(category, item, null), 2);
            Need(vm.Start(Program(995, new uint[] { 26, 6 })) == ScenarioRuntimeStatus.Completed && fresh.Giving && !fresh.IsRetired,
                "A fresh process could not replace a retired ItemSprite owner.");
            vm.ItemSpriteProcess = sprite;
            Need(vm.Start(Program(995, new uint[] { 26, 6 })) == ScenarioRuntimeStatus.Faulted, "995 accepted a replaced Process+108 binding.");
        }

        private static void SameIcon()
        {
            using var sprite = Fresh(8, true);
            var commands = LovePlusNativeCommands.CreateDefault(null); var vm = new ScenarioRuntime(new ScenarioGameState(), commands);
            var loads = 0; sprite.ResourceRequested += (_, __) => loads++;
            LovePlusItemSpriteCommands.Configure(commands, vm, sprite, (category, item) => Request(category, item, false), 1);
            Need(vm.Start(Program(995, new uint[] { 8, 6 })) == ScenarioRuntimeStatus.Completed, "First995 same-icon call failed.");
            Set(sprite, "State", 8); Set(sprite, "CurrentRequest", new LovePlusItemSpriteProcess.Request(6, 8, 0x140f0008, "original-name", null));
            var old = sprite.CurrentRequest; var generation = sprite.ResourceGeneration; var hold = sprite.HoldNanoseconds;
            Need(vm.Start(Program(995, new uint[] { 8, 3 })) == ScenarioRuntimeStatus.Completed && ReferenceEquals(old, sprite.CurrentRequest) &&
                sprite.CurrentRequest.Name == "original-name" && sprite.State == 4 && sprite.Giving && sprite.ResourceGeneration == generation &&
                sprite.HoldNanoseconds == hold && loads == 1, "995 same-icon request changed cached metadata, direction, resource or hold.");
        }

        private static LovePlusItemSpriteProcess Fresh(int state, bool giving)
        {
            var sprite = new LovePlusItemSpriteProcess(); sprite.Initialize(0, 0);
            sprite.SetBaseResourcesReady(true); sprite.SetGeometryReady(true);
            sprite.ResourceRequested += (_, generation) => sprite.CompleteItemResource(generation, true);
            Set(sprite, "State", state); Set(sprite, "Giving", giving); return sprite;
        }
        private static LovePlusItemSpriteProcess.Request Request(byte category, short item, bool? giving) =>
            new LovePlusItemSpriteProcess.Request(category, item, 0x140f0000u + (ushort)item, "fixture-item-" + item, giving);
        private static void Equal(LovePlusItemSpriteProcess sprite, JToken original, string label)
        {
            Need(sprite.State == (int)original["state"] && sprite.Giving == ((int)original["give"] != 0) && sprite.CloseRequested == ((int)original["close"] != 0), label + " state/Giving/close");
            //Original+95 retains stale bytes after the icon is released. The
            //portable model exposes only its active Request; no name remains
            //observable through that API when the original icon is zero.
            Need((sprite.CurrentRequest?.Icon ?? 0) == (uint)original["icon"] &&
                ((uint)original["icon"] == 0 || sprite.CurrentRequest.Name == (string)original["name"]), label + " active icon/name");
            Need(sprite.Screen == (byte)original["screen"] && sprite.RequestedScreen == (byte)original["requested_screen"] &&
                sprite.HoldNanoseconds == (long)original["hold_ns"] && sprite.LastNanoseconds == (long)original["last_ns"], label + " screen/clocks");
            Need(Bits(sprite.Position) == Bits((float)original["y"]) && Bits(sprite.Alpha) == Bits((float)original["alpha"]) && Bits(sprite.Fade) == Bits((float)original["fade"]), label + " original float bits");
        }
        private static uint Bits(float value) => BitConverter.ToUInt32(BitConverter.GetBytes(value), 0);
        private static string Digest(byte[] value) { using var sha = SHA256.Create(); return string.Concat(sha.ComputeHash(value).Select(part => part.ToString("x2"))); }
        private static void Set(object value, string name, object data) => value.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance).SetValue(value, data);
        public static ScenarioObjectIr Program(uint native, uint[] arguments)
        {
            var result = new ScenarioExpression { kind = "operation_result", source_offset = 1 };
            return new ScenarioObjectIr
            {
                entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock { label = "main", operations = new[] { new ScenarioOperation
                { op = "call_native", function_id = native, argument_count = arguments.Length, source_offsets = new[] { 1 },
                    arguments = arguments.Select((value, index) => new ScenarioArgument { push_index = index, value = new ScenarioExpression { kind = "constant", value = value } }).ToArray() } },
                    state_out = new ScenarioBlockState { accumulator = result, condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                    terminator = new ScenarioTerminator { op = "return", value = result } } }
            };
        }
        private static void Need(bool value, string message) { checks++; if (!value) throw new InvalidOperationException(message); }
    }
}
