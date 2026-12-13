using System;
using System.Collections.Generic;
using System.Linq;
using LovePlus.Content;
using LovePlus.Scenario;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusRenewalOrdinaryUiSmokeTest
    {
        private static bool legacyGraphical;
        private static string previousLegacyHold;
        private static readonly List<object> legacyRuns = new List<object>();
        private static readonly HashSet<string> legacyCaptures = new HashSet<string>();
        private static int legacyLines, legacyCountFrames, legacyMaximumPresses, legacyMaximumAttempts, legacyCleanupFrame;
        private static string legacyLastTicket, legacyLastStatus;
        private static double legacyLastProgress;
        private static UnityRenewalSkinshipInput legacyObservedInput;
        private static bool legacyCountProbeStarted, legacyCountProbeVisible, legacyCountProbeReleased;
        private static object legacyCountProbe;
        private const string LegacyScope = "Explicit isolated Date stage14 fixture, original t051 visual preparation and actual33 resource producer. Original t913/13 with no input, then t912/8 with original outer global60=2. Actual model ray hits and physical tap/hold driver, FEE/FEF/FF0/FF1, original script/voice waits and cleanup. Count-window presentation is a separate actual1042 opcode probe on the same live earned point owner; paired with its own actual1043 cleanup; the child script unloads its earlier window before the probed attempt. No natural-date entry or full-date publication claim.";

        public static void RunLegacyInteractionFromCommandLine() => Run(false, true);

        private static void InitializeLegacyGraphical()
        {
            previousLegacyHold = Environment.GetEnvironmentVariable("LOVEPLUS_LEGACY_HOLD_INPUT");
            Environment.SetEnvironmentVariable("LOVEPLUS_LEGACY_HOLD_INPUT", "1");
            legacyRuns.Clear(); ResetLegacyGraphicalCounters();
        }
        private static void RestoreLegacyGraphicalEnvironment() =>
            Environment.SetEnvironmentVariable("LOVEPLUS_LEGACY_HOLD_INPUT", previousLegacyHold);
        private static void ResetLegacyGraphicalCounters()
        {
            legacyCaptures.Clear(); legacyLastTicket = legacyLastStatus = null; legacyLastProgress = EditorApplication.timeSinceStartup; legacyObservedInput = null;
            legacyLines = legacyCountFrames = legacyMaximumPresses = legacyMaximumAttempts = 0;
            legacyCountProbeStarted = legacyCountProbeVisible = legacyCountProbeReleased = false; legacyCountProbe = null;
            LegacyInteractionUiDriver.Reset();
        }
        private static LovePlusLoadedScenario LoadLegacyGraphicalScene()
        {
            var catalog = Get<LovePlusScenarioPlayerCatalogDocument>("scriptBankCatalog");
            var script = run == 0 ? "t913" : "t912";
            return LovePlusScenarioPlayerLoader.Load(Get<LovePlusContentScanResult>("scriptBankScan"), catalog,
                catalog.RequireEntry("script/" + script), run == 0 ? 13 : 8, 0);
        }
        private static void PrepareLegacyGraphicalFixture()
        {
            // Original relationship ctor value, preserved independently in the
            // transaction. No good/bad target, gesture result or points are set.
            Require(date.Progression.LoverMode.SharedByte40 == 0,
                "Fresh original relationship did not preserve its known byte40 constructor state.");
            if (run == 1) date.State.WriteGlobal(60, 2); // Original outer caller's kiss-route argument.
        }
        private static void BeforeLegacyGraphicalStart()
        {
            var runtime = Get<ScenarioRuntimeDriver>("scenarioDriver").Runtime;
            runtime.RejectGenericPortableCommands = true;
            if (run == 0)
            {
                // t913/13 is a child script; its original t912 parent acquires
                // these effect/FF1 resources before calling it. Use actual875.
                Require(Execute(runtime, LovePlus.Scenario.Editor.LoverDateScriptSmokeTest.Call(875)) == 1, "Original parent875 did not acquire its resource owner.");
            }
            Get<LovePlusCameraPresentationController>("cameraPresentation").RefreshViewport();
            Capture("run-" + run + "-prepared-original-model");
        }
        private static void RequireLegacyCountProbeReleased(object presentation)
        {
            var ownedWindow = presentation?.GetType().GetField("countWindow", Private)?.GetValue(presentation) as LovePlusLegacyKissCountPresenter;
            var resources = Get<LovePlusRenewalResourceAssets>("renewalDateResources");
            Require(ownedWindow == null && !resources.IsEffectGroupLoaded(6) &&
                !resources.IsEffectGroupLoaded(7) && !resources.IsEffectGroupLoaded(8),
                "Independent actual1043 did not release its count task and all three texture groups.");
        }

        private static uint ExecuteLegacyCountProbe(ScenarioRuntime runtime, int native, params uint[] arguments)
        {
            // Use the production binding without replacing the active VM's registry or pending operation.
            var commands = (NativeCommandRegistry)typeof(ScenarioRuntime).GetField("commands", Private).GetValue(runtime);
            var operation = LovePlus.Scenario.Editor.LoverDateScriptSmokeTest.Call(native, arguments);
            var context = (NativeCommandContext)Activator.CreateInstance(typeof(NativeCommandContext), Private,
                null, new object[] { runtime, operation, arguments }, null);
            var result = commands.Execute(context);
            Require(!result.IsSuspended, "Count-window probe suspended its native call.");
            return result.ReturnValue;
        }

        private static void TickLegacyGraphical(ScenarioRuntime runtime)
        {
            if (phase == 8)
            {
                if (Time.frameCount <= legacyCleanupFrame + 1) return;
                Require(Get<LovePlusLegacySkinshipSession>("legacyDateSkinship") == null &&
                    (legacyObservedInput == null || !legacyObservedInput.Active), "Legacy task leaked its active input lease.");
                Require(!Get<Canvas>("canvas").GetComponentsInChildren<LovePlusLegacyKissCountPresenter>(true).Any(),
                    "Original count window survived legacy task disposal.");
                Capture("run-" + run + "-cleaned");
                if (run == 0)
                {
                    run = 1; ResetLegacyGraphicalCounters(); BeginWarmup(); return;
                }
                Finish(); return;
            }
            var session = Get<LovePlusLegacySkinshipSession>("legacyDateSkinship");
            Require(session != null, "Seeded original script lost its production legacy owner.");
            var status = runtime?.Status + ":" + runtime?.PendingTicket + ":D5=" + session.State.SkinshipPhase +
                ":D6=" + session.KissPhase + ":taps=" + session.AcceptedPresses + ":kisses=" + session.KissAttempts;
            if (status != legacyLastStatus)
            {
                legacyLastStatus = status; legacyLastProgress = EditorApplication.timeSinceStartup;
                Debug.Log("LOVEPLUS_LEGACY_GRAPHICAL_PROGRESS: run=" + run + " " + status);
            }
            Require(EditorApplication.timeSinceStartup - legacyLastProgress < 150,
                "Original legacy graphical route stopped advancing: " + status);
            legacyMaximumPresses = Math.Max(legacyMaximumPresses, session.AcceptedPresses);
            legacyMaximumAttempts = Math.Max(legacyMaximumAttempts, session.KissAttempts);
            var presentation = typeof(LovePlusDemoBootstrap).GetField("legacyDatePresentation", Private).GetValue(demo);
            var input = presentation?.GetType().GetField("input", Private)?.GetValue(presentation) as UnityRenewalSkinshipInput;
            if (input != null && input.Active)
            {
                legacyObservedInput = input;
                input.SetEditorSamples(true);
                Require(Get<LovePlusLegacySkinshipResources>("renewalDateLegacy").Ready,
                    "Actual input opened before FEE/FEF/FF0 readiness.");
                if (session.KissActive)
                    Require(Get<LovePlusLoverDateSkinshipSession>("renewalDateInteraction").Control.Resources.Ssb.Ready,
                        "Actual D6 input opened before FF1 parsing completed.");
                if (run == 0) input.FeedEditorSample(false, false, Vector2.zero);
                else LegacyInteractionUiDriver.TryDrive(demo);
                var key = "run-" + run + (session.KissActive ? "-kiss" : "-touch");
                if (legacyCaptures.Add(key)) Capture(key);
            }
            //t912/8 is a child: its outer t912/4..6 (or52) owns1042,
            //while8 itself only calls1043. Test the presentation separately on
            //the actual earned point owner, without inserting a fake success
            //or restarting/resuming the suspended original parent VM.
            if (run == 1 && session.KissAttempts > 0 && !legacyCountProbeStarted)
            {
                Require(ExecuteLegacyCountProbe(runtime, 1042, 1) == 1,
                    "Actual1042 did not open its live-owner count window.");
                legacyCountProbeStarted = true;
                Debug.Log("LOVEPLUS_LEGACY_COUNT_PROBE: independent actual1042, live earned points, original child VM unchanged");
            }
            var countWindow = Get<Canvas>("canvas").GetComponentsInChildren<LovePlusLegacyKissCountPresenter>().SingleOrDefault();
            if (countWindow != null)
            {
                legacyCountFrames++;
                var expected = unchecked((ushort)(session.Points.Read(1, date.Date.CheckDateEffect(24)) +
                    session.Points.Read(2, date.Date.CheckDateEffect(24)) + session.Points.Reserve));
                if (!legacyCountProbeVisible && countWindow.State.Alpha >= .15f && countWindow.State.Current > 0 && expected > 0)
                {
                    Require(countWindow.UsesFirstOriginalScreen && countWindow.State.Target == expected,
                        "Count window did not read the actual earned point owner.");
                    var layers = countWindow.GetComponentsInChildren<RawImage>();
                    Require(layers.Length == 10 && layers.All(layer => layer.texture != null && layer.enabled && layer.gameObject.activeInHierarchy),
                        "Original count window lacks its actual texture layers.");
                    legacyCountProbeVisible = true;
                    legacyCountProbe = new { scope = "Independent actual1042 after a real held attempt, paired with actual1043; no points or original-script state changed",
                        target = expected, current = countWindow.State.Current, alpha = countWindow.State.Alpha,
                        attempts = session.KissAttempts, layers = layers.Length };
                    Capture("run-" + run + "-independent1042-live-earned-count");
                    // The child's actual1043 precedes its D6 attempt. Our later
                    // independent1042 must release its own task/texture lease.
                    Require(ExecuteLegacyCountProbe(runtime, 1043) == 1,
                        "Actual1043 did not release the independent count-window probe.");
                    RequireLegacyCountProbeReleased(presentation);
                    legacyCountProbeReleased = true;
                    Debug.Log("LOVEPLUS_LEGACY_COUNT_PROBE: actual1043 released count task and groups6/7/8");
                }
            }
            if (run == 1 && LegacyInteractionUiDriver.CompletedHeldGestures > 0 && legacyCaptures.Add("held"))
                Capture("actual-held-reaction");
            if (runtime?.Status == ScenarioRuntimeStatus.Completed)
            {
                Require(legacyLines > 0, "Original legacy script skipped its actual dialogue.");
                if (run == 0)
                    Require(legacyMaximumPresses == 0 && legacyMaximumAttempts == 0,
                        "Zero-input original route fabricated a physical attempt.");
                else
                    Require(legacyMaximumPresses > 0 && legacyMaximumAttempts > 0 && legacyCountFrames > 0 && legacyCountProbeVisible &&
                        LegacyInteractionUiDriver.CompletedHeldGestures > 0,
                        "Original tap/hold/count route was incomplete: presses=" + legacyMaximumPresses +
                        " attempts=" + legacyMaximumAttempts + " countFrames=" + legacyCountFrames +
                        " held=" + LegacyInteractionUiDriver.CompletedHeldGestures + " visibleCountProbe=" + legacyCountProbeVisible);
                if (run == 1)
                {
                    Require(legacyCountProbeReleased, "Independent count-window probe did not execute its actual1043 cleanup.");
                    RequireLegacyCountProbeReleased(presentation);
                }
                legacyRuns.Add(new { run, script = run == 0 ? "t913/13" : "t912/8", lines = legacyLines,
                    presses = legacyMaximumPresses, attempts = legacyMaximumAttempts, countFrames = legacyCountFrames,
                    pointerSamples = LegacyInteractionUiDriver.PointerSamples, heldSamples = LegacyInteractionUiDriver.HeldPointerSamples,
                    heldGestures = LegacyInteractionUiDriver.CompletedHeldGestures, countProbe = legacyCountProbe, countProbeReleased = legacyCountProbeReleased, result = runtime.ReturnValue });
                Capture("run-" + run + "-script-completed");
                Call("DisposeLoverDateSkinshipResources"); EndRun();
                legacyCleanupFrame = Time.frameCount; phase = 8; return;
            }
            if (EditorApplication.timeSinceStartup < nextDialogue) return;
            nextDialogue = EditorApplication.timeSinceStartup + .2;
            if (runtime?.PendingTicket?.Kind == ScenarioTicketKind.Dialogue)
            {
                var ticket = runtime.PendingTicket.ToString();
                if (legacyLastTicket != ticket) { legacyLastTicket = ticket; legacyLines++; }
                Call("OnScenarioAdvance");
            }
            else if (runtime?.PendingTicket?.Kind == ScenarioTicketKind.Choice)
            {
                var button = Get<Canvas>("canvas").GetComponentsInChildren<Button>().FirstOrDefault(value =>
                    value.name == "Scenario Choice 1" && value.IsActive() && value.IsInteractable());
                if (button != null) ClickVisibleChoice(button);
            }
        }
    }
}
