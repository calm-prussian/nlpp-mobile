using System;
using System.IO;
using System.Reflection;
using LovePlus.Models;
using LovePlus.Scenario;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusNativeWindSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var type = typeof(LovePlusNativePhysicsSolver).Assembly.GetType("LovePlus.Models.LovePlusNativeWindState");
            if (type == null) throw new InvalidOperationException("Native scene wind owner is not implemented");
            var count = 0;
            var maximum = 0f;
            foreach (var sequence in JArray.Parse(File.ReadAllText("build/native-wind/fixtures.json")))
            {
                var state = Activator.CreateInstance(type);
                type.GetMethod("SetDirection").Invoke(state, new object[] { (uint)sequence["direction"] });
                type.GetMethod("SetStrength").Invoke(state, new object[] { (uint)sequence["strength"] });
                foreach (var step in sequence["steps"])
                {
                    if (step["strength"].Type != JTokenType.Null)
                        type.GetMethod("SetStrength").Invoke(state, new object[] { (uint)step["strength"] });
                    var actual = (Vector3)type.GetMethod("Tick").Invoke(state, new object[] { (float)step["delta"] });
                    var native = step["expected"]["acceleration"];
                    var error = Vector3.Distance(actual, new Vector3((float)native[0], (float)native[1], (float)native[2]));
                    maximum = Mathf.Max(maximum, error);
                    if (error > .0002f || Math.Abs((float)type.GetProperty("ElapsedSeconds").GetValue(state) -
                        (float)step["expected"]["elapsed"]) > .00001f)
                        throw new InvalidOperationException($"Original wind waveform/history differs: case={count}, error={error}, actual={actual}, expected={native}");
                    count++;
                }
            }
            Debug.Log($"LOVEPLUS_NATIVE_WIND_OK: frames={count}, maxError={maximum}");
            VerifyCommandPath();
        }

        private static void VerifyCommandPath()
        {
            var host = new GameObject("Native wind command fixture");
            try
            {
                var sink = host.AddComponent<LovePlusBackgroundPresentationController>();
                var registry = LovePlusNativeCommands.CreateDefault(null, background: sink);
                var runtime = new ScenarioRuntime(new ScenarioGameState(), registry);
                ScenarioCommandResult Execute(uint function, params uint[] arguments) => registry.Execute(
                    (NativeCommandContext)Activator.CreateInstance(typeof(NativeCommandContext),
                        BindingFlags.Instance | BindingFlags.NonPublic, null,
                        new object[] { runtime, new ScenarioOperation { op="call_native", function_id=function,
                            argument_count=arguments.Length }, arguments }, null));
                // The audited dispatch requires a real ScriptProcess owner.
                // An absent owner retains the argument count and leaves wind alone.
                if (Execute(1113, 2).ReturnValue != 1 || Execute(587).ReturnValue != 0 || sink.WindStrength != 0)
                    throw new InvalidOperationException("Absent Process changed the scene wind.");
                runtime.LoverScriptProcess = new LovePlusLoverScriptProcessState();
                foreach (var selector in new uint[] { 2, 0, 1, 3, uint.MaxValue, 0 })
                {
                    var expected = selector <= 2 ? selector : sink.WindStrength;
                    Execute(1113, selector);
                    if (Execute(587).ReturnValue != expected || sink.WindStrength != expected)
                        throw new InvalidOperationException("Wind VM setter/getter did not reach the scene owner");
                }
                sink.Wind.SetDirection(1);
                Execute(1113, 2);
                LovePlusNativePhysicsController.SceneAcceleration = sink.Wind.Tick(.1f);
                var physics = host.AddComponent<LovePlusNativePhysicsController>();
                if (physics.ExternalAccelerationForPart(0) == Vector3.zero || physics.ExternalAccelerationForPart(7) != Vector3.zero)
                    throw new InvalidOperationException("Scene wind did not reach native parts 0..6 only");
                physics.SetExternalAcceleration(Vector3.zero);
                if (physics.ExternalAccelerationForPart(0) != Vector3.zero) throw new InvalidOperationException("Explicit probe input lost priority");
                physics.UseSceneAcceleration();
                if (physics.ExternalAccelerationForPart(0) == Vector3.zero) throw new InvalidOperationException("Scene input did not resume");
                Debug.Log("LOVEPLUS_NATIVE_WIND_COMMAND_OK: setter/getter, invalid-domain retention, scene-to-physics routing");
            }
            finally
            {
                LovePlusNativePhysicsController.SceneAcceleration = Vector3.zero;
                UnityEngine.Object.DestroyImmediate(host);
            }
        }
    }
}
