#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Content;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LovePlusMiniGameScriptProcessSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var ordinary = new ScenarioRuntime(new ScenarioGameState(), commands);
            var opcode = NativeAsyncRegistrationSmokeTest.Program(LoverDateScriptSmokeTest.Call(558, 70, 71));
            uint ordinaryResult = uint.MaxValue;
            ordinary.NativeCommandExecuted += (_, result) => ordinaryResult = result.ReturnValue;
            Require(ordinary.Start(opcode) == ScenarioRuntimeStatus.Completed && ordinaryResult == 2 &&
                ordinary.RegisteredAsyncCommands.Count == 0, "Ordinary 558 must return argc without registration.");

            var scan = LovePlusExternalContentScanner.ScanPackagesFast(Path.Combine("build", "LovePlusContent", "v1"),
                new[] { LovePlusScenarioPlayerLoader.CatalogPackageId });
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            for (var girl = 0; girl < 3; girl++)
            {
                var scenario = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, LovePlusMiniGameScriptProcess.StartToken(girl));
                VerifyFormalRoute(scenario);
                if (girl == 0) VerifyFaultRetiresProcess(scenario);
            }
            Debug.Log("LOVEPLUS_MINIGAME_SCRIPT_PROCESS_OK: ordinary argc, three formal 134 objects and invalid response retirement");
        }

        private static void VerifyFormalRoute(LovePlusLoadedScenario scenario)
        {
            var view = new StoryView();
            var commands = LovePlusNativeCommands.CreateDefault(view);
            var vm = new ScenarioRuntime(new ScenarioGameState(), commands,
                new SceneDataPresentationDispatchHandler(scenario.Presentations, view), scenario.Scripts)
            {
                LoverScriptProcess = new LovePlusLoverScriptProcessState(),
                RejectGenericPortableCommands = true
            };
            using var process = new LovePlusMiniGameScriptProcess(vm);
            var host = new GameObject("MiniGame Script Fixture");
            try
            {
                var driver = host.AddComponent<ScenarioRuntimeDriver>();
                var update = typeof(ScenarioRuntimeDriver).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic);
                var responses = new List<int>();
                var completed = false;
                vm.ScriptCallStarted += (source, _) => responses.Add(source.entry_selector);
                driver.Completed += _ => completed = true;
                driver.Initialize(vm);
                driver.StartScenario(scenario.ScenarioObject);
                CompletePresentation(driver);
                var originalWait = vm.PendingTicket;
                Require(originalWait?.Kind == ScenarioTicketKind.MiniGameScriptCall && vm.RegisteredAsyncCommands.Last() == 558,
                    "Formal opcode87 did not enter the dedicated wait.");
                update.Invoke(driver, null);
                Require(vm.PendingTicket?.Kind == ScenarioTicketKind.MiniGameScriptCall &&
                    vm.PendingTicket != originalWait && responses.Count == 0,
                    "An empty mailbox must allow one slice of the formal loop per process update.");
                originalWait = vm.PendingTicket;
                try
                {
                    driver.ResumePending();
                    throw new Exception("A generic ticket resume discarded the minigame response.");
                }
                catch (InvalidOperationException) { }
                var route = scenario.ScenarioObject.route.Key;
                Require(process.TryQueueResponse(route | 1ul) && process.TryQueueResponse(route | 2ul),
                    "The owned process rejected a response.");
                driver.SetPaused(true);
                update.Invoke(driver, null);
                Require(vm.PendingTicket == originalWait, "The paused driver processed a response.");
                driver.SetPaused(false);
                update.Invoke(driver, null);
                CompletePresentation(driver);
                Require(vm.PendingTicket?.Kind == ScenarioTicketKind.Dialogue && vm.TokenCallDepth == 1 &&
                    responses.SequenceEqual(new[] { 2 }) && view.Dialogues == 1,
                    "The latest response did not enter the real 134 dialogue on the same VM.");

                Require(process.TryQueueResponse(route | 1000ul), "The process rejected the exit selector.");
                update.Invoke(driver, null);
                Require(responses.Count == 1, "The exit interrupted an active dialogue.");
                driver.ResumePending();
                CompletePresentation(driver);
                Require(vm.PendingTicket?.Kind == ScenarioTicketKind.MiniGameScriptCall &&
                    vm.PendingTicket != originalWait, "The reaction did not return to the formal 558 loop.");
                update.Invoke(driver, null);
                Require(completed && vm.Status == ScenarioRuntimeStatus.Completed && vm.TokenCallDepth == 0 &&
                    responses.SequenceEqual(new[] { 2, 1000 }) && !process.TryQueueResponse(route | 1ul),
                    "The exit selector did not clear the shared local or retire its mailbox.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        private static void VerifyFaultRetiresProcess(LovePlusLoadedScenario scenario)
        {
            var vm = new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(null),
                scriptResolver: scenario.Scripts);
            using var process = new LovePlusMiniGameScriptProcess(vm);
            var program = NativeAsyncRegistrationSmokeTest.Program(LoverDateScriptSmokeTest.Call(558));
            Require(vm.Start(program) == ScenarioRuntimeStatus.Suspended, "The fault fixture must suspend first.");
            var invalid = scenario.ScenarioObject.route.Key | (ulong)ushort.MaxValue;
            Require(process.TryQueueResponse(invalid) && process.TryAdvance() &&
                vm.Status == ScenarioRuntimeStatus.Faulted && vm.Error is FormatException &&
                vm.PendingTicket == null && !process.TryQueueResponse(invalid),
                "An invalid response must fault the owning VM and retire the mailbox.");
        }

        private static void CompletePresentation(ScenarioRuntimeDriver driver)
        {
            for (var i = 0; i < 24; i++)
            {
                var ticket = driver.Runtime.PendingTicket;
                if (ticket == null || ticket.Kind == ScenarioTicketKind.Dialogue || ticket.Kind == ScenarioTicketKind.MiniGameScriptCall)
                    return;
                Require(ticket.Kind == ScenarioTicketKind.Timer || ticket.Kind == ScenarioTicketKind.Motion ||
                    ticket.Kind == ScenarioTicketKind.AllPresentation, "Unexpected formal 134 ticket " + ticket);
                driver.ResumePending();
            }
            throw new InvalidOperationException("The formal script did not reach the expected input.");
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private sealed class StoryView : IScenarioPresentationSink
        {
            public int Dialogues { get; private set; }
            public void ShowDialogue(SceneDialogueLine line) => Dialogues++;
            public void PlayVoice(uint voiceId) { }
            public void PlayMotion(uint motionSelector, bool queued) { }
            public void SetFace(uint faceSelector, bool queued) { }
            public void SetBackground(uint backgroundSelector) { }
            public void ShowChoiceCandidates(IReadOnlyList<SceneChoiceCandidate> choices) { }
        }
    }
}
#endif
