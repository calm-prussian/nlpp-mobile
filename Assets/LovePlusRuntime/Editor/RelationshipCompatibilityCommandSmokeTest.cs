using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class RelationshipCompatibilityCommandSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/relationship_compatibility_native.json"));
            Need((string)proof["schema"] == "loveplus-relationship-compatibility-native-v1" &&
                (string)proof["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c",
                "Original compatibility proof identity changed.");
            var cases = 0;
            foreach (var row in proof["cases"])
            {
                var state = new ScenarioGameState();
                state.BindRandomStream(new ScenarioRandomStream(71));
                foreach (var native in new uint[] { 289, 308, 309, 313, 314, 318, 325, 401 })
                foreach (var selector in new uint[] { 0, 1, 2, 3, 7, uint.MaxValue })
                    state.WriteNativeValue(LovePlusNativeStateKeys.NativeCommandValue(native, selector), 0xdeadbeef);
                var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var runtime = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true,
                    LoverScriptProcess = (bool)row["process_present"] ? new LovePlusLoverScriptProcessState((byte)row["replay"]) : null };
                Need(Execute(runtime, Call((int)row["native"], row["arguments"].Values<uint>().ToArray())) == (uint)row["result"],
                    "Retail relationship compatibility return differs: " + row);
                Need(JsonConvert.SerializeObject(state.CaptureSnapshot()) == before && runtime.RegisteredAsyncCommands.Count == 0,
                    "A retail compatibility command mutated KVS/RNG or registered a wait.");
                Need(commands.GetImplementationStatus((uint)row["native"]) == NativeCommandImplementationStatus.Verified,
                    "A retail compatibility command retained a portable implementation.");
                cases++;
            }
            Need(cases == 448, "Missing original compatibility matrix cases.");
            Debug.Log("LOVEPLUS_RELATIONSHIP_COMPATIBILITY_COMMAND_PASS original_cases=" + cases +
                " 289-313-314-318=arity/308-325=one/309-401=zero/strict/poisoned-KVS/no-game-RNG-wait; UI=existing device=0");
        }
        private static void Need(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
