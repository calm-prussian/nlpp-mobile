using System;
using System.IO;
using System.Reflection;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusPhotographyLifetimeSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        public static void RunFromCommandLine()
        {
            LovePlusCameraEquipmentLifetimeSmokeTest.RunFromCommandLine();
            VerifyPresentationLifetime();
            VerifyNativeBinding();
            var repositoryRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            if (File.Exists(Path.Combine(repositoryRoot, "tools/data/camera_native.json")) &&
                File.Exists(Path.Combine(repositoryRoot, "tools/data/photography_studio_native.json")))
                LovePlus.Scenario.Editor.CameraSmokeTest.RunFromCommandLine();
            else
                LovePlus.Scenario.Editor.CameraSmokeTest.RunEventPhotographyFromCommandLine();
            LovePlus.Scenario.Editor.PhotographyFeedbackSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_PHOTOGRAPHY_LIFETIME_OK same-owner/same-VM/rebind/fault/native-foreign/retired/no-state-write");
        }

        private static void VerifyPresentationLifetime()
        {
            var root = new GameObject("Photography callback lifetime regression");
            root.SetActive(false);
            try
            {
                var host = root.AddComponent<LovePlusDemoBootstrap>();
                var driver = root.AddComponent<ScenarioRuntimeDriver>();
                var state = new ScenarioGameState();
                var commands = LovePlusNativeCommands.CreateDefault(null);
                driver.Initialize(state, commands);
                var owner = new LovePlusPhotographySession(state);
                Set(host, "scenarioDriver", driver);
                Set(host, "loverPhotography", owner);
                var calls = 0;
                Action Wrap() => (Action)Invoke(host, "GuardLoverPhotographyAction", (Action)(() => calls++));
                var typedCalls = 0;
                var oldTyped = (Action<int>)typeof(LovePlusDemoBootstrap).GetMethod("GuardLoverPhotographyCallback", Private)
                    .MakeGenericMethod(typeof(int)).Invoke(host, new object[] { (Action<int>)(value => typedCalls += value) });
                oldTyped(2);
                Need(typedCalls == 2, "Current typed photography input lost its value.");
                var old = Wrap(); old();
                Need(calls == 1, "Current photography action did not execute.");
                Invoke(host, "StopLoverPhotography");
                Set(host, "loverPhotography", owner); //Same object AND VM: only generation can distinguish it.
                oldTyped(7); Need(typedCalls == 2, "Retired typed photography input executed.");
                old(); Need(calls == 1, "Retired page action reached the same reused session and VM.");
                var current = Wrap(); current(); Need(calls == 2, "New page action did not execute.");
                driver.Initialize(state, commands); //Same page/session, a different VM.
                current(); Need(calls == 2, "Old VM action reached the next script.");
                var active = Wrap(); active(); Need(calls == 3, "New VM action did not execute.");
                var expected = new FormatException("Expected external photography failure");
                var ticket = new ScenarioAsyncTicket(ScenarioTicketKind.Platform, 950, "expected-photography-callback");
                commands.Register(65000, _ => ScenarioCommandResult.Suspended(ticket));
                var waiting = new ScenarioObjectIr { entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                    blocks = new[] { new ScenarioBasicBlock { label = "main", operations = new[] { Call(65000) },
                        state_out = new ScenarioBlockState { accumulator = new ScenarioExpression { kind = "constant", value = 0 },
                            condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                        terminator = new ScenarioTerminator { op = "return", value = new ScenarioExpression { kind = "constant", value = 0 } } } } };
                Need(driver.Runtime.Start(waiting) == ScenarioRuntimeStatus.Suspended && ReferenceEquals(driver.Runtime.PendingTicket, ticket),
                    "Photography callback failure fixture did not own a real wait.");
                var fail = (Action)Invoke(host, "GuardLoverPhotographyAction", (Action)(() => throw expected));
                fail();
                active();
                Need(calls == 3 && driver.Runtime.Status == ScenarioRuntimeStatus.Faulted && driver.Runtime.PendingTicket == null &&
                    ReferenceEquals(driver.Runtime.Error, expected), "Faulted action executed or replaced its original error.");
                driver.Initialize(state, commands);
                ticket = new ScenarioAsyncTicket(ScenarioTicketKind.Platform, 950, "expected-render-failure");
                Need(driver.Runtime.Start(waiting) == ScenarioRuntimeStatus.Suspended, "Render failure fixture did not wait.");
                LovePlusCameraWork.InitializeNewPlayer(state);
                owner.Create();
                owner.BindPoseOwners(_ => 0, () => 0, null, false);
                owner.Prepare2D(0, 60);
                owner.MarkPresentationReady();
                Set(host, "loverPhotographyDone", (Action)(() => { }));
                var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
                Invoke(host, "CaptureLoverPhotograph"); //No camera: actual rendering must fail before file creation.
                Need(driver.Runtime.Status == ScenarioRuntimeStatus.Faulted && driver.Runtime.PendingTicket == null &&
                    driver.Runtime.Error is InvalidOperationException && driver.Runtime.Error.Message == "Photography camera is unavailable." &&
                    before == JsonConvert.SerializeObject(state.CaptureSnapshot()), "Shutter rendering failure did not retire the VM without writes.");

                // Issue #49 regression: during an active scenario session, an external photography fault
                // must also tear down loverPhotographyRoot / loverPhotography instead of stranding the HUD frozen.
                driver.Initialize(state, commands);
                Need(driver.Runtime.Start(waiting) == ScenarioRuntimeStatus.Suspended, "Active-session fault fixture did not wait.");
                var overlay = new GameObject("Photography Overlay Active Fault Fixture");
                overlay.transform.SetParent(root.transform, false);
                Set(host, "loverPhotography", owner);
                Set(host, "loverPhotographyRoot", overlay);
                Set(host, "scenarioSessionActive", true);
                Set(host, "scenarioRuntimeCompleted", true);
                Set(host, "scenarioRunSucceeded", false);
                var activeFail = (Action)Invoke(host, "GuardLoverPhotographyAction", (Action)(() => throw expected));
                activeFail();
                Need(driver.Runtime.Status == ScenarioRuntimeStatus.Faulted && driver.Runtime.PendingTicket == null &&
                    ReferenceEquals(driver.Runtime.Error, expected) &&
                    Get(host, "loverPhotography") == null && Get(host, "loverPhotographyRoot") == null,
                    "Active-session photography fault left loverPhotographyRoot stranded.");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        private static void VerifyNativeBinding()
        {
            var state = new ScenarioGameState();
            LovePlusCameraWork.InitializeNewPlayer(state);
            var photo = new LovePlusPhotographySession(state);
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var first = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            ScenarioRuntime active = first;
            var cameraCalls = 0;
            photo.Configure(commands, _ => cameraCalls++, _ => { }, _ => ScenarioCommandResult.Completed(), () => { },
                validate: c =>
                {
                    if (!ReferenceEquals(c.Runtime, active) || !ReferenceEquals(c.GameState, state))
                        throw new InvalidOperationException("Retired actual photography VM.");
                });
            Need(Execute(first, Call(947, 0u)) == 1 && cameraCalls == 1, "Current947 lost its actual consumer.");
            var second = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
            Reject(second, 947, 0);
            Need(cameraCalls == 1 && JsonConvert.SerializeObject(state.CaptureSnapshot()) == before, "Foreign947 changed the camera/state.");
            active = second;
            Need(Execute(second, Call(947, 0u)) == 1 && cameraCalls == 2, "New bound VM did not execute.");
            active = null;
            foreach (var id in new[] { 695, 902, 903, 904, 905, 906, 907, 947, 949, 950, 951, 1059, 1112 })
            {
                Reject(first, id, 0);
                Need(cameraCalls == 2 && JsonConvert.SerializeObject(state.CaptureSnapshot()) == before, "Retired photography handler changed state: " + id);
            }
        }

        private static void Reject(ScenarioRuntime runtime, int id, params uint[] arguments)
        {
            try { Execute(runtime, Call(id, arguments)); }
            catch (Exception)
            {
                Need(runtime.Status == ScenarioRuntimeStatus.Faulted && runtime.Error is InvalidOperationException,
                    "Expected the original inactive-binding error before command evaluation.");
                Need(runtime.Error.Message == "Retired actual photography VM.", "A different command failure concealed an unguarded handler.");
                return;
            }
            throw new InvalidOperationException("Inactive photography native executed: " + id);
        }

        private static object Get(object host, string name) => typeof(LovePlusDemoBootstrap).GetField(name, Private).GetValue(host);
        private static void Set(object host, string name, object value) => typeof(LovePlusDemoBootstrap).GetField(name, Private).SetValue(host, value);
        private static object Invoke(object host, string name, params object[] values) => typeof(LovePlusDemoBootstrap).GetMethod(name, Private).Invoke(host, values);
        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
