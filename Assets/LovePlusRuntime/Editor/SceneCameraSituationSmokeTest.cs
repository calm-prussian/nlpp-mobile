using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class SceneCameraSituationSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var evidence = JObject.Parse(File.ReadAllText("tools/data/scene_camera_situation_native.json"));
            var count = 0;
            foreach (var row in evidence["rows"])
            {
                var camera = (bool)row["owner"] ? new CameraOwner() : null;
                var control = new Control();
                var process = new LovePlusLoverScriptProcessState(0, control);
                process.SetBackground((int)row["background"], (int)row["background"]);
                if (camera != null) process.SetSceneCameraSelector(13);
                Require(process.Situation == (uint)row["initialSituation"], "Initial camera owner differs from ARM.");
                var commands = LovePlusNativeCommands.CreateDefault(null, camera: camera);
                var game = new ScenarioGameState();
                var runtime = new ScenarioRuntime(game, commands) { LoverScriptProcess = process };
                process.Configure(commands);
                var arguments = row["arguments"].ToObject<uint[]>();
                if (arguments.Length > 0)
                    game.WriteNativeValue(0xa5000000u + 815u * 65537u,
                        unchecked((uint)(int)(short)arguments[arguments.Length - 1]));
                var before = JsonConvert.SerializeObject(game.CaptureSnapshot());
                if (camera != null) camera.BeforeSet = () => Require(process.Situation == (uint)row["initialSituation"],
                    "Situation refreshed before the original camera operation returned.");
                var result = Execute(runtime, Call((int)row["native"], arguments));
                Require(result == arguments.Length && process.Situation == (uint)row["situation"],
                    "Actual26/27 -> Process ->215 differs from ARM: " + row);
                Require(Execute(runtime, Call(215)) == process.Situation,
                    "The actual script query did not read the camera-produced situation.");
                Require(JsonConvert.SerializeObject(game.CaptureSnapshot()) == before,
                    "Observing a scene camera added persistent/player state.");
                if (camera != null)
                {
                    Require(camera.Calls.Count == row["cameraCalls"].Count(), "Camera invocation count differs.");
                    for (var index = 0; index < camera.Calls.Count; index++)
                    {
                        var expected = row["cameraCalls"][index];
                        Require(camera.Calls[index].selector == (int)expected["selector"] &&
                            camera.Calls[index].duration == (uint)expected["duration"],
                            "Camera signed16/argument order/default duration differs from the original handler.");
                    }
                    Require(process.SceneCameraSelector == (int)row["studioCamera"], "Scene camera cache differs from Studio+7c.");
                }
                var cameraSituation = process.Situation;
                var interrupt = Execute(runtime, Call(523, 1));
                var prohibited = cameraSituation == 1 || cameraSituation == 3;
                Require(process.Situation == cameraSituation,
                    "Native523 changed Situation instead of only testing its interrupt gate.");
                Require(interrupt == (prohibited ? 0u : 1u) && process.Interrupt == (prohibited ? 0 : 1),
                    "Camera13/14/52 did not retain the original ordinary-touch rejection, or7/10 lost its gate.");
                Require(Execute(runtime, Call(523, 1)) == interrupt && process.Situation == cameraSituation,
                    "The already-enabled/rejected interrupt branch changed its original camera gate.");
                count++;
            }
            VerifyStageAndRetirement();
            Debug.Log("LOVEPLUS_SCENE_CAMERA_SITUATION_OK: " + count +
                " ARM command/owner cases; native215/523, signed16, argument order, no-arity write, stage owner, retirement/cancel and temporary-camera isolation");
        }

        private static void VerifyStageAndRetirement()
        {
            var camera = new CameraOwner();
            var commands = LovePlusNativeCommands.CreateDefault(null, camera: camera);
            var runtime = new ScenarioRuntime(new ScenarioGameState(), commands);
            var first = new LovePlusLoverScriptProcessState();
            var entry = LovePlusLoverDateEntryContext.FromArchive(0, 11, new DateTime(2026, 11, 12, 12, 0, 0), 12, 0);
            using (var stage = new LovePlusLoverDateStageContext(new LovePlusLoverDateScriptState(false), entry))
            {
                stage.BindProcess(commands, first);
                stage.Bind(runtime);
                Execute(runtime, Call(26, 13));
                Require(first.SceneCameraSelector == 13 && first.Situation == 3,
                    "A real Date stage without LoverScriptProcess did not receive its camera producer.");
                camera.SetCamera(7); // Temporary presentation change; no script26/27.
                Require(first.SceneCameraSelector == 13 && first.Situation == 3,
                    "A photography/head/interaction view wrote the ScriptProcess scene camera.");
                runtime.LoverDateStageContext = null;
                Execute(runtime, Call(26, 10));
                Require(first.SceneCameraSelector == 13, "Retiring the stage left a camera observer attached to its old Process.");
            }
            var second = new LovePlusLoverScriptProcessState();
            runtime.LoverScriptProcess = second;
            Require(second.SceneCameraSelector == null && second.Situation == 0,
                "A new Process borrowed a global camera or the prior scene's situation.");
            second.Configure(commands);
            Execute(runtime, Call(26, 7));
            Require(second.SceneCameraSelector == 7 && second.Situation == 2 && first.SceneCameraSelector == 13,
                "Rebinding the VM published to an old camera owner.");
            Execute(runtime, Call(27, 0, 13));
            camera.ThrowNext = true;
            try { Execute(runtime, Call(26, 10)); }
            catch (InvalidOperationException) { }
            Require(runtime.Status == ScenarioRuntimeStatus.Faulted && second.SceneCameraSelector == 13 && second.Situation == 3,
                "A failed camera operation published a completed Situation refresh.");

            // A synchronous presentation callback may retire or replace the
            // process while accepting the command. Neither owner may receive
            // the now-retired command's completion observation.
            var replacement = new LovePlusLoverScriptProcessState();
            camera.BeforeSet = () => runtime.LoverScriptProcess = replacement;
            Execute(runtime, Call(26, 7));
            Require(second.SceneCameraSelector == 13 && replacement.SceneCameraSelector == null,
                "An in-flight camera command crossed a Process-generation replacement.");
            camera.BeforeSet = () => runtime.LoverScriptProcess = null;
            Execute(runtime, Call(26, 10));
            Require(replacement.SceneCameraSelector == null,
                "A cancelled Process received a camera completion observation.");
        }

        private sealed class CameraOwner : IScenarioCameraSink, IScenarioCameraSelectorSource
        {
            public uint CurrentSelector { get; private set; } = 13;
            public readonly List<(int selector, uint duration)> Calls = new List<(int, uint)>();
            public Action BeforeSet;
            public bool ThrowNext;
            public void SetCamera(uint selector) => Apply(selector, 0);
            public void MoveCamera(uint selector, uint durationMilliseconds) => Apply(selector, durationMilliseconds);
            private void Apply(uint selector, uint duration)
            {
                BeforeSet?.Invoke();
                if (ThrowNext) { ThrowNext = false; throw new InvalidOperationException("Explicit camera failure fixture."); }
                CurrentSelector = selector;
                Calls.Add((unchecked((short)selector), duration));
            }
            public void PanCamera(uint delayMilliseconds) { }
            public void ShakeCamera() { }
        }

        private sealed class Control : LovePlusLoverScriptProcessState.IInteractionOwner
        {
            public void SetSituation(uint situation) { }
            public void InitializeInterrupt() { }
            public void EnableInterrupt(bool? secondArgument) { }
            public void DisableInterrupt(bool specialExit) { }
            public uint ChangeSkinshipSituation(sbyte situation) => 0;
            public uint ReadKissBootMode() => 0;
            public int ReadModePoint(byte mode) => 0;
        }
        private static void Require(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }
    }
}
