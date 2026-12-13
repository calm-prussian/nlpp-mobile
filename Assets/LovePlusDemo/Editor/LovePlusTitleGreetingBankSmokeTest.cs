using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Content;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    /// <summary>Controlled execution of every original Title greeting; no live saves or invented eligibility.</summary>
    public static class LovePlusTitleGreetingBankSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var folder = Path.GetFullPath("build/title-finish-20261116");
            Directory.CreateDirectory(folder);
            var samples = new List<object>();
            string failure = null;
            try
            {
                var root = Environment.GetEnvironmentVariable("LOVEPLUS_EXTERNAL_CONTENT_ROOT") ?? Path.GetFullPath("build/LovePlusContentFull/v1");
                var scan = LovePlusExternalContentScanner.ScanFast(root);
                Require(scan.Status == LovePlusContentScanStatus.Available, "Formal content is unavailable.");
                var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
                var database = LovePlusFriendConditionDatabase.LoadFromResources();
                var native = LovePlusTitleNativeDocument.Load();
                var tokens = native.descriptors.SelectMany(row => row.queries)
                    .SelectMany(database.AllPossibleResults).Select(row => row.Token)
                    .Concat(Enumerable.Range(0, 3).Select(native.Fallback)).Distinct().OrderBy(value => value).ToArray();
                Require(tokens.Length == 555, "Original Title greeting coverage changed.");
                foreach (var token in tokens)
                {
                    var loaded = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, token);
                    Require(loaded.Entry.bank == "script" &&
                        (loaded.Entry.script.EndsWith("044", StringComparison.Ordinal) || loaded.Entry.script.EndsWith("113", StringComparison.Ordinal)),
                        "Title route escaped the original 044/113 bank.");
                    var host = new GameObject("Controlled Title greeting " + token.ToString("x16"));
                    host.SetActive(false);
                    try
                    {
                        var title = host.AddComponent<LovePlusTitleGirlPlayback>();
                        var driver = host.AddComponent<ScenarioRuntimeDriver>();
                        var wait = typeof(LovePlusTitleGirlPlayback).GetMethod("CreateRegisteredWaitTicket", BindingFlags.Instance | BindingFlags.NonPublic);
                        typeof(LovePlusTitleGirlPlayback).GetField("driver", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(title, driver);
                        var sink = new RecordingSink();
                        var commands = LovePlusNativeCommands.CreateDefault(sink, sceneDataCatalog: loaded.Presentations,
                            createAllWaitTicket: () => (ScenarioAsyncTicket)wait.Invoke(title, null));
                        driver.Initialize(new ScenarioGameState(), commands,
                            new SceneDataPresentationDispatchHandler(loaded.Presentations, sink), loaded.Scripts);
                        var runtime = driver.Runtime;
                        runtime.Start(loaded.ScenarioObject, (int)(token & 0xffff));
                        var tickets = new List<string>();
                        while (runtime.Status == ScenarioRuntimeStatus.Suspended)
                        {
                            var ticket = runtime.PendingTicket;
                            Require(tickets.Count < 128, "Greeting did not reach END: " + token.ToString("x16"));
                            Require(ticket.Kind == ScenarioTicketKind.Timer || ticket.Kind == ScenarioTicketKind.Dialogue ||
                                ticket.Kind == ScenarioTicketKind.Audio ||
                                (ticket.Kind == ScenarioTicketKind.Motion && ticket.MotionWaitKind == ScenarioMotionWaitKind.ModelTask &&
                                 ScenarioMotionWaitRules.IsComplete(ticket, sink)), "Unhandled Title wait owner: " + ticket.Kind);
                            tickets.Add(ticket.Kind.ToString());
                            // Controlled model-ready/timer/voice completion only. Body completion
                            // is deliberately false: resource readiness must not wait for an idle loop.
                            // Actual motion/audio timing and eligibility
                            // are covered separately by real ShowTitle/TitleGirl visual tests.
                            runtime.Resume(ticket, 0);
                        }
                        Require(runtime.Status == ScenarioRuntimeStatus.Completed,
                            "Title route faulted: " + token.ToString("x16") + " " + runtime.Error);
                        samples.Add(new { token = token.ToString("x16"), script = loaded.Entry.script,
                            originalObject = loaded.ScenarioObject.index, tickets, sink.Dialogues,
                            sink.Voices, sink.Motions, sink.Faces });
                    }
                    finally { UnityEngine.Object.DestroyImmediate(host); }
                }
                LovePlus.Scenario.Editor.TitleGirlSelectionSmokeTest.RunAll();
                LovePlusTitleGirlBehaviorSmokeTest.RunFromCommandLine();
                LovePlusTitleGridArtSmokeTest.Validate();
                LovePlusTitleOrnamentArtSmokeTest.Validate();
            }
            catch (Exception exception) { failure = exception.ToString(); }
            File.WriteAllText(Path.Combine(folder, "greetings.json"), JsonConvert.SerializeObject(new
            {
                passed = failure == null, failure, count = samples.Count,
                scope = "Every statically reachable original Title route executed through formal IR, SceneData/default native registry and production cmdAllWait owner. Model-ready/timer/dialogue/audio completion is controlled; no claim that all routes are naturally eligible or that all voice/motion timings were rendered.",
                samples
            }, Formatting.Indented));
            Debug.Log(failure == null ? "LOVEPLUS_TITLE_GREETING_BANK_OK: 555 formal routes, real native registry and END" : "LOVEPLUS_TITLE_GREETING_BANK_FAILED: " + failure);
            EditorApplication.Exit(failure == null ? 0 : 1);
        }

        private sealed class RecordingSink : IScenarioPresentationSink, IScenarioMotionQueuePresentationSink, IScenarioVoiceSequenceSink,
            IScenarioMotionWaitOwner, IScenarioMotionTaskWaitOwner, IScenarioFacePresentationSink
        {
            public int Dialogues;
            public readonly List<uint> Voices = new(), Motions = new(), Faces = new();
            public void PlayVoice(uint id) => Voices.Add(id);
            public void PlayMotion(uint selector, bool queued) => Motions.Add(selector);
            public void EnqueueMotionCommand(uint selector, IReadOnlyList<uint> arguments) => Motions.Add(selector);
            public void SetFace(uint selector, bool queued) => Faces.Add(selector);
            public void SetFaceCommand(LovePlusFaceCommand command) => Faces.Add(command.Selector);
            public void SetBackground(uint selector) => throw new InvalidOperationException("A Title greeting requested a story background.");
            public void ShowDialogue(SceneDialogueLine line)
            {
                Require(!string.IsNullOrEmpty(line.Text), "Formal greeting dialogue is empty.");
                Dialogues++;
            }
            public void ShowChoiceCandidates(IReadOnlyList<SceneChoiceCandidate> choices) =>
                throw new InvalidOperationException("A Title greeting requested a dialogue choice.");
            public void PlayVoiceSequence(IReadOnlyList<SceneVoiceCue> cues) => Voices.AddRange(cues.Select(cue => cue.VoiceId));
            public void StopVoiceSequence() { }
            public bool IsModelTaskReady => true;
            public bool IsMotionComplete => false;
            public bool IsMotionStartPending => false;
            public float MotionFrame => 0;
            public bool IsMotionResourceReady(short selector) => Motions.Contains(unchecked((uint)selector));
            public bool IsCurrentMotionResource(short selector) => Motions.LastOrDefault() == unchecked((uint)selector);
            public bool PollMotionCompletion(bool release) => throw new InvalidOperationException("Unexpected body-end wait.");
            public bool HasMotionReached(uint elapsed) => throw new InvalidOperationException("Unexpected elapsed body wait.");
        }

        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
