using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class PresentationCommandCompletionSmokeTest
    {
        public static void RunRemainingFromCommandLine()
        {
            var failures = new List<Exception>();
            void Run(Action test) { try { test(); } catch (Exception error) { failures.Add(error); Debug.LogException(error); } }
            Run(CameraPresentationCommandSmokeTest.RunFromCommandLine);
            Run(() => LovePlusDemoEditorBridge.Invoke("LovePlus.Demo.Editor.CameraPresentationHostSmokeTest", "RunFromCommandLine"));
            Run(PresentationCommandScriptFlowSmokeTest.RunFromCommandLine);
            if (failures.Count != 0) throw new AggregateException("Presentation remaining verification failed.", failures);
            Debug.Log("LOVEPLUS_PRESENTATION_REMAINING_PASS camera/formal; unchanged-passed-groups=unity-core-3.log,unity-remaining.log graphics=separate device=0");
        }
        public static void RunFromCommandLine()
        {
            var failures = new List<Exception>();
            void Run(Action test)
            {
                try { test(); }
                catch (Exception error) { failures.Add(error); Debug.LogException(error); }
            }
            Run(CameraPresentationCommandSmokeTest.RunFromCommandLine);
            Run(PresentationControlCommandSmokeTest.RunFromCommandLine);
            Run(ScriptRandomAndFoodOffsetCommandSmokeTest.RunFromCommandLine);
            Run(VerifyRecognitionExclusions);
            Run(() => LovePlusDemoEditorBridge.Invoke("LovePlus.Demo.Editor.CameraPresentationHostSmokeTest", "RunFromCommandLine"));
            Run(() => LovePlusDemoEditorBridge.Invoke("LovePlus.Demo.Editor.LovePlusFoodOffsetHostSmokeTest", "RunFromCommandLine"));
            Run(PresentationCommandScriptFlowSmokeTest.RunFromCommandLine);
            Run(FoodTableOffsetFormalFlowSmokeTest.RunFromCommandLine);
            Run(PhotographyInputSmokeTest.RunFromCommandLine);
            Run(PhotographyFeedbackSmokeTest.RunFromCommandLine);
            Run(LoverFoodSavedTransformSmokeTest.RunFromCommandLine);
            Run(LoverFoodManagerSmokeTest.RunFromCommandLine);
            Run(LoverFoodRecipeMenuSmokeTest.RunFromCommandLine);
            if (failures.Count != 0) throw new AggregateException("Presentation completion verification failed.", failures);
            Debug.Log("LOVEPLUS_PRESENTATION_COMPLETION_PASS ten-handlers/82/exclusions/actual-hosts/formal-prefixes/food/input/feedback; graphics-PlayMode=separate natural-and-device=0");
        }

        public static void VerifyRecognitionExclusions()
        {
            var count = 0;
            foreach (var native in new[] { 669, 957 })
            foreach (var arguments in new[] { Array.Empty<uint>(), new uint[] { 0 }, new uint[] { 7, 2 }, new uint[] { uint.MaxValue, 17, 0 } })
            {
                var state = new ScenarioGameState();
                state.WriteNativeValue(LovePlusNativeStateKeys.NativeCommandValue((uint)native, 0), 0xdeadbeef);
                var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
                var messages = new List<string>();
                void Log(string message, string stack, LogType type) { if (message.Contains("LOVEPLUS_NATIVE_RECOGNITION_SKIPPED")) messages.Add(message); }
                Application.logMessageReceived += Log;
                try
                {
                    if (Execute(vm, Call(native, arguments)) != arguments.Length || messages.Count != 1 ||
                        !messages[0].Contains("id=" + native) || vm.RegisteredAsyncCommands.Count != 0 ||
                        before != JsonConvert.SerializeObject(state.CaptureSnapshot()) ||
                        commands.GetImplementationStatus((uint)native) != NativeCommandImplementationStatus.Portable)
                        throw new InvalidOperationException("Excluded recognition companion retained a gameplay/wait effect: " + native);
                }
                finally { Application.logMessageReceived -= Log; }
                count++;
            }
            Debug.Log("LOVEPLUS_PRESENTATION_RECOGNITION_EXCLUSION_PASS cases=" + count + " strict/log/arity/no-state-RNG-task; deliberate-exclusion=1 original-business-implementation=0");
        }
    }
}
