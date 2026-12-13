using System;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using LovePlus.Scenario.Editor;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusBookMonthWaitSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        public static void RunFromCommandLine()
        {
            foreach (var arguments in new[] { Array.Empty<uint>(), new uint[] { 7 }, new uint[] { 17, 19, 23 } })
            {
                var state = new ScenarioGameState(); state.WriteGlobal(0, 71);
                var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
                var runtime = new ScenarioRuntime(state, LovePlusNativeCommands.CreateDefault(null));
                runtime.RejectGenericPortableCommands = true;
                Need(LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(888, arguments)) == arguments.Length &&
                    runtime.RegisteredAsyncCommands.SequenceEqual(new[] { 888u }), "888 lost original arity or async registration.");
                Need(JsonConvert.SerializeObject(state.CaptureSnapshot()) == before, "888 wrote an invented portable state/result.");
            }
            foreach (var prefix in new[] { Array.Empty<uint>(), new[] { 55u }, new[] { 20u } })
                CheckHost(prefix.Concat(new[] { 888u }).ToArray(), expectFault: true);
            CheckHost(new[] { 888u, 55u }, expectFault: true);
            //The original LAST-command Voice route does not poll state6.
            CheckHost(new[] { 888u, 20u }, expectFault: false);
            Debug.Log("LOVEPLUS_BOOK_MONTH_WAIT_OK arity0/1/3, unchanged state, four unsupported state6 lists, final Voice bypass");
        }

        private static void CheckHost(uint[] ids, bool expectFault)
        {
            var holder = new GameObject("BookMonth wait boundary"); holder.SetActive(false);
            try
            {
                var host = holder.AddComponent<LovePlusDemoBootstrap>();
                var driver = holder.AddComponent<ScenarioRuntimeDriver>();
                var sink = holder.AddComponent<UnityScenarioPresentationSink>();
                var fallbackPolls = 0;
                var barrier = new ScenarioAllPresentationBarrier(() => { fallbackPolls++; return false; });
                typeof(LovePlusDemoBootstrap).GetField("scenarioDriver", Private).SetValue(host, driver);
                typeof(LovePlusDemoBootstrap).GetField("scenarioPresentation", Private).SetValue(host, sink);
                typeof(LovePlusDemoBootstrap).GetField("allPresentationBarrier", Private).SetValue(host, barrier);
                ScenarioAsyncTicket Wait()
                {
                    try
                    {
                        return (ScenarioAsyncTicket)typeof(LovePlusDemoBootstrap).GetMethod("CreateScenarioAllWaitTicket", Private)
                            .Invoke(host, null);
                    }
                    catch (TargetInvocationException error) { throw error.InnerException ?? error; }
                }
                var commands = LovePlusNativeCommands.CreateDefault(sink, createAllWaitTicket: Wait);
                //Synthetic state6 registration, not a claim of natural BookMonth UI.
                commands.Register(55, _ => ScenarioCommandResult.Completed(), replace: true);
                driver.Initialize(new ScenarioGameState(), commands, completionSource: barrier);
                driver.Runtime.RejectGenericPortableCommands = true;
                var program = NativeAsyncRegistrationSmokeTest.Program(ids.Select(id => LoverDateScriptSmokeTest.Call(checked((int)id)))
                    .Concat(new[] { LoverDateScriptSmokeTest.Call(1) }).ToArray());
                var status = driver.StartScenario(program);
                if (status == ScenarioRuntimeStatus.Suspended && barrier.IsComplete(driver.Runtime.PendingTicket))
                    status = driver.ResumePending();
                if (expectFault)
                    Need(status == ScenarioRuntimeStatus.Faulted && driver.Runtime.Error is NotSupportedException &&
                        driver.Runtime.Error.Message.Contains("BookMonth") && fallbackPolls == 0,
                        "Unadapted BookMonth wait silently used unrelated presentation: " + status + "/" + driver.Runtime.Error);
                else
                    Need(status == ScenarioRuntimeStatus.Completed && fallbackPolls == 0,
                        "888 incorrectly replaced the original final Voice wait route.");
            }
            finally { UnityEngine.Object.DestroyImmediate(holder); }
        }

        private static void Need(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
