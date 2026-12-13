using System;
using System.Collections.Generic;
using System.IO;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static ScenarioRuntime photographyLifetimeVm;
        private static LovePlusPhotographySession photographyLifetimeOwner;
        private static NativeCommandContext photographyLifetimeContext, photographyLatestContext;
        private static NativeCommandHandler photographyLifetimeHandler, photographyLatestHandler;
        private static readonly List<Action> photographyOldActions = new List<Action>();
        private static int photographyLifetimeChecks, photographyRetiredActions, photographySameOwnerChecks;

        private static void BindPhotographyLifetimeProbe(NativeCommandRegistry commands, ScenarioRuntime runtime)
        {
            if (Environment.GetEnvironmentVariable("LOVEPLUS_PHOTOGRAPHY_LIFETIME_QA") != "1") return;
            runtime.NativeCommandExecuted += (c, _) =>
            {
                if (c.Operation.function_id != 902 && c.Operation.function_id != 903) return;
                photographyLatestContext = c;
                Require(commands.TryGetHandler((uint)c.Operation.function_id, out photographyLatestHandler), "Actual photography handler is unavailable.");
            };
        }

        private static void ObservePhotographyLifetimeProbe()
        {
            if (Environment.GetEnvironmentVariable("LOVEPLUS_PHOTOGRAPHY_LIFETIME_QA") != "1") return;
            var runtime = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
            var panel = Get<GameObject>("loverPhotographyRoot");
            if (runtime == null || ReferenceEquals(runtime, photographyLifetimeVm) || runtime.PendingTicket?.Payload != 950 ||
                photographyOwner?.IsReady != true || panel == null || !panel.activeInHierarchy) return;
            if (photographyLifetimeVm != null)
            {
                var before = JsonConvert.SerializeObject(photographyState.CaptureSnapshot());
                var ticket = runtime.PendingTicket;
                var remaining = photographyOwner.Remaining;
                var completed = photographyOwner.CompletedPhotographs;
                var files = Directory.GetFiles(photographyRoot, "*.png", SearchOption.AllDirectories).Length;
                var speech = Get<InputField>("loverPhotographySpeechInput");
                var speechText = speech != null ? speech.text : null;
                foreach (var action in photographyOldActions) action();
                var rejected = false;
                try { photographyLifetimeHandler(photographyLifetimeContext); }
                catch (InvalidOperationException error) { rejected = error.Message == "Retired QA photography VM."; }
                Require(rejected, "Retained old902/903 reached the new photography presentation.");
                Require(ReferenceEquals(ticket, runtime.PendingTicket) && ReferenceEquals(panel, Get<GameObject>("loverPhotographyRoot")) &&
                    panel.activeInHierarchy && !photographyOwner.IsFinished && photographyOwner.Remaining == remaining &&
                    photographyOwner.CompletedPhotographs == completed &&
                    before == JsonConvert.SerializeObject(photographyState.CaptureSnapshot()) &&
                    Directory.GetFiles(photographyRoot, "*.png", SearchOption.AllDirectories).Length == files &&
                    (speech == null || speech.text == speechText), "Old photography input changed the next actual same-owner task.");
                photographyRetiredActions += photographyOldActions.Count;
                photographyLifetimeChecks++;
                if (ReferenceEquals(photographyLifetimeOwner, photographyOwner)) photographySameOwnerChecks++;
            }
            photographyOldActions.Clear();
            foreach (var button in panel.GetComponentsInChildren<Button>(true))
            {
                var click = button.onClick;
                photographyOldActions.Add(() => click.Invoke());
            }
            foreach (var button in panel.GetComponentsInChildren<LovePlusPhotographyHoldButton>(true))
                if (button.Pulse != null) photographyOldActions.Add(button.Pulse);
            foreach (var drag in panel.GetComponentsInChildren<LovePlusPhotographyViewDrag>(true))
            {
                var move = drag.Drag;
                if (move != null) photographyOldActions.Add(() => move(new Vector2(12, 7)));
            }
            var recognize = Get<Action<int>>("loverPhotographyRecognizedText");
            if (recognize != null) photographyOldActions.Add(() => recognize(9));
            Require(ReferenceEquals(photographyLatestContext?.Runtime, runtime), "New actual902/903 was not observed.");
            photographyLifetimeVm = runtime;
            photographyLifetimeOwner = photographyOwner;
            photographyLifetimeContext = photographyLatestContext;
            photographyLifetimeHandler = photographyLatestHandler;
            File.WriteAllText(Path.Combine(output, "photography-lifetime-qa.json"), JsonConvert.SerializeObject(new
            {
                checks = photographyLifetimeChecks, retiredActions = photographyRetiredActions,
                heldActions = photographyOldActions.Count, sameOwnerChecks = photographySameOwnerChecks,
                scope = "Retained actual Button/Pulse/Drag/recognizer and902/903 from the previous VM, invoked only after the next actual950 (sameOwnerChecks records actual identity). No fabricated input result or singleton state."
            }, Formatting.Indented));
        }
    }
}
