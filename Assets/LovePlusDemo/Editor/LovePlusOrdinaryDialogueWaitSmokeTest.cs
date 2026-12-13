using System;
using System.Reflection;
using System.Linq;
using LovePlus.Scenario;
using LovePlus.Scenario.Editor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    // Exercise the production host callback, with an unrelated camera/appearance
    // operation still busy. Native517 does not register an async command.
    public static class LovePlusOrdinaryDialogueWaitSmokeTest
    {
        private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

        public static void RunFromCommandLine()
        {
            var holder = new GameObject("Dialogue wait boundary QA");
            holder.SetActive(false);
            try
            {
                var host = holder.AddComponent<LovePlusDemoBootstrap>();
                var sink = holder.AddComponent<UnityScenarioPresentationSink>();
                var driver = holder.AddComponent<ScenarioRuntimeDriver>();
                driver.Initialize(new ScenarioGameState(), new NativeCommandRegistry());
                Set(host, "scenarioPresentation", sink);
                Set(host, "scenarioDriver", driver);
                Set(host, "allPresentationBarrier", new ScenarioAllPresentationBarrier(() => true));
                var cache = new LovePlusOrdinaryDialogueCache();
                var line = new SceneDialogueLine();
                typeof(SceneDialogueLine).GetProperty("Text").SetValue(line, "Restored caller");
                typeof(SceneDialogueLine).GetProperty("VoiceCues").SetValue(line, new[] { new SceneVoiceCue() });
                cache.Capture(line);
                cache.Replay(new Sink());
                sink.DialogueCache = cache;
                var ticket = (ScenarioAsyncTicket)typeof(LovePlusDemoBootstrap)
                    .GetMethod("CreateScenarioAllWaitTicket", Private).Invoke(host, null);
                Require(ticket?.Kind == ScenarioTicketKind.Dialogue,
                    "An unrelated busy presentation suppressed the empty native517 confirmation boundary.");
                Require(!cache.ReplayWaitPending, "Replay confirmation was not consumed exactly once.");
                foreach (var busy in new[] { false, true })
                {
                    foreach (var ids in new[] { new int[0], new[] { 6 }, new[] { 6, 124 }, new[] { 50, 50 } })
                    {
                        var commands = new NativeCommandRegistry();
                        foreach (var id in ids.Distinct()) commands.Register((uint)id, _ => ScenarioCommandResult.Completed());
                        commands.Register(1, _ =>
                        {
                            var waiting = (ScenarioAsyncTicket)typeof(LovePlusDemoBootstrap)
                                .GetMethod("CreateScenarioAllWaitTicket", Private).Invoke(host, null);
                            var expected = ids.Length == 0 ? (ScenarioTicketKind?)ScenarioTicketKind.Dialogue :
                                ids.Last() == 50 ? ScenarioTicketKind.Motion :
                                busy && ids.Length > 1 ? ScenarioTicketKind.AllPresentation : (ScenarioTicketKind?)null;
                            Require(waiting?.Kind == expected, "Host used rendered busy state instead of native registrations.");
                            return waiting == null ? ScenarioCommandResult.Completed() : ScenarioCommandResult.Suspended(waiting);
                        });
                        Set(host, "allPresentationBarrier", new ScenarioAllPresentationBarrier(() => busy));
                        driver.Initialize(new ScenarioGameState(), commands);
                        cache.Replay(new Sink());
                        var operations = ids.Select(id => NativeAsyncRegistrationSmokeTest.Call(id))
                            .Concat(new[] { NativeAsyncRegistrationSmokeTest.Call(1) }).ToArray();
                        var status = driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(operations));
                        Require(status != ScenarioRuntimeStatus.Faulted && !cache.ReplayWaitPending,
                            "Host wait callback failed or left a stale replay flag: " + driver.Runtime.Error);
                        if (status == ScenarioRuntimeStatus.Suspended)
                            driver.Runtime.ReportExternalFailure(new OperationCanceledException("Isolated wait fixture retired"));
                    }
                }
                Debug.Log("LOVEPLUS_ORDINARY_DIALOGUE_WAIT_OK actual host/VM callback, empty/nonempty/duplicate registrations, busy/idle presentation, one-shot replay confirmation");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(holder);
            }
        }

        private static void Set(object target, string name, object value) =>
            target.GetType().GetField(name, Private).SetValue(target, value);
        private static void Require(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }
        private sealed class Sink : IScenarioPresentationSink
        {
            public void ShowDialogue(SceneDialogueLine line) { }
            public void PlayVoice(uint id) { }
            public void PlayMotion(uint selector, bool queued) { }
            public void SetFace(uint selector, bool queued) { }
            public void SetBackground(uint selector) { }
            public void ShowChoiceCandidates(System.Collections.Generic.IReadOnlyList<SceneChoiceCandidate> choices) { }
        }
    }
}
