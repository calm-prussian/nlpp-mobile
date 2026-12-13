using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using LovePlus.Scenario.Editor;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    /// <summary>Actual Bootstrap registered526 polling with the real private
    /// Process task and Date stage adapter. Show/Close are explicit presentation
    /// completion seams; this is not a graphical or natural interaction test.</summary>
    public static class LovePlusFreeTimeAcknowledgementHostSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static int checks, cases;

        public static void RunFromCommandLine()
        {
            checks = cases = 0;
            foreach (var calling in new[] { false, true })
            foreach (var acknowledge in new[] { 528, 529 })
            foreach (var immediateClose in new[] { false, true })
                Verify(calling, acknowledge, immediateClose);
            Debug.Log("LOVEPLUS_FREE_TIME_ACK_HOST_PASS checks=" + checks + " cases=" + cases +
                " actual-Bootstrap-registered526/Date-Stage-binding/Calling-Process/old89-busy/pure-ticket-query/close-ack/resume/retirement/no-KVS-RNG; presentation_completion_seam=1 pixels=0 device=0");
        }

        private static void Verify(bool calling, int acknowledge, bool immediateClose)
        {
            var root = new GameObject("Free-time acknowledgement host"); root.SetActive(false);
            LovePlusLoverFreeTimeSession freeTime = null;
            LovePlusLoverDateStageContext stage = null;
            try
            {
                var host = root.AddComponent<LovePlusDemoBootstrap>();
                var sink = root.AddComponent<UnityScenarioPresentationSink>();
                var driver = root.AddComponent<ScenarioRuntimeDriver>();
                var barrier = new ScenarioAllPresentationBarrier(() =>
                    throw new InvalidOperationException("Registered526 polled unrelated presentation."));
                Set(host, "scenarioPresentation", sink); Set(host, "scenarioDriver", driver);
                Set(host, "allPresentationBarrier", barrier);
                var mode = host.GetType().GetField("activePlayMode", Private);
                mode.SetValue(host, Enum.Parse(mode.FieldType, calling ? "CallingDate" : "LoverDate"));
                var game = new ScenarioGameState();
                game.NativeWeather.date = new LovePlusNativeDateWeatherState();
                var process = new LovePlusLoverScriptProcessState();
                var shows = 0; var closes = 0; var afterWait = 0; uint? returnedEndType = null;
                freeTime = new LovePlusLoverFreeTimeSession((owner, generation) => shows++, generation =>
                {
                    closes++;
                    if (immediateClose && freeTime.IsActive)
                        Need(freeTime.CompleteClose(generation), "The real close callback did not acknowledge its current task.");
                });
                Set(host, calling ? "callingDateFreeTime" : "loverDateFreeTime", freeTime);
                var commands = LovePlusNativeCommands.CreateDefault(sink,
                    createAllWaitTicket: () => (ScenarioAsyncTicket)Invoke(host, "CreateScenarioAllWaitTicket"));
                var checkpoint = new ScenarioAsyncTicket(ScenarioTicketKind.Platform, label: "free-time-before526");
                commands.Register(65000, _ => ScenarioCommandResult.Suspended(checkpoint));
                commands.Register(65001, _ => { afterWait++; return ScenarioCommandResult.Completed(); });
                var runtime = new ScenarioRuntime(game, commands) { LoverScriptProcess = process, RejectGenericPortableCommands = true };
                driver.Initialize(runtime);
                if (calling)
                {
                    //Same actual Task74 association used by the CallingDate
                    //adapter; the zero global Date hunger is a known input.
                    freeTime.BindProcess(process);
                    freeTime.ConfigureCallingDate(commands, () => 0);
                }
                else
                {
                    var progression = new LovePlusProgressionState();
                    progression.LoverMode.CompleteConfession(0, progression.Relationship(0),
                        new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                    var dateState = new LovePlusLoverDateScriptState().CaptureSnapshot();
                    dateState.invite_to_eat_rest = 1;
                    var date = LovePlusLoverDateScriptState.Restore(dateState);
                    date.SetPart(14);
                    var entry = LovePlusLoverDateEntryContext.FromArchive(0, 201,
                        new DateTime(2026, 11, 13, 12, 0, 0), 12, 0);
                    stage = LovePlusLoverDateStageCommands.Configure(commands, runtime, date,
                        new LovePlusLoverDateEvaluationState(), entry, progression.LoverMode,
                        new LovePlusLoverCalendar(null, new DateTime(2012, 4, 9), 0),
                        progression.FriendMode.MailCallbacks, progression.Relationship, freeTime: freeTime, process: process);
                }
                runtime.NativeCommandExecuted += (context, result) =>
                {
                    if (context.Operation.function_id == acknowledge)
                        Need(result.ReturnValue == 2, "The real acknowledgement lost its original arity.");
                    if (context.Operation.function_id == 532) returnedEndType = result.ReturnValue;
                };
                var before = JsonConvert.SerializeObject(game.CaptureSnapshot());
                var operations = new[]
                {
                    LoverDateScriptSmokeTest.Call(525, calling ? 11u : 4u, 0),
                    LoverDateScriptSmokeTest.Call(acknowledge, 0x80000000, uint.MaxValue),
                    LoverDateScriptSmokeTest.Call(65000), LoverDateScriptSmokeTest.Call(526),
                    LoverDateScriptSmokeTest.Call(1), LoverDateScriptSmokeTest.Call(65001),
                    LoverDateScriptSmokeTest.Call(532), LoverDateScriptSmokeTest.Call(531)
                };
                Need(driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(operations)) == ScenarioRuntimeStatus.Suspended &&
                    ReferenceEquals(runtime.PendingTicket, checkpoint) && shows == 1 && closes == 0,
                    "The actual task/acknowledgement did not reach the before526 boundary.");
                var generation = freeTime.Generation;
                var userTicket = freeTime.CreateAllWaitTicket();
                Need(userTicket != null && !freeTime.Task.CompletionReady && freeTime.Task.AcknowledgementPolledByte == 0,
                    "ACK fabricated UI completion or observed its own acknowledgement.");
                Need(calling ? freeTime.SubmitBackgroundFeedback(generation, false) : freeTime.SubmitMenu(generation, 6),
                    "The original allowed input was rejected.");
                Need(closes == 0 && afterWait == 0, "Input bypassed8a/8b before the actual registered poll.");
                for (var read = 0; read < 8; read++)
                    Need(ReferenceEquals(freeTime.CreateAllWaitTicket(), userTicket) && closes == 0,
                        "A pure ticket query changed task flags or issued close.");

                Need(driver.ResumePending(0) == ScenarioRuntimeStatus.Suspended,
                    "First526 poll ignored old89 busy after a synchronous close callback.");
                var registeredTicket = runtime.PendingTicket;
                Need(runtime.RegisteredAsyncCommands.Contains(526u) && registeredTicket != null &&
                    !ReferenceEquals(registeredTicket, userTicket) && closes == 1 && afterWait == 0,
                    "Bootstrap did not use the actual registered526 predicate or issued close more than once.");
                if (immediateClose)
                {
                    Need(freeTime.CreateAllWaitTicket() == null && freeTime.IsComplete(userTicket),
                        "A completed UI did not release its own ticket independently of the old-busy poll.");
                }
                else
                {
                    Need(!barrier.IsComplete(registeredTicket) && !barrier.IsComplete(registeredTicket) &&
                        closes == 1 && afterWait == 0, "Unacknowledged close completed the registered wait or requested duplicate closes.");
                    Need(freeTime.CompleteClose(generation), "Delayed actual UI completion was rejected.");
                }
                Need(barrier.IsComplete(registeredTicket) && closes == 1,
                    "The next526 poll did not observe the real UI completion.");
                Need(driver.ResumePending(0) == ScenarioRuntimeStatus.Completed && afterWait == 1 &&
                    returnedEndType == (calling ? 0u : 1u) && !freeTime.IsActive,
                    "Original532/531 did not publish the accepted result and release the same task.");
                Need(!freeTime.SubmitMenu(generation, 6) && !freeTime.CompleteClose(generation),
                    "A late callback revived the released task.");
                Need(before == JsonConvert.SerializeObject(game.CaptureSnapshot()), "Task acknowledgements or polling wrote KVS/shared RNG.");
                cases++;
            }
            finally
            {
                freeTime?.Dispose(); stage?.Dispose();
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static void Set(object target, string name, object value) => target.GetType().GetField(name, Private).SetValue(target, value);
        private static object Invoke(object target, string name, params object[] arguments)
        {
            try { return target.GetType().GetMethod(name, Private).Invoke(target, arguments); }
            catch (TargetInvocationException error) { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw; }
        }
        private static void Need(bool condition, string message) { checks++; if (!condition) throw new InvalidOperationException(message); }
    }
}
