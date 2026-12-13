using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class FashionSeasonCommandSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var proof = JObject.Parse(File.ReadAllText("build/fashion-cinema-completion-20261113/season-native.json"));
            Need((string)proof["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c",
                "Wrong original seasonal fashion input.");
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var checks = 0;
            foreach (var row in proof["cases"])
            {
                var state = new ScenarioGameState();
                var native = (int)row["native"];
                state.WriteNativeValue((uint)native, 99);
                if (native == 489) state.WriteU8Flag(LovePlusFashionSeasonCommands.HalloweenChoiceFlag, (uint)row["choice"]);
                var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
                var runtime = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
                LovePlusFashionSeasonCommands.Bind(runtime, new LovePlusFashionSeasonCommands.Inputs
                {
                    ProcessPresent = (bool)row["process"],
                    ByteFlagsPresent = native == 489 && (bool)row["byteOwner"],
                    Month = () => native == 1178 ? (sbyte?)unchecked((sbyte)(byte)row["monthRaw"]) : null
                });
                Need(Execute(runtime, Call(native, row["arguments"].Values<uint>().ToArray())) == (uint)row["result"],
                    "Seasonal fashion differs from original opcode: " + row);
                Need(JsonConvert.SerializeObject(state.CaptureSnapshot()) == before,
                    "Fashion query/retail no-op wrote a generic key, save state or RNG.");
                checks += 2;
            }

            // Use the real existing native78 producer, including the118 script's
            // three saved choices; query again after a normal state round trip.
            var live = true;
            var game = new ScenarioGameState();
            var vm = new ScenarioRuntime(game, commands) { RejectGenericPortableCommands = true };
            LovePlusFashionSeasonCommands.Bind(vm, new LovePlusFashionSeasonCommands.Inputs
            {
                Month = () => 12,
                Validate = () => { if (!live) throw new InvalidOperationException("retired fashion season test owner"); }
            });
            for (uint choice = 0; choice < 3; choice++)
            {
                Execute(vm, Call(78, choice, LovePlusFashionSeasonCommands.HalloweenChoiceFlag));
                for (uint girl = 0; girl < 3; girl++)
                    Need(Execute(vm, Call(489, girl)) == proof["halloween"][checked((int)(choice * 3 + girl))].Value<uint>(),
                        "Actual native78 ->489 producer/query chain differs.");
                checks += 3;
            }
            var restored = new ScenarioGameState(); restored.RestoreSnapshot(game.CaptureSnapshot());
            var restoredVm = new ScenarioRuntime(restored, commands);
            LovePlusFashionSeasonCommands.Bind(restoredVm, new LovePlusFashionSeasonCommands.Inputs());
            Need(Execute(restoredVm, Call(489, 2)) == 625, "Saved Halloween choice did not survive restoration.");
            Need(Execute(vm, Call(1178)) == 1, "1178 ignored its actual Process month.");
            live = false;
            var retired = false;
            try { Execute(vm, Call(489, 0)); } catch (InvalidOperationException) { retired = true; }
            Need(retired, "Retired seasonal fashion owner remained callable.");
            var unbound = new ScenarioRuntime(new ScenarioGameState(), commands);
            Need(Execute(unbound, Call(489, 0)) == 1 && Execute(unbound, Call(1178)) == 0,
                "An absent Process invented seasonal fashion state.");
            var unknown = new ScenarioRuntime(new ScenarioGameState(), commands);
            LovePlusFashionSeasonCommands.Bind(unknown, new LovePlusFashionSeasonCommands.Inputs());
            var refusedUnknown = false;
            try { Execute(unknown, Call(1178)); }
            catch (InvalidOperationException error) when (error.InnerException is NotSupportedException) { refusedUnknown = true; }
            Need(refusedUnknown, "A present Process borrowed an invented month.");
            Debug.Log("LOVEPLUS_FASHION_SEASON_PASS checks=" + (checks + 5) +
                " original2272; real78->489/save; signed-month ABI; no-op492; no UI; device=0");
        }
        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
