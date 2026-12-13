using System;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class FreeTimeQueryCommandSmokeTest
    {
        private static int checks;
        private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        public static void RunFromCommandLine()
        {
            checks = 0;
            VerifyMissingProcess();
            VerifyQueries();
            VerifyPresentationUpdates();
            VerifyCameraBoundaries();
            VerifyRetiredProcess();
            Debug.Log("LOVEPLUS_FREE_TIME_QUERY_COMMAND_OK checks=" + checks +
                " absent/actual/lazy/arity/replay/signed-domain/registration/close-steps/camera-film/retired/no-KVS");
        }

        private static void VerifyMissingProcess()
        {
            foreach (var native in new[] { 525, 526, 527, 531, 532 })
            foreach (var args in new[] { Array.Empty<uint>(), new[] { uint.MaxValue }, new uint[] { 9, 8, 7, 6, 5, 4, 0 } })
            {
                var game = new ScenarioGameState();
                game.WriteNativeValue(LovePlusNativeStateKeys.NativeCommandValue((uint)native), uint.MaxValue);
                var before = JsonConvert.SerializeObject(game.CaptureSnapshot());
                var runtime = new ScenarioRuntime(game, LovePlusNativeCommands.CreateDefault(null))
                    { RejectGenericPortableCommands = true };
                var expected = native is 525 or 526 or 531 ? (uint)args.Length : 0;
                Need(Execute(runtime, Call(native, args)) == expected,
                    "Absent Process lost the original fallback and full arity for " + native);
                Need(runtime.RegisteredAsyncCommands.SequenceEqual(native == 526 ? new[] { 526u } : Array.Empty<uint>()),
                    "Missing Process changed the original526 registration.");
                Need(!LovePlusFreeTimeAcknowledgementCommands.PollRegistered526(runtime) &&
                    JsonConvert.SerializeObject(game.CaptureSnapshot()) == before,
                    "Absent query wrote a portable key or waited for a foreign task.");
            }
        }

        private static void VerifyQueries()
        {
            foreach (var replay in new byte[] { 0, 1, 2, 255 })
            foreach (var state in new byte[] { 0, 1, 2, 255 })
            foreach (var end in new byte[] { 0, 5, 22, 255 })
            {
                var game = new ScenarioGameState();
                var before = JsonConvert.SerializeObject(game.CaptureSnapshot());
                var process = new LovePlusLoverScriptProcessState(replay);
                var runtime = new ScenarioRuntime(game, LovePlusNativeCommands.CreateDefault(null))
                    { LoverScriptProcess = process, RejectGenericPortableCommands = true };
                Need(process.CurrentFreeTimeTask == null && Execute(runtime, Call(527)) == 0,
                    "527 did not lazily acquire the actual Process task.");
                var task = process.CurrentFreeTimeTask;
                Need(task != null && task.Request == null && LovePlusFreeTimeAcknowledgementCommands.PollRegistered526(runtime),
                    "A lazily allocated task fabricated a UI or became immediately ready.");
                Set(task, "State", state);
                Set(task, "EndType", end);
                foreach (var args in new[] { Array.Empty<uint>(), new[] { uint.MaxValue }, new uint[] { 9, 8, 7, 6, 5, 4, 0 } })
                {
                    Need(Execute(runtime, Call(526, args)) == state && Execute(runtime, Call(527, args)) == state &&
                        Execute(runtime, Call(532, args)) == end, "State/end bytes were conflated or lost their unsigned domain.");
                    Need(ReferenceEquals(task, process.CurrentFreeTimeTask), "Queries replaced their settled Process task.");
                }
                Need(Execute(runtime, Call(525, uint.MaxValue)) == 1 && ReferenceEquals(task, process.CurrentFreeTimeTask),
                    "An incomplete525 replaced the task.");
                Need(Execute(runtime, Call(528)) == 0 && !task.AcknowledgementObserved &&
                    LovePlusFreeTimeAcknowledgementCommands.PollRegistered526(runtime) && task.AcknowledgementObserved,
                    "Only the actual registered526 predicate may receive its ACK.");
                Need(Execute(runtime, Call(531, 17, uint.MaxValue)) == 2 && task.IsRetired &&
                    process.CurrentFreeTimeTask == null && !LovePlusFreeTimeAcknowledgementCommands.PollRegistered526(runtime),
                    "531 lost arity, retained its owner or the predicate recreated a released task.");
                Need(JsonConvert.SerializeObject(game.CaptureSnapshot()) == before, "Free-time commands wrote a persistent copy.");
            }
        }

        private static void VerifyPresentationUpdates()
        {
            var close = 0;
            LovePlusLoverFreeTimeSession session = null;
            session = new LovePlusLoverFreeTimeSession((_, _) => { }, generation =>
            {
                close++;
                session.CompleteClose(generation);
            });
            using (session)
            {
                session.BindPresentationUpdates();
                session.Start(LovePlusLoverFreeTimeRequest.ForCallingDate(0, 0));
                var ticket = session.CreateAllWaitTicket();
                Need(session.SubmitBackgroundFeedback(session.Generation, false) && close == 1 &&
                    !session.Task.CompletionReady, "Hiding the real panel bypassed the native closing updates.");
                for (var poll = 0; poll < 8; poll++) Need(session.PollRegistered526(), "Polling advanced a presentation phase.");
                session.AdvancePresentation();
                Need(session.PollRegistered526() && !session.Task.CompletionReady, "Closing step2 published ready early.");
                session.AdvancePresentation();
                Need(session.Task.CompletionReady && session.IsComplete(ticket), "Closing step6 failed to publish actual readiness.");
                Invoke(session.Task, "Acknowledge");
                Need(session.PollRegistered526() && session.Task.AcknowledgementObserved && !session.Task.CompletionReady,
                    "A late ACK bypassed old89 sampling.");
                session.AdvancePresentation();
                Need(!session.PollRegistered526(), "The settled step6 did not republish ready after a late ACK.");
                session.End();
                Need(!session.CompleteClose(session.Generation) && !session.IsComplete(ticket), "Retirement revived the previous close.");
            }
        }

        private static void VerifyCameraBoundaries()
        {
            var game = new ScenarioGameState();
            LovePlusCameraWork.InitializeNewPlayer(game);
            var camera = new LovePlusPhotographySession(game);
            Need(camera.PrepareForFreeTime() && !camera.CanOfferFreeTimeSpecialAction && !camera.BlocksScriptTouch,
                "A missing CameraUI was invented for a free-time query.");
            camera.InitializeSceneFilm();
            Need(camera.NativeGyroOwner.OriginalControlCategory == 0 && camera.CanOfferFreeTimeSpecialAction,
                "Camera allocation fabricated a loaded control record or lost its actual film.");
            var shared = camera.NativeGyroOwner;
            camera.OpenStoryView(0);
            camera.MarkPresentationReady();
            Need(shared.Mode == 3 && shared.OriginalControlCategory == 4 && camera.BlocksScriptTouch &&
                !camera.PrepareForFreeTime(), "The actual rendered camera lost the separate raw4 touch gate.");
            camera.CloseStoryView();
            Need(shared.Mode == 1 && shared.OriginalControlCategory == 3 && !camera.BlocksScriptTouch &&
                !camera.PrepareForFreeTime(), "Closing the viewfinder conflated input Mode and CameraUI record category.");
            camera.AdvanceNativeGyroIdle();
            Need(shared.OriginalControlCategory == 1 && camera.PrepareForFreeTime() && camera.CanOfferFreeTimeSpecialAction,
                "The actual closed standby did not acknowledge the free-time close request.");
            var shows = 0;
            using (var session = new LovePlusLoverFreeTimeSession((_, _) => shows++, _ => { }))
            {
                session.BindCameraPreparation(camera.PrepareForFreeTime);
                session.BindSpecialCameraPermission(() => camera.CanOfferFreeTimeSpecialAction);
                var request = LovePlusLoverFreeTimeRequest.ForDate(0, new LovePlusLoverDateScriptState(), 0);
                session.Start(request);
                Need(shows == 1 && session.AllowsSpecialInteraction, "An available actual film did not expose the permitted special action.");
                session.End();
                var state = typeof(LovePlusPhotographySession).GetField("nativePhotographyState", Instance).GetValue(camera);
                state.GetType().GetField("Remaining", Instance).SetValue(state, (int?)0);
                session.Start(request);
                Need(shows == 2 && !session.AllowsSpecialInteraction &&
                    !session.SubmitBackgroundFeedback(session.Generation, true), "Exhausted actual film exposed a camera action.");
            }
            var borrowed = new LovePlusPhotographySession(game);
            borrowed.BindNativeGyroOwner(shared);
            Need(!borrowed.CanOfferFreeTimeSpecialAction, "A new borrower refilled the shared film count.");
            borrowed.RetireNativeGyroOwner();
            Need(shared.IsDestroyed && shared.OriginalControlCategory == 0, "Camera retirement retained a stale control record.");
        }

        private static void VerifyRetiredProcess()
        {
            var process = new LovePlusLoverScriptProcessState();
            var runtime = new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(null))
                { LoverScriptProcess = process };
            process.Kvs.Dispose();
            foreach (var native in new[] { 525, 526, 527, 531, 532 })
            {
                var rejected = false;
                try
                {
                    rejected = runtime.Start(NativeAsyncRegistrationSmokeTest.Program(Call(native))) == ScenarioRuntimeStatus.Faulted;
                }
                catch (InvalidOperationException) { rejected = true; }
                Need(rejected, "A retired Process continued to execute free-time commands.");
            }
        }

        private static void Set(object target, string property, object value) =>
            target.GetType().GetProperty(property, Instance).SetValue(target, value);
        private static void Invoke(object target, string method) => target.GetType().GetMethod(method, Instance).Invoke(target, null);
        private static void Need(bool condition, string message)
        {
            checks++;
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
