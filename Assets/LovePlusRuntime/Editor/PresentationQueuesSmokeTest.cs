using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class PresentationQueuesSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var checks = Verify(Directory.GetCurrentDirectory());
            VerifyUnityForwarding();
            VerifyMotionCommandBoundaries();
            Debug.Log("LOVEPLUS_PRESENTATION_QUEUES_OK: " + checks + "; actual Unity queue events");
        }

        private static void VerifyMotionCommandBoundaries()
        {
            var motions = new LovePlusMotionPlaybackQueue();
            motions.Request(99, new uint[] { 99 }, false);
            var sink = new QueueSink(motions, new LovePlusNativeFaceCommandState());
            var runtime = new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(sink));
            Need(Execute(runtime, Call(52)) == 0 && Execute(runtime, Call(592)) == 0 && !motions.HasQueued,
                "Zero-argument motion queue commands must leave the queue untouched.");
            Need(Execute(runtime, Call(52, 8, 250, 600, 0xfeedffff)) == 4 &&
                motions.Next.Selector == uint.MaxValue && motions.Next.Arguments.Count == 3 &&
                motions.Next.BlendMilliseconds == 250 && motions.Next.PostTransitionWaitMilliseconds == 600,
                "52 must sign-extend the selector and forward only its three tail values.");
            Need(Execute(runtime, Call(592, 999, 67, 700, 800, 0xbeef000b)) == 5 &&
                motions.CompleteCurrent().Selector == uint.MaxValue &&
                motions.Next.Selector == 11 && motions.Next.Arguments.Count == 4 &&
                motions.Next.InterruptAfterMilliseconds == 67 && motions.Next.PostTransitionWaitMilliseconds == 800,
                "592 must append the signed selector and retain its fourth-argument deadline.");
            LovePlusReviewedStateQueryCommands.Bind(runtime, new LovePlusReviewedStateQueryCommands.Inputs { ProcessPresent = false });
            Need(Execute(runtime, Call(52, 7)) == 1 && Execute(runtime, Call(592, 8)) == 1 &&
                motions.PendingCount == 1 && motions.Next.Selector == 11,
                "A missing ScriptProcess may not alter the owner's queue.");
        }

        private static void VerifyUnityForwarding()
        {
            var host = new GameObject("Original presentation queue binding");
            try
            {
                var sink = host.AddComponent<UnityScenarioPresentationSink>();
                var motions = new LovePlusMotionPlaybackQueue();
                motions.Request(99, new uint[] { 99 }, false);
                var faces = new LovePlusNativeFaceCommandState();
                sink.MotionQueueRequested += (selector, args) => motions.Request(selector, args, true, true);
                sink.FaceCommandRequested += command => faces.Request(command, true, false);
                var vm = new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(sink));
                Execute(vm, Call(592, 67, 400, 500, 10));
                Execute(vm, Call(592, 90, 800, 600, 11));
                Execute(vm, Call(596, 30, 4));
                Execute(vm, Call(596, 80, 5));
                Need(motions.PendingCount == 2 && motions.Next.InterruptAfterMilliseconds == 67 &&
                    motions.CompleteCurrent().Selector == 10 && motions.Next.Selector == 11,
                    "Unity motion append event did not retain original ABI/order.");
                Need(faces.QueuedSelectorAt(0) == 4 && faces.QueuedSelectorAt(1) == 5 &&
                    Math.Abs(faces.QueuedStrengthAt(1) - .8f) < .00001f,
                    "Unity expression append event was lost or replaced slot zero.");
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }
        public static int Verify(string root)
        {
            var document = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/presentation_queues_native.json")));
            var checks = 0;
            var player = new LovePlusScenarioPlayerPresentationSink();
            var playerMotions = new LovePlusMotionPlaybackQueue();
            playerMotions.Request(99, new uint[] { 99 }, false);
            var playerFaces = new LovePlusNativeFaceCommandState();
            player.MotionQueueRequested += (selector, args) => playerMotions.Request(selector, args, true, true);
            player.FaceCommandRequested += command => playerFaces.Request(command, true, false);
            var playerVm = new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(player));
            Execute(playerVm, Call(592, 67, 400, 500, 10));
            Execute(playerVm, Call(592, 90, 800, 600, 11));
            Execute(playerVm, Call(596, 30, 4));
            Execute(playerVm, Call(596, 80, 5));
            Need(playerMotions.PendingCount == 2 && playerMotions.Next.InterruptAfterMilliseconds == 67 &&
                playerMotions.CompleteCurrent().Selector == 10 && playerMotions.Next.Selector == 11,
                "Scenario player lost motion append ABI/order.");
            Need(playerFaces.QueuedSelectorAt(0) == 4 && playerFaces.QueuedSelectorAt(1) == 5 &&
                Math.Abs(playerFaces.QueuedStrengthAt(1) - .8f) < .00001f,
                "Scenario player lost face append ABI/order.");
            checks += 2;
            foreach (var sequence in document["sequences"])
            {
                var motions = new LovePlusMotionPlaybackQueue();
                motions.Request(99, new uint[] { 99 }, false);
                var faces = new LovePlusNativeFaceCommandState();
                var sink = new QueueSink(motions, faces);
                var runtime = new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(sink));
                runtime.RejectGenericPortableCommands = true;
                foreach (var step in sequence)
                {
                    var native = (int)step["native"];
                    var args = step["arguments"].ToObject<uint[]>();
                    if (native == 0)
                    {
                        motions.CompleteCurrent();
                        faces.PrepareMotion(false);
                    }
                    else Execute(runtime, Call(native, args));
                    var expected = step["expected"];
                    var pending = ((System.Collections.Generic.Queue<LovePlusMotionPlaybackRequest>)typeof(LovePlusMotionPlaybackQueue)
                        .GetField("pending", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(motions)).ToArray();
                    Need(pending.Length == expected["motions"].Count(), "motion queue capacity/order: " + step);
                    for (var i = 0; i < pending.Length; i++)
                    {
                        var item = expected["motions"][i];
                        Need(pending[i].Selector == (uint)item["selector"] && pending[i].BlendMilliseconds == (int)item["blend"] &&
                            pending[i].PostTransitionWaitMilliseconds == (int)item["wait"] && pending[i].InterruptAfterMilliseconds == (int)item["interrupt"],
                            "motion slot ABI: " + step);
                    }
                    for (var i = 0; i < 5; i++)
                        Need((faces.QueuedSelectorAt(i).HasValue ? (int)faces.QueuedSelectorAt(i).Value : -1) == (int)expected["faces"][i] &&
                            Math.Abs(faces.QueuedStrengthAt(i) - (float)expected["strengths"][i]) < .00001f, "expression slot ABI: " + step);
                    checks++;
                }
            }
            foreach (var row in document["deadlines"])
            {
                var mode = (int)row["mode"];
                var owner = new LovePlusNativeMotionOwnerState(mode, _ => 10, mode == 3 || mode == 4 ? 2 : 1, 9.75f);
                var manager = new LovePlusNativeMotionManagerState(_ => 123) { WaitLocked = (bool)row["locked"], AutoReturn = false };
                manager.Select(1, (bool)row["auto_idle"]);
                manager.Queue(500);
                typeof(LovePlusNativeMotionManagerState).GetProperty("WaitElapsed").SetValue(manager, (int)row["elapsed"]);
                var request = manager.Tick((int)row["delta"], owner, (bool)row["pending"], (int)row["deadline"]);
                var expected = row["expected"];
                Need(request == (expected["requested"].Type != JTokenType.Null) && manager.WaitElapsed == (int)expected["elapsed"] &&
                    manager.IdleElapsed == (int)expected["idle_elapsed"] && owner.Release == (bool)expected["release"], "queue deadline: " + row);
                checks++;
            }
            return checks;
        }
        private sealed class QueueSink : IScenarioPresentationSink, IScenarioCharacterPresentationSink,
            IScenarioFacePresentationSink, IScenarioMotionQueuePresentationSink
        {
            private readonly LovePlusMotionPlaybackQueue motions;
            private readonly LovePlusNativeFaceCommandState faces;
            public QueueSink(LovePlusMotionPlaybackQueue motions, LovePlusNativeFaceCommandState faces)
            { this.motions = motions; this.faces = faces; }
            public void PlayMotionCommand(uint selector, bool queued, IReadOnlyList<uint> args) => motions.Request(selector, args, queued);
            public void EnqueueMotionCommand(uint selector, IReadOnlyList<uint> args) => motions.Request(selector, args, true, true);
            public void SetFaceCommand(LovePlusFaceCommand command) => faces.Request(command, true, false);
            public void PlayMotion(uint selector, bool queued) => throw new InvalidOperationException("Lost raw motion ABI.");
            public void SetFace(uint selector, bool queued) => throw new InvalidOperationException("Lost raw expression ABI.");
            public void PlayVoice(uint id) { }
            public void SetBackground(uint id) { }
            public void ShowDialogue(SceneDialogueLine line) { }
            public void ShowChoiceCandidates(IReadOnlyList<SceneChoiceCandidate> choices) { }
            public void SetCharacterVisible(bool visible, IReadOnlyList<uint> args) { }
            public void SetMotionRegionControl(ScenarioMotionRegion region, IReadOnlyList<uint> args) { }
            public void SetFaceTowardCamera(bool enabled, uint ms) { }
            public void SetEyesTowardCamera(bool enabled, uint ms = 0) { }
            public void SetEyeDirection(int direction) { }
            public void ConfigureMouth(IReadOnlyList<uint> args) { }
        }

        private static void Need(bool valid, string message) { if (!valid) throw new InvalidOperationException(message); }
    }
}
