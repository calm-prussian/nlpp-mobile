using System;
using System.IO;
using System.Reflection;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusLplusAstrologyHostSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static int checks;

        public static void RunFromCommandLine()
        {
            checks = 0;
            for (var girl = 0; girl < 3; girl++) Verify(girl);
            Debug.Log("LOVEPLUS_LPLUS_ASTROLOGY_HOST_PASS checks=" + checks +
                " actual-home-factory/profile/live-RTC/current-pending-driver/nested-owner-retention/retired-VM-session/no-KVS-RNG-UI; device=0");
        }

        private static void Verify(int girl)
        {
            var folder = Path.Combine(Path.GetTempPath(), "lplus-astrology-host-" + Guid.NewGuid().ToString("N"));
            var root = new GameObject("Lplus astrology host boundary"); root.SetActive(false);
            try
            {
                var demo = root.AddComponent<LovePlusDemoBootstrap>();
                Set(demo, "scenarioPresentation", root.AddComponent<UnityScenarioPresentationSink>());
                var live = new LovePlusPersistentSession(new LovePlusJsonSaveStore(folder));
                var months = new[] { 3, 2, 12 }; var days = new[] { 21, 19, 22 }; var stars = new uint[] { 0, 11, 9 };
                live.StartNewGame(new LovePlusPlayerProfile("相川", "太郎", "あいかわ", "たろう", months[girl], days[girl]),
                    new DateTime(2026, 11, 13), deleteExistingSave: false);
                live.Progression.LoverMode.CompleteConfession(girl, live.Progression.Relationship((uint)girl), live.Progression.Calendar.OriginalDate);
                LovePlusLplusHomeSession.InitializeFirstPortableEntry(live.ScenarioState);
                var now = new DateTime(2026, 11, 13, 12, 0, 0); var clockReads = 0;
                Set(demo, "persistentSession", live); Set(demo, "activeScenarioState", live.ScenarioState);
                Set(demo, "lplusEditorClock", (Func<DateTime>)(() => { clockReads++; return now; }));
                //Invoke the same factory as StartLplusHome: profile is the
                //actual active StoryMode source, not a test-only command value.
                var owner = (LovePlusLplusHomeSession)Invoke(demo, "CreateLplusHomeSession");
                Set(demo, "lplusHomeSession", owner);
                var frozen = new DateTime(2012, 4, 16, 9, 30, 0);
                var pending = Pending(owner, frozen);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var vm = new ScenarioRuntime(live.ScenarioState, commands) { RejectGenericPortableCommands = true };
                vm.BindScriptInputs(frozen, new LovePlusPlayerProfile("別", "人", "べつ", "ひと", 1, 20));
                var driver = root.AddComponent<ScenarioRuntimeDriver>(); driver.Initialize(vm);
                Set(demo, "scenarioDriver", driver); Set(demo, "lplusScriptRuntime", vm); Set(demo, "lplusPendingScript", pending);
                Set(demo, "lplusScriptClock", frozen);
                Invoke(demo, "ConfigureLplusScriptTable", commands, pending, girl);
                var before = JsonConvert.SerializeObject(live.ScenarioState.CaptureSnapshot());
                var objectsBefore = root.GetComponentsInChildren<Transform>(true).Length;
                Need(Execute(vm, Call(480, 0xdeadbeef, uint.MaxValue)) == stars[girl] && clockReads == 0,
                    "The actual L+ factory did not capture this session's Profile birthday independently of VM inputs.");
                Need(Execute(vm, Call(478, 3)) == 8 && clockReads == 2 && Execute(vm, Call(479, 8)) == 3 && clockReads == 4,
                    "The actual L+ script table did not use two live RTC samples per rank query.");
                now = new DateTime(2426, 11, 13, 23, 59, 0);
                Need(Execute(vm, Call(478, 3)) == 8 && clockReads == 6,
                    "The L+ query borrowed its frozen object clock or included year in the seed.");

                var foreign = new ScenarioRuntime(live.ScenarioState, commands);
                Reject(foreign, 480, "A foreign VM used another L+ session binding.");
                Set(demo, "lplusPendingScript", Pending(owner, frozen));
                Reject(vm, 480, "A late old-object callback used the next pending script.");
                Set(demo, "lplusPendingScript", pending);
                var replacementDriver = root.AddComponent<ScenarioRuntimeDriver>();
                replacementDriver.Initialize(new ScenarioRuntime(live.ScenarioState, LovePlusNativeCommands.CreateDefault(null)));
                Set(demo, "scenarioDriver", replacementDriver);
                Reject(vm, 480, "A replaced driver left its old L+ query live.");
                Set(demo, "scenarioDriver", driver);

                Invoke(demo, "RetireLplusScriptContext");
                Reject(vm, 480, "Retiring an object VM retained its Profile binding.");
                var nextCommands = LovePlusNativeCommands.CreateDefault(null);
                var nextVm = new ScenarioRuntime(live.ScenarioState, nextCommands) { RejectGenericPortableCommands = true };
                var nextDriver = root.AddComponent<ScenarioRuntimeDriver>(); nextDriver.Initialize(nextVm);
                var nextPending = Pending(owner, frozen.AddHours(1));
                Set(demo, "scenarioDriver", nextDriver); Set(demo, "lplusScriptRuntime", nextVm); Set(demo, "lplusPendingScript", nextPending);
                Invoke(demo, "ConfigureLplusScriptTable", nextCommands, nextPending, girl);
                Need(Execute(nextVm, Call(480)) == stars[girl], "Retiring one child VM disposed the surviving actual L+ session.");
                Invoke(demo, "StopLplusHome");
                Reject(nextVm, 480, "Stopping the actual L+ host retained its retired session query.");
                Need(before == JsonConvert.SerializeObject(live.ScenarioState.CaptureSnapshot()), "L+ host astrology changed saved state or shared RNG.");
                Need(root.GetComponentsInChildren<Transform>(true).Length == objectsBefore && nextVm.PendingTicket == null &&
                    nextVm.RegisteredAsyncCommands.Count == 0, "Astrology created UI or an asynchronous wait.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }

        private static object Pending(LovePlusLplusHomeSession owner, DateTime clock) => Activator.CreateInstance(
            typeof(LovePlusDemoBootstrap).GetNestedType("LplusScriptWait", BindingFlags.NonPublic), owner, clock, (byte)1);
        private static void Set(object target, string name, object value) => target.GetType().GetField(name, Private).SetValue(target, value);
        private static object Invoke(object target, string name, params object[] args)
        {
            var method = target.GetType().GetMethod(name, Private);
            if (args.Length == 0 && method.GetParameters().Length == 1 && method.GetParameters()[0].IsOptional)
                args = new object[] { Type.Missing };
            try { return method.Invoke(target, args); }
            catch (TargetInvocationException error) { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw; }
        }
        private static void Reject(ScenarioRuntime runtime, int native, string message)
        {
            try { Execute(runtime, Call(native, 1)); }
            catch (InvalidOperationException) { checks++; return; }
            throw new InvalidOperationException(message);
        }
        private static void Need(bool condition, string message) { checks++; if (!condition) throw new InvalidOperationException(message); }
    }
}
