using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class TravelPreparationCommandSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var proof = JObject.Parse(File.ReadAllText("build/travel-command-completion-20261112/preparation-native.json"));
            Need((string)proof["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c",
                "Wrong original travel command proof.");
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var checks = 0;
            foreach (var row in proof["compatibility"])
            {
                var state = new ScenarioGameState();
                state.WriteNativeValue((uint)row["native"], 99);
                var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
                var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
                Need(Execute(vm, Call((int)row["native"], row["arguments"].Values<uint>().ToArray())) == (uint)row["result"],
                    "Overnight compatibility waited or changed result: " + row);
                Need(JsonConvert.SerializeObject(state.CaptureSnapshot()) == before, "Retail no-op wrote a cache/save/RNG key.");
                checks += 2;
            }
            foreach (var row in proof["byte_cases"])
            {
                var state = new ScenarioGameState(); state.WriteNativeValue((uint)row["native"], 99);
                state.WriteU8Flag(LovePlusTravelPreparationCommands.FutonDistanceFlag, (uint)row["initial"]);
                var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
                LovePlusTravelPreparationCommands.Bind(vm, new LovePlusTravelPreparationCommands.Inputs
                {
                    ProcessPresent = (bool)row["process"], ByteFlagsPresent = (bool)row["flags"], Replay = (byte)row["replay"]
                });
                var expected = state.CaptureSnapshot();
                Need(Execute(vm, Call((int)row["native"], row["arguments"].Values<uint>().ToArray())) == (uint)row["result"] &&
                    state.ReadU8Flag(LovePlusTravelPreparationCommands.FutonDistanceFlag) == (uint)row["output"],
                    "415/416/409 differs from original dispatch: " + row);
                // Reset only the documented byte to compare every other field.
                state.WriteU8Flag(LovePlusTravelPreparationCommands.FutonDistanceFlag, (uint)row["initial"]);
                Need(JsonConvert.SerializeObject(expected) == JsonConvert.SerializeObject(state.CaptureSnapshot()),
                    "Preparation command changed unrelated state or RNG.");
                checks += 2;
            }
            var lovers = Enumerable.Range(0, 6).Select(index =>
            {
                var girl = index % 3;
                var progress = new LovePlusProgressionState();
                progress.LoverMode.CompleteConfession(girl, progress.Relationship((uint)girl),
                    new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                if (index >= 3) progress.LoverMode.SuspendForFriendReplay();
                return progress.LoverMode;
            }).ToArray();
            var allFlags = ((JObject)proof["before_flags"]).Properties().SelectMany(p => p.Value.Values<uint>()).Distinct().ToArray();
            foreach (var row in proof["flag_cases"])
            {
                var state = new ScenarioGameState();
                foreach (var flag in allFlags) state.WriteBitFlag(flag, 1);
                state.WriteBitFlag(0x0400069c, 1); // completed trip is not a before-flag.
                state.WriteU8Flag(0x0400083b, 3);
                state.WriteNativeValue(1147, 99);
                var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
                var mode = (int)row["mode"]; var girl = (uint)row["girl"];
                var lover = girl < 3 && (mode == 2 || mode == 3) ? lovers[(mode == 3 ? 3 : 0) + girl] : null;
                LovePlusTravelPreparationCommands.Bind(vm, new LovePlusTravelPreparationCommands.Inputs
                { ProcessPresent = (bool)row["process"], BitFlagsPresent = (bool)row["flags"], Replay = (byte)row["replay"], Lover = lover });
                var expected = row["cleared"].Values<uint>().ToArray();
                Need(Execute(vm, Call(1147, row["arguments"].Values<uint>().ToArray())) == (uint)row["result"], "1147 arity differs.");
                foreach (var flag in allFlags)
                    Need(state.ReadBitFlag(flag) == (expected.Contains(flag) ? 0u : 1u), "1147 cleared wrong before-flag: " + flag);
                Need(state.ReadBitFlag(0x0400069c) == 1 && state.ReadU8Flag(0x0400083b) == 3 && state.ReadNativeValue(1147) == 99,
                    "1147 reused whole departure reset or wrote a generic key.");
                checks += allFlags.Length + 2;
            }
            var live = true;
            var unboundState = new ScenarioGameState();
            unboundState.WriteU8Flag(LovePlusTravelPreparationCommands.FutonDistanceFlag, 7);
            var unbound = new ScenarioRuntime(unboundState, commands)
                { LoverScriptProcess = new LovePlusLoverScriptProcessState(), RejectGenericPortableCommands = true };
            Need(Execute(unbound, Call(415, 1)) == 1 && Execute(unbound, Call(416, 1)) == 1 &&
                unboundState.ReadU8Flag(LovePlusTravelPreparationCommands.FutonDistanceFlag) == 7,
                "An isolated Process fabricated its unbound flags pointers.");
            var guarded = new ScenarioRuntime(new ScenarioGameState(), commands) { RejectGenericPortableCommands = true };
            LovePlusTravelPreparationCommands.Bind(guarded, new LovePlusTravelPreparationCommands.Inputs
            { Validate = () => { if (!live) throw new InvalidOperationException("retired travel preparation owner"); } });
            Execute(guarded, Call(415, 0)); Execute(guarded, Call(416, 1)); Execute(guarded, Call(416, 1));
            Need(guarded.GameState.ReadU8Flag(LovePlusTravelPreparationCommands.FutonDistanceFlag) == 2,
                "Real setter/add sequence did not publish to shared flag storage.");
            live = false;
            var rejected = false;
            try { Execute(guarded, Call(416, 1)); } catch (InvalidOperationException) { rejected = true; }
            Need(rejected, "Retired scene could still mutate preparation flags.");
            Debug.Log("LOVEPLUS_TRAVEL_PREPARATION_PASS checks=" + (checks + 4) +
                " original byte1260/flags1728/compat1344; exact flags; no UI; device=0");
        }
        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
