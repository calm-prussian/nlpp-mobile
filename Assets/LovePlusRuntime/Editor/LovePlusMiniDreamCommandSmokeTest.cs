#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Content;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LovePlusMiniDreamCommandSmokeTest
    {
        public static void RunFromCommandLine() =>
            Debug.Log("MINI_DREAM_COMMAND_PASS checks=" + Verify(Directory.GetCurrentDirectory()));

        public static int Verify(string root)
        {
            var scan = LovePlusExternalContentScanner.ScanPackagesFast(Path.Combine(root, "build", "LovePlusContent", "v1"),
                new[] { LovePlusScenarioPlayerLoader.CatalogPackageId });
            Require(scan.Status == LovePlusContentScanStatus.Available, "Formal short-dream packages are unavailable.");
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            var database = LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes(Path.Combine(root,
                "unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes")));
            var checks = 0;
            foreach (var (girl, code, file) in new[] { (0u, "tkn", "t960"), (1u, "kby", "k960"), (2u, "ang", "a960") })
            {
                var parent = LovePlusScenarioPlayerLoader.Load(scan, catalog, catalog.RequireEntry("script/" + file), 0, 0);
                var op = parent.ScenarioObject.blocks.SelectMany(block => block.operations)
                    .Single(value => value.function_id == 475);
                var queries = new[] { "condition_058" + code + "_simple_dream",
                    "condition_073" + code + "_simple_dream_append_00", "condition_073" + code + "_simple_dream_append_01",
                    "condition_106" + code + "_mini_dream_event_00", "condition_106" + code + "_mini_dream_event_01",
                    "condition_106" + code + "_mini_dream_event_02" };
                var rows = queries.SelectMany(query => database.Evaluate(query, predicate => predicate.Selector == 0)).ToArray();
                Require(rows.Length == 300, "Original short dream does not expose six pages of 50 options.");
                foreach (var expected in new[] { rows[1], rows[51], rows[151] })
                {
                    var state = new ScenarioGameState();
                    foreach (var row in rows)
                        if (row.Token != expected.Token) state.WriteBitFlag(row.NativeIdentity, 1);
                    var randomBefore = state.CaptureRandomState();
                    Require(LovePlusMiniDreamCommands.Select(database, state, girl) == expected.Token &&
                        randomBefore.SequenceEqual(state.CaptureRandomState()), "Single eligible short dream drew RNG.");

                    var view = new StoryView();
                    var commands = LovePlusNativeCommands.CreateDefault(view, screen: view);
                    var vm = new ScenarioRuntime(state, commands, new SceneDataPresentationDispatchHandler(parent.Presentations, view), parent.Scripts)
                        { LoverScriptProcess = new LovePlusLoverScriptProcessState(), RejectGenericPortableCommands = true };
                    LovePlusSharedFlagProcessOwners.BindState(vm, contextMode: 2, replay: 0, validate: null);
                    var result = (Arity: 0u, Token: 0ul);
                    vm.NativeCommandExecuted += (ctx, value) =>
                    {
                        if (ctx.Operation.function_id == 475) result = (value.ReturnValue, value.ScriptCallToken);
                    };
                    var parentProgram = NativeAsyncRegistrationSmokeTest.Program(
                        LoverDateScriptSmokeTest.Call(474), op, LoverDateScriptSmokeTest.Call(476));
                    var status = vm.Start(parentProgram);
                    Require(status == ScenarioRuntimeStatus.Suspended && view.ActiveEffect && view.ForceAuto,
                        "474 did not register its frame and start the current HUD task.");
                    status = vm.Resume(vm.PendingTicket);
                    Require(status == ScenarioRuntimeStatus.Suspended && vm.PendingTicket.Kind == ScenarioTicketKind.Dialogue &&
                        !ReferenceEquals(vm.CurrentScenarioObject, parentProgram) && result == (1u, expected.Token) && view.DialogueCount == 1,
                        "475 did not run the formal child inside the parent VM: " + vm.Error);
                    status = vm.Resume(vm.PendingTicket);
                    Require(status == ScenarioRuntimeStatus.Completed && state.ReadBitFlag(expected.NativeIdentity) == 1 &&
                        !view.ActiveEffect && !view.ForceAuto, "The formal short dream did not return or clean up: " + vm.Error);
                    checks++;
                }
            }
            return checks;
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private sealed class StoryView : IScenarioPresentationSink, IScenarioScreenSink, IScenarioMessageAutoSink, IScenarioMiniDreamScreenSink
        {
            public bool ActiveEffect { get; private set; }
            public bool ForceAuto { get; private set; }
            public int DialogueCount { get; private set; }
            public bool BeginMiniDream(ScenarioRuntime process) => ActiveEffect = true;
            public void EndMiniDream(ScenarioRuntime process) => ActiveEffect = false;
            public void SetForceAutoMessage(bool enabled) => ForceAuto = enabled;
            public void ShowDialogue(SceneDialogueLine line) => DialogueCount++;
            public void PlayVoice(uint voiceId) { }
            public void PlayMotion(uint motionSelector, bool queued) { }
            public void SetFace(uint faceSelector, bool queued) { }
            public void SetBackground(uint backgroundSelector) { }
            public void ShowChoiceCandidates(IReadOnlyList<SceneChoiceCandidate> choices) { }
            public void Fade(bool fadeOut, uint mode, uint durationMilliseconds) { }
            public void PushSubMenu(uint menuType) { }
            public uint? PopSubMenu() => null;
        }
    }
}
#endif
