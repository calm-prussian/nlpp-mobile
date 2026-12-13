using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class SpecialDayQueryCommandSmokeTest
    {
        private static int checks;
        public static void RunFromCommandLine()
        {
            checks = 0;
            var proof = JObject.Parse(File.ReadAllText("tools/data/special_day_queries_native.json"));
            Need((string)proof["schema"] == "loveplus-special-day-queries-native-v1" &&
                (string)proof["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c",
                "Original special-day evidence identity differs.");
            var cases = 0;
            foreach (var row in proof["cases"].Where(row => (int)row["native"] != 109))
            {
                var native = (int)row["native"];
                var state = PoisonState(); var before = Fingerprint(state);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true,
                    LoverScriptProcess = (bool)row["process_present"] ? new LovePlusLoverScriptProcessState((byte)row["replay"]) : null };
                var reads = 0;
                var now = native == 494 ? row["clock_input"].Value<DateTime>() : new DateTime(2026, 11, 14);
                vm.RealTimeClock = () => { reads++; return now; };
                vm.BindScriptClock(new DateTime(2010, 6, 1));
                Need(Execute(vm, Call(native, row["arguments"].Values<uint>().ToArray())) == (uint)row["result"],
                    "Special-day original opcode differs: " + row);
                Need(reads == (native == 494 ? 1 : 0), "Only494 must read RTC, once per command.");
                Need(Fingerprint(state) == before && vm.RegisteredAsyncCommands.Count == 0 &&
                    commands.GetImplementationStatus((uint)native) == NativeCommandImplementationStatus.Verified,
                    "Special-day query changed KVS/RNG/waits or retained portable behavior.");
                cases++;
            }
            Need(cases == 384, "Missing original317/388/494 matrix cases.");

            var clock = new DateTime(2026, 12, 31, 23, 59, 49, 500);
            var registry = LovePlusNativeCommands.CreateDefault(null);
            var runtime = new ScenarioRuntime(PoisonState(), registry) { RejectGenericPortableCommands = true };
            runtime.BindScriptClock(new DateTime(2001, 1, 1));
            using (var lplus = new LovePlusLplusScriptState(() => clock, () => null))
            {
                lplus.Configure(registry, runtime, _ => { });
                Need(Execute(runtime, Call(494)) == 10, "L+494 borrowed its frozen scene date.");
                clock = new DateTime(2026, 12, 31, 23, 59, 59, 999);
                Need(Execute(runtime, Call(494, uint.MaxValue)) == 0, "494 lost the last sub-second zero.");
                clock = new DateTime(2027, 1, 1);
                Need(Execute(runtime, Call(494)) == 31536000, "494 failed the live year rollover.");
            }
            //494 has no L+ or Process gate. Retiring that task does not turn
            //the global RTC query into an arity return or an owner exception.
            clock = new DateTime(2028, 1, 1);
            Need(Execute(runtime, Call(494, 1, 2)) == 31622400, "494 added a disposed-L+ gate or missed leap year.");
            foreach (var native in new uint[] { 109, 317, 388, 494 })
                Need(!LovePlusLoverEventArchiveQueries.Records(native), "Special-day query acquired an archive word.");
            Debug.Log("LOVEPLUS_SPECIAL_DAY_QUERY_COMMAND_PASS checks=" + checks + " original_cases=" + cases +
                " poisoned-KVS/strict/arity/fixed-zero/live-RTC/one-read/millisecond/year-rollover/leap-year/no-Process-or-replay-gate; pixels=0 device=0");
        }

        private static ScenarioGameState PoisonState()
        {
            var state = new ScenarioGameState();
            state.BindRandomStream(new ScenarioRandomStream(71));
            foreach (var native in new uint[] { 109, 317, 388, 494 })
            foreach (var selector in new uint[] { 0, 1, 2, 3, 7, 0xffff, uint.MaxValue })
                state.WriteNativeValue(LovePlusNativeStateKeys.NativeCommandValue(native, selector), 0xdeadbeef);
            return state;
        }
        private static string Fingerprint(ScenarioGameState state) => JsonConvert.SerializeObject(state.CaptureSnapshot());
        private static void Need(bool condition, string message)
        { checks++; if (!condition) throw new InvalidOperationException(message); }
    }
}
