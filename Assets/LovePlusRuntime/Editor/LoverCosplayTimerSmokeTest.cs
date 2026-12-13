using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverCosplayTimerSmokeTest
    {
        public static void RunFromCommandLine() => RunAll(Path.GetFullPath(Path.Combine(Application.dataPath, "..")));
        public static void RunAll(string root)
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/cosplay_timer_native.json")));
            var cases = 0;
            foreach (var row in proof["rows"])
            {
                var state = new ScenarioGameState(); state.ReseedRandom(1234);
                LovePlusCosplayTimerSession.Step(state, (float)row["remaining"], (float)row["elapsed"], (byte)row["reaction"],
                    (long)row["milliseconds"], (bool)row["skip"], out var remaining, out var elapsed, out var reaction, out var waiting);
                Need(remaining == (float)row["after_remaining"] && elapsed == (float)row["after_elapsed"] &&
                    reaction == (byte)row["after_reaction"] && waiting == ((int)row["waiting"] != 0) &&
                    state.CaptureRandomState().SequenceEqual(row["random"].Values<uint>()), "Original CosplayTimer boundary/RNG differs: " + row);
                cases++;
            }
            var game = new ScenarioGameState(); new LovePlusLoverStatisticsState(game).InitializeNewSave();
            var absent = new ScenarioRuntime(game, LovePlusNativeCommands.CreateDefault(null)) { RejectGenericPortableCommands = true };
            Need(LoverDateScriptSmokeTest.Execute(absent, LoverDateScriptSmokeTest.Call(364, 5, 7)) == 2 &&
                LoverDateScriptSmokeTest.Execute(absent, LoverDateScriptSmokeTest.Call(369, 5, 7)) == 2 &&
                LoverDateScriptSmokeTest.Execute(absent, LoverDateScriptSmokeTest.Call(370)) == 0,
                "Costume commands without a Process changed their ABI.");
            absent.LoverScriptProcess = new LovePlusLoverScriptProcessState();
            Need(LoverDateScriptSmokeTest.Execute(absent, LoverDateScriptSmokeTest.Call(370, 5, 7)) == 21,
                "Actual Process with no costume timer must return21.");
            ulong now = 0;
            var timer = new LovePlusCosplayTimerSession(game, () => now);
            var commands = LovePlusNativeCommands.CreateDefault(null); timer.Configure(commands);
            var vm = new ScenarioRuntime(game, commands) { RejectGenericPortableCommands = true };
            LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(364));
            LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(364));
            Need(game.ReadNativeValue(LovePlusLoverStatisticsState.CostumeViewCountKey) == 1, "Existing costume task was initialized or counted twice.");
            Need(vm.Start(new ScenarioObjectIr { entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock { label = "main", operations = new[] { LoverDateScriptSmokeTest.Call(369) },
                    state_out = new ScenarioBlockState { accumulator = new ScenarioExpression { kind = "constant", value = 0 },
                        condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                    terminator = new ScenarioTerminator { op = "return", value = new ScenarioExpression { kind = "constant", value = 0 } } } } })
                == ScenarioRuntimeStatus.Suspended && ReferenceEquals(vm.PendingTicket, timer.PendingTicket), "369 did not wait on its actual timer.");
            timer.RequestSkip(); now = 3000000000;
            Need(!timer.Advance() && timer.Waiting && timer.Reaction == 0, "Exact three-second boundary or hidden skip changed.");
            now += 1000000; Need(timer.Advance() && !timer.Waiting && timer.Reaction >= 1 && timer.Reaction <= 5, "First actual costume reaction was unavailable.");
            Need(vm.Resume(vm.PendingTicket, timer.ResumeValue) == ScenarioRuntimeStatus.Completed, "Actual costume ticket did not resume.");
            LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(390, 1));
            timer.RequestSkip(); now += 1000000; timer.Advance();
            Need(timer.Reaction == 21 && LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(370)) == 21 && !timer.IsActive,
                "Actual skip did not terminate and release the costume task.");
            var random = game.CaptureRandomState(); now += 999999999; timer.Advance();
            Need(random.SequenceEqual(game.CaptureRandomState()), "Released costume task continued consuming random state.");
            timer.Start(); var stateBeforeDispose = Newtonsoft.Json.JsonConvert.SerializeObject(game.CaptureSnapshot());
            timer.Dispose(); now += 999999999; timer.RequestSkip(); timer.Advance();
            Need(!timer.IsActive && timer.PendingTicket == null && stateBeforeDispose == Newtonsoft.Json.JsonConvert.SerializeObject(game.CaptureSnapshot()),
                "Disposed costume owner changed state or consumed RNG.");
            Debug.Log("LOVEPLUS_COSPLAY_TIMER_OK original=" + cases + " lifecycle=1");
        }
        private static void Need(bool value, string detail) { if (!value) throw new InvalidOperationException(detail); }
    }
}
