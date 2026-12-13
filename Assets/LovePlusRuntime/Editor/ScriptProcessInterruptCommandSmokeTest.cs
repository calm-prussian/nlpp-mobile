using System;
using Newtonsoft.Json;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class ScriptProcessInterruptCommandSmokeTest
    {
        public static void RunFromCommandLine()
        {
            VerifyAbsentAndImplicitProcess();
            VerifySituationAndCamera();
            VerifyInterruptBoost();
            Debug.Log("LOVEPLUS_SCRIPT_PROCESS_INTERRUPT_COMMANDS_OK full32/arity/Process/root/retired/boost");
        }

        private static NativeCommandRegistry Commands()
        {
            var commands = LovePlusNativeCommands.CreateDefault(null);
            LovePlusScriptProcessCommands.ConfigureDefault(commands);
            return commands;
        }

        private static void VerifyAbsentAndImplicitProcess()
        {
            var state = new ScenarioGameState();
            var commands = Commands();
            var runtime = new ScenarioRuntime(state, commands);
            var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
            Need(Execute(runtime, Call(214, 2, 3)) == 2 && Execute(runtime, Call(215, 7)) == 0 &&
                Execute(runtime, Call(522, 256)) == 1 && Execute(runtime, Call(523)) == 1 &&
                Execute(runtime, Call(524, uint.MaxValue)) == 0, "Absent Process command values differ.");
            LovePlusReviewedStateQueryCommands.Bind(runtime, new LovePlusReviewedStateQueryCommands.Inputs());
            var implicitProcess = LovePlusScriptProcessCommands.GetProcess(runtime);
            Need(implicitProcess != null && runtime.LoverScriptProcess == null,
                "Friend implicit Process changed the typed owner identity.");
            Need(Execute(runtime, Call(214, 3)) == 1 && Execute(runtime, Call(215)) == 3 &&
                Execute(runtime, Call(214, 0x10000)) == 1 && Execute(runtime, Call(215)) == 3,
                "Implicit Situation did not retain the actual full unsigned guard.");
            implicitProcess.SetSceneCameraSelector(13);
            Need(Execute(runtime, Call(215)) == 3, "Implicit scene camera did not publish Situation.");
            implicitProcess.SetBackground(11078, 11078);
            Need(Execute(runtime, Call(215)) == 1, "Implicit background did not override Situation.");
            LovePlusAudioProcessCommands.Bind(runtime, new LovePlusAudioProcessCommands.Inputs { ContextMode = () => 0 });
            Need(Execute(runtime, Call(522)) == 0 && implicitProcess.CameraInterrupt,
                "Ordinary admitted root did not enable its camera request.");
            LovePlusAudioProcessCommands.Bind(runtime, new LovePlusAudioProcessCommands.Inputs { ContextMode = () => 1 });
            Need(Execute(runtime, Call(522)) == 0 && !implicitProcess.CameraInterrupt,
                "Nonzero Context+98 admitted root retained the camera request.");
            Need(Execute(runtime, Call(523, 1)) == 0 && Execute(runtime, Call(524)) == 0,
                "An implicit Process without its interaction child fabricated permission.");
            Need(before == JsonConvert.SerializeObject(state.CaptureSnapshot()),
                "Transient Process commands wrote compatibility player keys.");
        }

        private static void VerifySituationAndCamera()
        {
            var state = new ScenarioGameState();
            var commands = Commands();
            var process = new LovePlusLoverScriptProcessState();
            var runtime = new ScenarioRuntime(state, commands) { LoverScriptProcess = process };
            process.Configure(commands);
            var camera = new LovePlusPhotographySession(state);
            camera.ConfigureStoryCameraCommands(commands, _ => { }, runtime: runtime);
            Need(Execute(runtime, Call(214, 1, 2)) == 2 && process.Situation == 2,
                "Scoped Situation did not preserve arity or the last argument.");
            Need(Execute(runtime, Call(215)) == 0,
                "The next admitted root did not rederive Situation from its retained background and camera.");
            Need(Execute(runtime, Call(522, 0x100)) == 1 && process.CameraInterrupt,
                "522 truncated its full-width nonzero argument.");
            Need(Execute(runtime, Call(522, 0)) == 1 && !process.CameraInterrupt,
                "522 did not disable the actual Process request.");
            //CallingDate installs its Process commands after its photography
            //adapter. Both orders must refer to the same actual field.
            process.Configure(commands);
            Need(Execute(runtime, Call(522, uint.MaxValue)) == 1 && process.CameraInterrupt,
                "The later Process handler disconnected photography admission.");
            runtime.LoverScriptProcess = new LovePlusLoverScriptProcessState();
            ExpectFailure(() => Execute(runtime, Call(215)));

            commands = Commands();
            process = new LovePlusLoverScriptProcessState(1);
            runtime = new ScenarioRuntime(state, commands) { LoverScriptProcess = process };
            process.Configure(commands);
            camera.ConfigureStoryCameraCommands(commands, _ => { }, replay: true, runtime: runtime);
            Need(Execute(runtime, Call(522, 1)) == 1 && !process.CameraInterrupt,
                "Replay 522 enabled the request.");
        }

        private static void VerifyInterruptBoost()
        {
            foreach (var increased in new[] { false, true })
            {
                var state = new ScenarioGameState();
                var commands = Commands();
                var control = new LovePlusLoverSkinshipControlOwner(new LovePlusProgressionState().Relationship(0), _ => { });
                var process = new LovePlusLoverScriptProcessState(0, control);
                var runtime = new ScenarioRuntime(state, commands) { LoverScriptProcess = process };
                process.Configure(commands);
                var date = new LovePlusLoverDateScriptState();
                date.SetPart(12);
                date.SetSelectedSkills(increased ? new[] { 20, -1, -1 } : new[] { 20, 19, -1 });
                runtime.BindScriptClock(new DateTime(2026, 11, 18));
                LovePlusSpotMoodCommands.BindApp(runtime, null, () => -1, () => true, () => date);
                Need(Execute(runtime, Call(523, 0x100)) == 1 && process.Interrupt == 1 &&
                    control.OrdinaryReaction.ReserveBoost50 == increased,
                    "523 did not publish the actual ordered Date skill boost.");
                control.LegacyPoints.ApplyReserve(100, false, control.OrdinaryReaction.ReserveBoost50);
                Need(control.LegacyPoints.Reserve == (increased ? 150 : 100),
                    "523 boost did not reach the shared points owner.");
                date.SetSelectedSkills(increased ? new[] { 19, -1, -1 } : new[] { 20, -1, -1 });
                Need(Execute(runtime, Call(523, 1)) == 1 && control.OrdinaryReaction.ReserveBoost50 == increased,
                    "Repeated523 refreshed the preserved ordinary input child.");
                Need(Execute(runtime, Call(523, 0)) == 1 && Execute(runtime, Call(524)) == 0,
                    "523/524 did not share the same permission byte.");
                process.InitializeInterrupt(false, 0, false, runtime);
                Need(process.Interrupt == 1 && control.OrdinaryReaction.ReserveBoost50 != increased,
                    "Automatic restoration omitted the actual reinitialization boost.");
                process.SetSituation(3);
                Need(Execute(runtime, Call(523, 0)) == 0 && Execute(runtime, Call(524)) == 1,
                    "Situation3 bypassed the native disable gate.");
                Need(Execute(runtime, Call(523)) == 1 && Execute(runtime, Call(214, 0)) == 1 &&
                    Execute(runtime, Call(523, 1, 0)) == 1 && Execute(runtime, Call(524)) == 0,
                    "523 no-argument or full last-argument semantics differ.");
            }
        }

        private static void ExpectFailure(Action operation)
        {
            try { operation(); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException("A retired Process command was accepted.");
        }

        private static void Need(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
