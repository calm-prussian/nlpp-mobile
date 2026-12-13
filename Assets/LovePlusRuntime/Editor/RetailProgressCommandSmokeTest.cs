using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class RetailProgressCommandSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/retail_progress_commands_native.json"));
            Need((string)proof["schema"] == "loveplus-retail-progress-commands-native-v1" &&
                (string)proof["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c",
                "The original retail progress evidence differs.");
            var count = 0;
            foreach (var row in proof["cases"])
            {
                var state = PoisonState(); var before = Fingerprint(state);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true,
                    LoverScriptProcess = (bool)row["process_present"] ? new LovePlusLoverScriptProcessState((byte)row["replay"]) : null };
                var native = (int)row["native"];
                Need(Execute(vm, Call(native, row["arguments"].Values<uint>().ToArray())) == (uint)row["result"],
                    "Retail progress opcode differs: " + row);
                Need(Fingerprint(state) == before && vm.RegisteredAsyncCommands.Count == 0 &&
                    commands.GetImplementationStatus((uint)native) == NativeCommandImplementationStatus.Verified,
                    "Retail progress command retained generic state, RNG, wait or portable behavior.");
                count++;
            }
            foreach (var replay in new byte[] { 0, 1, 2, 255 })
            foreach (var contextReplay in new[] { false, true })
            {
                var state = PoisonState(); var commands = LovePlusNativeCommands.CreateDefault(null);
                var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
                var date = new LovePlusLoverDateScriptState(contextReplay);
                using (var stage = new LovePlusLoverDateStageContext(date,
                    LovePlusLoverDateEntryContext.FromArchive(0, 201, new DateTime(2026, 11, 13, 12, 0, 0), 12, 0)))
                {
                    stage.Bind(vm); stage.BindProcess(commands, new LovePlusLoverScriptProcessState(replay));
                    var before = Fingerprint(state);
                    foreach (var native in new[] { 403, 404, 405, 488 })
                        Need(Execute(vm, Call(native, uint.MaxValue, 3)) == (native == 403 || native == 488 ? 2u : 0u),
                            "Date/Process modes added an owner gate to an unconditional retail command.");
                    Need(Fingerprint(state) == before, "Retail progress queries changed actual Date state.");
                }
            }
            Debug.Log("LOVEPLUS_RETAIL_PROGRESS_COMMAND_PASS original_cases=" + count +
                " poisoned-KVS/arguments/arity/fixed-zero/strict/Process-Date-mode-independent/no-state-RNG-wait; UI=none device=0");
        }

        private static ScenarioGameState PoisonState()
        {
            var state = new ScenarioGameState();
            state.WriteBitFlag(0x04000001, 1); state.WriteU8Flag(0x04000002, 17);
            foreach (var native in new uint[] { 403, 404, 405, 488 })
            foreach (var selector in new uint[] { 0, 1, 2, 3, 7, 0xffff, 0xffffffff })
                state.WriteNativeValue(LovePlusNativeStateKeys.NativeCommandValue(native, selector), 0xdeadbeef);
            return state;
        }
        private static string Fingerprint(ScenarioGameState state) => JsonConvert.SerializeObject(state.CaptureSnapshot());
        private static void Need(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
